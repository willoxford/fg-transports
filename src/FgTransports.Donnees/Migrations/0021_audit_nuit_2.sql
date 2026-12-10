-- =====================================================================================================
-- FG Transports — 0021 — Audit de nuit n°2 (version 1.13.0).
-- Facturation : avoir total avec lignes sans dossier, solde d'une facture et de ses avoirs.
-- Sécurité : fonctions sans session, statut posé sans droit, types de compte désactivés, droits sur étapes/trajets/documents,
--   numéros de facture consommés à la main.
-- Hausse gasoil et grilles : deux applications en même temps. Codes postaux : adresse normalisée.
-- Reprise Winfret : dossiers facturés écrasés, numéros déjà pris, pays, avoirs, dates, règlements.
-- =====================================================================================================

-- ---------------------------------------------------------------------- numéro de facture
-- Les numéros de facture sont réservés à l'émission (numérotation continue, obligation légale) : plus de numéro « FACTURE »
-- pris à la main par un poste, qui laisserait un trou.
create function fg.numero_facture() returns text
language plpgsql security definer set search_path = fg, pg_temp as $$
declare n bigint; p text;
begin
  update fg.numerotations set prochain = prochain + 1 where code = 'FACTURE' returning prochain - 1, prefixe into n, p;
  if n is null then raise exception using errcode = 'FG009', message = 'Numérotation inconnue : FACTURE'; end if;
  return p || n::text;
end $$;
revoke execute on function fg.numero_facture() from public;

CREATE OR REPLACE FUNCTION fg.prochain_numero(p_code text)
 RETURNS text
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'fg', 'pg_temp'
AS $function$
declare n bigint; p text;
begin
  if session_user = 'fg_app' and not fg.session_valide() then
    raise exception using errcode = 'FG004', message = 'Session expirée : reconnectez-vous.';
  end if;
  if session_user = 'fg_app' and p_code = 'FACTURE' then
    raise exception using errcode = 'FG005', message = 'Les numéros de facture ne se prennent qu''à l''émission d''une facture.';
  end if;
  update fg.numerotations set prochain = prochain + 1 where code = p_code returning prochain - 1, prefixe into n, p;
  if n is null then raise exception using errcode = 'FG009', message = format('Numérotation inconnue : %s', p_code); end if;
  return p || n::text;
end $function$
;

CREATE OR REPLACE FUNCTION fg.emettre_facture(p_tiers bigint, p_dossiers bigint[], p_date date, p_cmr boolean)
 RETURNS bigint
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'fg', 'pg_temp'
AS $function$
declare t fg.tiers%rowtype; d record; regime text; fid bigint; n int := 0; soc bigint; mention text; nb int; statut_facture bigint;
        delai int; echeance date;
begin
  perform fg.exiger('factures.emettre', 'Vous n''avez pas le droit d''émettre des factures.');
  select * into t from fg.tiers where id = p_tiers;
  if not found then raise exception using errcode = 'FG010', message = 'Client introuvable.'; end if;
  if coalesce(array_length(p_dossiers, 1), 0) = 0 then
    raise exception using errcode = 'FG010', message = format('Aucun dossier à facturer pour %s.', t.code);
  end if;
  perform 1 from fg.dossiers where id = any(p_dossiers) order by id for update;
  for d in select v.* from fg.v_a_facturer v where v.dossier_id = any(p_dossiers) loop
    if d.tiers_id is distinct from p_tiers then
      raise exception using errcode = 'FG015', message = format('Le dossier %s n''est pas au client %s.', d.numero, t.code);
    end if;
    if d.anomalies <> '' then
      raise exception using errcode = 'FG015', message = format('Dossier %s : %s. Corrigez-le avant de facturer.', d.numero, d.anomalies);
    end if;
    n := n + 1;
  end loop;
  if n <> (select count(distinct x) from unnest(p_dossiers) x) then
    raise exception using errcode = 'FG015', message = 'Un des dossiers n''est plus à facturer (déjà facturé, non livré ou non facturable). Actualisez la liste.';
  end if;

  regime := fg.regime_tva_tiers(p_tiers);
  mention := case regime
    when 'FRANCE' then fg.parametre('facture.mention_france', 'TVA acquittée sur les encaissements.')
    when 'UE' then fg.parametre('facture.mention_ue', 'Autoliquidation : TVA due par le preneur.') || ' N° TVA du client : ' || coalesce(t.tva_intra, '')
    else fg.parametre('facture.mention_hors_ue', 'TVA non applicable.') end;
  select id into soc from fg.societes order by par_defaut desc, id limit 1;
  delai := t.delai_paiement_jours;
  echeance := p_date + delai;
  if t.fin_de_mois then echeance := (date_trunc('month', echeance) + interval '1 month - 1 day')::date; end if;

  insert into fg.factures (numero, nature, societe_id, tiers_id, client, date_facture, date_echeance, regime_tva, mention_tva, cmr_jointes,
                           total_ht, total_tva, total_ttc)
  values (fg.numero_facture(), 'FACTURE', soc, p_tiers,
          jsonb_build_object('code', t.code,
            'nom', coalesce(t.fact_raison_sociale, t.raison_sociale),
            'adresse1', coalesce(t.fact_adresse1, t.adresse1), 'adresse2', coalesce(t.fact_adresse2, t.adresse2),
            'adresse3', coalesce(t.fact_adresse3, t.adresse3),
            'code_postal', coalesce(t.fact_code_postal, t.code_postal), 'ville', coalesce(t.fact_ville, t.ville),
            'pays', coalesce(t.fact_pays_code, t.pays_code), 'siren', t.siren, 'tva', t.tva_intra,
            'email', coalesce(t.email_facturation, t.email), 'reference_libelle', t.ref_facture_libelle,
            'compte', coalesce(t.compte_auxiliaire_client, '411' || t.code), 'compte_general', t.compte_general_client,
            'delai', delai),
          p_date, echeance, regime, mention, p_cmr, 0, 0, 0)
  returning id into fid;
  perform fg.exiger_date_chronologique(fid, p_date);

  n := 0;
  for d in select x.*, coalesce(e.ville, x.expediteur_ponctuel->>'Ville') exp_ville, coalesce(s.ville, x.destinataire_ponctuel->>'Ville') des_ville,
                  coalesce(s.raison_sociale, x.destinataire_ponctuel->>'Nom') des_nom
           from fg.dossiers x left join fg.tiers e on e.id = x.expediteur_id left join fg.tiers s on s.id = x.destinataire_id
           where x.id = any(p_dossiers) order by x.date_enlevement nulls last, x.numero loop
    insert into fg.factures_lignes (facture_id, ordre, dossier_id, dossier_numero, detail, article_code, libelle, quantite, prix_unitaire, montant_ht, taux_tva, compte_vente)
    select fid, n + row_number() over (order by p.ordre, p.id), d.id, d.numero,
           concat_ws(' — ', to_char(d.date_enlevement, 'DD/MM/YYYY'),
                     case when nullif(trim(d.ref_enlevement), '') is not null then coalesce(t.ref_facture_libelle, 'Réf.') || ' ' || d.ref_enlevement end,
                     concat_ws(' → ', d.exp_ville, coalesce(d.des_nom, '') || coalesce(' (' || d.des_ville || ')', '')),
                     trim(to_char(d.quantite, 'FM999990D##')) || ' colis' || coalesce(', ' || trim(to_char(d.poids_kg, 'FM999G999G990')) || ' kg', '')),
           a.code, coalesce(nullif(trim(p.libelle), ''), a.libelle), p.quantite, p.prix_vente, round(p.quantite * p.prix_vente, 2),
           case when regime = 'FRANCE' then coalesce(tp.taux, ta.taux, 20) else 0 end,
           a.compte_vente
    from fg.dossiers_prefacturation p
    join fg.articles a on a.id = p.article_id
    left join fg.taux_tva tp on tp.id = p.taux_tva_id
    left join fg.taux_tva ta on ta.id = a.taux_tva_id
    where p.dossier_id = d.id and coalesce(p.prix_vente, 0) * p.quantite <> 0
    order by p.ordre, p.id;
    get diagnostics nb = row_count;
    n := n + nb;
  end loop;
  perform fg.facture_totaliser(fid);

  select id into statut_facture from fg.statuts where code = 'FACTURE' and actif;
  update fg.dossiers set facture_le = now(), verrouille = true, facture_id = fid, statut_id = coalesce(statut_facture, statut_id)
  where id = any(p_dossiers);
  if statut_facture is not null then
    insert into fg.dossiers_statuts (dossier_id, statut_id, origine, par)
    select x, statut_facture, 'AUTOMATIQUE', fg.utilisateur_courant() from unnest(p_dossiers) x;
  end if;
  perform fg.ecrire_journal('factures', fid, 'EMISSION',
    (select format('Facture %s — %s — %s dossier(s) — %s € TTC', numero, t.code, array_length(p_dossiers, 1), total_ttc) from fg.factures where id = fid), null);
  return fid;
end $function$
;

