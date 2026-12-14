-- 1.38.0 (suite) — Audit de nuit n°5 : facturation.

-- 1. À facturer : client en autoliquidation (UE) sans numéro de TVA intracommunautaire → anomalie (facture bloquée).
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
              then 'Taux de TVA manquant' end,
         -- Pays du client absent de la table des pays : on ne sait pas quel régime de TVA appliquer.
         case when d.donneur_ordre_id is not null and fg.regime_tva_tiers(d.donneur_ordre_id) is null
              then 'Pays du client inconnu (TVA)' end,
         -- Autoliquidation (UE) sans numéro de TVA du client : la facture serait fausse (mention et Factur-X).
         case when d.donneur_ordre_id is not null and fg.regime_tva_tiers(d.donneur_ordre_id) = 'UE'
                   and nullif(trim(t.tva_intra), '') is null
              then 'N° de TVA intracommunautaire du client manquant' end
       ) as anomalies
from fg.dossiers d
left join fg.tiers t on t.id = d.donneur_ordre_id
left join fg.tiers e on e.id = d.expediteur_id
left join fg.tiers x on x.id = d.destinataire_id
where d.livre_le is not null and d.facturable and d.facture_le is null
  and not exists (select 1 from fg.dossiers_archives a where a.dossier_id = d.id);

-- 2. Règlements : montants au centime près (sinon 5,005 + 5,005 passait le contrôle puis devenait 10,02 €).
create or replace function fg.enregistrer_reglement(p_tiers bigint, p_date date, p_mode bigint, p_montant numeric, p_reference text,
                                         p_commentaire text, p_affectations jsonb) returns bigint
language plpgsql security definer set search_path = fg, pg_temp as $$
declare rid bigint; a record; total numeric := 0; reste numeric;
begin
  perform fg.exiger('reglements.saisir', 'Vous n''avez pas le droit de saisir des règlements.');
  if p_montant <> round(p_montant, 2) or exists (select 1 from jsonb_array_elements(coalesce(p_affectations, '[]')) x
                                                  where (x->>'montant')::numeric <> round((x->>'montant')::numeric, 2)) then
    raise exception using errcode = 'FG010', message = 'Les montants se saisissent au centime près (deux décimales au plus).';
  end if;
  if p_montant is null or p_montant <= 0 then raise exception using errcode = 'FG010', message = 'Le montant du règlement doit être positif.'; end if;
  perform 1 from fg.factures
   where id in (select (x->>'facture_id')::bigint from jsonb_array_elements(coalesce(p_affectations, '[]')) x)
   order by id for update;  -- deux règlements pointés en même temps sur la même facture : l'un attend l'autre
  insert into fg.reglements (tiers_id, date_reglement, mode_reglement_id, montant, reference, commentaire)
  values (p_tiers, p_date, p_mode, p_montant, nullif(trim(p_reference), ''), nullif(trim(p_commentaire), '')) returning id into rid;
  for a in select (x->>'facture_id')::bigint as facture_id, (x->>'montant')::numeric as montant from jsonb_array_elements(coalesce(p_affectations, '[]')) x loop
    if a.montant = 0 then continue; end if;
    select v.reste into reste from fg.v_factures_suivi v where v.id = a.facture_id and v.tiers_id = p_tiers;
    if reste is null then raise exception using errcode = 'FG010', message = 'Une des factures n''est pas à ce client.'; end if;
    if abs(a.montant) > abs(reste) or sign(a.montant) <> sign(reste) then
      raise exception using errcode = 'FG015', message = format('Le montant pointé (%s €) dépasse le reste dû de la facture (%s €).', a.montant, reste);
    end if;
    insert into fg.reglements_affectations (reglement_id, facture_id, montant) values (rid, a.facture_id, a.montant);
    total := total + a.montant;
  end loop;
  if total > p_montant then
    raise exception using errcode = 'FG015', message = format('Vous avez pointé %s € pour un règlement de %s €.', total, p_montant);
  end if;
  return rid;
end $$;

-- 3. Règlements et pointages : uniquement par les fonctions de la base (contrôles du reste dû, du client, du signe).
revoke insert, update, delete on fg.reglements, fg.reglements_affectations from fg_app;

-- 4. Le PDF d'une facture ne s'enregistre qu'à son émission (même transaction), jamais après coup.
create or replace function fg.enregistrer_pdf_facture(p_facture bigint, p_pdf bytea) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  if session_user = 'fg_app' and not (fg.en_facturation()
       and exists (select 1 from fg.factures where id = p_facture and xmin = pg_current_xact_id()::xid)) then
    raise exception using errcode = 'FG005', message = 'Le PDF d''une facture ne s''enregistre qu''au moment de son émission.';
  end if;
  insert into fg.factures_fichiers (facture_id, pdf, empreinte_sha256) values (p_facture, p_pdf, encode(ext.digest(p_pdf, 'sha256'), 'hex'));
end $$;
