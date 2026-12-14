-- 1.32.0 — Retours de test de Ludovic, deuxième session (14/12/2026).

-- ---------------------------------------------------------------------- n°18 : instructions du dossier
-- Les cases d'instructions rapides cochées sont enregistrées à part ; elles n'écrivent plus dans le texte libre.
-- Le texte imprimé = une ligne par case cochée (dans l'ordre des cases), puis le texte libre.
alter table fg.dossiers add column instructions_cochees text[] not null default '{}';

create function fg.texte_instructions(p_cochees text[], p_date_livraison date, p_libre text) returns text
language sql stable security definer set search_path = fg, pg_temp as $$
  select nullif(concat_ws(E'\n',
           (select string_agg(btrim(case when i.texte ilike '%{date_livraison}%'
                                         then replace(i.texte, '{date_livraison}', to_char(p_date_livraison, 'DD/MM/YYYY'))
                                         else i.texte end), E'\n' order by i.ordre, i.code)
              from fg.instructions_rapides i
             where i.code = any(coalesce(p_cochees, '{}'))
               and (i.texte not ilike '%{date_livraison}%' or p_date_livraison is not null)),
           nullif(btrim(p_libre), '')), '')
$$;
revoke all on function fg.texte_instructions(text[], date, text) from public;
grant execute on function fg.texte_instructions(text[], date, text) to fg_app, fg_sauvegarde;

-- Les plannings et l'écran d'arrivée montrent le texte complet (cases + texte libre).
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
  left join fg.sens sn on sn.id = d.sens_id;

-- ---------------------------------------------------------------------- n°26 : un dossier dans un seul planning
-- Une étape groupée sort de son planning (décision de Ludovic : disparition complète). Le reste est inchangé (0036).
create or replace view fg.v_planning with (security_invoker = true) as
select * from fg.v_etapes v
 where groupage_id is null
   and not (nature = 'RAMASSE' and enl_on_truck)
   and not (nature = 'LIVRAISON' and liv_on_truck)
   and not (transbordement and nature = 'RAMASSE' and enl_sous_traitant)
   and not (transbordement and nature = 'LIVRAISON' and liv_sous_traitant)
   and not (transbordement and nature = 'TRACTION' and (enl_sous_traitant or liv_sous_traitant))
   and not (nature = 'AFFRETEMENT' and enlevement_par_id is not null and livraison_par_id is not null)
   and not (nature = 'LIVRAISON' and traction_a_grouper and not (transbordement and enl_sous_traitant))
   and not (nature = 'TRACTION' and not enl_on_truck
            and exists (select 1 from fg.etapes r where r.dossier_id = v.dossier_id and r.nature = 'RAMASSE' and r.groupage_id is null))
   and not exists (select 1 from fg.dossiers_archives a where a.dossier_id = v.dossier_id);

-- ---------------------------------------------------------------------- n°16 : rapport annuel ADR
-- Pour le conseiller sécurité : tous les dossiers ADR d'une période, avec le détail des marchandises dangereuses.
-- Accessible aux exploitants (droit donné à ceux qui peuvent modifier les dossiers ou voir les statistiques).
insert into fg.droits (code, libelle, ecran, ordre) values
  ('statistiques.adr', 'Sortir le rapport des dossiers ADR (Statistiques)', 'Statistiques', 30)
on conflict (code) do nothing;
insert into fg.types_compte_droits (type_compte_id, droit_code)
select distinct type_compte_id, 'statistiques.adr' from fg.types_compte_droits
 where droit_code in ('dossiers.modifier', 'statistiques.consulter')
on conflict do nothing;

create function fg.rapport_adr(p_du date, p_au date, p_agence bigint)
returns table (id bigint, numero text, date_enlevement date, date_livraison date, donneur_ordre text,
               expediteur text, expediteur_ville text, destinataire text, destinataire_ville text,
               onu text, classe text, groupe text, quantite text, designation text)
language plpgsql stable security definer set search_path = fg, pg_temp as $$
begin
  perform fg.exiger('statistiques.adr', 'Vous n''avez pas le droit de sortir le rapport ADR.');
  if p_du is null or p_au is null or p_au < p_du then
    raise exception using errcode = 'FG001', message = 'Choisissez une période valide (la date de fin doit suivre la date de début).';
  end if;
  return query
    select d.id, d.numero, d.date_enlevement, d.date_livraison,
           coalesce(o.raison_sociale, ''),
           coalesce(ex.raison_sociale, d.expediteur_ponctuel->>'Nom', ''), coalesce(ex.ville, d.expediteur_ponctuel->>'Ville', ''),
           coalesce(de.raison_sociale, d.destinataire_ponctuel->>'Nom', ''), coalesce(de.ville, d.destinataire_ponctuel->>'Ville', ''),
           coalesce(d.adr_onu, ''), coalesce(d.adr_classe, ''), coalesce(d.adr_groupe, ''), coalesce(d.adr_quantite, ''),
           coalesce(d.adr_designation, '')
      from fg.dossiers d
      left join fg.tiers o on o.id = d.donneur_ordre_id
      left join fg.tiers ex on ex.id = d.expediteur_id
      left join fg.tiers de on de.id = d.destinataire_id
     where d.adr
       and d.date_enlevement between p_du and p_au
       and (p_agence is null or d.agence_id = p_agence)
     order by d.date_enlevement, d.numero;
end $$;
revoke all on function fg.rapport_adr(date, date, bigint) from public;
grant execute on function fg.rapport_adr(date, date, bigint) to fg_app;
