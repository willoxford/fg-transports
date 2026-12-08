-- =====================================================================================================
-- FG Transports — Lot 8 — Reprise des données Winfret (§19)
-- Le logiciel lit Winfret en lecture seule et range ce qu'il lit dans des tables de travail (reprise_lignes).
-- La base intègre ensuite chaque sorte de données. L'intégration est rejouable : une table de correspondance
-- relie chaque fiche Winfret à sa fiche FG Transports, et une deuxième reprise met à jour au lieu de doubler.
-- Les factures émises ne sont jamais modifiées : une facture déjà reprise est laissée telle quelle.
-- =====================================================================================================

-- ---------------------------------------------------------------------- tables de travail
create table fg.reprise_executions (
  id bigint generated always as identity primary key,
  debut timestamptz not null default now(),
  fin timestamptz,
  statut text not null default 'EN_COURS' check (statut in ('EN_COURS', 'TERMINEE', 'ECHEC')),
  source text,                         -- « Winfret » ou « Démonstration » (jamais d'adresse ni d'identifiant)
  message text,
  resultats jsonb not null default '{}',
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz
);

-- Une ligne lue dans Winfret, avec ses champs sous les noms de FG Transports.
create table fg.reprise_lignes (
  id bigint generated always as identity primary key,
  execution_id bigint not null references fg.reprise_executions on delete cascade,
  entite text not null,
  cle text not null,
  donnees jsonb not null
);
create index on fg.reprise_lignes (execution_id, entite, cle);

-- Fiche Winfret → fiche FG Transports.
create table fg.reprise_correspondances (
  entite text not null,
  cle text not null,
  cible_id bigint not null,
  execution_id bigint,
  primary key (entite, cle)
);
create index on fg.reprise_correspondances (entite, cible_id);

create table fg.reprise_anomalies (
  id bigint generated always as identity primary key,
  execution_id bigint not null references fg.reprise_executions on delete cascade,
  entite text not null,
  cle text,
  gravite text not null default 'ALERTE' check (gravite in ('INFO', 'ALERTE', 'ERREUR')),
  message text not null
);
create index on fg.reprise_anomalies (execution_id);

-- Conversions des codes Winfret (paramétrables) : LILLEINTRA → LILLE_LIV + service REGIONAL, STOCK → PRESTA, PAY / FOC…
create table fg.reprise_conversions (
  id bigint generated always as identity primary key,
  domaine text not null check (domaine in ('SENS', 'SERVICE', 'TERME', 'STATUT', 'AGENCE', 'EMBALLAGE', 'ARTICLE', 'MODE_REGLEMENT', 'PAYS', 'NATURE_GROUPAGE')),
  valeur_winfret text not null,
  valeur_fg text not null,
  service_fg text,                     -- pour un sens : service imposé (ex. LILLEINTRA → LILLE_LIV en REGIONAL)
  commentaire text,
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz
);
create unique index on fg.reprise_conversions (domaine, upper(btrim(valeur_winfret)));

-- Requêtes de lecture adaptées à la base Winfret (vide = requête prévue dans le logiciel).
create table fg.reprise_requetes (
  id bigint generated always as identity primary key,
  entite text not null unique,
  requete text,
  actif boolean not null default true,
  commentaire text,
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz
);

-- Groupes de tiers que Ludovic a déclarés « pas des doublons » : on ne les propose plus.
create table fg.reprise_doublons_ignores (
  id bigint generated always as identity primary key,
  tiers_ids bigint[] not null unique,
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz
);

-- Transactions de reprise en cours (seules les fonctions de reprise y écrivent).
create unlogged table fg.reprise_transactions (xid xid8 primary key);

