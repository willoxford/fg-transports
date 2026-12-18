-- Journal des modifications (chantier validé par Ludovic le 18/12/2026) : les prix des grilles tarifaires.
-- Factures, avoirs, règlements, hausses gasoil, dossiers (prix de vente et d'achat, sous-traitant) et factures
-- fournisseurs étaient déjà tracés. Les grilles ne gardaient que leur en-tête (nom, client, dates) : un prix changé dans
-- la matrice ne laissait aucune trace, car l'enregistrement remplace toutes les cases. On note maintenant, à chaque
-- enregistrement, chaque prix ajouté, changé ou retiré (avant → après), et tous les prix d'une grille supprimée.

-- Les prix d'une grille, sous la forme { "1-5 palettes / 33": 78.50, ... }.
create function fg.grille_prix_instantane(p_grille bigint) returns jsonb
language sql stable security definer set search_path = fg, pg_temp as $$
  select coalesce(jsonb_object_agg(format('%s-%s palettes / %s', t.palettes_min, t.palettes_max, p.departement), p.prix), '{}')
    from fg.grilles_tarifaires_prix p join fg.grilles_tarifaires_tranches t on t.id = p.tranche_id
   where p.grille_id = p_grille
$$;
revoke all on function fg.grille_prix_instantane(bigint) from public;

alter function fg.grille_enregistrer(bigint, integer, text, bigint, date, date, boolean, text, jsonb, jsonb)
  rename to grille_enregistrer_sans_journal;
revoke all on function fg.grille_enregistrer_sans_journal(bigint, integer, text, bigint, date, date, boolean, text, jsonb, jsonb)
  from public, fg_app;

create function fg.grille_enregistrer(p_id bigint, p_version integer, p_nom text, p_client bigint, p_du date, p_au date,
                                      p_actif boolean, p_commentaire text, p_tranches jsonb, p_prix jsonb) returns bigint
language plpgsql security definer set search_path = fg, pg_temp as $$
declare
  avant jsonb := case when coalesce(p_id, 0) > 0 then fg.grille_prix_instantane(p_id) else '{}' end;
  apres jsonb; ecarts jsonb; n int; gid bigint;
begin
  gid := fg.grille_enregistrer_sans_journal(p_id, p_version, p_nom, p_client, p_du, p_au, p_actif, p_commentaire, p_tranches, p_prix);
  apres := fg.grille_prix_instantane(gid);
  select jsonb_object_agg(k, jsonb_build_object('avant', avant -> k, 'apres', apres -> k)), count(*)
    into ecarts, n
    from (select jsonb_object_keys(avant) k union select jsonb_object_keys(apres)) cles
   where (avant -> k) is distinct from (apres -> k);
  if n > 0 then
    perform fg.ecrire_journal('grilles_tarifaires', gid, 'PRIX',
      format('Grille « %s » : %s prix %s', btrim(p_nom), n,
             case when avant = '{}' then 'saisi(s)' else 'ajouté(s), changé(s) ou retiré(s)' end),
      ecarts);
  end if;
  return gid;
end $$;
revoke all on function fg.grille_enregistrer(bigint, integer, text, bigint, date, date, boolean, text, jsonb, jsonb) from public;
grant execute on function fg.grille_enregistrer(bigint, integer, text, bigint, date, date, boolean, text, jsonb, jsonb) to fg_app;

create or replace function fg.grille_supprimer(p_id bigint) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare prix jsonb; nom text;
begin
  perform fg.exiger('tarifs.gerer', 'Vous n''avez pas le droit de modifier les grilles tarifaires.');
  select g.nom into nom from fg.grilles_tarifaires g where g.id = p_id;
  if nom is null then return; end if;
  prix := fg.grille_prix_instantane(p_id);
  delete from fg.grilles_tarifaires where id = p_id;
  perform fg.ecrire_journal('grilles_tarifaires', p_id, 'PRIX',
    format('Grille « %s » supprimée avec ses %s prix', nom, (select count(*) from jsonb_object_keys(prix))), prix);
end $$;
