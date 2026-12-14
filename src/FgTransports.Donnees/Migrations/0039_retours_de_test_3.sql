-- 1.33.0 — Retours de test de Ludovic, troisième session (14/12/2026).

-- ---------------------------------------------------------------------- n°28 : lot groupé insupprimable
-- Un dossier dont au moins une étape est dans un groupage ne se supprime pas (sinon il quitterait le groupage sans bruit).
create function fg.dossier_suppression_groupe() returns trigger
language plpgsql set search_path = fg, pg_temp as $$
begin
  if exists (select 1 from fg.etapes e where e.dossier_id = old.id and e.groupage_id is not null) then
    raise exception using errcode = 'FG001',
      message = 'Attention : lot insupprimable, il est inséré dans un groupage (dossier ' || old.numero || ').';
  end if;
  return old;
end $$;
create trigger dossier_suppression_groupe before delete on fg.dossiers
  for each row execute function fg.dossier_suppression_groupe();

-- ---------------------------------------------------------------------- n°33 : « Livraison zone… »
-- Seulement si l'administrateur n'a pas déjà renommé le sens.
update fg.sens set libelle = 'Livraison zone Sud (Bordeaux)' where code = 'BORD_LIV' and libelle = 'Livré zone Sud (Bordeaux)';
update fg.sens set libelle = 'Livraison zone Nord (Lille)' where code = 'LILLE_LIV' and libelle = 'Livré zone Nord (Lille)';

-- ---------------------------------------------------------------------- n°43 : texte tapé d'abord, puis les cases
create or replace function fg.texte_instructions(p_cochees text[], p_date_livraison date, p_libre text) returns text
language sql stable security definer set search_path = fg, pg_temp as $$
  select nullif(concat_ws(E'\n',
           nullif(btrim(p_libre), ''),
           (select string_agg(btrim(case when i.texte ilike '%{date_livraison}%'
                                         then replace(i.texte, '{date_livraison}', to_char(p_date_livraison, 'DD/MM/YYYY'))
                                         else i.texte end), E'\n' order by i.ordre, i.code)
              from fg.instructions_rapides i
             where i.code = any(coalesce(p_cochees, '{}'))
               and (i.texte not ilike '%{date_livraison}%' or p_date_livraison is not null))), '')
$$;

