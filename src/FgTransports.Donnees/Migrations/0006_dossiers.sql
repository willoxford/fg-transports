-- =====================================================================================================
-- FG Transports — Lot 2 — Dossiers (D-ROUTE)
-- =====================================================================================================

-- ---------------------------------------------------------------------- paramétrage
create table fg.sens (
  id bigint generated always as identity primary key,
  code text not null unique,
  libelle text not null,
  agence_livraison_id bigint references fg.agences,   -- zone de livraison
  ordre int not null default 0,
  actif boolean not null default true,
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz
);

create table fg.services (
  id bigint generated always as identity primary key,
  code text not null unique,
  libelle text not null,
  ordre int not null default 0,
  actif boolean not null default true,
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz
);

-- Statuts : nom, couleur, déclencheur (type de document joint), choix à la main, rôle dans la facturation.
create table fg.statuts (
  id bigint generated always as identity primary key,
  code text not null unique,
  libelle text not null,
  couleur text not null default '#9AA5B1' check (couleur ~ '^#[0-9A-Fa-f]{6}$'),
  categorie_document_id bigint references fg.categories_documents,  -- posé quand on joint ce type de document
  manuel boolean not null default false,          -- peut être posé à la main
  marque_livre boolean not null default false,    -- le dossier est livré (condition pour facturer)
  a_facturer boolean not null default false,      -- posé automatiquement : livré + facturable + pas encore facturé
  ordre int not null default 0,
  actif boolean not null default true,
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz
);

-- Trajets mémorisés : les km d'un trajet ne sont demandés (ou calculés) qu'une fois.
create table fg.trajets (
  id bigint generated always as identity primary key,
  pays_depart char(2) not null, cp_depart text not null, ville_depart text not null,
  pays_arrivee char(2) not null, cp_arrivee text not null, ville_arrivee text not null,
  km numeric(8,1) not null check (km > 0),
  source text not null default 'MANUEL' check (source in ('MANUEL', 'GOOGLE', 'IMPORT')),
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz,
  unique (pays_depart, cp_depart, ville_depart, pays_arrivee, cp_arrivee, ville_arrivee)
);

-- Les trajets sont comparés sans accents ni espaces : « Mazères » = « MAZERES ».
create function fg.trajet_normaliser() returns trigger
language plpgsql as $$
begin
  new.pays_depart := upper(btrim(new.pays_depart)); new.pays_arrivee := upper(btrim(new.pays_arrivee));
  new.cp_depart := coalesce(fg.compacter(new.cp_depart), ''); new.ville_depart := coalesce(fg.compacter(new.ville_depart), '');
  new.cp_arrivee := coalesce(fg.compacter(new.cp_arrivee), ''); new.ville_arrivee := coalesce(fg.compacter(new.ville_arrivee), '');
  return new;
end $$;
create trigger a0_normaliser before insert or update on fg.trajets for each row execute function fg.trajet_normaliser();

alter table fg.tiers add column service_defaut_id bigint references fg.services;