-- ---------------------------------------------------------------------- avoir total
-- Une facture avec des lignes sans dossier : l'avoir total ne plantait plus sur un dossier « vide ».
create or replace function fg.emettre_avoir(p_facture bigint, p_dossiers bigint[], p_date date, p_motif text) returns bigint
language plpgsql security definer set search_path = fg, pg_temp as $$
declare f fg.factures%rowtype; aid bigint; nb int; deja text; cibles bigint[]; af bigint;
begin
  perform fg.exiger('factures.avoir', 'Vous n''avez pas le droit de faire un avoir.');
  select * into f from fg.factures where id = p_facture for update;  -- deux avoirs en même temps : l'un attend l'autre
  if not found or f.nature <> 'FACTURE' then
    raise exception using errcode = 'FG010', message = 'Un avoir se fait sur une facture.';
  end if;
  if nullif(trim(p_motif), '') is null then
    raise exception using errcode = 'FG010', message = 'Indiquez le motif de l''avoir.';
  end if;
  -- Les lignes sans dossier (saisies à la main, reprises de Winfret) ne font pas partie des dossiers à remettre « à facturer ».
  select coalesce(array_agg(distinct dossier_id) filter (where dossier_id is not null), '{}') into cibles from fg.factures_lignes
  where facture_id = p_facture and (p_dossiers is null or dossier_id = any(p_dossiers));
  if p_dossiers is not null and cardinality(cibles) = 0 then
    raise exception using errcode = 'FG010', message = 'Aucun dossier de cette facture n''est choisi.';
  end if;
  perform 1 from fg.dossiers where id = any(cibles) order by id for update;
  select string_agg(distinct coalesce(l.dossier_numero, 'lignes sans dossier'), ', ') into deja
  from fg.factures_lignes l join fg.factures a on a.id = l.facture_id
  where a.facture_origine_id = p_facture and (l.dossier_id = any(cibles) or (p_dossiers is null and l.dossier_id is null));
  if deja is not null then
    raise exception using errcode = 'FG015', message = format('Un avoir a déjà été fait pour : %s.', deja);
  end if;
  insert into fg.factures (numero, nature, societe_id, tiers_id, client, date_facture, date_echeance, regime_tva, mention_tva, cmr_jointes,
                           total_ht, total_tva, total_ttc, facture_origine_id, motif)
  values (fg.numero_facture(), 'AVOIR', f.societe_id, f.tiers_id, f.client, p_date, p_date, f.regime_tva, f.mention_tva, false,
          0, 0, 0, p_facture, trim(p_motif))
  returning id into aid;
  perform fg.exiger_date_chronologique(aid, p_date);
  insert into fg.factures_lignes (facture_id, ordre, dossier_id, dossier_numero, detail, article_code, libelle, quantite, prix_unitaire, montant_ht, taux_tva, compte_vente)
  select aid, ordre, dossier_id, dossier_numero, detail, article_code, libelle, -quantite, prix_unitaire, -montant_ht, taux_tva, compte_vente
  from fg.factures_lignes where facture_id = p_facture and (dossier_id = any(cibles) or (p_dossiers is null and dossier_id is null)) order by ordre;
  get diagnostics nb = row_count;
  if nb = 0 then raise exception using errcode = 'FG015', message = 'Il n''y a rien à créditer sur cette facture.'; end if;
  perform fg.facture_totaliser(aid);
  select id into af from fg.statuts where a_facturer and actif order by ordre limit 1;
  update fg.dossiers set facture_le = null, verrouille = false, facture_id = null, statut_id = coalesce(af, statut_id) where id = any(cibles);
  if af is not null then
    insert into fg.dossiers_statuts (dossier_id, statut_id, origine, par)
    select x, af, 'AUTOMATIQUE', fg.utilisateur_courant() from unnest(cibles) x;
  end if;
  perform fg.ecrire_journal('factures', aid, 'AVOIR',
    (select format('Avoir %s sur la facture %s — %s € TTC — %s', numero, f.numero, total_ttc, motif) from fg.factures where id = aid), null);
  return aid;
end $$;

-- Solde d'une facture et de ses avoirs : les avoirs (et ce qui a été pointé dessus) sont imputés sur la facture d'origine.
-- Un règlement pointé autrefois sur un avoir (compensation) n'est donc pas compté deux fois.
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
       coalesce((select sum(av.total_ttc) from fg.factures av where av.facture_origine_id = f.id), 0) as avoirs
from fg.factures f join fg.tiers t on t.id = f.tiers_id;

-- ---------------------------------------------------------------------- codes postaux
-- Le zéro de tête doit être posé avant le calcul de l'adresse normalisée (détection des doublons).
alter trigger b_code_postal on fg.tiers rename to a00_code_postal;
update fg.tiers set adresse1 = adresse1
 where adresse_norm is distinct from (case when fg.normaliser(adresse1) is null then null
                                           else fg.normaliser(adresse1) || '|' || coalesce(fg.compacter(code_postal), '') end);

-- ---------------------------------------------------------------------- sécurité
-- Fonctions appelées par les postes : rien sans session ouverte (le mot de passe technique est sur chaque PC).

CREATE OR REPLACE FUNCTION fg.parametre(p_cle text, p_defaut text DEFAULT ''::text)
 RETURNS text
 LANGUAGE sql
 STABLE SECURITY DEFINER
 SET search_path TO 'fg', 'pg_temp'
AS $function$
  select case when session_user <> 'fg_app' or fg.session_valide() then coalesce((select valeur from fg.parametres where cle = p_cle), p_defaut) end
$function$
;

CREATE OR REPLACE FUNCTION fg.regime_tva_tiers(p_tiers bigint)
 RETURNS text
 LANGUAGE sql
 STABLE SECURITY DEFINER
 SET search_path TO 'fg', 'pg_temp'
AS $function$
select coalesce(t.regime_tva,
    case when t.pays_code = 'FR' then 'FRANCE'
         when p.union_europeenne and nullif(trim(t.tva_intra), '') is not null then 'UE'
         when p.union_europeenne then 'FRANCE'
         else 'HORS_UE' end)
  from fg.tiers t join fg.pays p on p.code = t.pays_code where t.id = p_tiers
    and (session_user <> 'fg_app' or fg.session_valide())
$function$
;

CREATE OR REPLACE FUNCTION fg.attendu_facture_fournisseur(p_facture bigint)
 RETURNS numeric
 LANGUAGE sql
 STABLE SECURITY DEFINER
 SET search_path TO 'fg', 'pg_temp'
AS $function$
select coalesce(sum(a.montant_attendu), 0)
  from fg.factures_fournisseurs_dossiers l
  join fg.v_achats_attendus a on a.dossier_id = l.dossier_id and a.tiers_id = l.tiers_id
  where l.facture_fournisseur_id = p_facture
    and (session_user <> 'fg_app' or fg.session_valide())
$function$
;

-- Statut d'un dossier : un poste ne pose qu'un statut « à la main » (avec les droits) ; les statuts automatiques
-- (document joint…) passent par la fonction interne, que les postes ne peuvent pas appeler.
CREATE OR REPLACE FUNCTION fg.poser_statut_interne(p_dossier bigint, p_statut bigint, p_origine text)
 RETURNS void
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'fg', 'pg_temp'
AS $function$
declare s fg.statuts%rowtype; d fg.dossiers%rowtype; af bigint;
begin
  select * into s from fg.statuts where id = p_statut;
  select * into d from fg.dossiers where id = p_dossier for update;
  if d.id is null or s.id is null then return; end if;
  -- Dossier facturé : son statut ne bouge plus tout seul (document joint…), et seuls les ayants droit le changent à la main.
  if d.verrouille then
    if p_origine <> 'MANUEL' then return; end if;
    if session_user = 'fg_app' and not fg.a_droit('dossiers.factures') then
      raise exception using errcode = 'FG012',
        message = format('Le dossier %s est facturé : il est verrouillé. Seules la Compta et le Secrétariat peuvent changer son statut.', d.numero);
    end if;
  end if;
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
end $function$
;
revoke execute on function fg.poser_statut_interne(bigint, bigint, text) from public;

CREATE OR REPLACE FUNCTION fg.poser_statut(p_dossier bigint, p_statut bigint, p_origine text)
 RETURNS void
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'fg', 'pg_temp'
AS $function$
begin
  if session_user = 'fg_app' and not fg.session_valide() then
    raise exception using errcode = 'FG004', message = 'Session expirée : reconnectez-vous.';
  end if;
  perform fg.poser_statut_interne(p_dossier, p_statut, case when session_user = 'fg_app' then 'MANUEL' else p_origine end);
end $function$;

CREATE OR REPLACE FUNCTION fg.document_statut()
 RETURNS trigger
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'fg', 'pg_temp'
AS $function$
declare st bigint;
begin
  if new.objet_type = 'dossiers' and new.categorie_id is not null then
    select id into st from fg.statuts where categorie_document_id = new.categorie_id and actif order by ordre limit 1;
    if st is not null then perform fg.poser_statut_interne(new.objet_id, st, 'DOCUMENT'); end if;
  end if;
  return null;
end $function$
;

-- Un type de compte désactivé coupe l'accès de ses utilisateurs.
CREATE OR REPLACE FUNCTION fg.a_droit(p_droit text)
 RETURNS boolean
 LANGUAGE sql
 STABLE SECURITY DEFINER
 SET search_path TO 'fg', 'pg_temp'
AS $function$
  select exists (
    select 1 from fg.sessions s
    join fg.utilisateurs u on u.id = s.utilisateur_id
    join fg.types_compte t on t.id = u.type_compte_id
    where s.id = fg.session_courante() and s.fermee_le is null and u.actif and t.actif
      and (t.est_admin or exists (select 1 from fg.types_compte_droits d
                                  where d.type_compte_id = t.id and d.droit_code = p_droit)))
$function$
;
CREATE OR REPLACE FUNCTION fg.session_valide()
 RETURNS boolean
 LANGUAGE sql
 STABLE SECURITY DEFINER
 SET search_path TO 'fg', 'pg_temp'
AS $function$
  select exists (
    select 1 from fg.sessions s
    join fg.utilisateurs u on u.id = s.utilisateur_id
    join fg.types_compte t on t.id = u.type_compte_id and t.actif
    cross join fg.systeme y
    where s.id = fg.session_courante() and s.fermee_le is null and u.actif
      and fg.version_en_tableau(s.version_client) >= fg.version_en_tableau(y.version_client_minimale))
$function$
;
CREATE OR REPLACE FUNCTION fg.ouvrir_session(p_login text, p_mot_de_passe text, p_version_client text, p_machine text)
 RETURNS TABLE(session_id uuid, utilisateur_id bigint, login text, nom_complet text, est_admin boolean, type_compte text, agence_id bigint, doit_changer_mot_de_passe boolean, droits text[], erreur_code text, erreur_message text)
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'fg', 'pg_temp'
AS $function$
#variable_conflict use_column
declare
  u fg.utilisateurs%rowtype; t fg.types_compte%rowtype; mini text; sid uuid;
  incorrect constant text := 'Identifiant ou mot de passe incorrect.';