call fg.equiper_table('fg.reprise_executions', 'reprise.executer', 'reprise.executer', 'reprise.executer', true);
call fg.equiper_table('fg.reprise_conversions', 'parametres.modifier', 'parametres.modifier', 'parametres.modifier');
call fg.equiper_table('fg.reprise_requetes', 'reprise.executer', 'reprise.executer', 'reprise.executer');
call fg.equiper_table('fg.reprise_doublons_ignores', 'reprise.executer', 'reprise.executer', 'reprise.executer');
-- Tables de travail : écriture par lots, sans journal ligne à ligne.
alter table fg.reprise_lignes enable row level security;
create policy session_valide on fg.reprise_lignes to fg_app using ((select fg.session_valide()) and fg.a_droit('reprise.executer'))
  with check ((select fg.session_valide()) and fg.a_droit('reprise.executer'));
grant select, insert on fg.reprise_lignes to fg_app;
alter table fg.reprise_anomalies enable row level security;
create policy session_valide on fg.reprise_anomalies to fg_app using ((select fg.session_valide()));
grant select on fg.reprise_anomalies to fg_app;
alter table fg.reprise_correspondances enable row level security;
create policy session_valide on fg.reprise_correspondances to fg_app using ((select fg.session_valide()));
grant select on fg.reprise_correspondances to fg_app;
grant select on fg.reprise_lignes, fg.reprise_anomalies, fg.reprise_correspondances, fg.reprise_transactions to fg_sauvegarde;

-- ---------------------------------------------------------------------- mode reprise
-- Pendant l'intégration : pas de journal ligne à ligne (un seul résumé par étape), pas d'étapes de planning
-- pour les vieux dossiers, pas de recalcul de hausse gasoil sur l'historique.
create function fg.en_reprise() returns boolean
language plpgsql stable security definer set search_path = fg, pg_temp as $$
begin
  if coalesce(current_setting('fg.reprise', true), '') <> 'on' then return false; end if;
  return exists (select 1 from fg.reprise_transactions where xid = pg_current_xact_id());
end $$;

create or replace function fg.apres_ecriture() returns trigger
language plpgsql security definer set search_path = fg, pg_temp as $$
declare
  avant jsonb; apres jsonb; diff jsonb; obj_id bigint; op text; cle text;
begin
  if fg.en_reprise() then return null; end if;
  if tg_op <> 'INSERT' then avant := fg.sans_champs_techniques(to_jsonb(old)); end if;
  if tg_op <> 'DELETE' then apres := fg.sans_champs_techniques(to_jsonb(new)); end if;
  obj_id := (coalesce(apres, avant) ->> 'id')::bigint;

  if tg_op = 'UPDATE' then
    select jsonb_object_agg(k, jsonb_build_object('avant', avant -> k, 'apres', apres -> k))
      into diff
      from jsonb_object_keys(apres) k
     where (avant -> k) is distinct from (apres -> k);
    op := 'MODIFICATION';
  elsif tg_op = 'INSERT' then
    diff := apres; op := 'CREATION';
  else
    diff := avant; op := 'SUPPRESSION';
  end if;

  if diff is not null or tg_op <> 'UPDATE' then
    perform fg.ecrire_journal(tg_table_name, obj_id, op, null, diff);
  end if;

  perform pg_notify('fg_changements', json_build_object(
    't', tg_table_name, 'id', obj_id, 'op', left(tg_op, 1), 'u', fg.utilisateur_courant())::text);
  return null;
end $$;

create or replace function fg.dossier_etapes() returns trigger
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  if fg.en_reprise() then return null; end if;
  if tg_op = 'INSERT' or new.sens_id is distinct from old.sens_id or new.service_id is distinct from old.service_id then
    perform fg.generer_etapes(new.id);
  end if;
  return null;
end $$;

create or replace function fg.gasoil_apres_prefacturation() returns trigger
language plpgsql as $$
begin
  if pg_trigger_depth() = 1 and not fg.en_reprise() then
    perform fg.gasoil_recalculer_dossier(coalesce(new.dossier_id, old.dossier_id));
  end if;
  return null;
end $$;