-- ---------------------------------------------------------------------- dossiers
create table fg.dossiers (
  id bigint generated always as identity primary key,
  numero text not null unique,
  agence_id bigint references fg.agences,
  sens_id bigint references fg.sens,
  service_id bigint references fg.services,
  facturable boolean not null default true,
  donneur_ordre_id bigint references fg.tiers,
  expediteur_id bigint references fg.tiers,
  expediteur_ponctuel jsonb,       -- adresse ponctuelle (« * » puis Entrée)
  destinataire_id bigint references fg.tiers,
  destinataire_ponctuel jsonb,
  -- marchandise
  quantite numeric(10,2) not null default 0,
  poids_kg numeric(12,2),
  poids_taxable_kg numeric(12,2),
  ml numeric(8,2) not null default 0,
  ml_force boolean not null default false,
  volume_m3 numeric(10,3),
  hayon boolean not null default false,
  palettes_consignees boolean not null default false,
  palettes_nombre int,
  adr boolean not null default false,
  adr_onu text, adr_classe text, adr_groupe text, adr_designation text, adr_quantite text,
  -- dates et références
  date_enlevement date,
  imperatif_enlevement text,
  ref_enlevement text,
  date_livraison date,
  imperatif_livraison text,
  ref_livraison text,
  immatriculation text,
  enl_on_truck boolean not null default false,
  liv_on_truck boolean not null default false,
  enlevement_par_id bigint references fg.tiers,
  livraison_par_id bigint references fg.tiers,
  transbordement boolean not null default false,
  quai_transbordement_agence_id bigint references fg.agences,
  commentaires text,
  -- CO2
  km numeric(8,1),
  profil_co2_id bigint references fg.profils_co2,
  co2_kg numeric(12,4),
  -- champs Winfret peu utilisés (masqués par défaut)
  nature_marchandise text,
  valeur_marchandise numeric(12,2),
  assurance_ad_valorem boolean not null default false,
  contre_remboursement numeric(12,2),
  -- totaux de préfacturation (tenus à jour par la base)
  total_vente numeric(12,2) not null default 0,
  total_achat numeric(12,2) not null default 0,
  -- statut et facturation
  statut_id bigint references fg.statuts,
  livre_le timestamptz,
  facture_le timestamptz,
  verrouille boolean not null default false,       -- facturé : seuls Compta et Secrétariat peuvent le modifier
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz
);
create index on fg.dossiers (date_enlevement);
create index on fg.dossiers (cree_le);
create index on fg.dossiers (donneur_ordre_id);
create index on fg.dossiers (expediteur_id);
create index on fg.dossiers (destinataire_id);
create index on fg.dossiers (statut_id);
create index on fg.dossiers using gin (ref_enlevement ext.gin_trgm_ops);

create table fg.dossiers_marchandises (
  id bigint generated always as identity primary key,
  dossier_id bigint not null references fg.dossiers on delete cascade,
  ordre int not null default 0,
  quantite numeric(10,2) not null default 0,
  emballage_id bigint references fg.emballages,
  description text,
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz
);
create index on fg.dossiers_marchandises (dossier_id);

create table fg.dossiers_prefacturation (
  id bigint generated always as identity primary key,
  dossier_id bigint not null references fg.dossiers on delete cascade,
  ordre int not null default 0,
  article_id bigint not null references fg.articles,
  libelle text,
  quantite numeric(12,3) not null default 1,
  prix_vente numeric(12,2),
  taux_tva_id bigint references fg.taux_tva,
  prix_achat numeric(12,2),
  sous_traitant_id bigint references fg.tiers,
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz
);
create index on fg.dossiers_prefacturation (dossier_id);

create table fg.dossiers_statuts (
  id bigint generated always as identity primary key,
  dossier_id bigint not null references fg.dossiers on delete cascade,
  statut_id bigint references fg.statuts,
  origine text not null,     -- MANUEL, DOCUMENT, AUTOMATIQUE
  quand timestamptz not null default now(),
  par bigint
);
create index on fg.dossiers_statuts (dossier_id);

-- ---------------------------------------------------------------------- règles

-- Totaux de préfacturation tenus à jour par la base.
create function fg.dossier_recalculer_totaux(p_dossier bigint) returns void
language sql security definer set search_path = fg, pg_temp as $$
  update fg.dossiers d set
    total_vente = coalesce((select sum(round(quantite * coalesce(prix_vente, 0), 2)) from fg.dossiers_prefacturation where dossier_id = p_dossier), 0),
    total_achat = coalesce((select sum(round(quantite * coalesce(prix_achat, 0), 2)) from fg.dossiers_prefacturation where dossier_id = p_dossier), 0)
  where d.id = p_dossier
    and (d.total_vente, d.total_achat) is distinct from (
      coalesce((select sum(round(quantite * coalesce(prix_vente, 0), 2)) from fg.dossiers_prefacturation where dossier_id = p_dossier), 0),
      coalesce((select sum(round(quantite * coalesce(prix_achat, 0), 2)) from fg.dossiers_prefacturation where dossier_id = p_dossier), 0))
$$;

create function fg.prefacturation_apres() returns trigger
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  perform fg.dossier_recalculer_totaux(coalesce(new.dossier_id, old.dossier_id));
  return null;
end $$;
create trigger y_totaux after insert or update or delete on fg.dossiers_prefacturation
  for each row execute function fg.prefacturation_apres();