begin
  select * into u from fg.utilisateurs where upper(fg.utilisateurs.login) = upper(btrim(p_login));
  if not found or not u.actif or u.mot_de_passe_hash is null
     or not exists (select 1 from fg.types_compte where id = u.type_compte_id and actif) then
    perform pg_sleep(0.5);
    return query select null::uuid, null::bigint, null::text, null::text, null::boolean, null::text, null::bigint, null::boolean,
                        null::text[], 'FG001'::text, incorrect;
    return;
  end if;
  if u.bloque_jusqu_a is not null and u.bloque_jusqu_a > now() then
    return query select null::uuid, null::bigint, null::text, null::text, null::boolean, null::text, null::bigint, null::boolean,
                        null::text[], 'FG003'::text,
                        format('Compte bloqué après plusieurs erreurs de mot de passe. Réessayez après %s.',
                               to_char(u.bloque_jusqu_a at time zone 'Europe/Paris', 'HH24:MI'));
    return;
  end if;
  if ext.crypt(p_mot_de_passe, u.mot_de_passe_hash) <> u.mot_de_passe_hash then
    update fg.utilisateurs set echecs_connexion = echecs_connexion + 1,
           bloque_jusqu_a = case when echecs_connexion + 1 >= 5 then now() + interval '5 minutes' end
     where id = u.id;
    if u.echecs_connexion + 1 >= 5 then
      perform fg.ecrire_journal('utilisateurs', u.id, 'BLOCAGE', 'Compte bloqué 5 minutes après 5 erreurs de mot de passe', null);
    end if;
    perform pg_sleep(0.5);
    return query select null::uuid, null::bigint, null::text, null::text, null::boolean, null::text, null::bigint, null::boolean,
                        null::text[], 'FG001'::text, incorrect;
    return;
  end if;
  select version_client_minimale into mini from fg.systeme;
  if fg.version_en_tableau(p_version_client) < fg.version_en_tableau(mini) then
    raise exception using errcode = 'FG002',
      message = format('Ce poste a la version %s du logiciel. La version %s au moins est nécessaire : relancez FG Transports pour le mettre à jour.', p_version_client, mini),
      detail = mini;
  end if;
  select * into t from fg.types_compte where id = u.type_compte_id;
  insert into fg.sessions (utilisateur_id, machine, version_client) values (u.id, p_machine, p_version_client) returning id into sid;
  update fg.utilisateurs set echecs_connexion = 0, bloque_jusqu_a = null, derniere_connexion = now() where id = u.id;
  perform set_config('fg.session', sid::text, false);
  perform fg.ecrire_journal('sessions', u.id, 'CONNEXION', format('Connexion depuis %s (version %s)', p_machine, p_version_client), null);
  return query select sid, u.id, u.login, btrim(coalesce(u.prenom, '') || ' ' || u.nom), t.est_admin, t.nom, u.agence_id,
                      u.doit_changer_mot_de_passe,
                      array(select d.droit_code from fg.types_compte_droits d where d.type_compte_id = t.id order by 1),
                      null::text, null::text;
end $function$
;

-- Fonctions internes (appelées seulement par la base elle-même) : plus appelables par les postes.
do $$
declare f regprocedure;
begin
  for f in select p.oid::regprocedure from pg_proc p join pg_namespace n on n.oid = p.pronamespace
            where n.nspname = 'fg' and p.proname in ('dossier_recalculer_totaux', 'gasoil_hausse_du_dossier',
              'gasoil_recalculer_dossier', 'gasoil_totaliser', 'facture_totaliser', 'exiger_date_chronologique', 'en_reprise',
              'reprise_cible', 'reprise_conv', 'reprise_lier', 'reprise_noter', 'reprise_parametre', 'reprise_taux_tva', 'reprise_tiers',
              'generer_etapes', 'recopier_chauffeur') loop
    execute format('revoke execute on function %s from public', f);
  end loop;
end $$;

-- Les déclencheurs de la hausse gasoil appellent ces fonctions internes : ils s'exécutent avec les droits du propriétaire.
alter function fg.gasoil_apres_dossier() security definer set search_path = fg, pg_temp;
alter function fg.gasoil_apres_prefacturation() security definer set search_path = fg, pg_temp;

-- Droits vérifiés par la base sur des tables qui n'en avaient pas.
drop trigger b_droits on fg.etapes;
create trigger b_droits before insert or update or delete on fg.etapes for each row
  execute function fg.controler_droits('groupages.modifier', 'groupages.modifier', 'groupages.modifier');
create trigger b_droits before insert or update or delete on fg.trajets for each row
  execute function fg.controler_droits('dossiers.consulter', 'dossiers.consulter', 'parametres.modifier');
create trigger b_droits before insert or update or delete on fg.documents for each row
  execute function fg.controler_droits('', '', 'dossiers.modifier');
create trigger b_droits before insert or update or delete on fg.impressions for each row
  execute function fg.controler_droits('', 'parametres.modifier', 'parametres.modifier');

-- ---------------------------------------------------------------------- hausse gasoil et grilles : une application à la fois

CREATE OR REPLACE FUNCTION fg.appliquer_hausse_gasoil(p_tiers bigint[], p_debut date, p_fin date, p_pourcentage numeric, p_article_base bigint, p_article_hausse bigint)
 RETURNS bigint
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'fg', 'pg_temp'
AS $function$
declare hid bigint; conflit text; r record;
begin
  perform fg.gasoil_exiger_droit();
  perform pg_advisory_xact_lock(hashtextextended('fg.hausse_gasoil', 0));  -- deux hausses en même temps : l'une attend l'autre
  if coalesce(array_length(p_tiers, 1), 0) = 0 then
    raise exception using errcode = 'FG010', message = 'Choisissez au moins un client soumis à la hausse.';
  end if;
  if p_article_base = p_article_hausse then
    raise exception using errcode = 'FG010', message = 'L''article de base et l''article de hausse doivent être différents.';
  end if;
  select string_agg(distinct format('%s (hausse du %s au %s)', t.code, to_char(h.periode_debut, 'DD/MM/YYYY'), to_char(h.periode_fin, 'DD/MM/YYYY')), ', ')
    into conflit
  from fg.hausses_gasoil h join fg.hausses_gasoil_tiers ht on ht.hausse_id = h.id join fg.tiers t on t.id = ht.tiers_id
  where not h.annulee and ht.tiers_id = any(p_tiers) and h.periode_debut <= p_fin and h.periode_fin >= p_debut;
  if conflit is not null then
    raise exception using errcode = 'FG013', message = format('Une hausse gasoil est déjà appliquée sur cette période pour : %s. Pour changer le pourcentage, modifiez cette hausse au lieu d''en créer une nouvelle.', conflit);
  end if;
  insert into fg.hausses_gasoil (periode_debut, periode_fin, pourcentage, article_base_id, article_hausse_id)
  values (p_debut, p_fin, p_pourcentage, p_article_base, p_article_hausse) returning id into hid;
  insert into fg.hausses_gasoil_tiers (hausse_id, tiers_id) select hid, unnest(p_tiers);
  update fg.tiers set soumis_hausse_gasoil = (id = any(p_tiers)) where soumis_hausse_gasoil <> (id = any(p_tiers)) and est_donneur_ordre;
  for r in select x.dossier_id from fg.gasoil_dossiers_concernes(p_tiers, p_debut, p_fin, p_pourcentage, p_article_base) x loop
    perform fg.gasoil_recalculer_dossier(r.dossier_id);
  end loop;
  perform fg.gasoil_totaliser(hid);
  perform fg.ecrire_journal('hausses_gasoil', hid, 'APPLICATION',
    (select format('Hausse gasoil %s %% du %s au %s : %s dossier(s), %s €', pourcentage, to_char(periode_debut, 'DD/MM/YYYY'),
                   to_char(periode_fin, 'DD/MM/YYYY'), nb_dossiers, montant_total) from fg.hausses_gasoil where id = hid),
    jsonb_build_object('tiers', p_tiers));
  return hid;
end $function$
;

CREATE OR REPLACE FUNCTION fg.modifier_hausse_gasoil(p_hausse bigint, p_pourcentage numeric)
 RETURNS void
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'fg', 'pg_temp'
AS $function$
declare h fg.hausses_gasoil%rowtype; r record; ancien numeric;
begin
  perform fg.gasoil_exiger_droit();
  perform pg_advisory_xact_lock(hashtextextended('fg.hausse_gasoil', 0));  -- deux hausses en même temps : l'une attend l'autre
  select * into h from fg.hausses_gasoil where id = p_hausse for update;
  if not found or h.annulee then
    raise exception using errcode = 'FG010', message = 'Cette hausse gasoil a été annulée : elle ne peut plus être modifiée.';
  end if;
  ancien := h.pourcentage;
  update fg.hausses_gasoil set pourcentage = p_pourcentage where id = p_hausse;
  for r in select x.dossier_id from fg.gasoil_dossiers_concernes((select array_agg(tiers_id) from fg.hausses_gasoil_tiers where hausse_id = p_hausse),
                                   h.periode_debut, h.periode_fin, p_pourcentage, h.article_base_id) x loop
    perform fg.gasoil_recalculer_dossier(r.dossier_id);
  end loop;
  perform fg.gasoil_totaliser(p_hausse);
  perform fg.ecrire_journal('hausses_gasoil', p_hausse, 'MODIFICATION',
    format('Hausse gasoil du %s au %s : %s %% → %s %% (recalcul de la période)', to_char(h.periode_debut, 'DD/MM/YYYY'),
           to_char(h.periode_fin, 'DD/MM/YYYY'), ancien, p_pourcentage), null);
end $function$
;