create or replace function fg.gasoil_apres_dossier() returns trigger
language plpgsql as $$
begin
  if pg_trigger_depth() = 1 and not fg.en_reprise() then perform fg.gasoil_recalculer_dossier(new.id); end if;
  return null;
end $$;

-- ---------------------------------------------------------------------- petites conversions
create function fg.reprise_texte(j jsonb, k text) returns text
language sql immutable as $$ select nullif(btrim(j ->> k), '') $$;

create function fg.reprise_bool(v text, defaut boolean default false) returns boolean
language sql immutable as $$
  select case when v is null or btrim(v) = '' then defaut
              when upper(btrim(v)) in ('1', '-1', 'TRUE', 'VRAI', 'O', 'OUI', 'Y', 'YES', 'X') then true
              else false end
$$;

create function fg.reprise_num(v text) returns numeric
language plpgsql immutable as $$
begin
  if v is null or btrim(v) = '' then return null; end if;
  return replace(replace(btrim(v), ' ', ''), ',', '.')::numeric;
exception when others then return null;
end $$;

create function fg.reprise_date(v text) returns date
language plpgsql immutable as $$
begin
  if v is null or btrim(v) = '' then return null; end if;
  return left(btrim(v), 10)::date;
exception when others then
  begin return to_date(left(btrim(v), 10), 'DD/MM/YYYY'); exception when others then return null; end;
end $$;

-- Code Winfret converti (table des conversions), sinon le code lui-même.
create function fg.reprise_conv(p_domaine text, p_valeur text) returns text
language sql stable security definer set search_path = fg, pg_temp as $$
  select case when p_valeur is null or btrim(p_valeur) = '' then null else
    coalesce((select valeur_fg from fg.reprise_conversions where domaine = p_domaine and upper(btrim(valeur_winfret)) = upper(btrim(p_valeur))),
             upper(btrim(p_valeur))) end
$$;

-- Code de tiers au format FG Transports (majuscules, chiffres, _ et -, 20 caractères au plus).
create function fg.reprise_code(p text) returns text
language sql immutable as $$
  select nullif(left(regexp_replace(upper(ext.unaccent('ext.unaccent'::regdictionary, btrim(coalesce(p, '')))), '[^A-Z0-9_-]+', '_', 'g'), 20), '')
$$;

create function fg.reprise_cible(p_entite text, p_cle text) returns bigint
language sql stable security definer set search_path = fg, pg_temp as $$
  select cible_id from fg.reprise_correspondances where entite = p_entite and cle = p_cle
$$;

-- Tiers FG Transports d'un code Winfret ; un tiers fusionné renvoie vers celui qui a été conservé.
create function fg.reprise_tiers(p_code text) returns bigint
language plpgsql stable security definer set search_path = fg, pg_temp as $$
declare id_ bigint; suivant bigint; n int := 0;
begin
  if p_code is null or btrim(p_code) = '' then return null; end if;
  id_ := coalesce(fg.reprise_cible('tiers', btrim(p_code)), (select id from fg.tiers where code = fg.reprise_code(p_code)));
  loop
    select fusionne_dans_id into suivant from fg.tiers where id = id_;
    exit when suivant is null or n > 10;
    id_ := suivant; n := n + 1;
  end loop;
  return id_;
end $$;

create function fg.reprise_noter(p_execution bigint, p_entite text, p_cle text, p_gravite text, p_message text) returns void
language sql security definer set search_path = fg, pg_temp as $$
  insert into fg.reprise_anomalies (execution_id, entite, cle, gravite, message) values (p_execution, p_entite, p_cle, p_gravite, p_message)
$$;

create function fg.reprise_lier(p_execution bigint, p_entite text, p_cle text, p_cible bigint) returns void
language sql security definer set search_path = fg, pg_temp as $$
  insert into fg.reprise_correspondances (entite, cle, cible_id, execution_id) values (p_entite, p_cle, p_cible, p_execution)
  on conflict (entite, cle) do update set cible_id = excluded.cible_id, execution_id = excluded.execution_id
