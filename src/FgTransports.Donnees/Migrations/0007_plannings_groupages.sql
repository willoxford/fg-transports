-- =====================================================================================================
-- FG Transports — Lot 3 — Plannings, étapes et groupages (G-ROUTE)
-- =====================================================================================================

create table fg.types_planning (
  id bigint generated always as identity primary key,
  code text not null unique,
  libelle text not null,
  agence_id bigint references fg.agences,
  affretement boolean not null default false,   -- planning de l'affréteur : les lots en sortent dès que chargeur et livreur sont attribués
  ordre int not null default 0,
  actif boolean not null default true,
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz
);

-- Règles : pour un sens (ou tous) et un service, les étapes suivies et le planning de chacune.
create table fg.regles_etapes (
  id bigint generated always as identity primary key,
  sens_id bigint references fg.sens,            -- vide = quel que soit le sens
  service_id bigint not null references fg.services,
  ordre int not null,
  nature text not null check (nature in ('RAMASSE', 'TRACTION', 'LIVRAISON', 'AFFRETEMENT')),
  type_planning_id bigint not null references fg.types_planning,
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz
);

create table fg.groupages (
  id bigint generated always as identity primary key,
  numero text not null unique,
  nature text not null default 'RAMASSE' check (nature in ('RAMASSE', 'TRACTION', 'LIVRAISON', 'DISTRIBUTION')),
  agence_id bigint references fg.agences,
  sens_id bigint references fg.sens,
  expediteur_id bigint references fg.tiers,
  destinataire_id bigint references fg.tiers,
  correspondant_id bigint references fg.tiers,      -- relais (ex. RELAI45ORL)
  chauffeur_id bigint references fg.tiers,
  tracteur_id bigint references fg.vehicules,
  remorque_id bigint references fg.vehicules,       -- la semi
  date_depart timestamptz,                          -- ETD
  date_arrivee timestamptz,                         -- ETA
  km numeric(8,1),
  reference text,
  commentaires text,
  cloture boolean not null default false,
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz
);
create index on fg.groupages (date_depart);
create index on fg.groupages (cree_le);

-- Une étape d'un dossier : c'est une ligne de planning, et c'est ce qu'on met dans un groupage.
create table fg.etapes (
  id bigint generated always as identity primary key,
  dossier_id bigint not null references fg.dossiers on delete cascade,
  ordre int not null,
  nature text not null check (nature in ('RAMASSE', 'TRACTION', 'LIVRAISON', 'AFFRETEMENT')),
  type_planning_id bigint references fg.types_planning,
  statut_id bigint references fg.statuts,           -- statut de l'étape (ex. À CHARGER) : propre à cette étape
  affecte_id bigint references fg.tiers,            -- pré-planning d'une traction (pour ramasse/livraison : « enlèvement / livraison par » du dossier)
  groupage_id bigint references fg.groupages on delete set null,
  ordre_enlevement int,
  ordre_livraison int,
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz
);
create index on fg.etapes (dossier_id);
create index on fg.etapes (groupage_id);
create index on fg.etapes (type_planning_id);

-- ---------------------------------------------------------------------- génération des étapes
-- Les étapes viennent du sens et du service (table regles_etapes). Les étapes déjà groupées sont conservées.
create function fg.generer_etapes(p_dossier bigint) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare d fg.dossiers%rowtype;
begin
  select * into d from fg.dossiers where id = p_dossier;
  if d.id is null then return; end if;
  delete from fg.etapes e where e.dossier_id = p_dossier and e.groupage_id is null
    and not exists (select 1 from fg.regles_etapes r
                     where r.service_id = d.service_id and (r.sens_id is null or r.sens_id = d.sens_id)
                       and r.nature = e.nature and r.type_planning_id = e.type_planning_id);
  insert into fg.etapes (dossier_id, ordre, nature, type_planning_id)
  select p_dossier, r.ordre, r.nature, r.type_planning_id
    from fg.regles_etapes r
   where r.service_id = d.service_id and (r.sens_id is null or r.sens_id = d.sens_id)
     and not exists (select 1 from fg.etapes e where e.dossier_id = p_dossier and e.nature = r.nature);
end $$;

create function fg.dossier_etapes() returns trigger
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  if tg_op = 'INSERT' or new.sens_id is distinct from old.sens_id or new.service_id is distinct from old.service_id then
    perform fg.generer_etapes(new.id);
  end if;
  return null;
end $$;
create trigger y_etapes after insert or update on fg.dossiers for each row execute function fg.dossier_etapes();

