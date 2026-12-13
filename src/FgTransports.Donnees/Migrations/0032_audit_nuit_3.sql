-- Audit de nuit n°3 (13/12/2026).
--
-- 1. Les migrations 0028 et 0030 ont modifié le service ou le sens de vieux dossiers repris de Winfret ; le déclencheur
--    des étapes leur a créé des étapes de planning (ramasse, livraison…) datées de leur date d'origine : des milliers de
--    lignes « en retard » dans les plannings. On les retire (dossiers livrés ou facturés, étapes non groupées créées par
--    ces deux migrations), et un dossier livré ou facturé ne reçoit plus d'étapes quand on change son sens ou son service.
-- 2. Rangement du sens DEPART : les codes ne sont plus écrits en dur (paramètres) ; un dossier sans code postal de
--    livraison connu reste en DEPART (à ranger à la main) au lieu de partir en Bordeaux livraison par défaut.
-- 3. Avoir : seuls les dossiers réellement livrés repassent au statut « livré » ; les autres gardent leur statut.

-- ---------------------------------------------------------------- 1. étapes de planning des vieux dossiers
delete from fg.etapes e
 using fg.dossiers d
 where d.id = e.dossier_id and e.groupage_id is null
   and (d.livre_le is not null or d.verrouille)
   and e.cree_le in (select appliquee_le from fg.migrations where numero in (28, 30));

create or replace function fg.dossier_etapes() returns trigger
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  if fg.en_reprise() then return null; end if;
  -- Dossier déjà livré ou facturé : plus rien à planifier.
  if tg_op = 'UPDATE' and (new.livre_le is not null or new.verrouille) then return null; end if;
  if tg_op = 'INSERT' or new.sens_id is distinct from old.sens_id or new.service_id is distinct from old.service_id then
    perform fg.generer_etapes(new.id);
  end if;
  return null;
end $$;

-- ---------------------------------------------------------------- 2. sens DEPART paramétrable
insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('reprise.sens_depart', 'DEPART', 'Reprise Winfret : code du sens à ranger selon le département de livraison', 'Reprise Winfret'),
  ('reprise.sens_depart_liste', 'LILLE_LIV', 'Reprise Winfret : code du sens donné quand le département (ou pays) est dans la liste « sens DEPART »', 'Reprise Winfret'),
  ('reprise.sens_depart_autres', 'BORD_LIV', 'Reprise Winfret : code du sens donné pour les autres départements (ou pays)', 'Reprise Winfret')
on conflict (cle) do nothing;

create or replace function fg.sens_selon_livraison(p_cp text, p_pays text) returns bigint
language sql stable security definer set search_path = fg, pg_temp as $$
  with liste as (
    select array_agg(upper(btrim(x))) as v
      from regexp_split_to_table(coalesce((select valeur from fg.parametres where cle = 'reprise.depart_lille'), ''), '[,; ]+') x
     where btrim(x) <> ''),
  cle as (
    select case when coalesce(nullif(upper(btrim(p_pays)), ''), 'FR') <> 'FR' then upper(btrim(p_pays))
                else left(regexp_replace(coalesce(p_cp, ''), '\s', '', 'g'), 2) end as k)
  select id from fg.sens
   where (select k from cle) <> ''   -- adresse de livraison inconnue : on ne devine pas
     and code = case when (select k from cle) = any(coalesce((select v from liste), array[]::text[]))
                     then coalesce(nullif(btrim(fg.parametre('reprise.sens_depart_liste', 'LILLE_LIV')), ''), 'LILLE_LIV')
                     else coalesce(nullif(btrim(fg.parametre('reprise.sens_depart_autres', 'BORD_LIV')), ''), 'BORD_LIV') end
$$;