-- Pose un statut et l'historise. Si le statut marque le dossier « livré », et qu'il est facturable et pas facturé,
-- le statut « à facturer » est posé à la suite.
create function fg.poser_statut(p_dossier bigint, p_statut bigint, p_origine text) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare s fg.statuts%rowtype; d fg.dossiers%rowtype; af bigint;
begin
  select * into s from fg.statuts where id = p_statut;
  select * into d from fg.dossiers where id = p_dossier for update;
  if d.id is null or s.id is null then return; end if;
  if p_origine = 'MANUEL' and session_user = 'fg_app' then
    if not s.manuel then
      raise exception using errcode = 'FG011', message = format('Le statut %s ne se pose pas à la main.', s.libelle);
    end if;
    if not fg.a_droit('dossiers.statut') then
      raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit de changer le statut des dossiers.';
    end if;
  end if;
  update fg.dossiers set statut_id = p_statut,
         livre_le = case when s.marque_livre and livre_le is null then now() else livre_le end
   where id = p_dossier;
  insert into fg.dossiers_statuts (dossier_id, statut_id, origine, par) values (p_dossier, p_statut, p_origine, fg.utilisateur_courant());
  if s.marque_livre and d.facturable and d.facture_le is null then
    select id into af from fg.statuts where a_facturer and actif order by ordre limit 1;
    if af is not null then
      update fg.dossiers set statut_id = af where id = p_dossier;
      insert into fg.dossiers_statuts (dossier_id, statut_id, origine, par) values (p_dossier, af, 'AUTOMATIQUE', fg.utilisateur_courant());
    end if;
  end if;
end $$;

-- Joindre un document peut poser un statut (commande du client → OTCLIENT, CMR signée → LIVRÉ).
create function fg.document_statut() returns trigger
language plpgsql security definer set search_path = fg, pg_temp as $$
declare st bigint;
begin
  if new.objet_type = 'dossiers' and new.categorie_id is not null then
    select id into st from fg.statuts where categorie_document_id = new.categorie_id and actif order by ordre limit 1;
    if st is not null then perform fg.poser_statut(new.objet_id, st, 'DOCUMENT'); end if;
  end if;
  return null;
end $$;
create trigger y_statut after insert on fg.documents for each row execute function fg.document_statut();

-- Un dossier facturé est verrouillé : seuls les ayants droit (Compta, Secrétariat) peuvent le modifier ou le débloquer.
create function fg.dossier_verrou() returns trigger
language plpgsql as $$
declare dossier bigint; verrou boolean;
begin
  if current_user <> 'fg_app' then return coalesce(new, old); end if;
  if tg_table_name = 'dossiers' then
    if tg_op = 'UPDATE' and old.verrouille and new.verrouille and not fg.a_droit('dossiers.factures') then
      raise exception using errcode = 'FG012', message = format('Le dossier %s est facturé : il est verrouillé. Seules la Compta et le Secrétariat peuvent le modifier.', old.numero);
    end if;
    if tg_op = 'UPDATE' and old.verrouille <> new.verrouille and not fg.a_droit('dossiers.factures') then
      raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit de débloquer un dossier facturé.';
    end if;
    if tg_op = 'DELETE' and old.verrouille then
      raise exception using errcode = 'FG012', message = format('Le dossier %s est facturé : il ne peut pas être supprimé.', old.numero);
    end if;
    return coalesce(new, old);
  end if;
  dossier := coalesce(new.dossier_id, old.dossier_id);
  select verrouille into verrou from fg.dossiers where id = dossier;
  if verrou and not fg.a_droit('dossiers.factures') then
    raise exception using errcode = 'FG012', message = 'Ce dossier est facturé : il est verrouillé. Seules la Compta et le Secrétariat peuvent le modifier.';
  end if;
  return coalesce(new, old);
end $$;
create trigger c_verrou before update or delete on fg.dossiers for each row execute function fg.dossier_verrou();
create trigger c_verrou before insert or update or delete on fg.dossiers_marchandises for each row execute function fg.dossier_verrou();
create trigger c_verrou before insert or update or delete on fg.dossiers_prefacturation for each row execute function fg.dossier_verrou();