-- ---------------------------------------------------------------------- n°40 : archivé = visible seulement dans Dossiers
-- Plus dans les plannings ni les groupages (tableau, manifeste, CMR / étiquettes du groupage) : v_etapes les écarte.
-- (L'onglet Groupages de la fiche dossier lit fg.etapes directement : le dossier, lui, montre toujours son histoire.)
create or replace view fg.v_etapes with (security_invoker = true) as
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
       d.quantite, d.poids_kg, d.ml, d.total_vente, d.cree_le, fg.texte_instructions(d.instructions_cochees, d.date_livraison, d.commentaires) as commentaires, sv.code as service, sn.code as sens,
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
  left join fg.sens sn on sn.id = d.sens_id
 where not exists (select 1 from fg.dossiers_archives a where a.dossier_id = e.dossier_id);

-- Plus ajoutable à un groupage.
create function fg.etape_groupage_archive() returns trigger
language plpgsql set search_path = fg, pg_temp as $$
begin
  if new.groupage_id is not null and new.groupage_id is distinct from old.groupage_id
     and exists (select 1 from fg.dossiers_archives a where a.dossier_id = new.dossier_id) then
    raise exception using errcode = 'FG001', message = 'Ce dossier est archivé : il ne peut pas être mis dans un groupage.';
  end if;
  return new;
end $$;
create trigger etape_groupage_archive before update of groupage_id on fg.etapes
  for each row execute function fg.etape_groupage_archive();

-- Plus dans À facturer (les factures déjà émises ne changent jamais).
create or replace view fg.v_a_facturer with (security_invoker = true) as
select d.id as dossier_id, d.numero, d.date_enlevement, d.date_livraison, d.livre_le, d.ref_enlevement, d.ref_livraison,
       d.donneur_ordre_id as tiers_id, t.code as tiers_code, t.raison_sociale as tiers_nom, t.cmr_jointes_facture_defaut,
       coalesce(e.ville, d.expediteur_ponctuel->>'Ville') as exp_ville, coalesce(x.ville, d.destinataire_ponctuel->>'Ville') as des_ville,
       coalesce(x.raison_sociale, d.destinataire_ponctuel->>'Nom') as des_nom,
       d.quantite, d.poids_kg, d.total_vente, d.total_achat,
       concat_ws(' ; ',
         case when d.donneur_ordre_id is null then 'Pas de donneur d''ordre' end,
         case when d.total_vente <= 0 then 'CA à 0' end,
         case when t.ref_facture_obligatoire and nullif(trim(d.ref_enlevement), '') is null
              then coalesce(t.ref_facture_libelle, 'Référence client') || ' manquante' end,
         case when t.bloque then 'Client bloqué' end,
         case when exists (select 1 from fg.dossiers_prefacturation p where p.dossier_id = d.id and p.prix_vente is null) then 'Prix de vente manquant' end
       ) as anomalies
from fg.dossiers d
left join fg.tiers t on t.id = d.donneur_ordre_id
left join fg.tiers e on e.id = d.expediteur_id
left join fg.tiers x on x.id = d.destinataire_id
where d.livre_le is not null and d.facturable and d.facture_le is null
  and not exists (select 1 from fg.dossiers_archives a where a.dossier_id = d.id);

-- Plus dans les achats attendus des sous-traitants.
create or replace view fg.v_achats_attendus with (security_invoker = true) as
select p.dossier_id,
       coalesce(p.sous_traitant_id,
                case when lp.est_sous_traitant and not lp.est_chauffeur and not coalesce(lp.est_agence, false) then d.livraison_par_id end,
                case when ep.est_sous_traitant and not ep.est_chauffeur and not coalesce(ep.est_agence, false) then d.enlevement_par_id end) as tiers_id,
       sum(round(p.quantite * p.prix_achat, 2)) as montant_attendu
from fg.dossiers_prefacturation p
join fg.dossiers d on d.id = p.dossier_id
left join fg.tiers lp on lp.id = d.livraison_par_id
left join fg.tiers ep on ep.id = d.enlevement_par_id
where coalesce(p.prix_achat, 0) <> 0
  and not exists (select 1 from fg.dossiers_archives a where a.dossier_id = d.id)
group by 1, 2;

-- Plus dans les palettes non apurées. (Les soldes par client, eux, restent : ce sont des comptes, repris de Winfret.)
create or replace view fg.v_palettes_non_apurees with (security_invoker = true) as
select d.id as dossier_id, d.numero, d.date_enlevement, d.donneur_ordre_id as tiers_id, t.code as donneur_code,
       t.raison_sociale as donneur_nom, d.palettes_nombre,
       m.chargees, m.rendues, m.livrees, m.recues, m.chargees - m.rendues as solde,
       case when m.id is null then 'Grille non remplie' else 'Solde non nul' end as motif
from fg.dossiers d
left join fg.palettes_mouvements m on m.dossier_id = d.id
left join fg.tiers t on t.id = d.donneur_ordre_id
where (d.palettes_consignees or m.id is not null)
  and ((m.id is null and d.livre_le is not null) or (m.id is not null and m.chargees <> m.rendues))
  and not exists (select 1 from fg.dossiers_archives a where a.dossier_id = d.id);

-- Plus dans la hausse gasoil.
create or replace function fg.gasoil_dossiers_concernes(p_tiers bigint[], p_debut date, p_fin date, p_pourcentage numeric, p_article_base bigint)
returns table (dossier_id bigint, numero text, date_enlevement date, tiers_id bigint, tiers_code text, tiers_nom text,
               base numeric, montant numeric, deja_soumis boolean)
language sql stable security definer set search_path = fg, pg_temp as $$
  select d.id, d.numero, d.date_enlevement, t.id, t.code, t.raison_sociale,
         fg.gasoil_base(d.id, p_article_base), fg.gasoil_montant(fg.gasoil_base(d.id, p_article_base), p_pourcentage),
         fg.gasoil_hausse_du_dossier(d.id) is not null
  from fg.dossiers d join fg.tiers t on t.id = d.donneur_ordre_id
  where (session_user <> 'fg_app' or (select fg.session_valide()))
    and d.donneur_ordre_id = any(p_tiers) and d.date_enlevement between p_debut and p_fin
    and d.facturable and d.facture_le is null and not d.verrouille
    and not exists (select 1 from fg.dossiers_archives a where a.dossier_id = d.id)
  order by t.code, d.date_enlevement, d.numero
$$;

-- ---------------------------------------------------------------------- n°38 : en attente de CMR
-- Lots sortis de tous les plannings (toutes les étapes groupées, ou affrètement attribué…) et pas encore livrés,
-- à partir du lendemain de la date de livraison (J+1). jours_retard sert au rouge (J+3).
create view fg.v_attente_cmr with (security_invoker = true) as
select d.id as dossier_id, d.numero, d.date_enlevement, d.date_livraison, (current_date - d.date_livraison) as jours_attente,
       o.code as do_code, o.raison_sociale as do_nom,
       coalesce(ex.raison_sociale, d.expediteur_ponctuel->>'Nom') as exp_nom, coalesce(ex.ville, d.expediteur_ponctuel->>'Ville') as exp_ville,
       coalesce(de.raison_sociale, d.destinataire_ponctuel->>'Nom') as des_nom, coalesce(de.ville, d.destinataire_ponctuel->>'Ville') as des_ville,
       d.ref_enlevement, d.ref_livraison, d.quantite, d.poids_kg, d.ml, sv.code as service,
       (select string_agg(g.numero, ', ' order by g.numero) from fg.etapes e join fg.groupages g on g.id = e.groupage_id
         where e.dossier_id = d.id) as groupages,
       lp.code as livre_par
  from fg.dossiers d
  left join fg.tiers o on o.id = d.donneur_ordre_id
  left join fg.tiers ex on ex.id = d.expediteur_id
  left join fg.tiers de on de.id = d.destinataire_id
  left join fg.tiers lp on lp.id = d.livraison_par_id
  left join fg.services sv on sv.id = d.service_id
 where d.livre_le is null
   and d.date_livraison is not null and d.date_livraison < current_date
   and exists (select 1 from fg.etapes e where e.dossier_id = d.id)
   and not exists (select 1 from fg.v_planning p where p.dossier_id = d.id)
   and not exists (select 1 from fg.dossiers_archives a where a.dossier_id = d.id);
grant select on fg.v_attente_cmr to fg_app, fg_sauvegarde;

-- ---------------------------------------------------------------------- n°41 : doublons de tiers
-- Case de la fiche tiers : « Vérifié : pas un doublon » (le tiers n'est plus proposé dans la recherche de doublons).
alter table fg.tiers add column pas_doublon boolean not null default false;

-- Onglet « En attente de CMR » (n°38) : affiché en permanence pour les types de compte qui ont déjà « À facturer ».
insert into fg.droits (code, libelle, ecran, ordre) values
  ('onglet.attente_cmr', 'Onglet affiché en permanence : En attente de CMR', 'Onglets', 1035)
on conflict (code) do nothing;
insert into fg.types_compte_droits (type_compte_id, droit_code)
select type_compte_id, 'onglet.attente_cmr' from fg.types_compte_droits where droit_code = 'onglet.a_facturer'
on conflict do nothing;