create or replace function fg.dossier_sens_depart() returns trigger
language plpgsql security definer set search_path = fg, pg_temp as $$
declare cp text; pays text; s bigint;
begin
  if new.sens_id is null or new.sens_id is distinct from
     (select id from fg.sens where code = coalesce(nullif(btrim(fg.parametre('reprise.sens_depart', 'DEPART')), ''), 'DEPART')) then
    return new;
  end if;
  if new.destinataire_id is not null then
    select code_postal, pays_code into cp, pays from fg.tiers where id = new.destinataire_id;
  else
    cp := new.destinataire_ponctuel ->> 'CodePostal';
    pays := new.destinataire_ponctuel ->> 'PaysCode';
  end if;
  s := fg.sens_selon_livraison(cp, pays);
  if s is not null then new.sens_id := s; end if;
  return new;
end $$;

-- ---------------------------------------------------------------- 3. avoir
create or replace function fg.emettre_avoir(p_facture bigint, p_dossiers bigint[], p_date date, p_motif text) returns bigint
language plpgsql security definer set search_path = fg, pg_temp as $$
declare f fg.factures%rowtype; aid bigint; nb int; deja text; cibles bigint[]; af bigint;
begin
  perform fg.exiger('factures.avoir', 'Vous n''avez pas le droit de faire un avoir.');
  select * into f from fg.factures where id = p_facture for update;  -- deux avoirs en même temps : l'un attend l'autre
  if not found or f.nature <> 'FACTURE' then
    raise exception using errcode = 'FG010', message = 'Un avoir se fait sur une facture.';
  end if;
  if nullif(trim(p_motif), '') is null then
    raise exception using errcode = 'FG010', message = 'Indiquez le motif de l''avoir.';
  end if;
  -- Les lignes sans dossier (saisies à la main, reprises de Winfret) ne font pas partie des dossiers à remettre « à facturer ».
  select coalesce(array_agg(distinct dossier_id) filter (where dossier_id is not null), '{}') into cibles from fg.factures_lignes
  where facture_id = p_facture and (p_dossiers is null or dossier_id = any(p_dossiers));
  if p_dossiers is not null and cardinality(cibles) = 0 then
    raise exception using errcode = 'FG010', message = 'Aucun dossier de cette facture n''est choisi.';
  end if;
  perform 1 from fg.dossiers where id = any(cibles) order by id for update;
  select string_agg(distinct coalesce(l.dossier_numero, 'lignes sans dossier'), ', ') into deja
  from fg.factures_lignes l join fg.factures a on a.id = l.facture_id
  where a.facture_origine_id = p_facture and (l.dossier_id = any(cibles) or (p_dossiers is null and l.dossier_id is null));
  if deja is not null then
    raise exception using errcode = 'FG015', message = format('Un avoir a déjà été fait pour : %s.', deja);
  end if;
  insert into fg.factures (numero, nature, societe_id, tiers_id, client, date_facture, date_echeance, regime_tva, mention_tva, cmr_jointes,
                           total_ht, total_tva, total_ttc, facture_origine_id, motif)
  values (fg.numero_facture(), 'AVOIR', f.societe_id, f.tiers_id, f.client, p_date, p_date, f.regime_tva, f.mention_tva, false,
          0, 0, 0, p_facture, trim(p_motif))
  returning id into aid;
  perform fg.exiger_date_chronologique(aid, p_date);
  insert into fg.factures_lignes (facture_id, ordre, dossier_id, dossier_numero, detail, article_code, libelle, quantite, prix_unitaire, montant_ht, taux_tva, compte_vente)
  select aid, ordre, dossier_id, dossier_numero, detail, article_code, libelle, -quantite, prix_unitaire, -montant_ht, taux_tva, compte_vente
  from fg.factures_lignes where facture_id = p_facture and (dossier_id = any(cibles) or (p_dossiers is null and dossier_id is null)) order by ordre;
  get diagnostics nb = row_count;
  if nb = 0 then raise exception using errcode = 'FG015', message = 'Il n''y a rien à créditer sur cette facture.'; end if;
  perform fg.facture_totaliser(aid);
  -- Le dossier rouvert reprend le statut « à facturer » s'il en existe un (paramétrage), sinon le statut « livré ».
  select id into af from fg.statuts where a_facturer and actif order by ordre limit 1;
  if af is null then select id into af from fg.statuts where marque_livre and actif order by ordre limit 1; end if;
  -- Seuls les dossiers réellement livrés prennent ce statut : un dossier jamais livré (ou annulé) garde le sien.
  update fg.dossiers set facture_le = null, verrouille = false, facture_id = null where id = any(cibles);
  if af is not null then
    with maj as (
      update fg.dossiers set statut_id = af where id = any(cibles) and livre_le is not null and statut_id is distinct from af returning id)
    insert into fg.dossiers_statuts (dossier_id, statut_id, origine, par)
    select id, af, 'AUTOMATIQUE', fg.utilisateur_courant() from maj;
  end if;
  perform fg.ecrire_journal('factures', aid, 'AVOIR',
    (select format('Avoir %s sur la facture %s — %s € TTC — %s', numero, f.numero, total_ttc, motif) from fg.factures where id = aid), null);
  return aid;
