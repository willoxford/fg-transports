-- 1.49.0 — Retours de la séance de debug du 16/12/2026.

-- n°5 : la clôture des groupages ne sert pas. Tous les groupages sont rouverts et restent ouverts
-- (la colonne est gardée pour ne pas casser la reprise, mais elle vaut toujours « non »).
update fg.groupages set cloture = false where cloture;

create or replace function fg.groupage_jamais_cloture() returns trigger
language plpgsql as $$
begin
  new.cloture := false;
  return new;
end $$;

drop trigger if exists groupage_jamais_cloture on fg.groupages;
create trigger groupage_jamais_cloture before insert or update on fg.groupages
  for each row execute function fg.groupage_jamais_cloture();

-- n°7 : les plannings de traction s'appellent désormais par leur quai. Le choix « affiché par défaut »
-- devient une case réglable du planning (avant, il dépendait du mot « Traction » dans le nom).
alter table fg.types_planning add column if not exists affiche_par_defaut boolean not null default true;
update fg.types_planning set affiche_par_defaut = false where libelle ilike 'Traction%';
update fg.types_planning set libelle = 'Quai de Lille' where code = '03' and libelle = 'Traction vers Bordeaux';
update fg.types_planning set libelle = 'Quai de Bordeaux' where code = '04' and libelle = 'Traction vers Lille';

-- n°10 : dans la liste des sens, livraison Bordeaux avant livraison Lille (seulement si l'ordre de départ n'a pas été retouché).
update fg.sens set ordre = case code when 'BORD_LIV' then 1 else 2 end
 where code in ('BORD_LIV', 'LILLE_LIV')
   and (select ordre from fg.sens where code = 'LILLE_LIV') = 1
   and (select ordre from fg.sens where code = 'BORD_LIV') = 2;

-- n°19 : 3 lignes de préfacturation par défaut au plus par donneur d'ordre (il ne reste qu'à taper le prix de vente).
-- (contrôlé à l'ajout seulement : une fusion de tiers, qui rattache des lignes existantes, n'est jamais refusée)
create or replace function fg.prefacturation_defaut_maximum() returns trigger
language plpgsql as $$
begin
  if (select count(*) from fg.tiers_prefacturation_defaut where tiers_id = new.tiers_id) > 3 then
    raise exception using errcode = 'FG001', message = 'Trois lignes de préfacturation par défaut au plus par donneur d''ordre.';
  end if;
  return null;
end $$;

drop trigger if exists prefacturation_defaut_maximum on fg.tiers_prefacturation_defaut;
create constraint trigger prefacturation_defaut_maximum after insert on fg.tiers_prefacturation_defaut
  deferrable initially deferred for each row execute function fg.prefacturation_defaut_maximum();

-- n°21 : la liste des dossiers montait au plus à 20 000 lignes sans le dire. La limite devient un réglage
-- (100 000 par défaut) et l'écran prévient quand elle est atteinte.
insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('dossiers.limite_liste', '100000', 'Nombre de dossiers affichés au plus dans la liste des dossiers (au-delà, un message demande d''affiner la période)', 'Dossiers')
on conflict (cle) do nothing;

-- n°29 : PHASE DE TEST SEULEMENT. L'administrateur peut supprimer une facture (au lieu de faire un avoir) pour
-- recommencer ses essais. Trois verrous : compte administrateur (pas Claude), réglage « facturation.suppression_test »
-- à « oui », et base sur le PC lui-même (connexion locale) : sur le serveur de l'entreprise, c'est toujours refusé.
-- Hors de cette fonction, une facture émise ne se supprime et ne se modifie toujours jamais.
insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('facturation.suppression_test', 'oui',
   'Phase de test : l''administrateur peut supprimer une facture (« oui » / « non »). Jamais possible sur le serveur de l''entreprise.', 'Facturation')
on conflict (cle) do nothing;

-- Passe-droit lu par les gardes d'immuabilité : seulement à l'intérieur de fg.supprimer_facture_test (fonction du
-- propriétaire), jamais pour une requête faite directement par le logiciel.
create or replace function fg.en_suppression_facture_test() returns boolean
language sql stable as $$
  select coalesce(current_setting('fg.suppression_facture_test', true), '') = 'on' and current_user is distinct from session_user
$$;

create or replace function fg.facture_immuable() returns trigger
language plpgsql as $$
declare suivi text[] := array['envoyee_le', 'relance1_le', 'relance2_le', 'relance3_le', 'relance4_le', 'exportee_le', 'version', 'modifie_par', 'modifie_le',
                              'tiers_id'];  -- la fusion de deux tiers rattache les factures au tiers conservé (l'identité imprimée ne change pas)
begin
  if tg_op = 'DELETE' and fg.en_suppression_facture_test() then return old; end if;
  -- les totaux sont posés juste après les lignes, dans la transaction même de l'émission
  if old.cree_le = now() then suivi := suivi || array['total_ht', 'total_tva', 'total_ttc']; end if;
  if tg_op = 'DELETE' then
    raise exception using errcode = 'FG014', message = 'Une facture émise ne se supprime jamais. Faites un avoir.';
  end if;
  if (to_jsonb(old) - suivi) <> (to_jsonb(new) - suivi) then
    raise exception using errcode = 'FG014', message = format('La facture %s est émise : elle ne se modifie jamais. Faites un avoir.', old.numero);
  end if;
  return new;
end $$;

create or replace function fg.ligne_facture_immuable() returns trigger
language plpgsql as $$
begin
  if tg_op = 'DELETE' and fg.en_suppression_facture_test() then return old; end if;
  raise exception using errcode = 'FG014', message = 'Une facture émise ne se modifie jamais. Faites un avoir.';
end $$;

create or replace function fg.factures_tva_immuable() returns trigger
language plpgsql as $$
begin
  if tg_op = 'DELETE' and fg.en_suppression_facture_test() then return old; end if;
  -- Seulement pendant la transaction d'émission de la facture.
  if exists (select 1 from fg.factures f where f.id = old.facture_id and f.cree_le = now()) then return old; end if;
  raise exception using errcode = 'FG014', message = 'Une facture émise ne se modifie jamais. Faites un avoir.';
end $$;

-- Vrai si la base tourne sur le PC lui-même (installation de test) : connexion locale, pas par le réseau.
create or replace function fg.base_locale() returns boolean
language sql stable as $$
  select inet_server_addr() is null or inet_server_addr() <<= inet '127.0.0.0/8' or inet_server_addr() = inet '::1'
$$;

create or replace function fg.supprimer_facture_test(p_facture bigint) returns text
language plpgsql security definer set search_path = fg, pg_temp as $$
declare f fg.factures%rowtype; cibles bigint[]; af bigint;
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
  delete from fg.factures_tva where facture_id = p_facture;
  delete from fg.factures_fichiers where facture_id = p_facture;
  delete from fg.factures_lignes where facture_id = p_facture;
  delete from fg.factures where id = p_facture;
  perform set_config('fg.suppression_facture_test', '', true);
  perform fg.ecrire_journal('factures', p_facture, 'SUPPRESSION_TEST',
    format('%s %s supprimé(e) en phase de test — %s — %s € TTC — %s dossier(s) remis à facturer',
           case f.nature when 'AVOIR' then 'Avoir' else 'Facture' end, f.numero, f.client->>'nom', f.total_ttc, cardinality(cibles)), null);
  return f.numero;
end $$;
revoke all on function fg.supprimer_facture_test(bigint) from public;
grant execute on function fg.supprimer_facture_test(bigint) to fg_app;
