-- L'administrateur (droit utilisateurs.gerer) peut débloquer un compte bloqué après des erreurs de mot de passe.
create function fg.debloquer_utilisateur(p_utilisateur_id bigint) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  if session_user = 'fg_app' and not fg.a_droit('utilisateurs.gerer') then
    raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit de gérer les utilisateurs.';
  end if;
  update fg.utilisateurs set echecs_connexion = 0, bloque_jusqu_a = null where id = p_utilisateur_id;
  perform fg.ecrire_journal('utilisateurs', p_utilisateur_id, 'DEBLOCAGE', 'Compte débloqué par un administrateur', null);
end $$;
grant execute on function fg.debloquer_utilisateur(bigint) to fg_app;