end $$;


-- ---------------------------------------------------------------- 4. totaux de la hausse gasoil après réouverture
-- La ligne de hausse d'un dossier rouvert est recalculée (0026) : les totaux des hausses concernées (ancienne et
-- nouvelle) le sont aussi, sinon le nombre de dossiers et le montant affichés sur la hausse seraient faux.
create or replace function fg.gasoil_apres_reouverture() returns trigger
language plpgsql security definer set search_path = fg, pg_temp as $$
declare avant bigint[]; h bigint;
begin
  if pg_trigger_depth() = 1 and not fg.en_reprise()
     and (old.verrouille or old.facture_le is not null) and not new.verrouille and new.facture_le is null then
    select coalesce(array_agg(distinct hausse_gasoil_id), '{}') into avant
      from fg.dossiers_prefacturation where dossier_id = new.id and hausse_gasoil_id is not null;
    perform fg.gasoil_recalculer_dossier(new.id);
    for h in select distinct x from (
               select unnest(avant) as x
               union select hausse_gasoil_id from fg.dossiers_prefacturation where dossier_id = new.id and hausse_gasoil_id is not null) t
             where x is not null loop
      perform fg.gasoil_totaliser(h);
    end loop;
  end if;
  return null;
end $$;


-- ---------------------------------------------------------------- 5. un client retiré d'une hausse
create or replace function fg.modifier_clients_hausse_gasoil(p_hausse bigint, p_tiers bigint[]) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare h fg.hausses_gasoil%rowtype; conflit text; ajoutes bigint[]; retires bigint[]; r record;
begin
  perform fg.gasoil_exiger_droit();
  select * into h from fg.hausses_gasoil where id = p_hausse for update;
  if not found or h.annulee then
    raise exception using errcode = 'FG010', message = 'Cette hausse gasoil a été annulée : elle ne peut plus être modifiée.';
  end if;
  if coalesce(array_length(p_tiers, 1), 0) = 0 then
    raise exception using errcode = 'FG010', message = 'Gardez au moins un client (ou annulez la hausse).';
  end if;
  select array_agg(distinct x) into ajoutes from unnest(p_tiers) x
   where not exists (select 1 from fg.hausses_gasoil_tiers where hausse_id = p_hausse and tiers_id = x);
  select array_agg(tiers_id) into retires from fg.hausses_gasoil_tiers where hausse_id = p_hausse and tiers_id <> all(p_tiers);
  if ajoutes is null and retires is null then return; end if;

  select string_agg(distinct format('%s (hausse du %s au %s)', t.code, to_char(o.periode_debut, 'DD/MM/YYYY'), to_char(o.periode_fin, 'DD/MM/YYYY')), ', ')
    into conflit
  from fg.hausses_gasoil o join fg.hausses_gasoil_tiers ht on ht.hausse_id = o.id join fg.tiers t on t.id = ht.tiers_id
  where o.id <> p_hausse and not o.annulee and ht.tiers_id = any(coalesce(ajoutes, '{}'))
    and o.periode_debut <= h.periode_fin and o.periode_fin >= h.periode_debut;
  if conflit is not null then
    raise exception using errcode = 'FG013', message = format('Une autre hausse gasoil s''applique déjà sur cette période pour : %s.', conflit);
  end if;

  delete from fg.hausses_gasoil_tiers where hausse_id = p_hausse and tiers_id = any(coalesce(retires, '{}'));
  insert into fg.hausses_gasoil_tiers (hausse_id, tiers_id) select p_hausse, unnest(coalesce(ajoutes, '{}'));
  update fg.tiers set soumis_hausse_gasoil = true where id = any(coalesce(ajoutes, '{}')) and not soumis_hausse_gasoil and est_donneur_ordre;
  -- Un client retiré garde sa coche s'il est encore dans une autre hausse non annulée.
  update fg.tiers t set soumis_hausse_gasoil = false
   where t.id = any(coalesce(retires, '{}')) and t.soumis_hausse_gasoil
     and not exists (select 1 from fg.hausses_gasoil_tiers ht join fg.hausses_gasoil o on o.id = ht.hausse_id
                      where ht.tiers_id = t.id and not o.annulee);

  for r in select d.id from fg.dossiers d
            where d.donneur_ordre_id = any(coalesce(ajoutes, '{}') || coalesce(retires, '{}'))
              and d.date_enlevement between h.periode_debut and h.periode_fin
              and d.facture_le is null and not d.verrouille loop
    perform fg.gasoil_recalculer_dossier(r.id);
  end loop;
  perform fg.gasoil_totaliser(p_hausse);
  perform fg.ecrire_journal('hausses_gasoil', p_hausse, 'MODIFICATION',
    format('Hausse gasoil %s %% du %s au %s : clients ajoutés : %s ; retirés : %s', h.pourcentage, to_char(h.periode_debut, 'DD/MM/YYYY'),
           to_char(h.periode_fin, 'DD/MM/YYYY'),
           coalesce((select string_agg(code, ', ' order by code) from fg.tiers where id = any(ajoutes)), 'aucun'),
           coalesce((select string_agg(code, ', ' order by code) from fg.tiers where id = any(retires)), 'aucun')),
    jsonb_build_object('ajoutes', ajoutes, 'retires', retires));
