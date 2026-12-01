-- =====================================================================================================
-- FG Transports — Lot 1 — Socle : sessions, droits, journal d'audit, paramètres, tiers.
-- Exécuté par l'outil d'installation avec le rôle fg_proprietaire (propriétaire de tous les objets).
-- Les rôles fg_app (logiciel) et fg_sauvegarde (service de sauvegarde) sont créés par l'outil d'installation.
-- =====================================================================================================

-- ---------------------------------------------------------------------------------------------------
-- Fonctions utilitaires
-- ---------------------------------------------------------------------------------------------------

-- Texte comparable : majuscules, sans accents, seulement lettres et chiffres séparés par une espace.
create function fg.normaliser(texte text) returns text
language sql immutable parallel safe as $$
  select nullif(btrim(regexp_replace(upper(ext.unaccent('ext.unaccent'::regdictionary,
         replace(replace(replace(coalesce(texte, ''), '''', ''), '’', ''), '.', ''))), '[^A-Z0-9]+', ' ', 'g')), '')
$$;

-- Texte compacté : seulement lettres et chiffres.
create function fg.compacter(texte text) returns text
language sql immutable parallel safe as $$ select replace(fg.normaliser(texte), ' ', '') $$;

-- Comparaison de numéros de version « 1.2.3 ».
create function fg.version_en_tableau(v text) returns int[]
language sql immutable as $$
  select array(select coalesce(nullif(x, ''), '0')::int
               from unnest((string_to_array(coalesce(v, '0') || '.0.0', '.'))[1:3]) as x)
$$;

-- ---------------------------------------------------------------------------------------------------
-- Système
-- ---------------------------------------------------------------------------------------------------

create table fg.systeme (
  id int primary key default 1 check (id = 1),
  version_client_minimale text not null default '1.0.0',
  nom_installation text not null default 'FG Transports'
);
insert into fg.systeme default values;

-- ---------------------------------------------------------------------------------------------------
-- Utilisateurs, types de compte, droits, sessions
-- ---------------------------------------------------------------------------------------------------

create table fg.types_compte (
  id bigint generated always as identity primary key,
  nom text not null,
  est_admin boolean not null default false,
  ordre int not null default 0,
  actif boolean not null default true,
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz
);
create unique index on fg.types_compte (lower(nom));

-- Catalogue des droits : il suit les écrans et actions du programme (rempli par les migrations).
create table fg.droits (
  id bigint generated always as identity primary key,
  code text not null unique,
  libelle text not null,
  ecran text not null,
  ordre int not null default 0
);

create table fg.types_compte_droits (
  id bigint generated always as identity primary key,
  type_compte_id bigint not null references fg.types_compte on delete cascade,
  droit_code text not null references fg.droits (code) on update cascade on delete cascade,
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz,
  unique (type_compte_id, droit_code)
);

create table fg.utilisateurs (
  id bigint generated always as identity primary key,
  login text not null,
  nom text not null,
  prenom text,
  telephone text,
  email text,
  type_compte_id bigint not null references fg.types_compte,
  agence_id bigint,  -- clé étrangère ajoutée après la création des agences
  mot_de_passe_hash text,
  actif boolean not null default true,
  doit_changer_mot_de_passe boolean not null default true,
  echecs_connexion int not null default 0,
  bloque_jusqu_a timestamptz,
  derniere_connexion timestamptz,
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz
);
create unique index on fg.utilisateurs (upper(login));

create table fg.sessions (
  id uuid primary key default gen_random_uuid(),
  utilisateur_id bigint not null references fg.utilisateurs,
  machine text,
  version_client text not null,
  ouverte_le timestamptz not null default now(),
  derniere_activite timestamptz not null default now(),
  fermee_le timestamptz
);
create index on fg.sessions (utilisateur_id) where fermee_le is null;

create function fg.session_courante() returns uuid
language plpgsql stable as $$
declare v text := current_setting('fg.session', true);
begin
  if v is null or v = '' then return null; end if;
  return v::uuid;
exception when invalid_text_representation then return null;
end $$;

-- Session ouverte, utilisateur actif et version du logiciel suffisante.
create function fg.session_valide() returns boolean
language sql stable security definer set search_path = fg, pg_temp as $$
  select exists (
    select 1 from fg.sessions s
    join fg.utilisateurs u on u.id = s.utilisateur_id
    cross join fg.systeme y
    where s.id = fg.session_courante() and s.fermee_le is null and u.actif
      and fg.version_en_tableau(s.version_client) >= fg.version_en_tableau(y.version_client_minimale))
$$;

create function fg.utilisateur_courant() returns bigint
language sql stable security definer set search_path = fg, pg_temp as $$
  select s.utilisateur_id from fg.sessions s where s.id = fg.session_courante() and s.fermee_le is null
$$;

create function fg.a_droit(p_droit text) returns boolean
language sql stable security definer set search_path = fg, pg_temp as $$
  select exists (
    select 1 from fg.sessions s
    join fg.utilisateurs u on u.id = s.utilisateur_id
    join fg.types_compte t on t.id = u.type_compte_id
    where s.id = fg.session_courante() and s.fermee_le is null and u.actif
      and (t.est_admin or exists (select 1 from fg.types_compte_droits d
                                  where d.type_compte_id = t.id and d.droit_code = p_droit)))
$$;

-- Le contrôle ne s'applique qu'au logiciel (rôle fg_app). Les outils d'installation et de reprise passent outre.
create function fg.exiger_droit(p_droit text) returns void
language plpgsql stable as $$
begin
  if current_user = 'fg_app' and not fg.a_droit(p_droit) then
    raise exception using errcode = 'FG005',
      message = format('Vous n''avez pas le droit nécessaire (%s).', coalesce((select libelle from fg.droits where code = p_droit), p_droit)),
      detail = p_droit;
  end if;
end $$;

-- ---------------------------------------------------------------------------------------------------
-- Journal d'audit (non modifiable)
-- ---------------------------------------------------------------------------------------------------

create table fg.journal (
  id bigint generated always as identity primary key,
  horodatage timestamptz not null default clock_timestamp(),
  utilisateur_id bigint,
  utilisateur_login text,
  session_id uuid,
  objet_type text not null,
  objet_id bigint,
  operation text not null,
  resume text,
  details jsonb
);
create index on fg.journal (objet_type, objet_id);
create index on fg.journal (horodatage);
create index on fg.journal (utilisateur_id, horodatage);

create function fg.journal_non_modifiable() returns trigger
language plpgsql as $$
begin
  raise exception using errcode = 'FG006', message = 'Le journal d''audit ne peut être ni modifié ni effacé.';
end $$;
create trigger journal_non_modifiable before update or delete on fg.journal
  for each row execute function fg.journal_non_modifiable();
create trigger journal_non_vidable before truncate on fg.journal
  for each statement execute function fg.journal_non_modifiable();

create function fg.ecrire_journal(p_objet_type text, p_objet_id bigint, p_operation text, p_resume text, p_details jsonb)
returns void language sql security definer set search_path = fg, pg_temp as $$
  insert into fg.journal (utilisateur_id, utilisateur_login, session_id, objet_type, objet_id, operation, resume, details)
  select u.id, coalesce(u.login, 'SYSTEME:' || session_user), fg.session_courante(), p_objet_type, p_objet_id, p_operation, p_resume, p_details
  from (select 1) x
  left join fg.sessions s on s.id = fg.session_courante()
  left join fg.utilisateurs u on u.id = s.utilisateur_id
$$;

-- Action notée par le logiciel (export Excel, impression…). Exige une session valide.
create function fg.journaliser_action(p_objet_type text, p_objet_id bigint, p_operation text, p_resume text, p_details jsonb default null)
returns void language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  if not fg.session_valide() then
    raise exception using errcode = 'FG004', message = 'Session expirée : reconnectez-vous.';
  end if;
  perform fg.ecrire_journal(p_objet_type, p_objet_id, p_operation, p_resume, p_details);
end $$;

-- Champs techniques qu'on ne note pas dans le détail des modifications.
create function fg.sans_champs_techniques(j jsonb) returns jsonb
language sql immutable as $$
  select j - 'version' - 'cree_par' - 'cree_le' - 'modifie_par' - 'modifie_le' - 'mot_de_passe_hash'
           - 'raison_sociale_norm' - 'adresse_norm' - 'ville_norm' - 'siren_norm' - 'tva_norm'
$$;

-- ---------------------------------------------------------------------------------------------------
-- Déclencheurs communs à toutes les tables métier
-- ---------------------------------------------------------------------------------------------------

-- Avant écriture : horodatage, auteur, n° de version (pour détecter les modifications simultanées).
create function fg.avant_ecriture() returns trigger
language plpgsql as $$
begin
  if tg_op = 'INSERT' then
    new.version := 1;
    new.cree_par := fg.utilisateur_courant();
    new.cree_le := now();
    new.modifie_par := null;
    new.modifie_le := null;
  else
    new.version := old.version + 1;
    new.cree_par := old.cree_par;
    new.cree_le := old.cree_le;
    new.modifie_par := fg.utilisateur_courant();
    new.modifie_le := now();
  end if;
  return new;
end $$;

-- Après écriture : journal d'audit + signal temps réel aux autres postes.
create function fg.apres_ecriture() returns trigger
language plpgsql security definer set search_path = fg, pg_temp as $$
declare
  avant jsonb; apres jsonb; diff jsonb; obj_id bigint; op text; cle text;
begin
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

-- Contrôle des droits par opération : créer, modifier, supprimer (null = pas de contrôle).
create function fg.controler_droits() returns trigger
language plpgsql as $$
declare d text;
begin
  d := case tg_op when 'INSERT' then tg_argv[0] when 'UPDATE' then tg_argv[1] else tg_argv[2] end;
  if d is not null and d <> '' then perform fg.exiger_droit(d); end if;
  return case when tg_op = 'DELETE' then old else new end;
end $$;

-- Équipe une table métier : droits d'accès du logiciel, lecture et écriture réservées à une session valide,
-- horodatage, journal, temps réel, et (facultatif) droits à exiger pour créer / modifier / supprimer.
create procedure fg.equiper_table(p_table regclass, p_droit_creer text default null,
                                  p_droit_modifier text default null, p_droit_supprimer text default null,
                                  p_lecture_seule boolean default false)
language plpgsql as $$
declare nom text := (select relname from pg_class where oid = p_table);
begin
  execute format('alter table %s enable row level security', p_table);
  execute format('create policy session_valide on %s to fg_app using ((select fg.session_valide())) with check ((select fg.session_valide()))', p_table);
  if p_lecture_seule then
    execute format('grant select on %s to fg_app', p_table);
  else
    execute format('grant select, insert, update, delete on %s to fg_app', p_table);
  end if;
  execute format('grant select on %s to fg_sauvegarde', p_table);
  execute format('create trigger a_avant_ecriture before insert or update on %s for each row execute function fg.avant_ecriture()', p_table);
  execute format('create trigger z_apres_ecriture after insert or update or delete on %s for each row execute function fg.apres_ecriture()', p_table);
  if coalesce(p_droit_creer, p_droit_modifier, p_droit_supprimer) is not null then
    execute format('create trigger b_droits before insert or update or delete on %s for each row execute function fg.controler_droits(%L, %L, %L)',
                   p_table, coalesce(p_droit_creer, ''), coalesce(p_droit_modifier, ''), coalesce(p_droit_supprimer, ''));
  end if;
end $$;

-- ---------------------------------------------------------------------------------------------------
-- Ouverture et fermeture de session
-- ---------------------------------------------------------------------------------------------------

-- Les erreurs d'identifiant sont retournées (et non levées) pour que le compteur d'échecs soit bien enregistré.
create function fg.ouvrir_session(p_login text, p_mot_de_passe text, p_version_client text, p_machine text)
returns table (session_id uuid, utilisateur_id bigint, login text, nom_complet text, est_admin boolean,
               type_compte text, agence_id bigint, doit_changer_mot_de_passe boolean, droits text[],
               erreur_code text, erreur_message text)
language plpgsql security definer set search_path = fg, pg_temp as $$
#variable_conflict use_column
declare
  u fg.utilisateurs%rowtype; t fg.types_compte%rowtype; mini text; sid uuid;
  incorrect constant text := 'Identifiant ou mot de passe incorrect.';
begin
  select * into u from fg.utilisateurs where upper(fg.utilisateurs.login) = upper(btrim(p_login));
  if not found or not u.actif or u.mot_de_passe_hash is null then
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
end $$;

create function fg.fermer_session() returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  update fg.sessions set fermee_le = now() where id = fg.session_courante() and fermee_le is null;
  delete from fg.verrous where session_id = fg.session_courante();
end $$;

-- Appelé régulièrement par chaque poste. Retourne faux si la session n'est plus valable (reconnexion nécessaire).
create function fg.signal_presence() returns boolean
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  update fg.sessions set derniere_activite = now() where id = fg.session_courante() and fermee_le is null;
  return fg.session_valide();
end $$;

create function fg.changer_mot_de_passe(p_ancien text, p_nouveau text) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare uid bigint := fg.utilisateur_courant(); h text;
begin
  if uid is null then raise exception using errcode = 'FG004', message = 'Session expirée : reconnectez-vous.'; end if;
  select mot_de_passe_hash into h from fg.utilisateurs where id = uid;
  if h is null or ext.crypt(p_ancien, h) <> h then
    raise exception using errcode = 'FG001', message = 'L''ancien mot de passe est incorrect.';
  end if;
  if length(coalesce(p_nouveau, '')) < 8 then
    raise exception using errcode = 'FG008', message = 'Le mot de passe doit faire au moins 8 caractères.';
  end if;
  update fg.utilisateurs set mot_de_passe_hash = ext.crypt(p_nouveau, ext.gen_salt('bf', 10)), doit_changer_mot_de_passe = false where id = uid;
  perform fg.ecrire_journal('utilisateurs', uid, 'MOT_DE_PASSE', 'Changement de son mot de passe', null);
end $$;

-- L'administrateur (droit utilisateurs.gerer) attribue un mot de passe provisoire.
create function fg.definir_mot_de_passe(p_utilisateur_id bigint, p_mot_de_passe text, p_provisoire boolean default true) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  if session_user = 'fg_app' and not fg.a_droit('utilisateurs.gerer') then
    raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit de gérer les utilisateurs.';
  end if;
  if length(coalesce(p_mot_de_passe, '')) < 8 then
    raise exception using errcode = 'FG008', message = 'Le mot de passe doit faire au moins 8 caractères.';
  end if;
  update fg.utilisateurs set mot_de_passe_hash = ext.crypt(p_mot_de_passe, ext.gen_salt('bf', 10)),
         doit_changer_mot_de_passe = p_provisoire, echecs_connexion = 0, bloque_jusqu_a = null
   where id = p_utilisateur_id;
  perform fg.ecrire_journal('utilisateurs', p_utilisateur_id, 'MOT_DE_PASSE', 'Mot de passe attribué par un administrateur', null);
end $$;

create function fg.definir_version_minimale(p_version text) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare ancienne text;
begin
  if session_user = 'fg_app' and not fg.a_droit('parametres.modifier') then
    raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit de modifier les paramètres.';
  end if;
  if p_version !~ '^[0-9]+(\.[0-9]+){0,2}$' then
    raise exception using errcode = 'FG008', message = format('Version invalide : %s (exemple : 1.2.0).', p_version);
  end if;
  select version_client_minimale into ancienne from fg.systeme;
  update fg.systeme set version_client_minimale = p_version;
  perform fg.ecrire_journal('systeme', 1, 'MODIFICATION', format('Version minimale des postes : %s → %s', ancienne, p_version), null);
  perform pg_notify('fg_changements', json_build_object('t', 'systeme', 'id', 1, 'op', 'U')::text);
end $$;

-- ---------------------------------------------------------------------------------------------------
-- Verrous visibles (« ouvert par X »). Purement informatifs : la protection contre l'écrasement
-- est assurée par le n° de version de chaque fiche.
-- ---------------------------------------------------------------------------------------------------

create table fg.verrous (
  objet_type text not null,
  objet_id bigint not null,
  session_id uuid not null references fg.sessions on delete cascade,
  pris_le timestamptz not null default now(),
  primary key (objet_type, objet_id, session_id)
);

-- Pose un verrou et retourne les autres personnes qui ont la même fiche ouverte.
create function fg.prendre_verrou(p_objet_type text, p_objet_id bigint)
returns table (login text, nom_complet text, machine text, depuis timestamptz)
language plpgsql security definer set search_path = fg, pg_temp as $$
#variable_conflict use_column
begin
  if not fg.session_valide() then raise exception using errcode = 'FG004', message = 'Session expirée : reconnectez-vous.'; end if;
  insert into fg.verrous (objet_type, objet_id, session_id) values (p_objet_type, p_objet_id, fg.session_courante())
    on conflict do nothing;
  return query
    select u.login, btrim(coalesce(u.prenom, '') || ' ' || u.nom), s.machine, v.pris_le
      from fg.verrous v join fg.sessions s on s.id = v.session_id join fg.utilisateurs u on u.id = s.utilisateur_id
     where v.objet_type = p_objet_type and v.objet_id = p_objet_id and v.session_id <> fg.session_courante()
       and s.fermee_le is null and s.derniere_activite > now() - interval '3 minutes'
     order by v.pris_le;
end $$;

create function fg.liberer_verrou(p_objet_type text, p_objet_id bigint) returns void
language sql security definer set search_path = fg, pg_temp as $$
  delete from fg.verrous where objet_type = p_objet_type and objet_id = p_objet_id and session_id = fg.session_courante()
$$;

-- ---------------------------------------------------------------------------------------------------
-- Paramètres généraux
-- ---------------------------------------------------------------------------------------------------

create table fg.parametres (
  id bigint generated always as identity primary key,
  cle text not null unique,
  valeur text,
  libelle text not null,
  groupe text not null default 'Général',
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz
);

create table fg.pays (
  id bigint generated always as identity primary key,
  code char(2) not null unique,
  nom text not null,
  union_europeenne boolean not null default false,
  actif boolean not null default true,
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz
);

create table fg.societes (
  id bigint generated always as identity primary key,
  raison_sociale text not null,
  forme_juridique text,
  adresse1 text, adresse2 text, adresse3 text,
  code_postal text, ville text,
  pays_code char(2) not null default 'FR' references fg.pays (code),
  telephone text, email text, site_web text,
  capital text, ape text, siren text, siret text, tva_intra text, rcs text,
  logo bytea,
  par_defaut boolean not null default false,
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz
);

create table fg.agences (
  id bigint generated always as identity primary key,
  code text not null unique,
  nom text not null,
  societe_id bigint references fg.societes,
  tiers_id bigint, -- clé étrangère ajoutée après la création des tiers
  telephone text, email text,
  ordre int not null default 0,
  actif boolean not null default true,
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz
);
alter table fg.utilisateurs add foreign key (agence_id) references fg.agences;

create table fg.taux_tva (
  id bigint generated always as identity primary key,
  code text not null unique,
  libelle text not null,
  taux numeric(5,2) not null check (taux >= 0 and taux < 100),
  mention text,
  ordre int not null default 0,
  actif boolean not null default true,
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz
);

create table fg.articles (
  id bigint generated always as identity primary key,
  code text not null unique,
  libelle text not null,
  taux_tva_id bigint references fg.taux_tva,
  compte_vente text,
  compte_achat text,
  prix_vente_defaut numeric(12,2),
  ordre int not null default 0,
  actif boolean not null default true,
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz
);

create table fg.emballages (
  id bigint generated always as identity primary key,
  code text not null unique,
  libelle text not null,
  ml_unitaire numeric(8,3) not null default 0 check (ml_unitaire >= 0),
  poids_unitaire_kg numeric(10,2),
  volume_unitaire_m3 numeric(10,3),
  consigne boolean not null default false,
  ordre int not null default 0,
  actif boolean not null default true,
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz
);

create table fg.types_vehicule (
  id bigint generated always as identity primary key,
  code text not null unique,
  libelle text not null,
  est_remorque boolean not null default false,
  ordre int not null default 0,
  actif boolean not null default true,
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz
);

create table fg.profils_co2 (
  id bigint generated always as identity primary key,
  libelle text not null unique,
  indice numeric(10,4) not null,
  par_defaut boolean not null default false,
  actif boolean not null default true,
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz
);
create unique index on fg.profils_co2 (par_defaut) where par_defaut;

create table fg.vehicules (
  id bigint generated always as identity primary key,
  immatriculation text not null unique,
  type_vehicule_id bigint not null references fg.types_vehicule,
  libelle text,
  agence_id bigint references fg.agences,
  profil_co2_id bigint references fg.profils_co2,
  notes text,
  actif boolean not null default true,
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz
);

create table fg.modes_reglement (
  id bigint generated always as identity primary key,
  code text not null unique,
  libelle text not null,
  ordre int not null default 0,
  actif boolean not null default true,
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz
);

-- Numérotations : dossiers 106…, groupages 115…, factures. Le prochain numéro est réglable pour continuer après Winfret.
create table fg.numerotations (
  id bigint generated always as identity primary key,
  code text not null unique,
  libelle text not null,
  prefixe text not null default '',
  prochain bigint not null check (prochain > 0),
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz
);

-- Donne le numéro suivant. La ligne reste verrouillée jusqu'à la fin de la transaction :
-- deux postes ne peuvent pas obtenir le même numéro, et un numéro n'est consommé que si la transaction aboutit.
create function fg.prochain_numero(p_code text) returns text
language plpgsql security definer set search_path = fg, pg_temp as $$
declare n bigint; p text;
begin
  if session_user = 'fg_app' and not fg.session_valide() then
    raise exception using errcode = 'FG004', message = 'Session expirée : reconnectez-vous.';
  end if;
  update fg.numerotations set prochain = prochain + 1 where code = p_code returning prochain - 1, prefixe into n, p;
  if n is null then raise exception using errcode = 'FG009', message = format('Numérotation inconnue : %s', p_code); end if;
  return p || n::text;
end $$;

-- Modules branchables (Fairfret, saisie IA, EDI…). Le code doit exister dans le programme pour être activé.
create table fg.modules (
  id bigint generated always as identity primary key,
  code text not null unique,
  libelle text not null,
  description text,
  actif boolean not null default false,
  parametres jsonb not null default '{}',
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz
);

-- Préférences de chaque utilisateur (disposition des colonnes, taille de police…).
create table fg.preferences_utilisateur (
  id bigint generated always as identity primary key,
  utilisateur_id bigint not null references fg.utilisateurs on delete cascade,
  cle text not null,
  valeur text,
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz,
  unique (utilisateur_id, cle)
);

-- ---------------------------------------------------------------------------------------------------
-- Sauvegardes (exécutées par le service FgSauvegarde sur le serveur)
-- ---------------------------------------------------------------------------------------------------

create table fg.sauvegarde_parametres (
  id bigint primary key default 1 check (id = 1),
  horaires text not null default '12:30 ; 18:00 ; 02:00',
  dossier text,
  dossier_copie text,
  retention_jours int not null default 30 check (retention_jours between 1 and 3650),
  actif boolean not null default true,
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz
);

create table fg.sauvegardes (
  id bigint generated always as identity primary key,
  declenchement text not null default 'PLANIFIEE' check (declenchement in ('PLANIFIEE', 'MANUELLE')),
  statut text not null default 'EN_ATTENTE' check (statut in ('EN_ATTENTE', 'EN_COURS', 'REUSSIE', 'ECHEC')),
  debut timestamptz,
  fin timestamptz,
  fichier text,
  taille_octets bigint,
  copie_statut text,
  message text,
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz
);
create index on fg.sauvegardes (cree_le desc);

-- ---------------------------------------------------------------------------------------------------
-- Tiers
-- ---------------------------------------------------------------------------------------------------

create table fg.tiers (
  id bigint generated always as identity primary key,
  code text not null,
  raison_sociale text not null,
  adresse1 text, adresse2 text, adresse3 text,
  code_postal text not null,
  ville text not null,
  pays_code char(2) not null default 'FR' references fg.pays (code) on update cascade,
  -- adresse de facturation distincte (facultative)
  fact_raison_sociale text, fact_adresse1 text, fact_adresse2 text, fact_adresse3 text,
  fact_code_postal text, fact_ville text, fact_pays_code char(2) references fg.pays (code) on update cascade,
  telephone text, portable text, fax text,
  email text, email_facturation text, site_web text,
  siren text, tva_intra text, ape text,
  horaires text,
  contact text,
  info_documents text,     -- imprimée sur les documents
  info_infobulle text,     -- affichée en infobulle dans les dossiers (ex. « solde palettes au… »)
  memo_interne text,
  -- rôles (plusieurs possibles)
  est_donneur_ordre boolean not null default false,
  est_sous_traitant boolean not null default false,
  est_chauffeur boolean not null default false,
  est_correspondant boolean not null default false,
  est_agence boolean not null default false,
  -- état
  actif boolean not null default true,
  bloque boolean not null default false,
  motif_blocage text,
  -- valeurs par défaut reprises dans les nouveaux dossiers
  facturable_defaut boolean not null default true,
  langue text not null default 'FR',
  ref_facture_obligatoire boolean not null default false,
  ref_facture_libelle text,
  hayon_defaut boolean not null default false,
  palettes_europe_defaut boolean not null default false,
  adr_defaut boolean not null default false,
  cmr_jointes_facture_defaut boolean not null default true,
  -- comptabilité client
  delai_paiement_jours int not null default 30 check (delai_paiement_jours between 0 and 120),
  fin_de_mois boolean not null default false,
  mode_reglement_id bigint references fg.modes_reglement,
  compte_general_client text,
  compte_auxiliaire_client text,
  -- comptabilité fournisseur
  delai_paiement_fournisseur_jours int not null default 30 check (delai_paiement_fournisseur_jours between 0 and 120),
  mode_reglement_fournisseur_id bigint references fg.modes_reglement,
  compte_general_fournisseur text,
  compte_auxiliaire_fournisseur text,
  -- pour les futurs modules (dispatch, SMS…)
  latitude numeric(9,6),
  longitude numeric(9,6),
  -- fusion de doublons : le tiers absorbé reste, désactivé, et pointe vers le tiers conservé
  fusionne_dans_id bigint references fg.tiers,
  -- colonnes calculées pour la recherche et la détection des doublons
  raison_sociale_norm text, adresse_norm text, ville_norm text, siren_norm text, tva_norm text,
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz,
  constraint tiers_code_forme check (code ~ '^[A-Z0-9_-]{1,20}$')
);
create unique index tiers_code_unique on fg.tiers (code);
create index on fg.tiers using gin (raison_sociale_norm ext.gin_trgm_ops);
create index on fg.tiers using gin (code ext.gin_trgm_ops);
create index on fg.tiers (ville_norm);
create index on fg.tiers (siren_norm) where siren_norm is not null;
create index on fg.tiers (tva_norm) where tva_norm is not null;
create index on fg.tiers (adresse_norm) where adresse_norm is not null;
create index on fg.tiers (code_postal);

alter table fg.agences add foreign key (tiers_id) references fg.tiers;

create function fg.tiers_normaliser() returns trigger
language plpgsql as $$
begin
  new.code := upper(btrim(new.code));
  new.raison_sociale_norm := fg.normaliser(new.raison_sociale);
  new.ville_norm := fg.compacter(new.ville);
  new.adresse_norm := case when fg.normaliser(new.adresse1) is null then null
                           else fg.normaliser(new.adresse1) || '|' || coalesce(fg.compacter(new.code_postal), '') end;
  new.siren_norm := nullif(left(regexp_replace(coalesce(new.siren, ''), '[^0-9]', '', 'g'), 9), '');
  if new.siren_norm is null and fg.compacter(new.tva_intra) ~ '^FR[0-9]{11}$' then
    new.siren_norm := right(fg.compacter(new.tva_intra), 9);
  end if;
  new.tva_norm := fg.compacter(new.tva_intra);
  return new;
end $$;
create trigger a0_normaliser before insert or update on fg.tiers for each row execute function fg.tiers_normaliser();

create table fg.tiers_rib (
  id bigint generated always as identity primary key,
  tiers_id bigint not null references fg.tiers on delete cascade,
  titulaire text,
  iban text not null,
  bic text,
  banque text,
  par_defaut boolean not null default true,
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz
);
create unique index on fg.tiers_rib (tiers_id) where par_defaut;

-- Lignes de préfacturation reprises par défaut dans les nouveaux dossiers du donneur d'ordre.
create table fg.tiers_prefacturation_defaut (
  id bigint generated always as identity primary key,
  tiers_id bigint not null references fg.tiers on delete cascade,
  article_id bigint not null references fg.articles,
  ordre int not null default 0,
  libelle text,
  quantite numeric(12,3) not null default 1,
  prix_vente numeric(12,2),
  prix_achat numeric(12,2),
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz
);
create index on fg.tiers_prefacturation_defaut (tiers_id);

-- ---------------------------------------------------------------------------------------------------
-- Documents joints (fichiers rangés dans le dossier partagé du serveur, description ici)
-- ---------------------------------------------------------------------------------------------------

create table fg.categories_documents (
  id bigint generated always as identity primary key,
  code text not null unique,
  libelle text not null,
  ordre int not null default 0,
  actif boolean not null default true,
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz
);

create table fg.documents (
  id bigint generated always as identity primary key,
  objet_type text not null,
  objet_id bigint not null,
  categorie_id bigint references fg.categories_documents,
  nom_fichier text not null,
  type_mime text,
  taille_octets bigint not null,
  empreinte_sha256 text not null,
  chemin_relatif text not null,
  commentaire text,
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz
);
create index on fg.documents (objet_type, objet_id);

-- ---------------------------------------------------------------------------------------------------
-- Fusion de deux tiers : tout ce qui pointe vers le tiers absorbé est rattaché au tiers conservé.
-- Les tables ajoutées aux lots suivants (dossiers, factures, palettes…) sont prises en compte
-- automatiquement : on suit toutes les clés étrangères qui pointent vers fg.tiers.
-- ---------------------------------------------------------------------------------------------------

create function fg.fusionner_tiers(p_conserve bigint, p_absorbe bigint)
returns table (table_nom text, lignes bigint)
language plpgsql security definer set search_path = fg, pg_temp as $$
declare
  fk record; n bigint; conserve fg.tiers%rowtype; absorbe fg.tiers%rowtype; bilan jsonb := '{}';
begin
  if session_user = 'fg_app' and not fg.a_droit('tiers.fusionner') then
    raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit de fusionner des tiers.';
  end if;
  if p_conserve = p_absorbe then
    raise exception using errcode = 'FG010', message = 'On ne peut pas fusionner un tiers avec lui-même.';
  end if;
  select * into conserve from fg.tiers where id = p_conserve for update;
  select * into absorbe from fg.tiers where id = p_absorbe for update;
  if conserve.id is null or absorbe.id is null then
    raise exception using errcode = 'FG010', message = 'Tiers introuvable.';
  end if;
  if conserve.fusionne_dans_id is not null then
    raise exception using errcode = 'FG010', message = format('Le tiers %s a déjà été fusionné : choisissez le tiers qui l''a absorbé.', conserve.code);
  end if;

  -- Un seul RIB par défaut par tiers : celui du tiers conservé l'emporte.
  if exists (select 1 from fg.tiers_rib where tiers_id = p_conserve and par_defaut) then
    update fg.tiers_rib set par_defaut = false where tiers_id = p_absorbe and par_defaut;
  end if;

  for fk in
    select c.conrelid::regclass as tbl, a.attname as col, cl.relname as nom
      from pg_constraint c
      join pg_class cl on cl.oid = c.conrelid
      join pg_attribute a on a.attrelid = c.conrelid and a.attnum = c.conkey[1]
     where c.contype = 'f' and c.confrelid = 'fg.tiers'::regclass and array_length(c.conkey, 1) = 1
       and not (c.conrelid = 'fg.tiers'::regclass and a.attname = 'fusionne_dans_id')
  loop
    execute format('update %s set %I = $1 where %I = $2', fk.tbl, fk.col, fk.col) using p_conserve, p_absorbe;
    get diagnostics n = row_count;
    if n > 0 then
      bilan := bilan || jsonb_build_object(fk.nom || '.' || fk.col, n);
      table_nom := fk.nom || '.' || fk.col; lignes := n; return next;
    end if;
  end loop;

  -- Les tiers qui avaient déjà été fusionnés dans l'absorbé pointent désormais vers le conservé.
  update fg.tiers set fusionne_dans_id = p_conserve where fusionne_dans_id = p_absorbe;

  update fg.tiers set
    est_donneur_ordre = conserve.est_donneur_ordre or absorbe.est_donneur_ordre,
    est_sous_traitant = conserve.est_sous_traitant or absorbe.est_sous_traitant,
    est_chauffeur = conserve.est_chauffeur or absorbe.est_chauffeur,
    est_correspondant = conserve.est_correspondant or absorbe.est_correspondant,
    est_agence = conserve.est_agence or absorbe.est_agence
  where id = p_conserve;

  update fg.tiers set actif = false, fusionne_dans_id = p_conserve where id = p_absorbe;

  perform fg.ecrire_journal('tiers', p_conserve, 'FUSION',
    format('Fusion : %s (%s) absorbé dans %s (%s)', absorbe.code, absorbe.raison_sociale, conserve.code, conserve.raison_sociale),
    jsonb_build_object('conserve_id', p_conserve, 'absorbe_id', p_absorbe, 'absorbe_code', absorbe.code, 'rattachements', bilan));
end $$;

-- ---------------------------------------------------------------------------------------------------
-- Équipement des tables : sécurité, journal, temps réel, droits
-- ---------------------------------------------------------------------------------------------------

call fg.equiper_table('fg.types_compte', 'utilisateurs.gerer', 'utilisateurs.gerer', 'utilisateurs.gerer');
call fg.equiper_table('fg.types_compte_droits', 'utilisateurs.gerer', 'utilisateurs.gerer', 'utilisateurs.gerer');
call fg.equiper_table('fg.utilisateurs', 'utilisateurs.gerer', 'utilisateurs.gerer', 'utilisateurs.gerer');
call fg.equiper_table('fg.parametres', 'parametres.modifier', 'parametres.modifier', 'parametres.modifier');
call fg.equiper_table('fg.pays', 'parametres.modifier', 'parametres.modifier', 'parametres.modifier');
call fg.equiper_table('fg.societes', 'parametres.modifier', 'parametres.modifier', 'parametres.modifier');
call fg.equiper_table('fg.agences', 'parametres.modifier', 'parametres.modifier', 'parametres.modifier');
call fg.equiper_table('fg.taux_tva', 'parametres.modifier', 'parametres.modifier', 'parametres.modifier');
call fg.equiper_table('fg.articles', 'parametres.modifier', 'parametres.modifier', 'parametres.modifier');
call fg.equiper_table('fg.emballages', 'parametres.modifier', 'parametres.modifier', 'parametres.modifier');
call fg.equiper_table('fg.types_vehicule', 'parametres.modifier', 'parametres.modifier', 'parametres.modifier');
call fg.equiper_table('fg.profils_co2', 'parametres.modifier', 'parametres.modifier', 'parametres.modifier');
call fg.equiper_table('fg.vehicules', 'parametres.modifier', 'parametres.modifier', 'parametres.modifier');
call fg.equiper_table('fg.modes_reglement', 'parametres.modifier', 'parametres.modifier', 'parametres.modifier');
call fg.equiper_table('fg.numerotations', 'parametres.modifier', 'parametres.modifier', 'parametres.modifier');
call fg.equiper_table('fg.modules', 'parametres.modifier', 'parametres.modifier', 'parametres.modifier');
call fg.equiper_table('fg.categories_documents', 'parametres.modifier', 'parametres.modifier', 'parametres.modifier');
call fg.equiper_table('fg.preferences_utilisateur');
call fg.equiper_table('fg.sauvegarde_parametres', 'sauvegardes.gerer', 'sauvegardes.gerer', 'sauvegardes.gerer');
call fg.equiper_table('fg.sauvegardes', 'sauvegardes.gerer', 'sauvegardes.gerer', 'sauvegardes.gerer');
call fg.equiper_table('fg.tiers', 'tiers.creer', 'tiers.modifier', 'tiers.supprimer');
call fg.equiper_table('fg.tiers_rib', 'tiers.rib', 'tiers.rib', 'tiers.rib');
call fg.equiper_table('fg.tiers_prefacturation_defaut', 'tiers.modifier', 'tiers.modifier', 'tiers.modifier');
call fg.equiper_table('fg.documents');

-- Chacun ne voit que ses propres préférences.
drop policy session_valide on fg.preferences_utilisateur;
create policy ses_preferences on fg.preferences_utilisateur to fg_app
  using (utilisateur_id = (select fg.utilisateur_courant()))
  with check (utilisateur_id = (select fg.utilisateur_courant()));

-- Le mot de passe chiffré n'est jamais lisible par le logiciel.
revoke select on fg.utilisateurs from fg_app;
grant select (id, login, nom, prenom, telephone, email, type_compte_id, agence_id, actif, doit_changer_mot_de_passe,
              echecs_connexion, bloque_jusqu_a, derniere_connexion, version, cree_par, cree_le, modifie_par, modifie_le)
  on fg.utilisateurs to fg_app;
revoke update on fg.utilisateurs from fg_app;
grant update (login, nom, prenom, telephone, email, type_compte_id, agence_id, actif, doit_changer_mot_de_passe)
  on fg.utilisateurs to fg_app;

-- Tables en lecture seule pour le logiciel.
grant select on fg.systeme, fg.droits to fg_app;
alter table fg.droits enable row level security;
create policy session_valide on fg.droits to fg_app using ((select fg.session_valide()));
grant select on fg.journal to fg_app;
alter table fg.journal enable row level security;
create policy journal_lecture on fg.journal to fg_app using ((select fg.a_droit('journal.consulter')));

-- Le service de sauvegarde lit les paramètres et note le résultat de ses sauvegardes.
grant select on fg.systeme, fg.journal, fg.droits, fg.sessions, fg.verrous to fg_sauvegarde;
grant insert, update on fg.sauvegardes to fg_sauvegarde;

-- Fonctions accessibles au logiciel.
revoke execute on all functions in schema fg from public;
grant execute on function
  fg.normaliser(text), fg.compacter(text), fg.version_en_tableau(text),
  fg.session_courante(), fg.session_valide(), fg.utilisateur_courant(), fg.a_droit(text), fg.exiger_droit(text),
  fg.ouvrir_session(text, text, text, text), fg.fermer_session(), fg.signal_presence(),
  fg.changer_mot_de_passe(text, text), fg.definir_mot_de_passe(bigint, text, boolean),
  fg.prendre_verrou(text, bigint), fg.liberer_verrou(text, bigint),
  fg.journaliser_action(text, bigint, text, text, jsonb), fg.prochain_numero(text),
  fg.fusionner_tiers(bigint, bigint), fg.sans_champs_techniques(jsonb), fg.definir_version_minimale(text)
  to fg_app;
grant execute on function fg.normaliser(text), fg.compacter(text), fg.version_en_tableau(text),
  fg.session_courante(), fg.session_valide(), fg.utilisateur_courant(), fg.sans_champs_techniques(jsonb),
  fg.avant_ecriture(), fg.apres_ecriture(), fg.ecrire_journal(text, bigint, text, text, jsonb),
  fg.a_droit(text), fg.exiger_droit(text)
  to fg_sauvegarde;