$$;

-- Paramétrage trouvé ou créé à la volée (un sens, un service… inconnu est créé avec son code et signalé).
create function fg.reprise_parametre(p_execution bigint, p_table text, p_code text) returns bigint
language plpgsql security definer set search_path = fg, pg_temp as $$
declare id_ bigint;
begin
  if p_code is null then return null; end if;
  execute format('select id from fg.%I where code = $1', p_table) into id_ using p_code;
  if id_ is null then
    if p_table = 'articles' then
      insert into fg.articles (code, libelle) values (p_code, p_code) returning id into id_;
    else
      execute format('insert into fg.%I (code, libelle) values ($1, $1) returning id', p_table) into id_ using p_code;
    end if;
    perform fg.reprise_noter(p_execution, p_table, p_code, 'INFO',
      format('Code %s inconnu : créé dans le paramétrage (%s). Vérifiez son libellé ou ajoutez une conversion.', p_code, p_table));
  end if;
  return id_;
end $$;

create function fg.reprise_taux_tva(p_taux numeric) returns bigint
language sql stable security definer set search_path = fg, pg_temp as $$
  select id from fg.taux_tva where taux = p_taux order by actif desc, ordre, id limit 1
$$;

create function fg.reprise_ponctuelle(j jsonb, p text) returns jsonb
language sql immutable as $$
  select case when fg.reprise_texte(j, p || '_nom') is null then null else jsonb_build_object(
    'Nom', fg.reprise_texte(j, p || '_nom'), 'Adresse1', fg.reprise_texte(j, p || '_adresse1'), 'Adresse2', fg.reprise_texte(j, p || '_adresse2'),
    'Adresse3', fg.reprise_texte(j, p || '_adresse3'), 'CodePostal', coalesce(fg.reprise_texte(j, p || '_cp'), ''),
    'Ville', coalesce(fg.reprise_texte(j, p || '_ville'), ''), 'PaysCode', coalesce(upper(left(fg.reprise_texte(j, p || '_pays'), 2)), 'FR'),
    'Telephone', fg.reprise_texte(j, p || '_telephone'), 'Contact', null) end
$$;

-- ---------------------------------------------------------------------- démarrer / terminer
create function fg.reprise_demarrer(p_source text) returns bigint
language plpgsql security definer set search_path = fg, pg_temp as $$
declare id_ bigint;
begin
  perform fg.exiger('reprise.executer', 'Seul l''administrateur peut lancer la reprise Winfret.');
  if exists (select 1 from fg.reprise_executions where statut = 'EN_COURS' and debut > now() - interval '12 hours') then
    raise exception using errcode = 'FG016', message = 'Une reprise est déjà en cours.';
  end if;
  update fg.reprise_executions set statut = 'ECHEC', fin = now(), message = 'Interrompue' where statut = 'EN_COURS';
  -- On garde les lignes lues des 3 dernières reprises seulement (le rapport et les anomalies restent).
  delete from fg.reprise_lignes where execution_id not in (select id from fg.reprise_executions order by id desc limit 2);
  insert into fg.reprise_executions (source) values (p_source) returning id into id_;
  perform fg.ecrire_journal('reprise_executions', id_, 'DEBUT', format('Reprise des données (%s)', p_source), null);
  return id_;
end $$;

create function fg.reprise_terminer(p_execution bigint, p_statut text, p_message text) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  perform fg.exiger('reprise.executer', 'Seul l''administrateur peut lancer la reprise Winfret.');
  update fg.reprise_executions set statut = p_statut, fin = now(), message = p_message where id = p_execution;
  perform fg.ecrire_journal('reprise_executions', p_execution, 'FIN', format('Reprise %s', lower(p_statut)), jsonb_build_object('message', p_message));
  perform pg_notify('fg_changements', json_build_object('t', t, 'id', null, 'op', 'U')::text)
    from unnest(array['tiers', 'dossiers', 'groupages', 'factures', 'reglements', 'palettes_mouvements', 'emballages', 'articles',
                      'sens', 'services', 'reprise_executions']) t;
