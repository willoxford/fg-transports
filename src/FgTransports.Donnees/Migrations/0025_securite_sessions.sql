-- FG Transports — 1.17.0 — failles S10 et S11 de l'audit n°2 (accord de Ludovic du 11/12/2026).
-- S10 : une session expire (inactivité, durée maximale) ; changer un mot de passe déconnecte les autres postes ;
--       le mot de passe provisoire est imposé par la base, pas seulement par le logiciel.
-- S11 : le blocage après 5 erreurs ne dit plus si un identifiant existe, et ne bloque pas un utilisateur sur ses PC habituels.

insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('securite.inactivite_minutes', '120', 'Sécurité : une session sans signe de vie depuis ce nombre de minutes est fermée (PC éteint, en veille…)', 'Système'),
  ('securite.duree_session_heures', '16', 'Sécurité : durée maximale d''une session, en heures (il faut se reconnecter ensuite)', 'Système')
on conflict (cle) do nothing;

create function fg.parametre_entier(p_cle text, p_defaut int) returns int
language sql stable security definer set search_path = fg, pg_temp as $$
  select coalesce((select case when valeur ~ '^\s*\d+\s*$' then btrim(valeur)::int end from fg.parametres where cle = p_cle), p_defaut)
$$;
revoke all on function fg.parametre_entier(text, int) from public;

-- ---------------------------------------------------------------------- S10 : sessions
create or replace function fg.session_valide() returns boolean
language sql stable security definer set search_path = fg, pg_temp as $$
  select exists (
    select 1 from fg.sessions s
    join fg.utilisateurs u on u.id = s.utilisateur_id
    join fg.types_compte t on t.id = u.type_compte_id and t.actif
    cross join fg.systeme y
    where s.id = fg.session_courante() and s.fermee_le is null and u.actif
      and not u.doit_changer_mot_de_passe   -- mot de passe provisoire : rien d'autre que le changer
      and s.derniere_activite > now() - make_interval(mins => greatest(fg.parametre_entier('securite.inactivite_minutes', 120), 5))
      and s.ouverte_le > now() - make_interval(hours => greatest(fg.parametre_entier('securite.duree_session_heures', 16), 1))
      and fg.version_en_tableau(s.version_client) >= fg.version_en_tableau(y.version_client_minimale))
$$;

-- Les droits ne valent que dans une session valable.
create or replace function fg.a_droit(p_droit text) returns boolean
language sql stable security definer set search_path = fg, pg_temp as $$
  select fg.session_valide() and exists (
    select 1 from fg.sessions s
    join fg.utilisateurs u on u.id = s.utilisateur_id
    join fg.types_compte t on t.id = u.type_compte_id
    where s.id = fg.session_courante()
      and (s.origine <> 'CLAUDE' or (fg.claude_allume() and exists (select 1 from fg.droits d where d.code = p_droit and d.permis_claude)))
      and (t.est_admin or exists (select 1 from fg.types_compte_droits d
                                  where d.type_compte_id = t.id and d.droit_code = p_droit)))
$$;

-- Ferme des sessions et libère leurs fiches (temps réel).
create function fg.fermer_sessions(p_utilisateur bigint, p_sauf uuid) returns int
language plpgsql security definer set search_path = fg, pg_temp as $$
declare n int; r record;
begin
  update fg.sessions set fermee_le = now()
   where utilisateur_id = p_utilisateur and fermee_le is null and id is distinct from p_sauf;
  get diagnostics n = row_count;
  for r in delete from fg.verrous v using fg.sessions s
            where s.id = v.session_id and s.utilisateur_id = p_utilisateur and s.id is distinct from p_sauf
            returning v.objet_type, v.objet_id loop
    perform pg_notify('fg_changements', json_build_object('t', 'verrous.' || r.objet_type, 'id', r.objet_id, 'op', 'D')::text);
  end loop;
  -- Un mot de passe changé coupe aussi les Claude branchés (ils ont pu l'être avec l'ancien mot de passe).
  update fg.jetons_claude set revoque_le = now() where utilisateur_id = p_utilisateur and revoque_le is null;
  return n;
