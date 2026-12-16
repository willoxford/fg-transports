-- 1.45.0 — Réponses de Ludovic aux questions de l'audit de nuit n°6 (16/12/2026).

-- ------------------------------------------------------------------ 1. Un client bloqué se facture normalement
-- Le blocage ne concerne que l'exploitation (nouvelles commandes) : un lot livré passe en attente CMR puis à facturer
-- comme les autres. L'anomalie « Client bloqué » est retirée de la liste « à facturer » (reste de la vue inchangé).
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

-- ------------------------------------------------------------------ 2. Tiers bloqué : seulement dans une nouvelle commande
-- Une nouvelle commande ne peut prendre aucun tiers bloqué. Sur une commande existante, seuls le donneur d'ordre,
-- l'expéditeur et le destinataire sont contrôlés quand on les change ; le chauffeur, le correspondant ou le
-- sous-traitant (enlèvement / livraison par, y compris quand le groupage les pose sur ses dossiers) ne le sont pas.
create or replace function fg.dossier_tiers_bloques() returns trigger
language plpgsql as $$
declare m text;
begin
  if fg.en_reprise() or fg.en_fusion_tiers() then return new; end if;
  if tg_op = 'INSERT' or new.donneur_ordre_id is distinct from old.donneur_ordre_id then
    m := fg.tiers_bloque_message(new.donneur_ordre_id); if m is not null then raise exception using errcode = 'FG001', message = m; end if;
  end if;
  if tg_op = 'INSERT' or new.expediteur_id is distinct from old.expediteur_id then
    m := fg.tiers_bloque_message(new.expediteur_id); if m is not null then raise exception using errcode = 'FG001', message = m; end if;
  end if;
  if tg_op = 'INSERT' or new.destinataire_id is distinct from old.destinataire_id then
    m := fg.tiers_bloque_message(new.destinataire_id); if m is not null then raise exception using errcode = 'FG001', message = m; end if;
  end if;
  if tg_op = 'INSERT' then
    m := fg.tiers_bloque_message(new.enlevement_par_id); if m is not null then raise exception using errcode = 'FG001', message = m; end if;
    m := fg.tiers_bloque_message(new.livraison_par_id); if m is not null then raise exception using errcode = 'FG001', message = m; end if;
  end if;
  return new;
end $$;

-- ------------------------------------------------------------------ 3. Délai de paiement : 30 jours date de facture
-- La loi impose 30 jours : tout le monde est à 30 jours date de facture, sans fin de mois, y compris les fiches reprises
-- de Winfret. Un accord différent reste possible fiche par fiche (onglet Compta). La reprise n'importe plus les délais.
alter table fg.tiers alter column delai_paiement_jours set default 30;
update fg.tiers t set delai_paiement_jours = 30, fin_de_mois = false
 where (t.delai_paiement_jours = 0 or t.fin_de_mois
        or exists (select 1 from fg.reprise_correspondances c where c.entite = 'tiers' and c.cible_id = t.id))
   and (t.delai_paiement_jours, t.fin_de_mois) is distinct from (30, false);
update fg.tiers t set delai_paiement_fournisseur_jours = 30
 where t.delai_paiement_fournisseur_jours <> 30
   and exists (select 1 from fg.reprise_correspondances c where c.entite = 'tiers' and c.cible_id = t.id);

do $$
declare def text;
        avant1 constant text := 'delai_paiement_jours = least(greatest(coalesce(fg.reprise_num(j ->> ''delai_paiement_jours'')::int, delai_paiement_jours), 0), 120),';
        avant2 constant text := 'fin_de_mois = fg.reprise_bool(j ->> ''fin_de_mois'', fin_de_mois),';
begin
  select pg_get_functiondef(p.oid) into def from pg_proc p join pg_namespace n on n.oid = p.pronamespace
   where n.nspname = 'fg' and p.proname = 'reprise_integrer';
  if position(avant1 in def) = 0 or position(avant2 in def) = 0 then raise exception 'reprise_integrer : délai de paiement introuvable'; end if;
  def := replace(def, avant1, 'delai_paiement_jours = delai_paiement_jours,   -- 30 jours pour tous (décision du 16/12/2026)');
  def := replace(def, avant2, 'fin_de_mois = fin_de_mois,');
  execute def;
end $$;

