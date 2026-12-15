-- 1.43.0 — Corrections de l'audit de sécurité R2 (registre .security-audit, 15/12/2026).
-- Rappel : chaque poste connaît le mot de passe technique fg_app ; la base doit donc vérifier elle-même chaque droit.

-- =============================================================================== SEC-015 : droit « Bloquer un tiers »
-- Le passe-droit de la fusion de tiers était un simple réglage (fg.fusion_tiers) que n'importe quelle connexion pouvait
-- poser elle-même. Il devient, comme pour la facturation et la reprise, une marque liée à la transaction, que seule la
-- fonction de fusion peut écrire.
create table fg.fusion_transactions (xid xid8 primary key);
revoke all on fg.fusion_transactions from public;

create or replace function fg.en_fusion_tiers() returns boolean
language sql stable security definer set search_path = fg, pg_temp as $$
  select exists (select 1 from fg.fusion_transactions where xid = pg_current_xact_id_if_assigned())
$$;
revoke all on function fg.en_fusion_tiers() from public;
grant execute on function fg.en_fusion_tiers() to fg_app;

create or replace function fg.tiers_blocage_droit() returns trigger
language plpgsql as $$
begin
  if fg.en_reprise() or session_user <> 'fg_app' or fg.en_fusion_tiers() then return new; end if;
  if (tg_op = 'INSERT' and (new.bloque or new.motif_blocage is not null))
     or (tg_op = 'UPDATE' and (new.bloque, new.motif_blocage) is distinct from (old.bloque, old.motif_blocage)) then
    if not fg.a_droit('tiers.bloquer') then
      raise exception using errcode = 'FG001',
        message = 'Seules la Compta et le Secrétariat peuvent bloquer ou débloquer un tiers (droit « Bloquer ou débloquer un tiers »).';
    end if;
  end if;
  return new;
end $$;

do $$
declare def text := pg_get_functiondef('fg.fusionner_tiers(bigint,bigint)'::regprocedure);
        avant constant text := 'perform set_config(''fg.fusion_tiers'', ''on'', true);';
begin
  if position(avant in def) = 0 then raise exception 'fusionner_tiers : marque de fusion introuvable'; end if;
  execute replace(def, avant,
    'delete from fg.fusion_transactions where pg_xact_status(xid) in (''committed'', ''aborted''); '
    || 'insert into fg.fusion_transactions values (pg_current_xact_id()) on conflict do nothing;');
end $$;

-- =============================================================================== SEC-016 : droits de consultation
-- Les factures clients, leurs lignes, fichiers, TVA, le recouvrement et les règlements ne se lisent qu'avec un droit
-- de facturation (comme le RIB depuis la R1). Les factures fournisseurs, avec un droit « fournisseurs ».
-- Les statistiques passent par des fonctions de la base, qui vérifient leurs propres droits : elles ne changent pas.
create or replace function fg.peut_lire_factures() returns boolean
language sql stable security definer set search_path = fg, pg_temp as $$
  select fg.a_droit('factures.consulter') or fg.a_droit('factures.emettre') or fg.a_droit('factures.avoir')
      or fg.a_droit('factures.suivre') or fg.a_droit('factures.exporter') or fg.a_droit('reglements.saisir')
$$;
create or replace function fg.peut_lire_factures_fournisseurs() returns boolean
language sql stable security definer set search_path = fg, pg_temp as $$
  select fg.a_droit('fournisseurs.consulter') or fg.a_droit('fournisseurs.saisir') or fg.a_droit('fournisseurs.valider')
      or fg.a_droit('fournisseurs.payer') or fg.a_droit('fournisseurs.exporter')
$$;
revoke all on function fg.peut_lire_factures(), fg.peut_lire_factures_fournisseurs() from public;
grant execute on function fg.peut_lire_factures(), fg.peut_lire_factures_fournisseurs() to fg_app;

do $$
declare t text;
begin
  foreach t in array array['factures', 'factures_lignes', 'factures_tva', 'factures_fichiers', 'factures_recouvrement',
                           'reglements', 'reglements_affectations'] loop
    execute format('drop policy if exists session_valide on fg.%I', t);
    execute format('create policy lecture_facturation on fg.%I using ((select fg.session_valide()) and (select fg.peut_lire_factures()))', t);
  end loop;
  foreach t in array array['factures_fournisseurs', 'factures_fournisseurs_dossiers'] loop
    execute format('drop policy if exists session_valide on fg.%I', t);
    execute format('create policy lecture_fournisseurs on fg.%I using ((select fg.session_valide()) and (select fg.peut_lire_factures_fournisseurs()))', t);
  end loop;
end $$;

-- Le contrôle « une seule facture par n° et sous-traitant » doit voir toutes les lignes, quels que soient les droits.
alter function fg.facture_fournisseur_unique() security definer set search_path = fg, pg_temp;

