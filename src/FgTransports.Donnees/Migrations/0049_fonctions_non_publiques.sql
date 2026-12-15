-- 0049 — Plus aucune fonction de la base appelable par « tout le monde » (version 1.42.0).
--
-- Le réglage posé à l'installation (« alter default privileges … in schema fg revoke execute … from public »)
-- n'avait aucun effet : PostgreSQL ne retire pas, schéma par schéma, un droit donné de façon générale.
-- Les fonctions créées après la migration 0001 restaient donc appelables par tous les comptes de la base.
--
-- 1. Le retrait devient général pour le propriétaire (fait ici, et non à l'installation, pour qu'une base neuve et une
--    base mise à jour arrivent au même résultat) : les fonctions créées à l'avenir ne seront appelables
--    que par les comptes à qui une migration les donne nommément.
alter default privileges for role fg_proprietaire revoke execute on functions from public;

-- 2. Le logiciel garde exactement ce qu'il pouvait appeler : on lui donne nommément chaque fonction
--    qui était ouverte à tous (sauf les fonctions de déclencheur, que personne n'appelle directement).
do $$
declare f regprocedure;
begin
  for f in select p.oid::regprocedure from pg_proc p
            where p.pronamespace = 'fg'::regnamespace and p.prokind = 'f'
              and has_function_privilege('public', p.oid, 'execute')
              and pg_get_function_result(p.oid) is distinct from 'trigger' loop
    execute format('grant execute on function %s to fg_app', f);
  end loop;
end $$;

-- 3. Puis on ferme à tous les autres (service de sauvegarde compris, qui a ses propres droits nommés).
--    Les procédures (outils internes des migrations) ne sont données à personne.
revoke execute on all functions in schema fg from public;
revoke execute on all procedures in schema fg from public;
