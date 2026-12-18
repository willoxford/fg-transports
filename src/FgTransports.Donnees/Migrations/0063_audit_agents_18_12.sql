-- 1.59.0 — Audit du 18/12/2026 par trois relecteurs (sécurité, fiabilité, vitesse) : corrections sans changement de
-- fonctionnement.

-- =================================================================== 1. Émission possible après une restauration
-- Les tables qui notent les transactions d'émission, de fusion et de reprise gardaient l'identifiant de la dernière
-- transaction. Restaurées sur une autre installation PostgreSQL (PC perdu, réinstallé), cet identifiant est « dans le
-- futur » et pg_xact_status() échoue : plus aucune facture ni aucun avoir ne pouvait être émis. Le ménage ignore
-- désormais ces lignes sans demander leur état (une ligne visible dont l'identifiant dépasse le compteur actuel ne peut
-- venir que d'une restauration). Les sauvegardes n'emportent plus ces tables (voir le code de sauvegarde).
create or replace function fg.transaction_terminee(p_xid xid8) returns boolean
language sql volatile set search_path = fg, pg_temp as $$
  select case when p_xid >= pg_snapshot_xmax(pg_current_snapshot()) then true
              else coalesce(pg_xact_status(p_xid) in ('committed', 'aborted'), true) end
$$;
revoke all on function fg.transaction_terminee(xid8) from public;

create or replace function fg.debut_facturation() returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  if session_user = 'fg_app' and not (fg.a_droit('factures.emettre') or fg.a_droit('factures.avoir')) then
    raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit d''émettre des factures ou des avoirs.';
  end if;
  -- Ménage : transactions d'émission terminées (validées, annulées, ou venues d'une base restaurée).
  delete from fg.facturation_transactions where fg.transaction_terminee(xid);
  insert into fg.facturation_transactions values (pg_current_xact_id()) on conflict do nothing;
end $$;
revoke all on function fg.debut_facturation() from public;
grant execute on function fg.debut_facturation() to fg_app;

do $$
declare def text := pg_get_functiondef('fg.fusionner_tiers(bigint,bigint)'::regprocedure);
        avant constant text := 'delete from fg.fusion_transactions where pg_xact_status(xid) in (''committed'', ''aborted'');';
begin
  if position(avant in def) = 0 then raise exception 'fusionner_tiers : ménage des transactions introuvable'; end if;
  execute replace(def, avant, 'delete from fg.fusion_transactions where fg.transaction_terminee(xid);');
end $$;

-- Ménage immédiat (bases déjà restaurées).
delete from fg.facturation_transactions where fg.transaction_terminee(xid);
delete from fg.fusion_transactions where fg.transaction_terminee(xid);
delete from fg.reprise_transactions where fg.transaction_terminee(xid);

-- ====================================================== 2. Hausse gasoil pendant l'émission d'une facture du dossier
-- Le recalcul lisait le dossier sans le verrouiller : pendant qu'une facture était émise, une hausse gasoil pouvait
-- s'ajouter au dossier sans figurer sur la facture. Le dossier est maintenant verrouillé avant d'être lu : après
-- l'émission, il est vu facturé et le recalcul s'arrête.
do $$
declare def text := pg_get_functiondef('fg.gasoil_recalculer_dossier(bigint)'::regprocedure);
        avant constant text := 'select * into d from fg.dossiers where id = p_dossier;';
begin
  if position(avant in def) = 0 then raise exception 'gasoil_recalculer_dossier : lecture du dossier introuvable'; end if;
  execute replace(def, avant, 'select * into d from fg.dossiers where id = p_dossier for update;');
end $$;

-- ======================================================= 3. Lectures réservées (sécurité, constats 5 et 6 du 18/12)
-- TVA d'une facture, montant d'achat attendu, ligne créditée : réservés à ceux qui peuvent lire ces factures.
do $$
declare f text; def text;
begin
  foreach f in array array['fg.tva_facture(bigint)', 'fg.ligne_facture_creditee(bigint)'] loop
    def := pg_get_functiondef(f::regprocedure);
    if position('(session_user <> ''fg_app'' or fg.session_valide())' in def) = 0 then
      raise exception '% : contrôle de session introuvable', f;
    end if;
    execute replace(def, '(session_user <> ''fg_app'' or fg.session_valide())',
                    '(session_user <> ''fg_app'' or (fg.session_valide() and fg.peut_lire_factures()))');
  end loop;
  def := pg_get_functiondef('fg.attendu_facture_fournisseur(bigint)'::regprocedure);
  if position('(session_user <> ''fg_app'' or fg.session_valide())' in def) = 0 then
    raise exception 'attendu_facture_fournisseur : contrôle de session introuvable';
  end if;
  execute replace(def, '(session_user <> ''fg_app'' or fg.session_valide())',
                  '(session_user <> ''fg_app'' or (fg.session_valide() and fg.peut_lire_factures_fournisseurs()))');
end $$;

-- ============================================================================== 4. Vitesse (constats du 18/12)
-- « Voir ses dossiers » d'un tiers, plannings, recherche globale, écrans « à facturer » et « attente CMR ».
create index if not exists dossiers_enlevement_par_id_idx on fg.dossiers (enlevement_par_id) where enlevement_par_id is not null;
create index if not exists dossiers_livraison_par_id_idx on fg.dossiers (livraison_par_id) where livraison_par_id is not null;
create index if not exists etapes_affecte_id_idx on fg.etapes (affecte_id) where affecte_id is not null;
create index if not exists etapes_planning_non_groupees_idx on fg.etapes (type_planning_id, dossier_id) where groupage_id is null;
create index if not exists groupages_chauffeur_id_idx on fg.groupages (chauffeur_id) where chauffeur_id is not null;
create index if not exists groupages_correspondant_id_idx on fg.groupages (correspondant_id) where correspondant_id is not null;
create index if not exists groupages_expediteur_id_idx on fg.groupages (expediteur_id) where expediteur_id is not null;
create index if not exists groupages_destinataire_id_idx on fg.groupages (destinataire_id) where destinataire_id is not null;
create index if not exists tiers_code_prefixe_idx on fg.tiers (code text_pattern_ops);
create index if not exists dossiers_a_facturer_idx on fg.dossiers (donneur_ordre_id)
  where livre_le is not null and facturable and facture_le is null;
create index if not exists dossiers_non_livres_idx on fg.dossiers (date_livraison) where livre_le is null;
create index if not exists impressions_confirmations_idx on fg.impressions (objet_id, id desc)
  where objet_type = 'dossiers' and document = 'CONFIRMATION' and mode <> 'APERCU';