-- =============================================================================== SEC-017 : blocage après 5 erreurs
-- Le nom du PC est déclaré par le poste. Le compteur par PC tient désormais compte de l'adresse réseau réelle de la
-- connexion : donner le nom du PC d'un collègue ne le bloque plus sur son propre PC, et ne fait plus passer pour
-- « PC habituel ». Les essais d'un même identifiant passent l'un après l'autre (plus d'essais en parallèle).
alter table fg.sessions add column if not exists adresse inet default inet_client_addr();

create or replace function fg.poste_connexion(p_machine text) returns text
language sql stable as $$
  select upper(coalesce(nullif(btrim(p_machine), ''), '?')) || '@' || coalesce(host(inet_client_addr()), 'local')
$$;
revoke all on function fg.poste_connexion(text) from public;

create or replace function fg.noter_echec_connexion(p_login text, p_machine text) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare m text;
begin
  foreach m in array array[fg.poste_connexion(p_machine), '*'] loop
    insert into fg.echecs_connexion as e (login, machine, nombre, dernier_echec) values (p_login, m, 1, now())
    on conflict (login, machine) do update
      set nombre = case when e.dernier_echec < now() - interval '1 hour' then 1 else e.nombre + 1 end,
          dernier_echec = now();
    update fg.echecs_connexion set bloque_jusqu_a = now() + interval '5 minutes'
     where login = p_login and machine = m and nombre >= 5 and nombre % 5 = 0;
  end loop;
end $$;
revoke all on function fg.noter_echec_connexion(text, text) from public;

do $$
declare def text := pg_get_functiondef('fg.ouvrir_session(text,text,text,text)'::regprocedure);
        r text[][] := array[
          ['poste text := upper(coalesce(nullif(btrim(p_machine), ''''), ''?''));',
           'poste text := fg.poste_connexion(p_machine);'],
          ['begin
  select * into u from fg.utilisateurs where upper(fg.utilisateurs.login) = cle;',
           'begin
  perform pg_advisory_xact_lock(hashtext(''fg.connexion:'' || cle));
  select * into u from fg.utilisateurs where upper(fg.utilisateurs.login) = cle;'],
          ['where s.utilisateur_id = u.id and upper(s.machine) = poste and s.origine = ''LOGICIEL''',
           'where s.utilisateur_id = u.id and upper(coalesce(nullif(btrim(s.machine), ''''), ''?'')) || ''@'' || coalesce(host(s.adresse), ''local'') = poste
       and s.origine = ''LOGICIEL''']];
        i int;
begin
  for i in 1 .. array_length(r, 1) loop
    if position(r[i][1] in def) = 0 then raise exception 'ouvrir_session : passage % introuvable', i; end if;
    def := replace(def, r[i][1], r[i][2]);
  end loop;
  execute def;
end $$;

-- =============================================================================== SEC-023 : fonctions sans session
-- Recalcul des totaux et génération des étapes : appelées seulement par d'autres fonctions de la base.
revoke execute on function fg.dossier_recalculer_totaux(bigint), fg.generer_etapes(bigint) from fg_app;

-- Contrôle de version : session exigée, et seulement les tables qui s'en servent.
create or replace function fg.exiger_version(p_table text, p_id bigint, p_version int) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare v int;
begin
  if session_user = 'fg_app' and not fg.session_valide() then
    raise exception using errcode = 'FG001', message = 'Session expirée : reconnectez-vous.';
  end if;
  if p_table is null or p_table not in ('grilles_tarifaires', 'hausses_gasoil', 'utilisateurs') then
    raise exception using errcode = 'FG010', message = 'Contrôle de version impossible sur cette table.';
  end if;
  if p_version is null then return; end if;
  execute format('select version from fg.%I where id = $1 for update', p_table) into v using p_id;
  if v is distinct from p_version then
    raise exception using errcode = 'FG019',
      message = 'Un collègue vient de modifier cette fiche : elle a été rechargée, refaites votre modification.';
  end if;
end $$;
revoke all on function fg.exiger_version(text, bigint, int) from public;
grant execute on function fg.exiger_version(text, bigint, int) to fg_app;

