-- Retour de debug n°36 : clic droit sur un dossier > « Enlever de tous les groupages ».
-- Retire toutes les étapes du dossier de leurs groupages (ramasse, traction, livraison, affrètement), d'un seul coup,
-- pour un seul dossier à la fois. Mêmes règles que le retrait depuis la fiche groupage (fg.degrouper) : droit de modifier
-- les groupages, chauffeur posé par le groupage retiré du dossier.
create or replace function fg.degrouper_dossier(p_dossier bigint) returns int
language plpgsql security definer set search_path = fg, pg_temp as $$
declare
  v_etapes bigint[]; v_groupages text; v_numero text;
begin
  if session_user = 'fg_app' and not fg.a_droit('groupages.modifier') then
    raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit de modifier les groupages.';
  end if;
  select d.numero into v_numero from fg.dossiers d where d.id = p_dossier;
  if v_numero is null then
    raise exception using errcode = 'FG013', message = 'Ce dossier n''existe plus.';
  end if;
  select array_agg(e.id order by e.id), string_agg(distinct g.numero, ', ')
    into v_etapes, v_groupages
    from fg.etapes e join fg.groupages g on g.id = e.groupage_id
   where e.dossier_id = p_dossier;
  if v_etapes is null then
    return 0;
  end if;
  perform fg.degrouper(v_etapes);
  perform fg.ecrire_journal('dossiers', p_dossier, 'DEGROUPAGE',
    format('Dossier %s enlevé de tous ses groupages (%s)', v_numero, v_groupages), jsonb_build_object('etapes', v_etapes));
  return cardinality(v_etapes);
end $$;
revoke all on function fg.degrouper_dossier(bigint) from public;
grant execute on function fg.degrouper_dossier(bigint) to fg_app;