end $$;
revoke all on function fg.fermer_sessions(bigint, uuid) from public;

create or replace function fg.changer_mot_de_passe(p_ancien text, p_nouveau text) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare uid bigint := fg.utilisateur_courant(); h text; n int;
begin
  if uid is null then raise exception using errcode = 'FG004', message = 'Session expirée : reconnectez-vous.'; end if;
  if fg.session_origine() = 'CLAUDE' then
    raise exception using errcode = 'FG005', message = 'Claude ne peut pas changer un mot de passe.';
  end if;
  select mot_de_passe_hash into h from fg.utilisateurs where id = uid;
  if h is null or ext.crypt(p_ancien, h) <> h then
    raise exception using errcode = 'FG001', message = 'L''ancien mot de passe est incorrect.';
  end if;
  if length(coalesce(p_nouveau, '')) < 8 then
    raise exception using errcode = 'FG008', message = 'Le mot de passe doit faire au moins 8 caractères.';
  end if;
  if ext.crypt(p_nouveau, h) = h then
    raise exception using errcode = 'FG008', message = 'Choisissez un mot de passe différent de l''ancien.';
  end if;
  update fg.utilisateurs set mot_de_passe_hash = ext.crypt(p_nouveau, ext.gen_salt('bf', 10)), doit_changer_mot_de_passe = false where id = uid;
  n := fg.fermer_sessions(uid, fg.session_courante());
  perform fg.ecrire_journal('utilisateurs', uid, 'MOT_DE_PASSE',
    format('Changement de son mot de passe (%s autre(s) session(s) fermée(s))', n), null);
end $$;

create or replace function fg.definir_mot_de_passe(p_utilisateur_id bigint, p_mot_de_passe text, p_provisoire boolean default true) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare n int;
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
  delete from fg.echecs_connexion where login = (select upper(login) from fg.utilisateurs where id = p_utilisateur_id);
  n := fg.fermer_sessions(p_utilisateur_id, fg.session_courante());
  perform fg.ecrire_journal('utilisateurs', p_utilisateur_id, 'MOT_DE_PASSE',
    format('Mot de passe attribué par un administrateur (%s session(s) fermée(s))', n), null);
end $$;

-- ---------------------------------------------------------------------- S11 : erreurs de connexion
-- Compteurs tenus sur l'identifiant saisi (qu'il existe ou non) : la réponse est la même dans les deux cas.
-- machine = '*' : toutes machines confondues. Un PC où la personne s'est déjà connectée (30 derniers jours) n'est
-- bloqué que par ses propres erreurs : on ne peut pas bloquer l'administrateur depuis un autre PC.
create table fg.echecs_connexion (
  login text not null,
  machine text not null,
  nombre int not null default 0,
  bloque_jusqu_a timestamptz,
  dernier_echec timestamptz not null default now(),
  primary key (login, machine)
);
revoke all on fg.echecs_connexion from public;
grant select on fg.echecs_connexion to fg_sauvegarde;

create function fg.noter_echec_connexion(p_login text, p_machine text) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare m text;
begin
  foreach m in array array[upper(coalesce(nullif(btrim(p_machine), ''), '?')), '*'] loop
    insert into fg.echecs_connexion as e (login, machine, nombre, dernier_echec) values (p_login, m, 1, now())
    on conflict (login, machine) do update
      set nombre = case when e.dernier_echec < now() - interval '1 hour' then 1 else e.nombre + 1 end,
          dernier_echec = now();
    update fg.echecs_connexion set bloque_jusqu_a = now() + interval '5 minutes'
     where login = p_login and machine = m and nombre >= 5 and nombre % 5 = 0;
  end loop;
end $$;
revoke all on function fg.noter_echec_connexion(text, text) from public;