CREATE OR REPLACE FUNCTION fg.annuler_hausse_gasoil(p_hausse bigint)
 RETURNS integer
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'fg', 'pg_temp'
AS $function$
declare n int := 0; r record; h fg.hausses_gasoil%rowtype;
begin
  perform fg.gasoil_exiger_droit();
  perform pg_advisory_xact_lock(hashtextextended('fg.hausse_gasoil', 0));  -- deux hausses en même temps : l'une attend l'autre
  select * into h from fg.hausses_gasoil where id = p_hausse for update;
  if not found or h.annulee then return 0; end if;
  update fg.hausses_gasoil set annulee = true, annulee_par = fg.utilisateur_courant(), annulee_le = now() where id = p_hausse;
  for r in select distinct p.dossier_id from fg.dossiers_prefacturation p join fg.dossiers d on d.id = p.dossier_id
           where p.hausse_gasoil_id = p_hausse and d.facture_le is null and not d.verrouille loop
    perform fg.gasoil_recalculer_dossier(r.dossier_id);
    n := n + 1;
  end loop;
  perform fg.gasoil_totaliser(p_hausse);
  perform fg.ecrire_journal('hausses_gasoil', p_hausse, 'ANNULATION',
    format('Annulation de la hausse gasoil %s %% du %s au %s : retirée de %s dossier(s) ; %s dossier(s) déjà facturé(s) gardent la leur',
           h.pourcentage, to_char(h.periode_debut, 'DD/MM/YYYY'), to_char(h.periode_fin, 'DD/MM/YYYY'), n,
           (select count(distinct dossier_id) from fg.dossiers_prefacturation where hausse_gasoil_id = p_hausse)), null);
  return n;
end $function$
;

CREATE OR REPLACE FUNCTION fg.grille_enregistrer(p_id bigint, p_version integer, p_nom text, p_client bigint, p_du date, p_au date, p_actif boolean, p_commentaire text, p_tranches jsonb, p_prix jsonb)
 RETURNS bigint
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'fg', 'pg_temp'
AS $function$
declare gid bigint := p_id; v int; ids bigint[] := '{}'; t jsonb; tid bigint; i int := 0; autre text;
begin
  perform fg.exiger('tarifs.gerer', 'Vous n''avez pas le droit de modifier les grilles tarifaires.');
  if coalesce(trim(p_nom), '') = '' then
    raise exception using errcode = 'FG001', message = 'Donnez un nom à la grille.';
  end if;
  if p_du is not null and p_au is not null and p_au < p_du then
    raise exception using errcode = 'FG001', message = 'La date de fin de validité doit suivre la date de début.';
  end if;
  if jsonb_array_length(coalesce(p_tranches, '[]')) = 0 then
    raise exception using errcode = 'FG001', message = 'Indiquez au moins une tranche de palettes.';
  end if;
  -- Les tranches ne doivent pas se chevaucher.
  if exists (select 1 from jsonb_array_elements(p_tranches) with ordinality a(v, i), jsonb_array_elements(p_tranches) with ordinality b(v, j)
             where a.i < b.j and (a.v->>'min')::int <= (b.v->>'max')::int and (b.v->>'min')::int <= (a.v->>'max')::int) then
    raise exception using errcode = 'FG001', message = 'Deux tranches de palettes se chevauchent.';
  end if;
  -- Une seule grille active à la fois pour un même client (ou pour la grille générale) sur une même période.
  perform pg_advisory_xact_lock(hashtextextended('fg.grille.' || coalesce(p_client, 0), 0));
  if p_actif then
    select g.nom into autre from fg.grilles_tarifaires g
    where g.actif and g.id is distinct from p_id and g.client_id is not distinct from p_client
      and coalesce(g.valable_du, '-infinity'::date) <= coalesce(p_au, 'infinity'::date)
      and coalesce(p_du, '-infinity'::date) <= coalesce(g.valable_au, 'infinity'::date)
    limit 1;
    if autre is not null then
      raise exception using errcode = 'FG001',
        message = format('La grille « %s » est déjà valable sur cette période pour %s. Changez les dates de validité ou désactivez l''une des deux.',
                         autre, case when p_client is null then 'la grille générale' else 'ce client' end);
    end if;
  end if;

  if gid is null or gid = 0 then
    insert into fg.grilles_tarifaires (nom, client_id, valable_du, valable_au, actif, commentaire)
    values (trim(p_nom), p_client, p_du, p_au, p_actif, nullif(trim(p_commentaire), '')) returning id into gid;
  else
    select version into v from fg.grilles_tarifaires where id = gid for update;
    if v is null then
      raise exception using errcode = 'FG001', message = 'Cette grille a été supprimée par quelqu''un d''autre.';
    end if;
    if v <> p_version then
      raise exception using errcode = 'FG006', message = 'Cette grille a été modifiée par quelqu''un d''autre pendant que vous l''aviez ouverte. Rien n''a été enregistré : rouvrez-la, puis refaites vos changements.';
    end if;
    update fg.grilles_tarifaires set nom = trim(p_nom), client_id = p_client, valable_du = p_du, valable_au = p_au,
           actif = p_actif, commentaire = nullif(trim(p_commentaire), '')
    where id = gid;
    delete from fg.grilles_tarifaires_tranches where grille_id = gid;  -- les prix partent avec (cascade)
  end if;

  for t in select value from jsonb_array_elements(p_tranches) loop
    insert into fg.grilles_tarifaires_tranches (grille_id, palettes_min, palettes_max, ordre)
    values (gid, (t->>'min')::int, (t->>'max')::int, i) returning id into tid;
    ids := ids || tid;
    i := i + 1;
  end loop;

  insert into fg.grilles_tarifaires_prix (grille_id, tranche_id, departement, prix)
  select gid, ids[(p->>'tranche')::int + 1], upper(trim(p->>'departement')), (p->>'prix')::numeric
  from jsonb_array_elements(coalesce(p_prix, '[]')) p
  where p->>'prix' is not null;
  return gid;
end $function$
;
-- ---------------------------------------------------------------------- reprise Winfret
-- Date : format ISO (2026-12-10) ou français (10/12/2026), sans dépendre du réglage de la base.
CREATE OR REPLACE FUNCTION fg.reprise_date(v text)
 RETURNS date
 LANGUAGE plpgsql
 IMMUTABLE
AS $function$
declare t text := left(btrim(coalesce(v, '')), 10);
begin
  if t = '' then return null; end if;
  if t ~ '^\d{4}-\d{2}-\d{2}$' then return to_date(t, 'YYYY-MM-DD'); end if;
  if t ~ '^\d{1,2}/\d{1,2}/\d{4}$' then return to_date(t, 'DD/MM/YYYY'); end if;
  return null;
exception when others then return null;
end $function$;

-- Pays : conversion paramétrée, puis code à deux lettres, puis nom du pays (« BELGIQUE »). Inconnu : null.
create function fg.reprise_pays(p text) returns text
language sql stable security definer set search_path = fg, pg_temp as $$
  select case when p is null or btrim(p) = '' then null else coalesce(
    (select code from fg.pays where code = fg.reprise_conv('PAYS', p)),
    (select code from fg.pays where upper(fg.normaliser(nom)) = upper(fg.normaliser(fg.reprise_conv('PAYS', p))) order by id limit 1)) end
$$;
revoke execute on function fg.reprise_pays(text) from public;

CREATE OR REPLACE FUNCTION fg.reprise_ponctuelle(j jsonb, p text)
 RETURNS jsonb
 LANGUAGE sql
 STABLE
AS $function$
  select case when fg.reprise_texte(j, p || '_nom') is null then null else jsonb_build_object(
    'Nom', fg.reprise_texte(j, p || '_nom'), 'Adresse1', fg.reprise_texte(j, p || '_adresse1'), 'Adresse2', fg.reprise_texte(j, p || '_adresse2'),
    'Adresse3', fg.reprise_texte(j, p || '_adresse3'), 'CodePostal', coalesce(fg.reprise_texte(j, p || '_cp'), ''),
    'Ville', coalesce(fg.reprise_texte(j, p || '_ville'), ''), 'PaysCode', coalesce(fg.reprise_pays(fg.reprise_texte(j, p || '_pays')), 'FR'),
    'Telephone', fg.reprise_texte(j, p || '_telephone'), 'Contact', null) end
$function$;

-- Nature d'une facture Winfret (facture ou avoir) : conversion paramétrable au lieu d'une liste écrite en dur.
alter table fg.reprise_conversions drop constraint reprise_conversions_domaine_check;
alter table fg.reprise_conversions add constraint reprise_conversions_domaine_check check (domaine in
  ('SENS', 'SERVICE', 'TERME', 'STATUT', 'AGENCE', 'EMBALLAGE', 'ARTICLE', 'MODE_REGLEMENT', 'PAYS', 'NATURE_GROUPAGE', 'NATURE_FACTURE'));
insert into fg.reprise_conversions (domaine, valeur_winfret, valeur_fg, commentaire)
select 'NATURE_FACTURE', v, 'AVOIR', 'Avoir dans Winfret' from unnest(array['A', 'AV', 'AVOIR']) v
 where not exists (select 1 from fg.reprise_conversions where domaine = 'NATURE_FACTURE' and upper(valeur_winfret) = v);

CREATE OR REPLACE FUNCTION fg.reprise_integrer(p_execution bigint, p_entite text)
 RETURNS jsonb
 LANGUAGE plpgsql
 SECURITY DEFINER
 SET search_path TO 'fg', 'pg_temp'
AS $function$
declare
  r record; j jsonb; n int; id_ bigint; existe bigint; crees int := 0; maj int := 0; ignores int := 0;
  v_code text; v_sens text; v_service text; v_conv record; v_bool boolean; v_num numeric; v_tiers bigint; v_txt text;
  v_exp bigint; v_des bigint; v_expp jsonb; v_desp jsonb; v_livre timestamptz; v_avoir boolean; signe int;
  v_client jsonb; vt fg.tiers%rowtype; v_soc bigint; v_ht numeric; v_tva numeric; v_ttc numeric; v_lignes numeric;
  non_affecte text := fg.parametre('reprise.code_non_affecte', 'NON_AFFECTE');
  jours_en_cours int := coalesce(fg.reprise_num(fg.parametre('reprise.jours_en_cours', '30'))::int, 30);
  annees int := coalesce(fg.reprise_num(fg.parametre('reprise.annees_inactivite', '3'))::int, 3);
