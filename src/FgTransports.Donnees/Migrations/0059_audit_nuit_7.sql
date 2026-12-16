-- Audit de nuit n°7 (versions 1.46 à 1.56).

-- 1. Il reste toujours au moins un type de compte administrateur utilisé : décocher « Utilisé » sur tous les types de
--    compte (ou supprimer le dernier type administrateur) bloquerait toutes les connexions, administrateur compris.
create or replace function fg.garder_un_type_admin() returns trigger
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  if not exists (select 1 from fg.types_compte where est_admin and actif) then
    raise exception using errcode = 'FG013',
      message = 'Il doit rester au moins un type de compte administrateur « utilisé » : sinon plus personne ne pourrait se connecter.';
  end if;
  return null;
end $$;
revoke all on function fg.garder_un_type_admin() from public;
drop trigger if exists z_garder_un_type_admin on fg.types_compte;
create constraint trigger z_garder_un_type_admin after update or delete on fg.types_compte
  deferrable initially deferred for each row execute function fg.garder_un_type_admin();

-- 2. « Enlever de tous les groupages » (debug n°36) : la confirmation nomme les groupages lus à l'ouverture du menu.
--    Si un collègue a changé les groupages du dossier entre-temps, on refuse au lieu d'enlever un groupage non montré.
create or replace function fg.degrouper_dossier(p_dossier bigint, p_etapes_confirmees bigint[]) returns int
language plpgsql security definer set search_path = fg, pg_temp as $$
declare v_actuelles bigint[];
begin
  if session_user = 'fg_app' and not fg.a_droit('groupages.modifier') then
    raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit de modifier les groupages.';
  end if;
  perform 1 from fg.etapes where dossier_id = p_dossier order by id for update;
  select coalesce(array_agg(id order by id), '{}') into v_actuelles from fg.etapes where dossier_id = p_dossier and groupage_id is not null;
  if v_actuelles <> coalesce((select array_agg(x order by x) from unnest(p_etapes_confirmees) x), '{}') then
    raise exception using errcode = 'FG001',
      message = 'Les groupages de ce dossier ont changé entre-temps (un collègue ?). Rouvrez le menu pour voir la liste à jour.';
  end if;
  return fg.degrouper_dossier(p_dossier);
end $$;
revoke all on function fg.degrouper_dossier(bigint, bigint[]) from public;
grant execute on function fg.degrouper_dossier(bigint, bigint[]) to fg_app;

-- 3. Palettes lues sur les CMR scannées (0057) : verrous contre deux postes en même temps, dossier archivé refusé,
--    une lecture identique à la grille efface l'ancien doute.
create or replace function fg.palettes_depuis_cmr(p_dossier bigint, p_lue boolean, p_sure boolean,
    p_chargees int, p_rendues int, p_livrees int, p_recues int, p_doute text, p_image bytea) returns text
language plpgsql security definer set search_path = fg, pg_temp as $$
declare
  d record;
  m record;
  v_doute text := nullif(trim(coalesce(p_doute, '')), '');