-- ---------------------------------------------------------------------- équipement et droits
call fg.equiper_table('fg.sens', 'parametres.modifier', 'parametres.modifier', 'parametres.modifier');
call fg.equiper_table('fg.services', 'parametres.modifier', 'parametres.modifier', 'parametres.modifier');
call fg.equiper_table('fg.statuts', 'parametres.modifier', 'parametres.modifier', 'parametres.modifier');
call fg.equiper_table('fg.trajets');
call fg.equiper_table('fg.dossiers', 'dossiers.creer', 'dossiers.modifier', 'dossiers.supprimer');
call fg.equiper_table('fg.dossiers_marchandises', 'dossiers.modifier', 'dossiers.modifier', 'dossiers.modifier');
call fg.equiper_table('fg.dossiers_prefacturation', 'dossiers.modifier', 'dossiers.modifier', 'dossiers.modifier');
alter table fg.dossiers_statuts enable row level security;
create policy session_valide on fg.dossiers_statuts to fg_app using ((select fg.session_valide()));
grant select on fg.dossiers_statuts to fg_app;
grant select on fg.dossiers_statuts to fg_sauvegarde;
grant execute on function fg.poser_statut(bigint, bigint, text), fg.dossier_recalculer_totaux(bigint) to fg_app;

insert into fg.droits (code, libelle, ecran, ordre) values
  ('dossiers.consulter', 'Consulter les dossiers', 'Dossiers', 400),
  ('dossiers.creer', 'Créer un dossier', 'Dossiers', 410),
  ('dossiers.modifier', 'Modifier un dossier', 'Dossiers', 420),
  ('dossiers.supprimer', 'Supprimer un dossier', 'Dossiers', 430),
  ('dossiers.statut', 'Changer le statut d''un dossier à la main', 'Dossiers', 440),
  ('dossiers.factures', 'Modifier ou débloquer un dossier facturé', 'Dossiers', 450);

insert into fg.types_compte_droits (type_compte_id, droit_code)
select t.id, d.code from fg.types_compte t
cross join (values ('dossiers.consulter'), ('dossiers.creer'), ('dossiers.modifier'), ('dossiers.supprimer'), ('dossiers.statut')) d(code)
where t.nom in ('Exploitation', 'Compta', 'Secrétariat');
insert into fg.types_compte_droits (type_compte_id, droit_code)
select t.id, 'dossiers.factures' from fg.types_compte t where t.nom in ('Compta', 'Secrétariat');

-- ---------------------------------------------------------------------- valeurs de départ
insert into fg.sens (code, libelle, agence_livraison_id, ordre) values
  ('LILLE_LIV', 'Livré zone Nord (Lille)', (select id from fg.agences where code = 'NORD'), 1),
  ('BORD_LIV', 'Livré zone Sud (Bordeaux)', (select id from fg.agences where code = 'SUD'), 2);

insert into fg.services (code, libelle, ordre) values
  ('STANDARD', 'Standard : ramasse → traction → livraison', 1),
  ('REGIONAL', 'Régional : ramasse + livraison dans la zone', 2),
  ('STOCK IN', 'Stock in : ramasse seule', 3),
  ('STOCK OUT', 'Stock out : livraison seule', 4),
  ('AFFRETEMENT', 'Affrètement : confié à des sous-traitants', 5),
  ('PRESTA', 'Prestation complémentaire (aucune étape)', 6);

insert into fg.statuts (code, libelle, couleur, categorie_document_id, manuel, marque_livre, a_facturer, ordre) values
  ('OTCLIENT', 'OTCLIENT', '#F6D04D', (select id from fg.categories_documents where code = 'COMMANDE_CLIENT'), true, false, false, 1),
  ('A_CHARGER', 'À CHARGER', '#5CB85C', null, true, false, false, 2),
  ('LIVRE', 'LIVRÉ', '#3B82F6', (select id from fg.categories_documents where code = 'CMR_SIGNEE'), true, true, false, 3),
  ('A_FACTURER', 'À FACTURER', '#8B5CF6', null, false, false, true, 4);

insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('dossier.kg_par_ml', '1000', 'Poids taxable (information) : kg par mètre linéaire', 'Dossiers'),
  ('itineraire.cle_google', '', 'Clé Google pour calculer les kilomètres des trajets inconnus (vide = saisie à la main)', 'Dossiers');

insert into fg.modules (code, libelle, description) values
  ('itineraire_google', 'Kilomètres par Google', 'Calcule les km des trajets jamais vus (chaque trajet est mémorisé : un seul appel par trajet)')
on conflict (code) do nothing;