-- ---------------------------------------------------------------------- grouper / dégrouper
-- Mettre des étapes dans un groupage : le chauffeur du groupage s'inscrit dans « Enlèvement par » (ramasse)
-- ou « Livraison par » (livraison) de chaque dossier.
create function fg.recopier_chauffeur(p_groupage bigint) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare g fg.groupages%rowtype;
begin
  select * into g from fg.groupages where id = p_groupage;
  if g.chauffeur_id is null then return; end if;
  update fg.dossiers d set enlevement_par_id = g.chauffeur_id
    from fg.etapes e where e.groupage_id = p_groupage and e.dossier_id = d.id and e.nature = 'RAMASSE'
     and d.enlevement_par_id is distinct from g.chauffeur_id and not d.verrouille;
  update fg.dossiers d set livraison_par_id = g.chauffeur_id
    from fg.etapes e where e.groupage_id = p_groupage and e.dossier_id = d.id and e.nature = 'LIVRAISON'
     and d.livraison_par_id is distinct from g.chauffeur_id and not d.verrouille;
end $$;

create function fg.grouper(p_groupage bigint, p_etapes bigint[]) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare n int; g fg.groupages%rowtype;
begin
  if session_user = 'fg_app' and not fg.a_droit('groupages.modifier') then
    raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit de modifier les groupages.';
  end if;
  select * into g from fg.groupages where id = p_groupage for update;
  if g.cloture then raise exception using errcode = 'FG013', message = format('Le groupage %s est clôturé.', g.numero); end if;
  if exists (select 1 from fg.etapes where id = any(p_etapes) and groupage_id is not null and groupage_id <> p_groupage) then
    raise exception using errcode = 'FG013', message = 'Une des étapes est déjà dans un autre groupage : retirez-la d''abord.';
  end if;
  select coalesce(max(greatest(coalesce(ordre_enlevement, 0), coalesce(ordre_livraison, 0))), 0) into n from fg.etapes where groupage_id = p_groupage;
  update fg.etapes e set groupage_id = p_groupage,
         ordre_enlevement = n + x.rang, ordre_livraison = n + x.rang
    from (select id, row_number() over (order by array_position(p_etapes, id)) as rang from fg.etapes where id = any(p_etapes)) x
   where e.id = x.id and e.groupage_id is null;
  perform fg.recopier_chauffeur(p_groupage);
  perform pg_notify('fg_changements', json_build_object('t', 'groupages', 'id', p_groupage, 'op', 'U')::text);
end $$;

create function fg.degrouper(p_etapes bigint[]) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  if session_user = 'fg_app' and not fg.a_droit('groupages.modifier') then
    raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit de modifier les groupages.';
  end if;
  if exists (select 1 from fg.etapes e join fg.groupages g on g.id = e.groupage_id where e.id = any(p_etapes) and g.cloture) then
    raise exception using errcode = 'FG013', message = 'Le groupage est clôturé : on ne peut plus en retirer d''étape.';
  end if;
  update fg.etapes set groupage_id = null, ordre_enlevement = null, ordre_livraison = null where id = any(p_etapes);
end $$;

create function fg.groupage_chauffeur() returns trigger
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  if new.chauffeur_id is distinct from old.chauffeur_id then perform fg.recopier_chauffeur(new.id); end if;
  return null;
end $$;
create trigger y_chauffeur after update on fg.groupages for each row execute function fg.groupage_chauffeur();

-- Statut d'une étape (ex. À CHARGER) : propre à l'étape. Un statut « livré » posé depuis un planning
-- s'applique aussi au dossier (pour la facturation).
create function fg.poser_statut_etapes(p_etapes bigint[], p_statut bigint) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare s fg.statuts%rowtype; d bigint;
begin
  select * into s from fg.statuts where id = p_statut;
  if session_user = 'fg_app' then
    if not fg.a_droit('dossiers.statut') then
      raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit de changer le statut des dossiers.';
    end if;
    if not s.manuel then raise exception using errcode = 'FG011', message = format('Le statut %s ne se pose pas à la main.', s.libelle); end if;
  end if;
  update fg.etapes set statut_id = p_statut where id = any(p_etapes);
  if s.marque_livre then
    for d in select distinct dossier_id from fg.etapes where id = any(p_etapes) loop
      perform fg.poser_statut(d, p_statut, 'MANUEL');
    end loop;
  end if;
end $$;