begin
  if session_user = 'fg_app' and not fg.a_droit('dossiers.modifier') then
    raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit de ranger les CMR.';
  end if;
  -- Audit n°7 : le dossier est verrouillé le temps de la lecture (deux postes qui rangent la même CMR passent l'un
  -- après l'autre au lieu de créer deux grilles) ; un dossier archivé ne reçoit plus de palettes.
  select id, numero, donneur_ordre_id, palettes_consignees into d from fg.dossiers where id = p_dossier for update;
  if not found then
    raise exception using errcode = 'FG010', message = 'Ce dossier n''existe plus.';
  end if;
  if exists (select 1 from fg.dossiers_archives x where x.dossier_id = p_dossier) then
    raise exception using errcode = 'FG013', message = format('Le dossier %s est archivé : la CMR n''y est pas rangée.', d.numero);
  end if;
  select * into m from fg.palettes_mouvements where dossier_id = p_dossier;

  if not p_lue then
    if m.id is not null or not d.palettes_consignees then return 'RIEN'; end if;
    v_doute := 'CMR d''un autre modèle : cases palettes non lues';
  elsif p_sure and v_doute is null then
    if m.id is not null then
      if (m.chargees, m.rendues, m.livrees, m.recues) = (p_chargees, p_rendues, p_livrees, p_recues) then
        delete from fg.palettes_a_verifier where dossier_id = p_dossier;   -- un ancien doute n'a plus lieu d'être
        return 'IDENTIQUE';
      end if;
      v_doute := format('grille déjà saisie (%s chargées, %s rendues, %s livrées, %s reçues), différente du scan',
                        m.chargees, m.rendues, m.livrees, m.recues);
    elsif coalesce(p_chargees, 0) + coalesce(p_rendues, 0) + coalesce(p_livrees, 0) + coalesce(p_recues, 0) = 0
          and not d.palettes_consignees then
      return 'RIEN';
    elsif d.donneur_ordre_id is null then
      v_doute := 'le dossier n''a pas de donneur d''ordre';
    else
      insert into fg.palettes_mouvements (tiers_id, dossier_id, chargees, rendues, livrees, recues, commentaire)
      values (d.donneur_ordre_id, p_dossier, p_chargees, p_rendues, p_livrees, p_recues, 'Lu sur la CMR scannée');
      delete from fg.palettes_a_verifier where dossier_id = p_dossier;
      perform fg.ecrire_journal('dossiers', p_dossier, 'PALETTES_CMR', 'Palettes lues sur la CMR scannée',
        jsonb_build_object('chargees', p_chargees, 'rendues', p_rendues, 'livrees', p_livrees, 'recues', p_recues));
      return 'ENREGISTRE';
    end if;
  end if;

  insert into fg.palettes_a_verifier (dossier_id, chargees, rendues, livrees, recues, doute, image)
  values (p_dossier, p_chargees, p_rendues, p_livrees, p_recues, coalesce(v_doute, 'lecture incertaine'), p_image)
  on conflict (dossier_id) do update set chargees = excluded.chargees, rendues = excluded.rendues, livrees = excluded.livrees,
    recues = excluded.recues, doute = excluded.doute, image = excluded.image;
  return 'A_VERIFIER';
end $$;
revoke all on function fg.palettes_depuis_cmr(bigint, boolean, boolean, int, int, int, int, text, bytea) from public;
grant execute on function fg.palettes_depuis_cmr(bigint, boolean, boolean, int, int, int, int, text, bytea) to fg_app;


create or replace function fg.valider_palettes_cmr(p_id bigint, p_version int, p_chargees int, p_rendues int,
    p_livrees int, p_recues int, p_version_grille int) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare
  a record;
  m record;
begin
  if session_user = 'fg_app' and not fg.a_droit('palettes.saisir') then
    raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit de saisir les palettes Europe.';
  end if;
  if least(p_chargees, p_rendues, p_livrees, p_recues) < 0 or p_chargees is null or p_rendues is null or p_livrees is null or p_recues is null then
    raise exception using errcode = 'FG010', message = 'Indiquez les 4 nombres de palettes (0 si la case est vide).';
  end if;
  -- Audit n°7 : lot et grille verrouillés : deux validations en même temps, la seconde est refusée.
  select * into a from fg.palettes_a_verifier where id = p_id and version = p_version for update;
  if not found then
    raise exception using errcode = 'FG003', message = 'Ce lot a déjà été vérifié ou modifié par quelqu''un d''autre. Actualisez la liste.';
  end if;
  select * into m from fg.palettes_mouvements where dossier_id = a.dossier_id for update;
  if m.id is distinct from null and m.version is distinct from p_version_grille
     or m.id is null and p_version_grille is not null then
    raise exception using errcode = 'FG003', message = 'La grille palettes de ce dossier a été modifiée entre-temps. Actualisez la liste.';
  end if;
  if m.id is null then
    insert into fg.palettes_mouvements (tiers_id, dossier_id, chargees, rendues, livrees, recues, commentaire)
    select d.donneur_ordre_id, d.id, p_chargees, p_rendues, p_livrees, p_recues, 'CMR scannée vérifiée à la main'
    from fg.dossiers d where d.id = a.dossier_id;
  else
    update fg.palettes_mouvements set chargees = p_chargees, rendues = p_rendues, livrees = p_livrees, recues = p_recues
    where id = m.id and version = p_version_grille;
    if not found then
      raise exception using errcode = 'FG003', message = 'La grille palettes de ce dossier a été modifiée entre-temps. Actualisez la liste.';
    end if;
  end if;
  delete from fg.palettes_a_verifier where id = p_id;
  perform fg.ecrire_journal('dossiers', a.dossier_id, 'PALETTES_CMR', 'Palettes de la CMR scannée vérifiées à la main',
    jsonb_build_object('chargees', p_chargees, 'rendues', p_rendues, 'livrees', p_livrees, 'recues', p_recues, 'doute', a.doute));
end $$;
revoke all on function fg.valider_palettes_cmr(bigint, int, int, int, int, int, int) from public;
grant execute on function fg.valider_palettes_cmr(bigint, int, int, int, int, int, int) to fg_app;

-- 4. Suppression d'un avoir en phase de test : ses dossiers reviennent sur la facture d'origine.
create or replace function fg.supprimer_facture_test(p_facture bigint) returns text
language plpgsql security definer set search_path = fg, pg_temp as $$
declare f fg.factures%rowtype; cibles bigint[]; af bigint; sf bigint; refact text;
begin
  if not exists (select 1 from fg.sessions s join fg.utilisateurs u on u.id = s.utilisateur_id join fg.types_compte t on t.id = u.type_compte_id
                  where s.id = fg.session_courante() and fg.session_valide() and t.est_admin and s.origine <> 'CLAUDE') then
    raise exception using errcode = 'FG005', message = 'Seul un administrateur peut supprimer une facture.';
  end if;
  if fg.parametre('facturation.suppression_test', 'non') <> 'oui' then
    raise exception using errcode = 'FG014', message = 'La suppression des factures est coupée (Paramètres > Paramètres divers : facturation.suppression_test). Faites un avoir.';
  end if;
  if not fg.base_locale() then
    raise exception using errcode = 'FG014', message = 'Sur le serveur de l''entreprise, une facture ne se supprime jamais. Faites un avoir.';
  end if;
  select * into f from fg.factures where id = p_facture for update;
  if not found then raise exception using errcode = 'FG010', message = 'Cette facture n''existe plus.'; end if;
  if exists (select 1 from fg.factures a where a.facture_origine_id = p_facture) then
    raise exception using errcode = 'FG015', message = format('La facture %s a un avoir : supprimez d''abord l''avoir.', f.numero);
  end if;
  if exists (select 1 from fg.reglements_affectations r where r.facture_id = p_facture) then
    raise exception using errcode = 'FG015', message = format('Un règlement est affecté à la facture %s : retirez d''abord le règlement.', f.numero);
  end if;
  perform set_config('fg.suppression_facture_test', 'on', true);
  if f.nature = 'AVOIR' then
    -- Audit n°7 : supprimer un avoir remet ses dossiers sur la facture d'origine (facturés, verrouillés). Avant, ils
    -- restaient « à facturer » alors que la facture d'origine n'était plus créditée : on les facturait deux fois.
    select coalesce(array_agg(distinct l.dossier_id), '{}') into cibles from fg.factures_lignes l
     where l.facture_id = p_facture and l.dossier_id is not null;
    perform 1 from fg.dossiers where id = any(cibles) order by id for update;
    select string_agg(numero, ', ' order by numero) into refact from fg.dossiers
     where id = any(cibles) and facture_id is not null and facture_id is distinct from f.facture_origine_id;
    if refact is not null then
      raise exception using errcode = 'FG015',
        message = format('Les dossiers %s ont déjà été refacturés depuis cet avoir : supprimez d''abord la nouvelle facture.', refact);
    end if;
    if f.facture_origine_id is not null then
      select id into sf from fg.statuts where code = 'FACTURE' and actif;
      with maj as (
        update fg.dossiers d set facture_id = f.facture_origine_id, verrouille = true,
               facture_le = (select o.cree_le from fg.factures o where o.id = f.facture_origine_id),
               statut_id = coalesce(sf, d.statut_id)
         where d.id = any(cibles) and d.facture_id is null returning d.id)
      insert into fg.dossiers_statuts (dossier_id, statut_id, origine, par)
      select id, sf, 'AUTOMATIQUE', fg.utilisateur_courant() from maj where sf is not null;
    end if;
  else
  -- Les dossiers de la facture redeviennent « à facturer » (comme après un avoir).
  select coalesce(array_agg(id), '{}') into cibles from fg.dossiers where facture_id = p_facture;
  perform 1 from fg.dossiers where id = any(cibles) order by id for update;
  update fg.dossiers set facture_le = null, verrouille = false, facture_id = null where id = any(cibles);
  select id into af from fg.statuts where a_facturer and actif order by ordre limit 1;
  if af is null then select id into af from fg.statuts where marque_livre and actif order by ordre limit 1; end if;
  if af is not null and f.nature = 'FACTURE' then
    with maj as (
      update fg.dossiers set statut_id = af where id = any(cibles) and livre_le is not null and statut_id is distinct from af returning id)
    insert into fg.dossiers_statuts (dossier_id, statut_id, origine, par)
    select id, af, 'AUTOMATIQUE', fg.utilisateur_courant() from maj;
  end if;
  end if;
  delete from fg.factures_tva where facture_id = p_facture;
  delete from fg.factures_fichiers where facture_id = p_facture;
  delete from fg.factures_lignes where facture_id = p_facture;
  delete from fg.factures where id = p_facture;
  perform set_config('fg.suppression_facture_test', '', true);
  perform fg.ecrire_journal('factures', p_facture, 'SUPPRESSION_TEST',
    format('%s %s supprimé(e) en phase de test — %s — %s € TTC — %s dossier(s) ' || case f.nature when 'AVOIR' then 'remis sur la facture d''origine' else 'remis à facturer' end,
           case f.nature when 'AVOIR' then 'Avoir' else 'Facture' end, f.numero, f.client->>'nom', f.total_ttc, cardinality(cibles)), null);
  return f.numero;
end $$;
revoke all on function fg.supprimer_facture_test(bigint) from public;
grant execute on function fg.supprimer_facture_test(bigint) to fg_app;
