-- Version 1.37.0 — Paramétrage de la première connexion (demande de Ludovic, 14/12/2026).
-- Chaque compte hors administrateur voit, à sa première connexion, une fenêtre rapide pour régler SON compte
-- (coordonnées, taille d'affichage, plannings, imprimantes). L'administrateur peut la faire revenir pour un utilisateur.

alter table fg.utilisateurs add column parametrage_fait_le timestamptz;
grant select (parametrage_fait_le) on fg.utilisateurs to fg_app;

-- Faut-il proposer le paramétrage à l'utilisateur connecté ? Jamais pour un administrateur.
create function fg.parametrage_a_faire() returns boolean
language sql stable security definer set search_path = fg, pg_temp as $$
  select u.parametrage_fait_le is null and not t.est_admin
    from fg.utilisateurs u join fg.types_compte t on t.id = u.type_compte_id
   where u.id = fg.utilisateur_courant()
$$;

-- L'utilisateur enregistre ses propres coordonnées (et seulement les siennes) ; le paramétrage est noté comme fait.
create function fg.enregistrer_mon_compte(p_nom text, p_prenom text, p_telephone text, p_email text) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare v_id bigint := fg.utilisateur_courant();
begin
  if v_id is null then
    raise exception using errcode = 'FG005', message = 'Session non valide.';
  end if;
  if coalesce(btrim(p_nom), '') = '' then
    raise exception using errcode = 'FG008', message = 'Le nom est obligatoire.';
  end if;
  if coalesce(btrim(p_email), '') <> '' and btrim(p_email) !~ '^[^@\s]+@[^@\s]+\.[^@\s]+$' then
    raise exception using errcode = 'FG008', message = format('L''adresse e-mail « %s » n''est pas valable.', btrim(p_email));
  end if;
  update fg.utilisateurs
     set nom = btrim(p_nom), prenom = nullif(btrim(p_prenom), ''), telephone = nullif(btrim(p_telephone), ''),
         email = nullif(btrim(p_email), ''), parametrage_fait_le = now()
   where id = v_id;
  perform fg.ecrire_journal('utilisateurs', v_id, 'PARAMETRAGE', 'Paramétrage de son compte enregistré par l''utilisateur', null);
end $$;

-- L'administrateur fait revenir la fenêtre de paramétrage à la prochaine connexion de l'utilisateur.
create function fg.reinitialiser_parametrage(p_utilisateur_id bigint) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  if session_user = 'fg_app' and not fg.a_droit('utilisateurs.gerer') then
    raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit de gérer les utilisateurs.';
  end if;
  update fg.utilisateurs set parametrage_fait_le = null where id = p_utilisateur_id;
  perform fg.ecrire_journal('utilisateurs', p_utilisateur_id, 'PARAMETRAGE',
    'Paramétrage de la première connexion à refaire (demandé par un administrateur)', null);
end $$;

revoke all on function fg.parametrage_a_faire(), fg.enregistrer_mon_compte(text, text, text, text),
  fg.reinitialiser_parametrage(bigint) from public;
grant execute on function fg.parametrage_a_faire(), fg.enregistrer_mon_compte(text, text, text, text),
  fg.reinitialiser_parametrage(bigint) to fg_app;