-- ---------------------------------------------------------------------- vue des plannings
-- Une ligne par étape à afficher. Ce qui retire une étape des plannings :
--   ON TRUCK (ramasse / livraison) ; en transbordement, une étape faite par un sous-traitant (la traction aussi si un
--   sous-traitant fait l'enlèvement ou la livraison) ; le service AFFRÈTEMENT dès que chargeur et livreur sont attribués.
-- Une livraison qui suit une traction n'apparaît qu'une fois la traction groupée.
create view fg.v_etapes with (security_invoker = true) as
select e.id as etape_id, e.dossier_id, e.nature, e.type_planning_id, tp.libelle as planning, e.groupage_id, g.numero as groupage,
       e.statut_id as statut_etape_id,
       coalesce(se.libelle, sd.libelle) as statut_libelle, coalesce(se.couleur, sd.couleur) as statut_couleur,
       d.numero, d.date_enlevement, d.date_livraison, d.imperatif_enlevement, d.imperatif_livraison, d.ref_enlevement,
       o.code as do_code, o.raison_sociale as do_nom,
       ex.code as exp_code, coalesce(ex.raison_sociale, d.expediteur_ponctuel->>'Nom') as exp_nom,
       coalesce(ex.code_postal, d.expediteur_ponctuel->>'CodePostal') as exp_cp, coalesce(ex.ville, d.expediteur_ponctuel->>'Ville') as exp_ville,
       coalesce(ex.pays_code, d.expediteur_ponctuel->>'PaysCode') as exp_pays,
       de.code as des_code, coalesce(de.raison_sociale, d.destinataire_ponctuel->>'Nom') as des_nom,
       coalesce(de.code_postal, d.destinataire_ponctuel->>'CodePostal') as des_cp, coalesce(de.ville, d.destinataire_ponctuel->>'Ville') as des_ville,
       coalesce(de.pays_code, d.destinataire_ponctuel->>'PaysCode') as des_pays,
       case e.nature when 'RAMASSE' then d.enlevement_par_id when 'LIVRAISON' then d.livraison_par_id else coalesce(g.chauffeur_id, e.affecte_id) end as affecte_id,
       case e.nature when 'RAMASSE' then ep.code when 'LIVRAISON' then lp.code else coalesce(gc.code, ea.code) end as chauffeur,
       d.quantite, d.poids_kg, d.ml, d.total_vente, d.cree_le, d.commentaires, sv.code as service, sn.code as sens,
       case e.nature when 'LIVRAISON' then d.date_livraison else d.date_enlevement end as date_etape,
       e.ordre_enlevement, e.ordre_livraison, d.agence_id, d.palettes_consignees, d.adr,
       d.enl_on_truck, d.liv_on_truck, d.transbordement, d.enlevement_par_id, d.livraison_par_id,
       coalesce(ep.est_sous_traitant and not ep.est_chauffeur and not ep.est_agence, false) as enl_sous_traitant,
       coalesce(lp.est_sous_traitant and not lp.est_chauffeur and not lp.est_agence, false) as liv_sous_traitant,
       exists (select 1 from fg.etapes t where t.dossier_id = e.dossier_id and t.nature = 'TRACTION' and t.groupage_id is null) as traction_a_grouper
  from fg.etapes e
  join fg.dossiers d on d.id = e.dossier_id
  left join fg.types_planning tp on tp.id = e.type_planning_id
  left join fg.groupages g on g.id = e.groupage_id
  left join fg.tiers gc on gc.id = g.chauffeur_id
  left join fg.tiers ea on ea.id = e.affecte_id
  left join fg.statuts se on se.id = e.statut_id
  left join fg.statuts sd on sd.id = d.statut_id
  left join fg.tiers o on o.id = d.donneur_ordre_id
  left join fg.tiers ex on ex.id = d.expediteur_id
  left join fg.tiers de on de.id = d.destinataire_id
  left join fg.tiers ep on ep.id = d.enlevement_par_id
  left join fg.tiers lp on lp.id = d.livraison_par_id
  left join fg.services sv on sv.id = d.service_id
  left join fg.sens sn on sn.id = d.sens_id;

-- Les lignes affichées dans les plannings.
create view fg.v_planning with (security_invoker = true) as
select * from fg.v_etapes
 where not (nature = 'RAMASSE' and enl_on_truck)
   and not (nature = 'LIVRAISON' and liv_on_truck)
   and not (transbordement and nature = 'RAMASSE' and enl_sous_traitant)
   and not (transbordement and nature = 'LIVRAISON' and liv_sous_traitant)
   and not (transbordement and nature = 'TRACTION' and (enl_sous_traitant or liv_sous_traitant))
   and not (nature = 'AFFRETEMENT' and enlevement_par_id is not null and livraison_par_id is not null)
   and not (nature = 'LIVRAISON' and traction_a_grouper);

-- ---------------------------------------------------------------------- équipement et droits
call fg.equiper_table('fg.types_planning', 'parametres.modifier', 'parametres.modifier', 'parametres.modifier');
call fg.equiper_table('fg.regles_etapes', 'parametres.modifier', 'parametres.modifier', 'parametres.modifier');
call fg.equiper_table('fg.groupages', 'groupages.creer', 'groupages.modifier', 'groupages.supprimer');
call fg.equiper_table('fg.etapes', null, 'groupages.modifier', null);
grant select on fg.v_planning, fg.v_etapes to fg_app, fg_sauvegarde;
grant execute on function fg.grouper(bigint, bigint[]), fg.degrouper(bigint[]), fg.poser_statut_etapes(bigint[], bigint),
  fg.generer_etapes(bigint) to fg_app;

insert into fg.droits (code, libelle, ecran, ordre) values
  ('plannings.consulter', 'Consulter les plannings', 'Plannings', 500),
  ('groupages.creer', 'Créer un groupage', 'Groupages', 510),
  ('groupages.modifier', 'Modifier un groupage (y mettre ou retirer des lots, affecter)', 'Groupages', 520),
  ('groupages.supprimer', 'Supprimer un groupage', 'Groupages', 530);
insert into fg.types_compte_droits (type_compte_id, droit_code)
select t.id, d.code from fg.types_compte t
cross join (values ('plannings.consulter'), ('groupages.creer'), ('groupages.modifier'), ('groupages.supprimer')) d(code)
where t.nom = 'Exploitation';
insert into fg.types_compte_droits (type_compte_id, droit_code)
select t.id, 'plannings.consulter' from fg.types_compte t where t.nom in ('Compta', 'Secrétariat');

insert into fg.numerotations (code, libelle, prefixe, prochain) select 'GROUPAGE', 'Groupages (G-ROUTE)', '', 11500001
where not exists (select 1 from fg.numerotations where code = 'GROUPAGE');

-- ---------------------------------------------------------------------- valeurs de départ (§10 du cahier des charges)
insert into fg.types_planning (code, libelle, agence_id, affretement, ordre) values
  ('01', 'Distribution Bordeaux', (select id from fg.agences where code = 'SUD'), false, 1),
  ('02', 'Distribution Lille', (select id from fg.agences where code = 'NORD'), false, 2),
  ('03', 'Traction destination Bordeaux', (select id from fg.agences where code = 'NORD'), false, 3),
  ('04', 'Traction destination Lille', (select id from fg.agences where code = 'SUD'), false, 4),
  ('05', 'Affrètement', null, true, 5);

insert into fg.regles_etapes (sens_id, service_id, ordre, nature, type_planning_id)
select (select id from fg.sens where code = r.sens), (select id from fg.services where code = r.service), r.ordre, r.nature,
       (select id from fg.types_planning where code = r.planning)
  from (values
    ('LILLE_LIV', 'STANDARD', 1, 'RAMASSE', '01'), ('LILLE_LIV', 'STANDARD', 2, 'TRACTION', '04'), ('LILLE_LIV', 'STANDARD', 3, 'LIVRAISON', '02'),
    ('BORD_LIV', 'STANDARD', 1, 'RAMASSE', '02'), ('BORD_LIV', 'STANDARD', 2, 'TRACTION', '03'), ('BORD_LIV', 'STANDARD', 3, 'LIVRAISON', '01'),
    ('BORD_LIV', 'REGIONAL', 1, 'RAMASSE', '01'), ('BORD_LIV', 'REGIONAL', 2, 'LIVRAISON', '01'),
    ('LILLE_LIV', 'REGIONAL', 1, 'RAMASSE', '02'), ('LILLE_LIV', 'REGIONAL', 2, 'LIVRAISON', '02'),
    ('BORD_LIV', 'STOCK IN', 1, 'RAMASSE', '01'), ('BORD_LIV', 'STOCK OUT', 1, 'LIVRAISON', '01'),
    ('LILLE_LIV', 'STOCK IN', 1, 'RAMASSE', '02'), ('LILLE_LIV', 'STOCK OUT', 1, 'LIVRAISON', '02'),
    (null, 'AFFRETEMENT', 1, 'AFFRETEMENT', '05')
  ) r(sens, service, ordre, nature, planning);

-- Étapes des dossiers déjà saisis.
select fg.generer_etapes(id) from fg.dossiers;
