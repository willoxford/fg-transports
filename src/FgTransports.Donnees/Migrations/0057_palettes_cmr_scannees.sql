-- Retour de debug n°33 : palettes Europe lues sur les CMR scannées.
-- Au rangement d'une CMR, les 4 cases (Chargées, Rendues, Livrées, Reçues) sont lues sur le scan. Une lecture sûre
-- remplit la grille palettes du dossier ; tout doute (rature, écriture illisible, deux nombres, nombre différent de celui
-- imprimé ou déjà saisi) part dans la liste « Palettes à vérifier », triée à la main lot par lot. Jamais d'écrasement
-- silencieux : une grille déjà saisie différente de la lecture n'est pas modifiée, elle est mise à vérifier.

create table if not exists fg.palettes_a_verifier (
  id bigint generated always as identity primary key,
  dossier_id bigint not null unique references fg.dossiers on delete cascade,
  -- Proposition de la lecture (null : illisible).
  chargees int check (chargees >= 0),
  rendues int check (rendues >= 0),
  livrees int check (livrees >= 0),
  recues int check (recues >= 0),
  doute text not null,
  -- Image du bandeau Palettes Europe du scan (PNG), null pour une CMR d'un autre modèle.
  image bytea,
  version int not null default 1,
  cree_par bigint, cree_le timestamptz not null default now(),
  modifie_par bigint, modifie_le timestamptz
);
call fg.equiper_table('fg.palettes_a_verifier', 'dossiers.modifier', 'palettes.saisir', 'palettes.saisir');

-- Résultat de la lecture d'une CMR au rangement. Retourne :
--   'RIEN'        aucune palette lue, aucune grille, dossier non consigné : rien à faire ;
--   'IDENTIQUE'   la grille déjà saisie correspond à la lecture ;
--   'ENREGISTRE'  grille créée depuis la lecture ;
--   'A_VERIFIER'  doute : le lot est mis dans « Palettes à vérifier ».
-- p_sure = false (ou p_doute non vide) : la lecture n'est pas sûre. p_lue = false : CMR d'un autre modèle, rien n'a pu
-- être lu ; seuls les dossiers « palettes consignées » sans grille sont alors mis à vérifier.
create or replace function fg.palettes_depuis_cmr(p_dossier bigint, p_lue boolean, p_sure boolean,
    p_chargees int, p_rendues int, p_livrees int, p_recues int, p_doute text, p_image bytea) returns text
language plpgsql security definer set search_path = fg, pg_temp as $$
declare
  d record;
  m record;
  v_doute text := nullif(trim(coalesce(p_doute, '')), '');
begin
  if session_user = 'fg_app' and not fg.a_droit('dossiers.modifier') then
    raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit de ranger les CMR.';
  end if;
  select id, numero, donneur_ordre_id, palettes_consignees into d from fg.dossiers where id = p_dossier;
  if not found then
    raise exception using errcode = 'FG010', message = 'Ce dossier n''existe plus.';
  end if;
  select * into m from fg.palettes_mouvements where dossier_id = p_dossier;

  if not p_lue then
    if m.id is not null or not d.palettes_consignees then return 'RIEN'; end if;
    v_doute := 'CMR d''un autre modèle : cases palettes non lues';
  elsif p_sure and v_doute is null then
    if m.id is not null then
      if (m.chargees, m.rendues, m.livrees, m.recues) = (p_chargees, p_rendues, p_livrees, p_recues) then return 'IDENTIQUE'; end if;
      v_doute := format('grille déjà saisie (%s chargées, %s rendues, %s livrées, %s reçues), différente du scan',
                        m.chargees, m.rendues, m.livrees, m.recues);
    elsif coalesce(p_chargees, 0) + coalesce(p_rendues, 0) + coalesce(p_livrees, 0) + coalesce(p_recues, 0) = 0
          and not d.palettes_consignees then
      return 'RIEN';
    elsif d.donneur_ordre_id is null then
      v_doute := 'le dossier n''a pas de donneur d''ordre';
    else
      insert into fg.palettes_mouvements (tiers_id, dossier_id, chargees, rendues, livrees, recues, commentaire)
      values (d.donneur_ordre_id, p_dossier, p_chargees, p_rendues, p_livrees, p_recues, 'Lu sur la CMR scannée');
      delete from fg.palettes_a_verifier where dossier_id = p_dossier;
      perform fg.ecrire_journal('dossiers', p_dossier, 'PALETTES_CMR', 'Palettes lues sur la CMR scannée',
        jsonb_build_object('chargees', p_chargees, 'rendues', p_rendues, 'livrees', p_livrees, 'recues', p_recues));
      return 'ENREGISTRE';
    end if;
  end if;

  insert into fg.palettes_a_verifier (dossier_id, chargees, rendues, livrees, recues, doute, image)
  values (p_dossier, p_chargees, p_rendues, p_livrees, p_recues, coalesce(v_doute, 'lecture incertaine'), p_image)
  on conflict (dossier_id) do update set chargees = excluded.chargees, rendues = excluded.rendues, livrees = excluded.livrees,
    recues = excluded.recues, doute = excluded.doute, image = excluded.image;
  return 'A_VERIFIER';
