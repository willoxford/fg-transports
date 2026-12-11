-- Lot 10 — Connexion à Claude (décision du 11/12/2026).
-- Chaque personne peut brancher son propre Claude sur son propre compte FG Transports, depuis son PC.
-- Claude agit avec les droits de la personne, mais seulement pour les actions permises à Claude
-- (chercher, créer, modifier des dossiers…). Il ne touche JAMAIS à la facturation.
-- Le journal note « (via Claude) » derrière l'identifiant.

-- Origine de la session : le logiciel, ou Claude.
alter table fg.sessions add column origine text not null default 'LOGICIEL'
  constraint sessions_origine_check check (origine in ('LOGICIEL', 'CLAUDE'));

-- Actions que Claude peut faire au nom de quelqu'un (toujours dans la limite des droits de la personne).
alter table fg.droits add column permis_claude boolean not null default false;
update fg.droits set permis_claude = true
 where code in ('dossiers.consulter', 'dossiers.creer', 'dossiers.modifier', 'dossiers.statut',
                'tiers.consulter', 'tiers.creer', 'tiers.modifier',
                'plannings.consulter', 'palettes.consulter', 'gasoil.consulter',
                'statistiques.consulter', 'statistiques.marges');
-- Garde-fou : rien de la facturation, même si quelqu'un coche par erreur.
alter table fg.droits add constraint droits_claude_sans_facturation
  check (not permis_claude or (code not like 'factures.%' and code not like 'fournisseurs.%' and code not like 'reglements.%'
                               and code <> 'dossiers.factures' and code <> 'tiers.rib'));

-- Liens entre un PC et Claude. Seule l'empreinte du jeton est gardée : le jeton lui-même n'est connu que du PC.
create table fg.jetons_claude (
  id bigint generated always as identity primary key,
  utilisateur_id bigint not null references fg.utilisateurs on delete cascade,
  machine text not null,
  empreinte text not null unique,
  cree_le timestamptz not null default now(),
  dernier_usage timestamptz,
  revoque_le timestamptz
);
revoke all on fg.jetons_claude from public;

create function fg.session_origine() returns text
language sql stable security definer set search_path = fg, pg_temp as $$
  select origine from fg.sessions where id = fg.session_courante()
$$;
revoke all on function fg.session_origine() from public;
grant execute on function fg.session_origine() to fg_app;

-- Règle 1 : rien ne part vers Claude tant que l'administrateur n'a pas allumé le module.
insert into fg.modules (code, libelle, description, actif) values
  ('claude', 'Claude', 'Chacun peut brancher son Claude (application de bureau) sur son compte : recherche, création et modification de dossiers et de tiers, jamais la facturation', false)
on conflict (code) do nothing;

create function fg.claude_allume() returns boolean
language sql stable security definer set search_path = fg, pg_temp as $$
  select coalesce((select actif from fg.modules where code = 'claude'), false)
$$;

-- Brancher Claude sur ce PC : crée un jeton (remplace celui de ce PC). Seulement depuis le logiciel.
create function fg.creer_jeton_claude(p_machine text) returns text
language plpgsql security definer set search_path = fg, pg_temp as $$
declare jeton text; uid bigint := fg.utilisateur_courant();
begin
  if not fg.session_valide() then raise exception using errcode = 'FG004', message = 'Session expirée : reconnectez-vous.'; end if;
  if fg.session_origine() <> 'LOGICIEL' then
    raise exception using errcode = 'FG005', message = 'Claude ne peut pas créer lui-même un lien avec Claude.';
  end if;
  if coalesce(btrim(p_machine), '') = '' then
    raise exception using errcode = 'FG015', message = 'Nom du PC manquant.';
  end if;
  if not fg.claude_allume() then
    raise exception using errcode = 'FG015',
      message = 'La connexion à Claude n''est pas allumée. L''administrateur l''allume dans Paramètres → Modules → Claude.';
  end if;
  update fg.jetons_claude set revoque_le = now()
   where utilisateur_id = uid and upper(machine) = upper(btrim(p_machine)) and revoque_le is null;
  jeton := encode(ext.gen_random_bytes(32), 'hex');
  insert into fg.jetons_claude (utilisateur_id, machine, empreinte)
  values (uid, btrim(p_machine), encode(ext.digest(jeton, 'sha256'), 'hex'));
  perform fg.ecrire_journal('utilisateurs', uid, 'CLAUDE', format('Claude branché sur le PC %s', btrim(p_machine)), null);
  return jeton;
