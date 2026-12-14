-- 1.36.0 — Réponses de Ludovic à l'audit de nuit n°4 (14/12/2026).

-- 1. TVA : un article sans taux n'est plus facturé à 20 % sans prévenir. Le dossier est en anomalie
--    « Taux de TVA manquant » dans À facturer, et l'émission de la facture le refuse (comme les autres anomalies).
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
         case when exists (select 1 from fg.dossiers_prefacturation p where p.dossier_id = d.id and p.prix_vente is null) then 'Prix de vente manquant' end,
         -- Décision de Ludovic (14/12/2026) : plus de TVA à 20 % par défaut sans prévenir.
         case when d.donneur_ordre_id is not null and fg.regime_tva_tiers(d.donneur_ordre_id) = 'FRANCE'
                   and exists (select 1 from fg.dossiers_prefacturation p join fg.articles a on a.id = p.article_id
                                where p.dossier_id = d.id and coalesce(p.prix_vente, 0) * p.quantite <> 0
                                  and p.taux_tva_id is null and a.taux_tva_id is null)
              then 'Taux de TVA manquant' end
       ) as anomalies
from fg.dossiers d
left join fg.tiers t on t.id = d.donneur_ordre_id
left join fg.tiers e on e.id = d.expediteur_id
left join fg.tiers x on x.id = d.destinataire_id
where d.livre_le is not null and d.facturable and d.facture_le is null
  and not exists (select 1 from fg.dossiers_archives a where a.dossier_id = d.id);

-- 2. Déblocage d'un dossier facturé : le suivi des factures montre les dossiers débloqués (avoir à faire).
create or replace view fg.v_factures_suivi with (security_invoker = true) as
select f.id, f.numero, f.nature, f.tiers_id, t.code as tiers_code, f.client->>'nom' as tiers_nom, f.client->>'email' as email,
       f.date_facture, f.date_echeance, f.total_ht, f.total_tva, f.total_ttc, f.regime_tva, f.cmr_jointes,
       f.envoyee_le, f.relance1_le, f.relance2_le, f.relance3_le, f.relance4_le, f.exportee_le, f.facture_origine_id,
       (select numero from fg.factures o where o.id = f.facture_origine_id) as facture_origine,
       coalesce((select sum(montant) from fg.reglements_affectations a where a.facture_id = f.id), 0) as regle,
       case when f.nature = 'AVOIR' and f.facture_origine_id is not null then 0
            else f.total_ttc - coalesce((select sum(montant) from fg.reglements_affectations a where a.facture_id = f.id), 0)
                 + coalesce((select sum(av.total_ttc - coalesce((select sum(montant) from fg.reglements_affectations a where a.facture_id = av.id), 0))
                               from fg.factures av where av.facture_origine_id = f.id), 0) end as reste,
       (select max(r.date_reglement) from fg.reglements_affectations a join fg.reglements r on r.id = a.reglement_id where a.facture_id = f.id) as dernier_reglement,
       (select count(distinct dossier_id) from fg.factures_lignes l where l.facture_id = f.id) as nb_dossiers,
       f.version, f.cree_le,
       coalesce((select sum(av.total_ttc) from fg.factures av where av.facture_origine_id = f.id), 0) as avoirs,
       coalesce((select jsonb_object_agg(r.etape_id::text, r.fait_le) from fg.factures_recouvrement r where r.facture_id = f.id), '{}'::jsonb)::text as etapes,
       coalesce(nullif(btrim(t.email_facturation), ''), nullif(btrim(t.email), ''), f.client->>'email') as email_facturation,
       nullif(btrim(t.email), '') as email_contact,
       t.cmr_mail_separe,
       -- Dossiers débloqués après cette facture : l'avoir et la nouvelle facture restent à faire.
       (select string_agg(d.numero, ', ' order by d.numero) from fg.dossiers d where d.facture_id = f.id and not d.verrouille) as dossiers_debloques
from fg.factures f join fg.tiers t on t.id = f.tiers_id;

-- 3. Dossier : la date de livraison n'est jamais avant la date d'enlèvement (refusé), et les quantités, poids, métrage,
--    volume et nombre de palettes ne sont jamais négatifs. Contrôle seulement quand ces valeurs changent (les anciens
--    dossiers restent modifiables) et jamais pendant la reprise Winfret (les imports s'adaptent, règle 7).
create or replace function fg.dossier_valeurs_coherentes() returns trigger
language plpgsql as $$
begin
  if fg.en_reprise() then return new; end if;
  if (tg_op = 'INSERT' or new.date_livraison is distinct from old.date_livraison or new.date_enlevement is distinct from old.date_enlevement)
     and new.date_livraison is not null and new.date_enlevement is not null and new.date_livraison::date < new.date_enlevement::date then
    raise exception using errcode = 'FG001',
      message = format('Dossier %s : la date de livraison (%s) est avant la date d''enlèvement (%s).',
                       coalesce(new.numero, ''), to_char(new.date_livraison, 'DD/MM/YYYY'), to_char(new.date_enlevement, 'DD/MM/YYYY'));
  end if;
  if (tg_op = 'INSERT' or (new.quantite, new.poids_kg, new.ml, new.volume_m3, new.palettes_nombre)
                          is distinct from (old.quantite, old.poids_kg, old.ml, old.volume_m3, old.palettes_nombre))
     and (new.quantite < 0 or new.poids_kg < 0 or new.ml < 0 or new.volume_m3 < 0 or new.palettes_nombre < 0) then
    raise exception using errcode = 'FG001',
      message = format('Dossier %s : la quantité, le poids, le métrage, le volume et le nombre de palettes ne peuvent pas être négatifs.', coalesce(new.numero, ''));
  end if;
  return new;
end $$;
drop trigger if exists b_valeurs on fg.dossiers;
create trigger b_valeurs before insert or update on fg.dossiers
  for each row execute function fg.dossier_valeurs_coherentes();

create or replace function fg.marchandise_valeurs_coherentes() returns trigger
language plpgsql as $$
begin
  if fg.en_reprise() then return new; end if;
  if (tg_op = 'INSERT' or new.quantite is distinct from old.quantite) and new.quantite < 0 then
    raise exception using errcode = 'FG001', message = 'Une ligne de marchandise ne peut pas avoir une quantité négative.';
  end if;
  return new;
end $$;
drop trigger if exists b_valeurs on fg.dossiers_marchandises;
create trigger b_valeurs before insert or update on fg.dossiers_marchandises
  for each row execute function fg.marchandise_valeurs_coherentes();