-- =============================================================================== SEC-025 : Claude et la facturation
-- Claude ne touche jamais à la facturation : en plus des droits, la base refuse à une session Claude de changer les
-- lignes à facturer d'un dossier existant, les lignes par défaut d'un tiers et ses réglages de facturation.
-- (À la création d'un dossier, les lignes par défaut du donneur d'ordre sont recopiées : c'est permis.)
create or replace function fg.session_claude() returns boolean
language sql stable security definer set search_path = fg, pg_temp as $$
  select exists (select 1 from fg.sessions where id = fg.session_courante() and origine = 'CLAUDE')
$$;
revoke all on function fg.session_claude() from public;
grant execute on function fg.session_claude() to fg_app;

create or replace function fg.claude_sans_facturation() returns trigger
language plpgsql as $$
declare
  techniques constant text[] := array['version', 'cree_par', 'cree_le', 'modifie_par', 'modifie_le'];
  refus constant text := 'Claude ne modifie pas la facturation : faites ce changement vous-même dans FG Transports.';
begin
  if session_user <> 'fg_app' or not fg.session_claude() then return coalesce(new, old); end if;
  if tg_table_name = 'dossiers_prefacturation' then
    if tg_op = 'INSERT' and exists (select 1 from fg.dossiers d where d.id = new.dossier_id and d.xmin = pg_current_xact_id()::xid) then
      return new;   -- dossier créé dans cette même opération
    end if;
    -- le logiciel renumérote l'ordre d'affichage des lignes en enregistrant : seul changement permis
    if tg_op = 'UPDATE' and (to_jsonb(new) - techniques - 'ordre') = (to_jsonb(old) - techniques - 'ordre') then return new; end if;
    raise exception using errcode = 'FG005', message = refus;
  end if;
  if tg_table_name = 'tiers_prefacturation_defaut' then
    raise exception using errcode = 'FG005', message = refus;
  end if;
  -- fg.tiers : les réglages de facturation et de comptabilité
  if tg_op = 'INSERT' then return new; end if;
  if tg_op = 'DELETE' then raise exception using errcode = 'FG005', message = refus; end if;
  if (new.fact_raison_sociale, new.fact_adresse1, new.fact_adresse2, new.fact_adresse3, new.fact_code_postal, new.fact_ville,
      new.fact_pays_code, new.email_facturation, new.facturable_defaut, new.ref_facture_obligatoire, new.ref_facture_libelle,
      new.cmr_jointes_facture_defaut, new.delai_paiement_jours, new.fin_de_mois, new.mode_reglement_id,
      new.compte_general_client, new.compte_auxiliaire_client, new.delai_paiement_fournisseur_jours,
      new.mode_reglement_fournisseur_id, new.compte_general_fournisseur, new.compte_auxiliaire_fournisseur,
      new.soumis_hausse_gasoil, new.regime_tva, new.cmr_mail_separe, new.bloque, new.motif_blocage)
     is distinct from
     (old.fact_raison_sociale, old.fact_adresse1, old.fact_adresse2, old.fact_adresse3, old.fact_code_postal, old.fact_ville,
      old.fact_pays_code, old.email_facturation, old.facturable_defaut, old.ref_facture_obligatoire, old.ref_facture_libelle,
      old.cmr_jointes_facture_defaut, old.delai_paiement_jours, old.fin_de_mois, old.mode_reglement_id,
      old.compte_general_client, old.compte_auxiliaire_client, old.delai_paiement_fournisseur_jours,
      old.mode_reglement_fournisseur_id, old.compte_general_fournisseur, old.compte_auxiliaire_fournisseur,
      old.soumis_hausse_gasoil, old.regime_tva, old.cmr_mail_separe, old.bloque, old.motif_blocage) then
    raise exception using errcode = 'FG005', message = refus;
  end if;
  return new;
end $$;
drop trigger if exists b_claude_sans_facturation on fg.dossiers_prefacturation;
create trigger b_claude_sans_facturation before insert or update or delete on fg.dossiers_prefacturation
  for each row execute function fg.claude_sans_facturation();
drop trigger if exists b_claude_sans_facturation on fg.tiers_prefacturation_defaut;
create trigger b_claude_sans_facturation before insert or update or delete on fg.tiers_prefacturation_defaut
  for each row execute function fg.claude_sans_facturation();
drop trigger if exists b_claude_sans_facturation on fg.tiers;
create trigger b_claude_sans_facturation before insert or update or delete on fg.tiers
  for each row execute function fg.claude_sans_facturation();

-- =============================================================================== SEC-027 : IBAN dans le journal
-- Le journal garde « FR76 •••• 1234 » au lieu de l'IBAN complet, et ne garde plus le BIC.
create or replace function fg.sans_champs_techniques(j jsonb) returns jsonb
language sql immutable as $$
  select (j - 'version' - 'cree_par' - 'cree_le' - 'modifie_par' - 'modifie_le' - 'mot_de_passe_hash'
            - 'raison_sociale_norm' - 'adresse_norm' - 'ville_norm' - 'siren_norm' - 'tva_norm' - 'bic')
         || case when j ? 'iban' then jsonb_build_object('iban',
              case when nullif(btrim(j->>'iban'), '') is null then j->'iban'
                   else to_jsonb(left(replace(j->>'iban', ' ', ''), 4) || ' •••• ' || right(replace(j->>'iban', ' ', ''), 4)) end)
            else '{}'::jsonb end
$$;