end $$;

-- Débrancher Claude (de ce PC, ou de tous les PC si p_machine est null).
create function fg.revoquer_jetons_claude(p_machine text) returns int
language plpgsql security definer set search_path = fg, pg_temp as $$
declare n int; uid bigint := fg.utilisateur_courant();
begin
  if not fg.session_valide() then raise exception using errcode = 'FG004', message = 'Session expirée : reconnectez-vous.'; end if;
  update fg.jetons_claude set revoque_le = now()
   where utilisateur_id = uid and revoque_le is null and (p_machine is null or upper(machine) = upper(btrim(p_machine)));
  get diagnostics n = row_count;
  -- Les sessions Claude en cours de cette personne sont fermées tout de suite.
  update fg.sessions set fermee_le = now()
   where utilisateur_id = uid and origine = 'CLAUDE' and fermee_le is null
     and (p_machine is null or upper(machine) = upper('Claude ' || btrim(p_machine)));
  if n > 0 then
    perform fg.ecrire_journal('utilisateurs', uid, 'CLAUDE',
      format('Claude débranché (%s)', coalesce('PC ' || btrim(p_machine), 'tous les PC')), null);
  end if;
  return n;
end $$;

create function fg.jetons_claude_actifs()
returns table (machine text, cree_le timestamptz, dernier_usage timestamptz)
language sql stable security definer set search_path = fg, pg_temp as $$
  select j.machine, j.cree_le, j.dernier_usage from fg.jetons_claude j
   where j.utilisateur_id = fg.utilisateur_courant() and j.revoque_le is null and fg.session_valide()
   order by j.cree_le
$$;

-- Session ouverte par Claude avec un jeton. Mêmes contrôles qu'une connexion normale (compte actif,
-- type de compte actif, version), mais droits limités aux actions permises à Claude.
create function fg.ouvrir_session_claude(p_jeton text, p_version_client text, p_machine text)
returns table (session_id uuid, utilisateur_id bigint, login text, nom_complet text, est_admin boolean, type_compte text,
               agence_id bigint, doit_changer_mot_de_passe boolean, droits text[], erreur_code text, erreur_message text)
language plpgsql security definer set search_path = fg, pg_temp as $$
#variable_conflict use_column
declare
  j fg.jetons_claude%rowtype; u fg.utilisateurs%rowtype; t fg.types_compte%rowtype; mini text; sid uuid;