create or replace function fg.reprise_tiers_complements(p_execution bigint) returns jsonb
language plpgsql security definer set search_path = fg, pg_temp as $$
declare maj int := 0;
begin
  perform fg.exiger('reprise.executer', 'Seul l''administrateur peut lancer la reprise Winfret.');
  insert into fg.reprise_transactions values (pg_current_xact_id()) on conflict do nothing;
  perform set_config('fg.reprise', 'on', true);

  update fg.tiers t set
    bloque = case when l.j ? 'bloque' then fg.reprise_bool(l.j ->> 'bloque', t.bloque) else t.bloque end,
    motif_blocage = case when l.j ? 'motif_blocage' then fg.reprise_texte(l.j, 'motif_blocage') else t.motif_blocage end,
    hayon_defaut = case when l.j ? 'hayon_defaut' then fg.reprise_bool(l.j ->> 'hayon_defaut', t.hayon_defaut) else t.hayon_defaut end,
    palettes_europe_defaut = case when l.j ? 'palettes_europe_defaut'
                                  then fg.reprise_bool(l.j ->> 'palettes_europe_defaut', t.palettes_europe_defaut) else t.palettes_europe_defaut end,
    adr_defaut = case when l.j ? 'adr_defaut' then fg.reprise_bool(l.j ->> 'adr_defaut', t.adr_defaut) else t.adr_defaut end,
    service_defaut_id = coalesce((select s.id from fg.services s where s.code = fg.reprise_conv('SERVICE', fg.reprise_texte(l.j, 'service_defaut'))),
                                 t.service_defaut_id),
    mode_reglement_fournisseur_id = coalesce((select m.id from fg.modes_reglement m
                                               where m.code = fg.reprise_conv('MODE_REGLEMENT', fg.reprise_texte(l.j, 'mode_reglement_fournisseur'))),
                                             t.mode_reglement_fournisseur_id)
  from (select distinct on (cle) cle, donnees as j from fg.reprise_lignes
         where execution_id = p_execution and entite = 'tiers' order by cle, id) l
  join fg.reprise_correspondances c on c.entite = 'tiers' and c.cle = l.cle
  where t.id = c.cible_id and t.fusionne_dans_id is null;
  get diagnostics maj = row_count;

  update fg.reprise_executions set resultats = resultats || jsonb_build_object('tiers_complements', jsonb_build_object('crees', 0, 'maj', maj, 'ignores', 0))
   where id = p_execution;
  perform fg.ecrire_journal('reprise_executions', p_execution, 'INTEGRATION',
    format('Reprise des compléments des tiers (blocage, valeurs par défaut, mode de règlement fournisseur) : %s tiers', maj), null);
  delete from fg.reprise_transactions where xid = pg_current_xact_id();
  perform set_config('fg.reprise', 'off', true);
  return jsonb_build_object('crees', 0, 'maj', maj, 'ignores', 0);
end $$;

-- ------------------------------------------------------------------ 4. Mode de règlement imprimé sur la facture
-- Chaque mode de règlement porte sa phrase pour la facture et son code Factur-X (paramétrables). La facture garde à
-- l'émission le mode de règlement du client : une facture émise ne change jamais, même si la fiche change ensuite.
alter table fg.modes_reglement add column mention_facture text, add column code_facturx text
  check (code_facturx is null or code_facturx ~ '^[0-9]{1,3}$');
update fg.modes_reglement set mention_facture = 'Règlement par virement — IBAN : {IBAN}   BIC : {BIC}', code_facturx = '58' where code = 'VIR';
update fg.modes_reglement set mention_facture = 'Règlement par chèque à l''ordre de {SOCIETE}', code_facturx = '20' where code = 'CHQ';
update fg.modes_reglement set mention_facture = 'Règlement par LCR (lettre de change relevé)', code_facturx = '1' where code = 'LCR';
update fg.modes_reglement set mention_facture = 'Règlement par prélèvement', code_facturx = '59' where code = 'PRLV';

alter table fg.factures add column reglement jsonb;
create or replace function fg.facture_reglement() returns trigger
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  select jsonb_build_object('code', m.code, 'libelle', m.libelle, 'mention', m.mention_facture, 'code_facturx', m.code_facturx)
    into new.reglement
    from fg.tiers t join fg.modes_reglement m on m.id = t.mode_reglement_id where t.id = new.tiers_id;
  return new;
end $$;
revoke execute on function fg.facture_reglement() from public;
create trigger facture_reglement before insert on fg.factures for each row execute function fg.facture_reglement();

-- ------------------------------------------------------------------ 5. Suivi des factures : couleurs du retard
insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('suivi.tranches_retard', '1:#F59E0B;15:#EA580C;30:#DC2626;45:#7F1D1D',
   'Suivi des factures : couleur des factures en retard (jours de retard:couleur, séparés par « ; » ; « aucune » = pas de couleur ; vide = couleurs de départ)', 'Facturation')
on conflict (cle) do nothing;

-- ------------------------------------------------------------------ 6. Claude ne passe jamais un dossier en « livré »
-- Passer un dossier en livré reste manuel (même sans CMR). La base le refuse à une session Claude, quel que soit le
-- chemin (statut, planning, groupage).
create or replace function fg.claude_sans_livraison() returns trigger
language plpgsql as $$
begin
  if session_user <> 'fg_app' or not fg.session_claude() then return new; end if;
  if (new.livre_le is not null and (tg_op = 'INSERT' or old.livre_le is null))
     or ((tg_op = 'INSERT' or new.statut_id is distinct from old.statut_id)
         and exists (select 1 from fg.statuts s where s.id = new.statut_id and s.marque_livre)) then
    raise exception using errcode = 'FG005',
      message = 'Claude ne passe pas un dossier en « livré » : faites-le vous-même dans FG Transports.';
  end if;
  return new;
end $$;
revoke execute on function fg.claude_sans_livraison() from public;
create trigger claude_sans_livraison before insert or update of statut_id, livre_le on fg.dossiers
  for each row execute function fg.claude_sans_livraison();