begin
  perform fg.exiger('reprise.executer', 'Seul l''administrateur peut lancer la reprise Winfret.');
  insert into fg.reprise_transactions values (pg_current_xact_id()) on conflict do nothing;
  perform set_config('fg.reprise', 'on', true);

  -- ---------------------------------------------------------------- paramétrage simple
  if p_entite in ('emballages', 'articles', 'modes_reglement') then
    for r in select distinct on (cle) cle, donnees from fg.reprise_lignes where execution_id = p_execution and entite = p_entite order by cle, id loop
      j := r.donnees;
      v_code := fg.reprise_conv(case p_entite when 'emballages' then 'EMBALLAGE' when 'articles' then 'ARTICLE' else 'MODE_REGLEMENT' end,
                                coalesce(fg.reprise_texte(j, 'code'), r.cle));
      execute format('select id from fg.%I where code = $1', p_entite) into existe using v_code;
      if p_entite = 'emballages' then
        insert into fg.emballages as e (code, libelle) values (v_code, coalesce(fg.reprise_texte(j, 'libelle'), v_code))
        on conflict (code) do update set libelle = excluded.libelle where e.libelle is distinct from excluded.libelle
        returning id into id_;
      elsif p_entite = 'articles' then
        insert into fg.articles as a (code, libelle, taux_tva_id, compte_vente, compte_achat, prix_vente_defaut)
        values (v_code, coalesce(fg.reprise_texte(j, 'libelle'), v_code), fg.reprise_taux_tva(fg.reprise_num(j ->> 'taux_tva')),
                fg.reprise_texte(j, 'compte_vente'), fg.reprise_texte(j, 'compte_achat'), fg.reprise_num(j ->> 'prix'))
        on conflict (code) do update set libelle = excluded.libelle,
          taux_tva_id = coalesce(excluded.taux_tva_id, a.taux_tva_id), compte_vente = coalesce(excluded.compte_vente, a.compte_vente),
          compte_achat = coalesce(excluded.compte_achat, a.compte_achat), prix_vente_defaut = coalesce(excluded.prix_vente_defaut, a.prix_vente_defaut)
        returning id into id_;
      else
        insert into fg.modes_reglement as m (code, libelle) values (v_code, coalesce(fg.reprise_texte(j, 'libelle'), v_code))
        on conflict (code) do update set libelle = excluded.libelle where m.libelle is distinct from excluded.libelle
        returning id into id_;
      end if;
      if id_ is null then execute format('select id from fg.%I where code = $1', p_entite) into id_ using v_code; end if;
      perform fg.reprise_lier(p_execution, p_entite, r.cle, id_);
      if existe is null then crees := crees + 1; else maj := maj + 1; end if;
    end loop;

  -- ---------------------------------------------------------------- tiers
  elsif p_entite = 'tiers' then
    for r in select distinct on (cle) cle, donnees from fg.reprise_lignes where execution_id = p_execution and entite = 'tiers' order by cle, id loop
      j := r.donnees;
      if r.cle = non_affecte then ignores := ignores + 1; continue; end if;
      existe := fg.reprise_cible('tiers', r.cle);
      if existe is not null and (select fusionne_dans_id from fg.tiers where id = existe) is not null then
        ignores := ignores + 1; continue;   -- fusionné dans un autre : on ne le recrée pas
      end if;
      v_code := fg.reprise_code(coalesce(fg.reprise_texte(j, 'code'), r.cle));
      if existe is null then
        existe := (select id from fg.tiers where code = v_code);
        if existe is not null and exists (select 1 from fg.reprise_correspondances where entite = 'tiers' and cible_id = existe) then
          -- deux codes Winfret donnent le même code FG : on suffixe
          n := 2;
          while exists (select 1 from fg.tiers where code = left(v_code, 16) || '_' || n) loop n := n + 1; end loop;
          v_code := left(v_code, 16) || '_' || n;
          existe := null;
        end if;
      end if;
      v_txt := coalesce(fg.reprise_pays(fg.reprise_texte(j, 'pays')), case when fg.reprise_texte(j, 'pays') is null then 'FR' end);
      if v_txt is null then
        perform fg.reprise_noter(p_execution, 'tiers', r.cle, 'ALERTE', format('Pays inconnu « %s » : France mise à la place.', fg.reprise_texte(j, 'pays')));
        v_txt := 'FR';
      end if;
      if existe is null then
        insert into fg.tiers (code, raison_sociale, code_postal, ville, pays_code) values (v_code, '?', '', '', v_txt) returning id into existe;
        crees := crees + 1;
      else
        maj := maj + 1;
      end if;
      update fg.tiers set
        raison_sociale = coalesce(fg.reprise_texte(j, 'raison_sociale'), v_code),
        adresse1 = fg.reprise_texte(j, 'adresse1'), adresse2 = fg.reprise_texte(j, 'adresse2'), adresse3 = fg.reprise_texte(j, 'adresse3'),
        code_postal = coalesce(fg.reprise_texte(j, 'code_postal'), ''), ville = coalesce(fg.reprise_texte(j, 'ville'), ''), pays_code = v_txt,
        fact_raison_sociale = fg.reprise_texte(j, 'fact_raison_sociale'), fact_adresse1 = fg.reprise_texte(j, 'fact_adresse1'),
        fact_adresse2 = fg.reprise_texte(j, 'fact_adresse2'), fact_code_postal = fg.reprise_texte(j, 'fact_code_postal'),
        fact_ville = fg.reprise_texte(j, 'fact_ville'),
        telephone = fg.reprise_texte(j, 'telephone'), portable = fg.reprise_texte(j, 'portable'), fax = fg.reprise_texte(j, 'fax'),
        email = fg.reprise_texte(j, 'email'), email_facturation = fg.reprise_texte(j, 'email_facturation'), site_web = fg.reprise_texte(j, 'site_web'),
        siren = fg.reprise_texte(j, 'siren'), tva_intra = fg.reprise_texte(j, 'tva_intra'), ape = fg.reprise_texte(j, 'ape'),
        contact = fg.reprise_texte(j, 'contact'), horaires = fg.reprise_texte(j, 'horaires'),
        memo_interne = fg.reprise_texte(j, 'memo_interne'), info_documents = fg.reprise_texte(j, 'info_documents'),
        est_donneur_ordre = fg.reprise_bool(j ->> 'est_donneur_ordre'), est_sous_traitant = fg.reprise_bool(j ->> 'est_sous_traitant'),
        est_chauffeur = fg.reprise_bool(j ->> 'est_chauffeur'), est_correspondant = fg.reprise_bool(j ->> 'est_correspondant'),
        ref_facture_obligatoire = fg.reprise_bool(j ->> 'ref_facture_obligatoire'),
        delai_paiement_jours = least(greatest(coalesce(fg.reprise_num(j ->> 'delai_paiement_jours')::int, delai_paiement_jours), 0), 120),
        fin_de_mois = fg.reprise_bool(j ->> 'fin_de_mois', fin_de_mois),
        mode_reglement_id = coalesce((select id from fg.modes_reglement where code = fg.reprise_conv('MODE_REGLEMENT', fg.reprise_texte(j, 'mode_reglement'))), mode_reglement_id),
        compte_general_client = fg.reprise_texte(j, 'compte_general_client'), compte_auxiliaire_client = fg.reprise_texte(j, 'compte_auxiliaire_client'),
        compte_general_fournisseur = fg.reprise_texte(j, 'compte_general_fournisseur'),
        compte_auxiliaire_fournisseur = fg.reprise_texte(j, 'compte_auxiliaire_fournisseur'),
        latitude = fg.reprise_num(j ->> 'latitude'), longitude = fg.reprise_num(j ->> 'longitude'),
        actif = fg.reprise_bool(j ->> 'actif', true)
      where id = existe;
      perform fg.reprise_lier(p_execution, 'tiers', r.cle, existe);
    end loop;

  -- ---------------------------------------------------------------- dossiers
  elsif p_entite = 'dossiers' then
    for r in select distinct on (cle) cle, donnees from fg.reprise_lignes where execution_id = p_execution and entite = 'dossiers' order by cle, id loop
      j := r.donnees;
      existe := fg.reprise_cible('dossiers', r.cle);
      if existe is null and exists (select 1 from fg.dossiers where numero = coalesce(fg.reprise_texte(j, 'numero'), r.cle)) then
        perform fg.reprise_noter(p_execution, 'dossiers', r.cle, 'ERREUR',
          format('Le numéro de dossier %s existe déjà dans FG Transports (dossier saisi dans FG) : dossier non repris.', coalesce(fg.reprise_texte(j, 'numero'), r.cle)));
        ignores := ignores + 1; continue;
      end if;
      if existe is not null and exists (select 1 from fg.dossiers where id = existe and (verrouille or facture_id is not null)) then
        ignores := ignores + 1; continue;   -- dossier facturé : il ne bouge plus
      end if;
      -- sens et service, avec les conversions (LILLEINTRA → LILLE_LIV en REGIONAL, STOCK → PRESTA)
      select * into v_conv from fg.reprise_conversions where domaine = 'SENS' and upper(btrim(valeur_winfret)) = upper(fg.reprise_texte(j, 'sens'));
      v_sens := coalesce(v_conv.valeur_fg, upper(fg.reprise_texte(j, 'sens')));
      v_service := coalesce(v_conv.service_fg, fg.reprise_conv('SERVICE', fg.reprise_texte(j, 'service')));
      -- facturable : PAY = oui, FOC = non
      v_txt := fg.reprise_conv('TERME', fg.reprise_texte(j, 'terme'));
      v_bool := case when v_txt is null then coalesce(fg.reprise_bool(j ->> 'facturable', true), true) else fg.reprise_bool(v_txt, true) end;
      -- expéditeur / destinataire : NON_AFFECTE → adresse ponctuelle
      v_exp := case when upper(fg.reprise_texte(j, 'expediteur_code')) = non_affecte then null else fg.reprise_tiers(fg.reprise_texte(j, 'expediteur_code')) end;
      v_des := case when upper(fg.reprise_texte(j, 'destinataire_code')) = non_affecte then null else fg.reprise_tiers(fg.reprise_texte(j, 'destinataire_code')) end;
      v_expp := case when v_exp is null then fg.reprise_ponctuelle(j, 'exp') end;
      v_desp := case when v_des is null then fg.reprise_ponctuelle(j, 'des') end;
      if (v_expp is not null and fg.reprise_texte(j, 'exp_pays') is not null and fg.reprise_pays(fg.reprise_texte(j, 'exp_pays')) is null)
         or (v_desp is not null and fg.reprise_texte(j, 'des_pays') is not null and fg.reprise_pays(fg.reprise_texte(j, 'des_pays')) is null) then
        perform fg.reprise_noter(p_execution, 'dossiers', r.cle, 'ALERTE',
          format('Pays inconnu « %s » : France mise à la place (ajoutez une conversion PAYS).', coalesce(fg.reprise_texte(j, 'exp_pays'), fg.reprise_texte(j, 'des_pays'))));
      end if;
      v_tiers := case when upper(fg.reprise_texte(j, 'donneur_code')) = non_affecte then null else fg.reprise_tiers(fg.reprise_texte(j, 'donneur_code')) end;
      if v_tiers is null then
        perform fg.reprise_noter(p_execution, 'dossiers', r.cle, 'ALERTE', format('Donneur d''ordre « %s » introuvable.', fg.reprise_texte(j, 'donneur_code')));
      end if;
      v_livre := coalesce(fg.reprise_date(j ->> 'livre_le')::timestamptz,
                          case when fg.reprise_bool(j ->> 'livre') then coalesce(fg.reprise_date(j ->> 'date_livraison'), fg.reprise_date(j ->> 'date_enlevement'))::timestamptz end);
      if existe is null then
        insert into fg.dossiers (numero) values (coalesce(fg.reprise_texte(j, 'numero'), r.cle)) returning id into existe;
        crees := crees + 1;
      else
        maj := maj + 1;
      end if;
      update fg.dossiers set
        agence_id = (select id from fg.agences where code = fg.reprise_conv('AGENCE', fg.reprise_texte(j, 'agence'))),
        sens_id = fg.reprise_parametre(p_execution, 'sens', v_sens),
        service_id = fg.reprise_parametre(p_execution, 'services', v_service),
        facturable = v_bool,
        donneur_ordre_id = v_tiers, expediteur_id = v_exp, expediteur_ponctuel = v_expp, destinataire_id = v_des, destinataire_ponctuel = v_desp,
        quantite = coalesce(fg.reprise_num(j ->> 'quantite'), 0), poids_kg = fg.reprise_num(j ->> 'poids_kg'),
        poids_taxable_kg = fg.reprise_num(j ->> 'poids_taxable_kg'), ml = coalesce(fg.reprise_num(j ->> 'ml'), 0),
        ml_force = fg.reprise_num(j ->> 'ml') is not null, volume_m3 = fg.reprise_num(j ->> 'volume_m3'),
        hayon = fg.reprise_bool(j ->> 'hayon'), palettes_consignees = fg.reprise_bool(j ->> 'palettes_consignees'),
        palettes_nombre = fg.reprise_num(j ->> 'palettes_nombre')::int,
        adr = fg.reprise_bool(j ->> 'adr'), adr_onu = fg.reprise_texte(j, 'adr_onu'), adr_classe = fg.reprise_texte(j, 'adr_classe'),
        date_enlevement = fg.reprise_date(j ->> 'date_enlevement'), imperatif_enlevement = fg.reprise_texte(j, 'imperatif_enlevement'),
        ref_enlevement = fg.reprise_texte(j, 'ref_enlevement'),
        date_livraison = fg.reprise_date(j ->> 'date_livraison'), imperatif_livraison = fg.reprise_texte(j, 'imperatif_livraison'),
        ref_livraison = fg.reprise_texte(j, 'ref_livraison'), immatriculation = fg.reprise_texte(j, 'immatriculation'),
        enl_on_truck = fg.reprise_bool(j ->> 'enl_on_truck'), liv_on_truck = fg.reprise_bool(j ->> 'liv_on_truck'),
        enlevement_par_id = fg.reprise_tiers(fg.reprise_texte(j, 'enlevement_par_code')),
        livraison_par_id = fg.reprise_tiers(fg.reprise_texte(j, 'livraison_par_code')),
        transbordement = fg.reprise_bool(j ->> 'transbordement'),
        commentaires = fg.reprise_texte(j, 'commentaires'), km = nullif(fg.reprise_num(j ->> 'km'), 0),
        nature_marchandise = fg.reprise_texte(j, 'nature_marchandise'), valeur_marchandise = fg.reprise_num(j ->> 'valeur_marchandise'),
        contre_remboursement = fg.reprise_num(j ->> 'contre_remboursement'),
        statut_id = coalesce((select id from fg.statuts where code = fg.reprise_conv('STATUT', fg.reprise_texte(j, 'statut'))),
                             case when v_livre is not null then (select id from fg.statuts where marque_livre and actif order by ordre limit 1) end, statut_id),
        livre_le = v_livre,
        cree_le = coalesce(fg.reprise_date(j ->> 'date_creation')::timestamptz, cree_le)
      where id = existe;
      -- Seuls les dossiers en cours vont dans les plannings ; l'historique n'y apparaît pas.
      if v_livre is null and coalesce(fg.reprise_date(j ->> 'date_enlevement'), current_date) >= current_date - jours_en_cours then
        perform fg.generer_etapes(existe);
      end if;
      perform fg.reprise_lier(p_execution, 'dossiers', r.cle, existe);
    end loop;

  elsif p_entite = 'dossiers_marchandises' then
    delete from fg.dossiers_marchandises m using fg.reprise_correspondances c, fg.dossiers dd
     where c.entite = 'dossiers' and c.cible_id = m.dossier_id and dd.id = m.dossier_id and not dd.verrouille and dd.facture_id is null
       and c.cle in (select l.donnees ->> 'dossier_cle' from fg.reprise_lignes l where l.execution_id = p_execution and l.entite = p_entite);
    for r in select l.cle, l.donnees, fg.reprise_cible('dossiers', l.donnees ->> 'dossier_cle') as dossier, row_number() over (partition by l.donnees ->> 'dossier_cle' order by l.id) as n
               from fg.reprise_lignes l where l.execution_id = p_execution and l.entite = p_entite loop
      j := r.donnees;
      if r.dossier is null or exists (select 1 from fg.dossiers where id = r.dossier and (verrouille or facture_id is not null)) then
        ignores := ignores + 1; continue;
      end if;
      insert into fg.dossiers_marchandises (dossier_id, ordre, quantite, emballage_id, description)
      values (r.dossier, coalesce(fg.reprise_num(j ->> 'ordre')::int, r.n::int), coalesce(fg.reprise_num(j ->> 'quantite'), 0),
              fg.reprise_parametre(p_execution, 'emballages', fg.reprise_conv('EMBALLAGE', fg.reprise_texte(j, 'emballage'))),
              fg.reprise_texte(j, 'description'));
      crees := crees + 1;
    end loop;

  elsif p_entite = 'dossiers_prefacturation' then
    delete from fg.dossiers_prefacturation p using fg.reprise_correspondances c, fg.dossiers dd
     where c.entite = 'dossiers' and c.cible_id = p.dossier_id and dd.id = p.dossier_id and not dd.verrouille and dd.facture_id is null
       and c.cle in (select l.donnees ->> 'dossier_cle' from fg.reprise_lignes l where l.execution_id = p_execution and l.entite = p_entite);
    for r in select l.cle, l.donnees, fg.reprise_cible('dossiers', l.donnees ->> 'dossier_cle') as dossier, row_number() over (partition by l.donnees ->> 'dossier_cle' order by l.id) as n
               from fg.reprise_lignes l where l.execution_id = p_execution and l.entite = p_entite loop
      j := r.donnees;
      if r.dossier is null or exists (select 1 from fg.dossiers where id = r.dossier and (verrouille or facture_id is not null)) then
        ignores := ignores + 1; continue;
      end if;
      v_code := fg.reprise_conv('ARTICLE', fg.reprise_texte(j, 'article'));
      if v_code is null then
        perform fg.reprise_noter(p_execution, p_entite, r.cle, 'ALERTE', 'Ligne de taxation sans article : ignorée.');
        ignores := ignores + 1; continue;
      end if;
      if fg.reprise_num(j ->> 'prix_vente') <> round(fg.reprise_num(j ->> 'prix_vente'), 2)
         or fg.reprise_num(j ->> 'prix_achat') <> round(fg.reprise_num(j ->> 'prix_achat'), 2) then
        perform fg.reprise_noter(p_execution, p_entite, r.cle, 'ALERTE',
          format('Prix %s / %s arrondi au centime.', j ->> 'prix_vente', coalesce(j ->> 'prix_achat', '-')));
      end if;
      insert into fg.dossiers_prefacturation (dossier_id, ordre, article_id, libelle, quantite, prix_vente, taux_tva_id, prix_achat, sous_traitant_id)
      values (r.dossier, coalesce(fg.reprise_num(j ->> 'ordre')::int, r.n::int), fg.reprise_parametre(p_execution, 'articles', v_code),
              fg.reprise_texte(j, 'libelle'), coalesce(fg.reprise_num(j ->> 'quantite'), 1), fg.reprise_num(j ->> 'prix_vente'),
              fg.reprise_taux_tva(fg.reprise_num(j ->> 'taux_tva')), fg.reprise_num(j ->> 'prix_achat'),
              fg.reprise_tiers(fg.reprise_texte(j, 'sous_traitant_code')));
      crees := crees + 1;
    end loop;

  -- ---------------------------------------------------------------- groupages
  elsif p_entite = 'groupages' then
    for r in select distinct on (cle) cle, donnees from fg.reprise_lignes where execution_id = p_execution and entite = 'groupages' order by cle, id loop
      j := r.donnees;
      existe := fg.reprise_cible('groupages', r.cle);
      if existe is null and exists (select 1 from fg.groupages where numero = coalesce(fg.reprise_texte(j, 'numero'), r.cle)) then
        perform fg.reprise_noter(p_execution, 'groupages', r.cle, 'ERREUR',
          format('Le numéro de groupage %s existe déjà dans FG Transports : groupage non repris.', coalesce(fg.reprise_texte(j, 'numero'), r.cle)));
        ignores := ignores + 1; continue;
      end if;
      v_txt := coalesce(fg.reprise_conv('NATURE_GROUPAGE', fg.reprise_texte(j, 'nature')), 'RAMASSE');
      if v_txt not in ('RAMASSE', 'TRACTION', 'LIVRAISON', 'DISTRIBUTION') then
        perform fg.reprise_noter(p_execution, 'groupages', r.cle, 'ALERTE', format('Nature « %s » inconnue : RAMASSE mise à la place (ajoutez une conversion).', v_txt));
        v_txt := 'RAMASSE';
      end if;
      if existe is null then
        insert into fg.groupages (numero, nature) values (coalesce(fg.reprise_texte(j, 'numero'), r.cle), v_txt) returning id into existe;
        crees := crees + 1;
      else
        maj := maj + 1;
      end if;
      update fg.groupages set nature = v_txt,
        agence_id = (select id from fg.agences where code = fg.reprise_conv('AGENCE', fg.reprise_texte(j, 'agence'))),
        sens_id = (select id from fg.sens where code = fg.reprise_conv('SENS', fg.reprise_texte(j, 'sens'))),
        chauffeur_id = fg.reprise_tiers(fg.reprise_texte(j, 'chauffeur_code')),
        correspondant_id = fg.reprise_tiers(fg.reprise_texte(j, 'correspondant_code')),
        date_depart = fg.reprise_date(j ->> 'date_depart'), date_arrivee = fg.reprise_date(j ->> 'date_arrivee'),
        km = nullif(fg.reprise_num(j ->> 'km'), 0), reference = fg.reprise_texte(j, 'reference'),
        commentaires = fg.reprise_texte(j, 'commentaires'), cloture = fg.reprise_bool(j ->> 'cloture', true)
      where id = existe;
      perform fg.reprise_lier(p_execution, 'groupages', r.cle, existe);
    end loop;

  elsif p_entite = 'groupages_dossiers' then
    for r in select l.cle, l.donnees, fg.reprise_cible('groupages', l.donnees ->> 'groupage_cle') as groupage,
                    fg.reprise_cible('dossiers', l.donnees ->> 'dossier_cle') as dossier
               from fg.reprise_lignes l where l.execution_id = p_execution and l.entite = p_entite loop
      if r.groupage is null or r.dossier is null then ignores := ignores + 1; continue; end if;
      v_txt := coalesce(fg.reprise_conv('NATURE_GROUPAGE', fg.reprise_texte(r.donnees, 'nature')), (select nature from fg.groupages where id = r.groupage));
      v_txt := case v_txt when 'DISTRIBUTION' then 'LIVRAISON' else v_txt end;
      if v_txt not in ('RAMASSE', 'TRACTION', 'LIVRAISON') then v_txt := 'RAMASSE'; end if;
      select id into id_ from fg.etapes where dossier_id = r.dossier and nature = v_txt order by (groupage_id = r.groupage) desc nulls last, id limit 1;
      if id_ is null then
        insert into fg.etapes (dossier_id, ordre, nature, groupage_id)
        values (r.dossier, coalesce((select max(ordre) + 1 from fg.etapes where dossier_id = r.dossier), 1), v_txt, r.groupage);
        crees := crees + 1;
      else
        update fg.etapes set groupage_id = r.groupage where id = id_ and groupage_id is distinct from r.groupage;
        maj := maj + 1;
      end if;
    end loop;

  -- ---------------------------------------------------------------- factures (jamais modifiées une fois reprises)
  elsif p_entite = 'factures' then
    select id into v_soc from fg.societes order by par_defaut desc, id limit 1;
    -- Les avoirs viennent après les factures, pour retrouver leur facture d'origine.
    for r in select x.cle, x.donnees from (select distinct on (cle) cle, donnees from fg.reprise_lignes
                                           where execution_id = p_execution and entite = 'factures' order by cle, id) x
              order by fg.reprise_texte(x.donnees, 'facture_origine') is not null, x.cle loop
      j := r.donnees;
      if fg.reprise_cible('factures', r.cle) is not null then ignores := ignores + 1; continue; end if;
      v_txt := coalesce(fg.reprise_texte(j, 'numero'), r.cle);
      if exists (select 1 from fg.factures where numero = v_txt) then
        perform fg.reprise_noter(p_execution, 'factures', r.cle, 'ERREUR',
          format('Le numéro de facture %s existe déjà dans FG Transports (facture créée à la main ou donnée d''exemple) : facture non reprise.', v_txt));
        ignores := ignores + 1; continue;
      end if;
      if fg.reprise_date(j ->> 'date_facture') is null or fg.reprise_date(j ->> 'date_facture') > current_date then
        perform fg.reprise_noter(p_execution, 'factures', r.cle, 'ERREUR',
          format('Facture %s : date « %s » absente, illisible ou dans le futur : facture non reprise.', v_txt, coalesce(j ->> 'date_facture', '')));
        ignores := ignores + 1; continue;
      end if;
      v_tiers := fg.reprise_tiers(fg.reprise_texte(j, 'client_code'));
      if v_tiers is null then
        perform fg.reprise_noter(p_execution, 'factures', r.cle, 'ERREUR', format('Client « %s » introuvable : facture non reprise.', fg.reprise_texte(j, 'client_code')));
        ignores := ignores + 1; continue;
      end if;
      select * into vt from fg.tiers where id = v_tiers;
      v_ht := coalesce(fg.reprise_num(j ->> 'total_ht'), 0);
      v_tva := coalesce(fg.reprise_num(j ->> 'total_tva'), 0);
      v_ttc := coalesce(fg.reprise_num(j ->> 'total_ttc'), v_ht + v_tva);
      v_avoir := fg.reprise_bool(j ->> 'avoir') or coalesce(fg.reprise_conv('NATURE_FACTURE', fg.reprise_texte(j, 'nature')), '') = 'AVOIR' or v_ttc < 0;
      -- Un avoir a des montants négatifs dans FG Transports.
      signe := case when v_avoir and v_ttc > 0 then -1 else 1 end;
      v_client := jsonb_build_object('code', vt.code,
            'nom', coalesce(fg.reprise_texte(j, 'client_nom'), vt.fact_raison_sociale, vt.raison_sociale),
            'adresse1', coalesce(fg.reprise_texte(j, 'client_adresse1'), vt.fact_adresse1, vt.adresse1),
            'adresse2', coalesce(fg.reprise_texte(j, 'client_adresse2'), vt.fact_adresse2, vt.adresse2),
            'adresse3', coalesce(vt.fact_adresse3, vt.adresse3),
            'code_postal', coalesce(fg.reprise_texte(j, 'client_cp'), vt.fact_code_postal, vt.code_postal),
            'ville', coalesce(fg.reprise_texte(j, 'client_ville'), vt.fact_ville, vt.ville),
            'pays', coalesce(vt.fact_pays_code, vt.pays_code), 'siren', vt.siren, 'tva', vt.tva_intra,
            'email', coalesce(vt.email_facturation, vt.email), 'reference_libelle', vt.ref_facture_libelle,
            'compte', coalesce(vt.compte_auxiliaire_client, '411' || vt.code), 'compte_general', vt.compte_general_client,
            'delai', vt.delai_paiement_jours, 'reprise_winfret', true);
      insert into fg.factures (numero, nature, societe_id, tiers_id, client, date_facture, date_echeance, regime_tva, mention_tva,
                               total_ht, total_tva, total_ttc, facture_origine_id, motif, envoyee_le, exportee_le)
      values (v_txt, case when v_avoir then 'AVOIR' else 'FACTURE' end, v_soc, v_tiers, v_client,
              coalesce(fg.reprise_date(j ->> 'date_facture'), current_date),
              coalesce(fg.reprise_date(j ->> 'date_echeance'), fg.reprise_date(j ->> 'date_facture'), current_date),
              fg.regime_tva_tiers(v_tiers), fg.reprise_texte(j, 'mention_tva'),
              signe * v_ht, signe * v_tva, signe * v_ttc,
              (select id from fg.factures where numero = fg.reprise_texte(j, 'facture_origine') and tiers_id = v_tiers), fg.reprise_texte(j, 'motif'),
              -- Déjà envoyées et déjà passées en comptabilité par Winfret : on ne les renvoie pas et on ne les réexporte pas.
              coalesce(fg.reprise_date(j ->> 'date_facture'), current_date)::timestamptz,
              coalesce(fg.reprise_date(j ->> 'date_facture'), current_date)::timestamptz)
      returning id into id_;
      insert into fg.factures_lignes (facture_id, ordre, dossier_id, dossier_numero, detail, article_code, libelle, quantite, prix_unitaire, montant_ht, taux_tva, compte_vente)
      select id_, row_number() over (order by coalesce(fg.reprise_num(l.donnees ->> 'ordre'), 0), l.id),
             fg.reprise_cible('dossiers', l.donnees ->> 'dossier_cle'), fg.reprise_texte(l.donnees, 'dossier_numero'),
             fg.reprise_texte(l.donnees, 'detail'), fg.reprise_conv('ARTICLE', fg.reprise_texte(l.donnees, 'article')),
             coalesce(fg.reprise_texte(l.donnees, 'libelle'), fg.reprise_texte(l.donnees, 'article'), '-'),
             coalesce(fg.reprise_num(l.donnees ->> 'quantite'), 1),
             coalesce(fg.reprise_num(l.donnees ->> 'prix_unitaire'), fg.reprise_num(l.donnees ->> 'montant_ht'), 0),
             signe * coalesce(fg.reprise_num(l.donnees ->> 'montant_ht'), 0),
             coalesce(fg.reprise_num(l.donnees ->> 'taux_tva'), 0), fg.reprise_texte(l.donnees, 'compte_vente')
        from fg.reprise_lignes l
       where l.execution_id = p_execution and l.entite = 'factures_lignes' and l.donnees ->> 'facture_cle' = r.cle;
      select coalesce(sum(montant_ht), 0) into v_lignes from fg.factures_lignes where facture_id = id_;
      if v_lignes <> signe * v_ht and exists (select 1 from fg.factures_lignes where facture_id = id_) then
        perform fg.reprise_noter(p_execution, 'factures', r.cle, 'ALERTE',
          format('Facture %s : total HT %s mais lignes à %s. Le total de Winfret est conservé.', v_txt, signe * v_ht, v_lignes));
      end if;
      update fg.dossiers d set facture_id = id_, facture_le = coalesce(fg.reprise_date(j ->> 'date_facture'), current_date)::timestamptz, verrouille = true,
             statut_id = coalesce((select id from fg.statuts where code = 'FACTURE' and actif), d.statut_id)
       where d.id in (select dossier_id from fg.factures_lignes where facture_id = id_ and dossier_id is not null)
         and d.facture_id is null and not v_avoir;
      perform fg.reprise_lier(p_execution, 'factures', r.cle, id_);
      crees := crees + 1;
    end loop;

  -- ---------------------------------------------------------------- règlements
  elsif p_entite = 'reglements' then
    for r in select distinct on (cle) cle, donnees from fg.reprise_lignes where execution_id = p_execution and entite = 'reglements' order by cle, id loop
      j := r.donnees;
      v_tiers := fg.reprise_tiers(fg.reprise_texte(j, 'client_code'));
      v_num := fg.reprise_num(j ->> 'montant');
      if v_tiers is null or coalesce(v_num, 0) <= 0 then
        perform fg.reprise_noter(p_execution, 'reglements', r.cle, 'ERREUR',
          format('Règlement non repris : client « %s » introuvable ou montant %s.', fg.reprise_texte(j, 'client_code'), coalesce(v_num::text, 'vide')));
        ignores := ignores + 1; continue;
      end if;
      existe := fg.reprise_cible('reglements', r.cle);
      if existe is not null and not exists (select 1 from fg.reglements where id = existe) then existe := null; end if;
      if existe is null then
        insert into fg.reglements (tiers_id, date_reglement, montant) values (v_tiers, coalesce(fg.reprise_date(j ->> 'date_reglement'), current_date), v_num)
        returning id into existe;
        crees := crees + 1;
      else
        maj := maj + 1;
      end if;
      update fg.reglements set tiers_id = v_tiers, date_reglement = coalesce(fg.reprise_date(j ->> 'date_reglement'), date_reglement), montant = v_num,
             mode_reglement_id = (select id from fg.modes_reglement where code = fg.reprise_conv('MODE_REGLEMENT', fg.reprise_texte(j, 'mode'))),
             reference = fg.reprise_texte(j, 'reference'), commentaire = coalesce(fg.reprise_texte(j, 'commentaire'), 'Reprise Winfret')
       where id = existe;
      delete from fg.reglements_affectations where reglement_id = existe;
      insert into fg.reglements_affectations (reglement_id, facture_id, montant)
      select existe, f.id, fg.reprise_num(l.donnees ->> 'montant')
        from fg.reprise_lignes l
        join fg.factures f on f.numero = fg.reprise_texte(l.donnees, 'facture_numero') and f.tiers_id = v_tiers
       where l.execution_id = p_execution and l.entite = 'reglements_affectations' and l.donnees ->> 'reglement_cle' = r.cle
         and coalesce(fg.reprise_num(l.donnees ->> 'montant'), 0) <> 0;
      select string_agg(coalesce(fg.reprise_texte(l.donnees, 'facture_numero'), '?'), ', ') into v_txt
        from fg.reprise_lignes l
       where l.execution_id = p_execution and l.entite = 'reglements_affectations' and l.donnees ->> 'reglement_cle' = r.cle
         and coalesce(fg.reprise_num(l.donnees ->> 'montant'), 0) <> 0
         and not exists (select 1 from fg.factures f where f.numero = fg.reprise_texte(l.donnees, 'facture_numero') and f.tiers_id = v_tiers);
      if v_txt is not null then
        perform fg.reprise_noter(p_execution, 'reglements', r.cle, 'ALERTE',
          format('Règlement repris sans pointage sur : %s (facture introuvable chez ce client).', v_txt));
      end if;
      perform fg.reprise_lier(p_execution, 'reglements', r.cle, existe);
    end loop;

  -- ---------------------------------------------------------------- soldes de palettes Europe (une régularisation par client)
  elsif p_entite = 'palettes_soldes' then
    for r in select distinct on (cle) cle, donnees from fg.reprise_lignes where execution_id = p_execution and entite = 'palettes_soldes' order by cle, id loop
      j := r.donnees;
      v_tiers := fg.reprise_tiers(coalesce(fg.reprise_texte(j, 'client_code'), r.cle));
      v_num := coalesce(fg.reprise_num(j ->> 'solde'), 0);
      if v_tiers is null then
        perform fg.reprise_noter(p_execution, 'palettes_soldes', r.cle, 'ERREUR', 'Client introuvable : solde de palettes non repris.');
        ignores := ignores + 1; continue;
      end if;
      existe := fg.reprise_cible('palettes_soldes', r.cle);
      if existe is not null and not exists (select 1 from fg.palettes_mouvements where id = existe) then existe := null; end if;
      if existe is null then
        insert into fg.palettes_mouvements (tiers_id, date_mouvement, chargees, rendues, commentaire)
        values (v_tiers, coalesce(fg.reprise_date(j ->> 'date'), current_date), greatest(v_num, 0)::int, greatest(-v_num, 0)::int, 'Solde repris de Winfret')
        returning id into existe;
        crees := crees + 1;
      else
        update fg.palettes_mouvements set tiers_id = v_tiers, date_mouvement = coalesce(fg.reprise_date(j ->> 'date'), date_mouvement),
               chargees = greatest(v_num, 0)::int, rendues = greatest(-v_num, 0)::int
         where id = existe;
        maj := maj + 1;
      end if;
      perform fg.reprise_lier(p_execution, 'palettes_soldes', r.cle, existe);
    end loop;

  -- ---------------------------------------------------------------- fin : tiers sans activité, numérotation
  elsif p_entite = 'fin' then
    -- Tiers repris sans dossier depuis N ans (et créés il y a plus de N ans) : désactivés, retrouvables.
    with repris as (
      select c.cible_id as id, max(fg.reprise_date(l.donnees ->> 'date_creation')) as cree
        from fg.reprise_correspondances c
        left join fg.reprise_lignes l on l.execution_id = p_execution and l.entite = 'tiers' and l.cle = c.cle
       where c.entite = 'tiers' group by c.cible_id)
    update fg.tiers t set actif = false
      from repris
     where t.id = repris.id and t.actif and t.fusionne_dans_id is null and not t.est_agence
       and coalesce(repris.cree, '1900-01-01') < current_date - make_interval(years => annees)
       and not exists (select 1 from fg.dossiers d
                        where coalesce(d.date_enlevement, d.cree_le::date) >= current_date - make_interval(years => annees)
                          and t.id in (d.donneur_ordre_id, d.expediteur_id, d.destinataire_id, d.enlevement_par_id, d.livraison_par_id))
       and not exists (select 1 from fg.dossiers_prefacturation p join fg.dossiers d on d.id = p.dossier_id
                        where p.sous_traitant_id = t.id and coalesce(d.date_enlevement, d.cree_le::date) >= current_date - make_interval(years => annees))
       and not exists (select 1 from fg.factures f where f.tiers_id = t.id and f.date_facture >= current_date - make_interval(years => annees));
    get diagnostics maj = row_count;
    -- La numérotation continue après les derniers numéros de Winfret (jamais en arrière ; pas pour la démonstration).
    update fg.numerotations n set prochain = x.suivant
      from (select 'DOSSIER' as code, max(numero::bigint) + 1 as suivant from fg.dossiers
             where numero ~ '^[0-9]{1,18}$' and id in (select cible_id from fg.reprise_correspondances where entite = 'dossiers')
            union all
            select 'GROUPAGE', max(numero::bigint) + 1 from fg.groupages
             where numero ~ '^[0-9]{1,18}$' and id in (select cible_id from fg.reprise_correspondances where entite = 'groupages')
            union all
            select 'FACTURE', max(numero::bigint) + 1 from fg.factures
             where numero ~ '^[0-9]{1,18}$' and id in (select cible_id from fg.reprise_correspondances where entite = 'factures')) x
     where n.code = x.code and x.suivant is not null and n.prochain < x.suivant
       and (select source from fg.reprise_executions where id = p_execution) = 'Winfret';
    get diagnostics crees = row_count;
  else
    raise exception using errcode = 'FG017', message = format('Sorte de données inconnue pour la reprise : %s', p_entite);
  end if;

  update fg.reprise_executions set resultats = resultats || jsonb_build_object(p_entite, jsonb_build_object('crees', crees, 'maj', maj, 'ignores', ignores))
   where id = p_execution;
  perform fg.ecrire_journal('reprise_executions', p_execution, 'INTEGRATION',
    format('Reprise %s : %s créé(s), %s mis à jour, %s ignoré(s)', p_entite, crees, maj, ignores), null);
  delete from fg.reprise_transactions where xid = pg_current_xact_id();
  perform set_config('fg.reprise', 'off', true);
  return jsonb_build_object('crees', crees, 'maj', maj, 'ignores', ignores);
end $function$
;