end $$;

-- ---------------------------------------------------------------- 6. la reprise ne recrée plus le sens « départ » actif
create or replace function fg.reprise_parametre(p_execution bigint, p_table text, p_code text) returns bigint
language plpgsql security definer set search_path = fg, pg_temp as $$
declare id_ bigint;
begin
  if p_code is null then return null; end if;
  execute format('select id from fg.%I where code = $1', p_table) into id_ using p_code;
  if id_ is null then
    if p_table = 'articles' then
      insert into fg.articles (code, libelle) values (p_code, p_code) returning id into id_;
    else
      -- Le sens « départ » de Winfret n'est qu'un sens d'attente : recréé inactif, le déclencheur range ses dossiers.
      execute format('insert into fg.%I (code, libelle, actif) values ($1, $1, $2) returning id', p_table) into id_
        using p_code, not (p_table = 'sens' and p_code = fg.parametre('reprise.sens_depart'));
    end if;
    perform fg.reprise_noter(p_execution, p_table, p_code, 'INFO',
      format('Code %s inconnu : créé dans le paramétrage (%s). Vérifiez son libellé ou ajoutez une conversion.', p_code, p_table));
  end if;
  return id_;
end $$;

update fg.sens set actif = false
 where code = fg.parametre('reprise.sens_depart') and actif
   and not exists (select 1 from fg.dossiers d where d.sens_id = fg.sens.id and d.facture_le is null and not d.verrouille);