begin
  select * into j from fg.jetons_claude
   where empreinte = encode(ext.digest(coalesce(p_jeton, ''), 'sha256'), 'hex') and revoque_le is null;
  if found then select * into u from fg.utilisateurs where id = j.utilisateur_id; end if;
  if j.id is null or not u.actif or not exists (select 1 from fg.types_compte where id = u.type_compte_id and actif)
     or (u.bloque_jusqu_a is not null and u.bloque_jusqu_a > now()) then
    perform pg_sleep(0.5);
    return query select null::uuid, null::bigint, null::text, null::text, null::boolean, null::text, null::bigint, null::boolean,
                        null::text[], 'FG001'::text,
                        'Le lien avec Claude n''est plus valable (débranché, ou compte désactivé). Rebranchez Claude depuis FG Transports.'::text;
    return;
  end if;
  if not fg.claude_allume() then
    return query select null::uuid, null::bigint, null::text, null::text, null::boolean, null::text, null::bigint, null::boolean,
                        null::text[], 'FG015'::text,
                        'La connexion à Claude est éteinte dans FG Transports (Paramètres → Modules → Claude).'::text;
    return;
  end if;
  select version_client_minimale into mini from fg.systeme;
  if fg.version_en_tableau(p_version_client) < fg.version_en_tableau(mini) then
    raise exception using errcode = 'FG002',
      message = format('Le programme de liaison avec Claude est en version %s ; la version %s au moins est nécessaire. Ouvrez FG Transports pour le mettre à jour.', p_version_client, mini),
      detail = mini;
  end if;
  select * into t from fg.types_compte where id = u.type_compte_id;
  insert into fg.sessions (utilisateur_id, machine, version_client, origine)
  values (u.id, 'Claude ' || coalesce(nullif(btrim(p_machine), ''), j.machine), p_version_client, 'CLAUDE') returning id into sid;
  update fg.jetons_claude set dernier_usage = now() where id = j.id;
  perform set_config('fg.session', sid::text, false);
  perform fg.ecrire_journal('sessions', u.id, 'CONNEXION', format('Connexion de Claude depuis %s (version %s)', j.machine, p_version_client), null);
  return query select sid, u.id, u.login, btrim(coalesce(u.prenom, '') || ' ' || u.nom), false, t.nom, u.agence_id, false,
                      array(select d.code from fg.droits d
                             where d.permis_claude
                               and (t.est_admin or exists (select 1 from fg.types_compte_droits x
                                                           where x.type_compte_id = t.id and x.droit_code = d.code))
                             order by 1),
                      null::text, null::text;
end $$;

revoke all on function fg.creer_jeton_claude(text), fg.revoquer_jetons_claude(text), fg.jetons_claude_actifs(),
  fg.ouvrir_session_claude(text, text, text) from public;
grant execute on function fg.creer_jeton_claude(text), fg.revoquer_jetons_claude(text), fg.jetons_claude_actifs(),
  fg.ouvrir_session_claude(text, text, text) to fg_app;

-- Les droits d'une session Claude sont limités aux actions permises à Claude, même pour un administrateur.
create or replace function fg.a_droit(p_droit text) returns boolean
language sql stable security definer set search_path = fg, pg_temp as $$
  select exists (
    select 1 from fg.sessions s
    join fg.utilisateurs u on u.id = s.utilisateur_id
    join fg.types_compte t on t.id = u.type_compte_id
    where s.id = fg.session_courante() and s.fermee_le is null and u.actif and t.actif
      and (s.origine <> 'CLAUDE' or (fg.claude_allume() and exists (select 1 from fg.droits d where d.code = p_droit and d.permis_claude)))
      and (t.est_admin or exists (select 1 from fg.types_compte_droits d
                                  where d.type_compte_id = t.id and d.droit_code = p_droit)))
$$;

-- Éteindre le module ferme tout de suite les sessions Claude en cours.
create function fg.claude_eteint() returns trigger
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  if new.code = 'claude' and old.actif and not new.actif then
    update fg.sessions set fermee_le = now() where origine = 'CLAUDE' and fermee_le is null;
  end if;
  return new;
end $$;
create trigger claude_eteint after update of actif on fg.modules for each row execute function fg.claude_eteint();

-- Le journal dit quand une action a été faite par Claude.
create or replace function fg.ecrire_journal(p_objet_type text, p_objet_id bigint, p_operation text, p_resume text, p_details jsonb)
returns void language sql security definer set search_path = fg, pg_temp as $$
  insert into fg.journal (utilisateur_id, utilisateur_login, session_id, objet_type, objet_id, operation, resume, details)
  select u.id,
         coalesce(u.login || case when s.origine = 'CLAUDE' then ' (via Claude)' else '' end, 'SYSTEME:' || session_user),
         fg.session_courante(), p_objet_type, p_objet_id, p_operation, p_resume, p_details
  from (select 1) x
  left join fg.sessions s on s.id = fg.session_courante()
  left join fg.utilisateurs u on u.id = s.utilisateur_id
$$;