end $$;
revoke all on function fg.palettes_depuis_cmr(bigint, boolean, boolean, int, int, int, int, text, bytea) from public;
grant execute on function fg.palettes_depuis_cmr(bigint, boolean, boolean, int, int, int, int, text, bytea) to fg_app;

-- Validation à la main d'un lot à vérifier : la grille du dossier prend les valeurs choisies et le lot sort de la liste.
-- p_version_grille : version de la grille affichée (null s'il n'y en avait pas) ; si elle a changé entre-temps, refus.
create or replace function fg.valider_palettes_cmr(p_id bigint, p_version int, p_chargees int, p_rendues int,
    p_livrees int, p_recues int, p_version_grille int) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
declare
  a record;
  m record;
begin
  if session_user = 'fg_app' and not fg.a_droit('palettes.saisir') then
    raise exception using errcode = 'FG005', message = 'Vous n''avez pas le droit de saisir les palettes Europe.';
  end if;
  if least(p_chargees, p_rendues, p_livrees, p_recues) < 0 or p_chargees is null or p_rendues is null or p_livrees is null or p_recues is null then
    raise exception using errcode = 'FG010', message = 'Indiquez les 4 nombres de palettes (0 si la case est vide).';
  end if;
  select * into a from fg.palettes_a_verifier where id = p_id and version = p_version;
  if not found then
    raise exception using errcode = 'FG003', message = 'Ce lot a déjà été vérifié ou modifié par quelqu''un d''autre. Actualisez la liste.';
  end if;
  select * into m from fg.palettes_mouvements where dossier_id = a.dossier_id;
  if m.id is distinct from null and m.version is distinct from p_version_grille
     or m.id is null and p_version_grille is not null then
    raise exception using errcode = 'FG003', message = 'La grille palettes de ce dossier a été modifiée entre-temps. Actualisez la liste.';
  end if;
  if m.id is null then
    insert into fg.palettes_mouvements (tiers_id, dossier_id, chargees, rendues, livrees, recues, commentaire)
    select d.donneur_ordre_id, d.id, p_chargees, p_rendues, p_livrees, p_recues, 'CMR scannée vérifiée à la main'
    from fg.dossiers d where d.id = a.dossier_id;
  else
    update fg.palettes_mouvements set chargees = p_chargees, rendues = p_rendues, livrees = p_livrees, recues = p_recues
    where id = m.id;
  end if;
  delete from fg.palettes_a_verifier where id = p_id;
  perform fg.ecrire_journal('dossiers', a.dossier_id, 'PALETTES_CMR', 'Palettes de la CMR scannée vérifiées à la main',
    jsonb_build_object('chargees', p_chargees, 'rendues', p_rendues, 'livrees', p_livrees, 'recues', p_recues, 'doute', a.doute));
end $$;
revoke all on function fg.valider_palettes_cmr(bigint, int, int, int, int, int, int) from public;
grant execute on function fg.valider_palettes_cmr(bigint, int, int, int, int, int, int) to fg_app;