end $$;

-- ---------------------------------------------------------------------- intégration
-- Intègre une sorte de données lue dans Winfret. Retourne le nombre de fiches créées, mises à jour, ignorées.
create function fg.reprise_integrer(p_execution bigint, p_entite text) returns jsonb
language plpgsql security definer set search_path = fg, pg_temp as $$
declare
  r record; j jsonb; id_ bigint; existe bigint; crees int := 0; maj int := 0; ignores int := 0;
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
          v_code := left(v_code, 16) || '_' || (select count(*) + 1 from fg.tiers where code like left(v_code, 16) || '\_%');
          existe := null;
        end if;
      end if;
      v_txt := upper(left(coalesce(fg.reprise_conv('PAYS', fg.reprise_texte(j, 'pays')), 'FR'), 2));
      if not exists (select 1 from fg.pays where code = v_txt) then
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
      existe := coalesce(fg.reprise_cible('dossiers', r.cle), (select id from fg.dossiers where numero = coalesce(fg.reprise_texte(j, 'numero'), r.cle)));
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
    delete from fg.dossiers_marchandises m using fg.reprise_correspondances c
     where c.entite = 'dossiers' and c.cible_id = m.dossier_id
       and c.cle in (select l.donnees ->> 'dossier_cle' from fg.reprise_lignes l where l.execution_id = p_execution and l.entite = p_entite);
    for r in select l.cle, l.donnees, fg.reprise_cible('dossiers', l.donnees ->> 'dossier_cle') as dossier, row_number() over (partition by l.donnees ->> 'dossier_cle' order by l.id) as n
               from fg.reprise_lignes l where l.execution_id = p_execution and l.entite = p_entite loop
      j := r.donnees;
      if r.dossier is null then ignores := ignores + 1; continue; end if;
      insert into fg.dossiers_marchandises (dossier_id, ordre, quantite, emballage_id, description)
      values (r.dossier, coalesce(fg.reprise_num(j ->> 'ordre')::int, r.n::int), coalesce(fg.reprise_num(j ->> 'quantite'), 0),
              fg.reprise_parametre(p_execution, 'emballages', fg.reprise_conv('EMBALLAGE', fg.reprise_texte(j, 'emballage'))),
              fg.reprise_texte(j, 'description'));
      crees := crees + 1;
    end loop;

  elsif p_entite = 'dossiers_prefacturation' then
    delete from fg.dossiers_prefacturation p using fg.reprise_correspondances c
     where c.entite = 'dossiers' and c.cible_id = p.dossier_id
       and c.cle in (select l.donnees ->> 'dossier_cle' from fg.reprise_lignes l where l.execution_id = p_execution and l.entite = p_entite);
    for r in select l.cle, l.donnees, fg.reprise_cible('dossiers', l.donnees ->> 'dossier_cle') as dossier, row_number() over (partition by l.donnees ->> 'dossier_cle' order by l.id) as n
               from fg.reprise_lignes l where l.execution_id = p_execution and l.entite = p_entite loop
      j := r.donnees;
      if r.dossier is null then ignores := ignores + 1; continue; end if;
      v_code := fg.reprise_conv('ARTICLE', fg.reprise_texte(j, 'article'));
      if v_code is null then
        perform fg.reprise_noter(p_execution, p_entite, r.cle, 'ALERTE', 'Ligne de taxation sans article : ignorée.');
        ignores := ignores + 1; continue;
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
      existe := coalesce(fg.reprise_cible('groupages', r.cle), (select id from fg.groupages where numero = coalesce(fg.reprise_texte(j, 'numero'), r.cle)));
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
    for r in select distinct on (cle) cle, donnees from fg.reprise_lignes where execution_id = p_execution and entite = 'factures' order by cle, id loop
      j := r.donnees;
      if fg.reprise_cible('factures', r.cle) is not null then ignores := ignores + 1; continue; end if;
      v_txt := coalesce(fg.reprise_texte(j, 'numero'), r.cle);
      if exists (select 1 from fg.factures where numero = v_txt) then
        perform fg.reprise_noter(p_execution, 'factures', r.cle, 'ERREUR',
          format('Le numéro de facture %s existe déjà dans FG Transports (facture créée à la main ou donnée d''exemple) : facture non reprise.', v_txt));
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
      v_avoir := fg.reprise_bool(j ->> 'avoir') or upper(coalesce(fg.reprise_texte(j, 'nature'), '')) in ('A', 'AV', 'AVOIR') or v_ttc < 0;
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
              (select id from fg.factures where numero = fg.reprise_texte(j, 'facture_origine')), fg.reprise_texte(j, 'motif'),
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
        join fg.factures f on f.numero = fg.reprise_texte(l.donnees, 'facture_numero')
       where l.execution_id = p_execution and l.entite = 'reglements_affectations' and l.donnees ->> 'reglement_cle' = r.cle
         and coalesce(fg.reprise_num(l.donnees ->> 'montant'), 0) <> 0;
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
end $$;