create or replace function fg.ouvrir_session(p_login text, p_mot_de_passe text, p_version_client text, p_machine text)
returns table (session_id uuid, utilisateur_id bigint, login text, nom_complet text, est_admin boolean, type_compte text,
               agence_id bigint, doit_changer_mot_de_passe boolean, droits text[], erreur_code text, erreur_message text)
language plpgsql security definer set search_path = fg, pg_temp as $$
#variable_conflict use_column
declare
  u fg.utilisateurs%rowtype; t fg.types_compte%rowtype; mini text; sid uuid;
  cle text := upper(btrim(coalesce(p_login, '')));
  poste text := upper(coalesce(nullif(btrim(p_machine), ''), '?'));
  habituel boolean; bloque timestamptz; ok boolean;
  incorrect constant text := 'Identifiant ou mot de passe incorrect.';
begin
  select * into u from fg.utilisateurs where upper(fg.utilisateurs.login) = cle;
  habituel := u.id is not null and exists (
    select 1 from fg.sessions s where s.utilisateur_id = u.id and upper(s.machine) = poste and s.origine = 'LOGICIEL'
       and s.ouverte_le > now() - interval '30 days');
  select max(e.bloque_jusqu_a) into bloque from fg.echecs_connexion e
   where e.login = cle and e.bloque_jusqu_a > now() and (e.machine = poste or (e.machine = '*' and not habituel));
  if bloque is not null then
    perform pg_sleep(0.5);
    return query select null::uuid, null::bigint, null::text, null::text, null::boolean, null::text, null::bigint, null::boolean,
                        null::text[], 'FG003'::text,
                        format('Trop d''essais pour cet identifiant. Réessayez après %s.', to_char(bloque at time zone 'Europe/Paris', 'HH24:MI'));
    return;
  end if;
  -- Même travail (et même durée) que l'identifiant existe ou non.
  ok := u.id is not null and u.actif and u.mot_de_passe_hash is not null
        and exists (select 1 from fg.types_compte where id = u.type_compte_id and actif)
        and ext.crypt(coalesce(p_mot_de_passe, ''), u.mot_de_passe_hash) = u.mot_de_passe_hash;
  if u.id is null or u.mot_de_passe_hash is null then
    perform ext.crypt(coalesce(p_mot_de_passe, ''), ext.gen_salt('bf', 10));
  end if;
  if not ok then
    perform fg.noter_echec_connexion(cle, p_machine);
    if u.id is not null and exists (select 1 from fg.echecs_connexion where login = cle and bloque_jusqu_a > now()) then
      perform fg.ecrire_journal('utilisateurs', u.id, 'BLOCAGE',
        format('Trop d''erreurs de mot de passe (dernière depuis %s) : identifiant bloqué 5 minutes', coalesce(nullif(btrim(p_machine), ''), '?')), null);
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
  delete from fg.echecs_connexion e where e.login = cle and (e.machine = poste or e.machine = '*');
  update fg.utilisateurs set echecs_connexion = 0, bloque_jusqu_a = null, derniere_connexion = now() where id = u.id;
  perform set_config('fg.session', sid::text, false);
  perform fg.ecrire_journal('sessions', u.id, 'CONNEXION', format('Connexion depuis %s (version %s)', p_machine, p_version_client), null);
  return query select sid, u.id, u.login, btrim(coalesce(u.prenom, '') || ' ' || u.nom), t.est_admin, t.nom, u.agence_id,
                      u.doit_changer_mot_de_passe,
                      array(select d.droit_code from fg.types_compte_droits d where d.type_compte_id = t.id order by 1),
                      null::text, null::text;
end $$;

-- Un signe de vie ne ranime pas une session déjà expirée.
create or replace function fg.signal_presence() returns boolean
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  if not fg.session_valide() then return false; end if;
  update fg.sessions set derniere_activite = now() where id = fg.session_courante() and fermee_le is null;
  return true;
end $$;