-- ---------------------------------------------------------------------- rapport de contrôle
-- Chiffres de Winfret (lus par les requêtes de contrôle) face aux mêmes chiffres calculés sur les données reprises.
create function fg.reprise_controle(p_execution bigint)
returns table (ordre int, rubrique text, libelle text, winfret numeric, fg numeric, ecart numeric)
language plpgsql stable security definer set search_path = fg, pg_temp as $$
begin
  perform fg.exiger('reprise.executer', 'Seul l''administrateur peut consulter la reprise Winfret.');
  return query
  with lues as (
    select entite, count(distinct cle) as n from fg.reprise_lignes
     where execution_id = p_execution and not (entite = 'tiers' and cle = fg.parametre('reprise.code_non_affecte', 'NON_AFFECTE'))
     group by entite),
  reprises as (
    select l.entite, count(distinct l.cle) as n
      from fg.reprise_lignes l join fg.reprise_correspondances c on c.entite = l.entite and c.cle = l.cle
     where l.execution_id = p_execution group by l.entite),
  ctl as (
    select upper(fg.reprise_texte(donnees, 'indicateur')) as indicateur, coalesce(fg.reprise_texte(donnees, 'cle'), '') as cle,
           sum(fg.reprise_num(donnees ->> 'valeur')) as valeur
      from fg.reprise_lignes where execution_id = p_execution and entite = 'controles' group by 1, 2),
  fact as (
    select f.* from fg.factures f where f.id in (select cible_id from fg.reprise_correspondances where entite = 'factures')),
  fg_ca as (
    select extract(year from date_facture)::text as cle, sum(total_ht) as v from fact group by 1),
  soldes_w as (
    select fg.reprise_tiers(c.cle) as tiers_id, sum(c.valeur) as v from ctl c where c.indicateur = 'SOLDE_CLIENT' group by 1),
  soldes_fg as (
    select t.id as tiers_id,
           coalesce((select sum(total_ttc) from fg.factures f where f.tiers_id = t.id), 0)
         - coalesce((select sum(montant) from fg.reglements g where g.tiers_id = t.id), 0) as v
      from fg.tiers t where t.id in (select tiers_id from soldes_w))
  select 1, 'Lecture'::text, format('%s lus dans Winfret / repris', e.entite), l.n::numeric, coalesce(p.n, 0)::numeric, coalesce(p.n, 0) - l.n
    from (select distinct entite from fg.reprise_lignes where execution_id = p_execution and entite <> 'controles') e
    join lues l on l.entite = e.entite left join reprises p on p.entite = e.entite
   where e.entite in ('emballages', 'articles', 'modes_reglement', 'tiers', 'dossiers', 'groupages', 'factures', 'reglements', 'palettes_soldes')
  union all
  select 2, 'Nombres', 'Tiers', c.valeur, (select count(distinct cible_id) from fg.reprise_correspondances where entite = 'tiers')::numeric,
         (select count(distinct cible_id) from fg.reprise_correspondances where entite = 'tiers') - c.valeur
    from ctl c where c.indicateur = 'NB_TIERS'
  union all
  select 2, 'Nombres', 'Dossiers', c.valeur, (select count(*) from fg.reprise_correspondances where entite = 'dossiers')::numeric,
         (select count(*) from fg.reprise_correspondances where entite = 'dossiers') - c.valeur
    from ctl c where c.indicateur = 'NB_DOSSIERS'
  union all
  select 2, 'Nombres', 'Factures et avoirs', c.valeur, (select count(*) from fact)::numeric, (select count(*) from fact) - c.valeur
    from ctl c where c.indicateur = 'NB_FACTURES'
  union all
  select 3, 'Chiffre d''affaires HT', 'Année ' || coalesce(c.cle, g.cle), c.valeur, coalesce(g.v, 0), coalesce(g.v, 0) - coalesce(c.valeur, 0)
    from (select * from ctl where indicateur = 'CA_HT') c full join fg_ca g on g.cle = c.cle
  union all
  select 4, 'Soldes clients (TTC)', coalesce(t.code || ' — ' || t.raison_sociale, '(client introuvable)'), w.v, coalesce(s.v, 0), coalesce(s.v, 0) - w.v
    from soldes_w w left join fg.tiers t on t.id = w.tiers_id left join soldes_fg s on s.tiers_id = w.tiers_id
  order by 1, 3;
end $$;

-- Problème vu par le logiciel pendant la lecture de Winfret (requête à adapter…).
create function fg.reprise_signaler(p_execution bigint, p_entite text, p_gravite text, p_message text) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  perform fg.exiger('reprise.executer', 'Seul l''administrateur peut lancer la reprise Winfret.');
  perform fg.reprise_noter(p_execution, p_entite, null, p_gravite, p_message);
end $$;

grant execute on function fg.reprise_demarrer(text), fg.reprise_terminer(bigint, text, text), fg.reprise_integrer(bigint, text),
  fg.reprise_controle(bigint), fg.en_reprise(), fg.reprise_signaler(bigint, text, text, text) to fg_app;

-- ---------------------------------------------------------------------- droits, paramètres, conversions de départ
insert into fg.droits (code, libelle, ecran, ordre) values
  ('reprise.executer', 'Reprendre les données de Winfret (administrateur)', 'Administration', 900);

insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('reprise.code_non_affecte', 'NON_AFFECTE', 'Reprise Winfret : code du tiers « non affecté » (devient une adresse ponctuelle)', 'Reprise Winfret'),
  ('reprise.jours_en_cours', '30', 'Reprise Winfret : un dossier non livré enlevé depuis moins de N jours va dans les plannings', 'Reprise Winfret'),
  ('reprise.annees_inactivite', '3', 'Reprise Winfret : tiers sans dossier depuis N ans repris désactivés', 'Reprise Winfret');

insert into fg.reprise_conversions (domaine, valeur_winfret, valeur_fg, service_fg, commentaire) values
  ('SENS', 'LILLEINTRA', 'LILLE_LIV', 'REGIONAL', 'Ancien régional Lille, abandonné'),
  ('SERVICE', 'STOCK', 'PRESTA', null, 'Dossier sans transport, pour facturer une prestation'),
  ('TERME', 'PAY', 'OUI', null, 'Facturable'),
  ('TERME', 'FOC', 'NON', null, 'Non facturable (transport de service)'),
  ('PAYS', 'F', 'FR', null, 'France');
