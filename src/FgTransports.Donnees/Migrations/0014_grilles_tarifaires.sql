-- =====================================================================================================
-- FG Transports — Lot 10 — Module « Grilles tarifaires » (prix de vente proposé dans la préfacturation).
-- Règles (validées par Ludovic) :
--   * le prix dépend du DÉPARTEMENT DE LIVRAISON et du NOMBRE DE PALETTES ;
--   * prix forfaitaire par tranche de palettes (ex. 1, 2, 3-4, 5-6) ;
--   * une grille générale et des grilles propres à certains clients : la grille du client passe avant
--     (si elle n'a pas de prix pour ce département et cette tranche, la grille générale prend le relais) ;
--   * le nombre de palettes = somme (quantité × équivalent palettes de l'emballage), arrondie au-dessus ;
--   * hors grille : aucun prix proposé ;
--   * le prix est proposé dans la ligne Transport, modifiable ; vente seulement (pas d'achat).
-- =====================================================================================================

-- ---------------------------------------------------------------------- équivalent palettes des emballages
alter table fg.emballages add column equivalent_palettes numeric(6,2) not null default 1 check (equivalent_palettes >= 0);
update fg.emballages set equivalent_palettes = 0 where code = 'COLIS';

-- ---------------------------------------------------------------------- grilles
create table fg.grilles_tarifaires (
  id bigint generated always as identity primary key,
  nom text not null,
  client_id bigint references fg.tiers,          -- vide = grille générale
  valable_du date,                                -- vide = depuis toujours
  valable_au date,                                -- vide = sans fin
  commentaire text,
  actif boolean not null default true,
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz,
  check (valable_au is null or valable_du is null or valable_au >= valable_du)
);
create index on fg.grilles_tarifaires (client_id);

create table fg.grilles_tarifaires_tranches (
  id bigint generated always as identity primary key,
  grille_id bigint not null references fg.grilles_tarifaires on delete cascade,
  palettes_min int not null check (palettes_min >= 1),
  palettes_max int not null,
  ordre int not null default 0,
  check (palettes_max >= palettes_min)
);
create index on fg.grilles_tarifaires_tranches (grille_id);

create table fg.grilles_tarifaires_prix (
  id bigint generated always as identity primary key,
  grille_id bigint not null references fg.grilles_tarifaires on delete cascade,
  tranche_id bigint not null references fg.grilles_tarifaires_tranches on delete cascade,
  departement text not null check (departement ~ '^([0-9]{2}|2A|2B|97[0-9]|98[0-9])$'),
  prix numeric(12,2) not null check (prix >= 0),
  unique (tranche_id, departement)
);
create index on fg.grilles_tarifaires_prix (grille_id, departement);

-- Lecture pour tous ; l'écriture passe uniquement par fg.grille_enregistrer / fg.grille_supprimer (droit tarifs.gerer).
-- L'en-tête est journalisé et signalé en temps réel (sa version change à chaque enregistrement) ; tranches et prix
-- sont réécrits en bloc avec lui, sans journal ligne à ligne (des centaines de prix par grille).
call fg.equiper_table('fg.grilles_tarifaires', p_lecture_seule => true);
alter table fg.grilles_tarifaires_tranches enable row level security;
alter table fg.grilles_tarifaires_prix enable row level security;
create policy session_valide on fg.grilles_tarifaires_tranches to fg_app using ((select fg.session_valide()));
create policy session_valide on fg.grilles_tarifaires_prix to fg_app using ((select fg.session_valide()));
grant select on fg.grilles_tarifaires_tranches, fg.grilles_tarifaires_prix to fg_app, fg_sauvegarde;

-- ---------------------------------------------------------------------- droits, module, paramètres
insert into fg.droits (code, libelle, ecran, ordre) values
  ('tarifs.gerer', 'Créer et modifier les grilles tarifaires', 'Grilles tarifaires', 900);
insert into fg.types_compte_droits (type_compte_id, droit_code)
select t.id, 'tarifs.gerer' from fg.types_compte t where t.nom in ('Compta', 'Direction')
on conflict do nothing;

insert into fg.modules (code, libelle, description, actif) values
  ('grilles_tarifaires', 'Grilles tarifaires', 'Propose le prix de vente de la ligne Transport d''après le département de livraison et le nombre de palettes', true)
on conflict (code) do nothing;

insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('tarif.article_transport', '301', 'Grilles tarifaires : code de l''article de la ligne dont le prix est proposé', 'Facturation');

-- ---------------------------------------------------------------------- enregistrement d'une grille (en une fois)
-- p_tranches : [{"min":1,"max":1}, {"min":3,"max":4}, …] dans l'ordre d'affichage.
-- p_prix : [{"departement":"33","tranche":0,"prix":45.00}, …] où « tranche » est la position dans p_tranches.
-- p_version : la version lue (contrôle : personne n'a modifié la grille entre-temps) ; 0 pour une nouvelle grille.
create function fg.grille_enregistrer(p_id bigint, p_version int, p_nom text, p_client bigint, p_du date, p_au date,
                                      p_actif boolean, p_commentaire text, p_tranches jsonb, p_prix jsonb)
returns bigint
language plpgsql security definer set search_path = fg, pg_temp as $$
declare gid bigint := p_id; v int; ids bigint[] := '{}'; t jsonb; tid bigint; i int := 0; autre text;
begin
  perform fg.exiger('tarifs.gerer', 'Vous n''avez pas le droit de modifier les grilles tarifaires.');
  if coalesce(trim(p_nom), '') = '' then
    raise exception using errcode = 'FG001', message = 'Donnez un nom à la grille.';
  end if;
  if p_du is not null and p_au is not null and p_au < p_du then
    raise exception using errcode = 'FG001', message = 'La date de fin de validité doit suivre la date de début.';
  end if;
  if jsonb_array_length(coalesce(p_tranches, '[]')) = 0 then
    raise exception using errcode = 'FG001', message = 'Indiquez au moins une tranche de palettes.';
  end if;
  -- Les tranches ne doivent pas se chevaucher.
  if exists (select 1 from jsonb_array_elements(p_tranches) a, jsonb_array_elements(p_tranches) b
             where a <> b and (a->>'min')::int <= (b->>'max')::int and (b->>'min')::int <= (a->>'max')::int) then
    raise exception using errcode = 'FG001', message = 'Deux tranches de palettes se chevauchent.';
  end if;
  -- Une seule grille active à la fois pour un même client (ou pour la grille générale) sur une même période.
  if p_actif then
    select g.nom into autre from fg.grilles_tarifaires g
    where g.actif and g.id is distinct from p_id and g.client_id is not distinct from p_client
      and coalesce(g.valable_du, '-infinity'::date) <= coalesce(p_au, 'infinity'::date)
      and coalesce(p_du, '-infinity'::date) <= coalesce(g.valable_au, 'infinity'::date)
    limit 1;
    if autre is not null then
      raise exception using errcode = 'FG001',
        message = format('La grille « %s » est déjà valable sur cette période pour %s. Changez les dates de validité ou désactivez l''une des deux.',
                         autre, case when p_client is null then 'la grille générale' else 'ce client' end);
    end if;
  end if;

  if gid is null or gid = 0 then
    insert into fg.grilles_tarifaires (nom, client_id, valable_du, valable_au, actif, commentaire)
    values (trim(p_nom), p_client, p_du, p_au, p_actif, nullif(trim(p_commentaire), '')) returning id into gid;
  else
    select version into v from fg.grilles_tarifaires where id = gid for update;
    if v is null then
      raise exception using errcode = 'FG001', message = 'Cette grille a été supprimée par quelqu''un d''autre.';
    end if;
    if v <> p_version then
      raise exception using errcode = 'FG006', message = 'Cette grille a été modifiée par quelqu''un d''autre pendant que vous l''aviez ouverte. Rien n''a été enregistré : rouvrez-la, puis refaites vos changements.';
    end if;
    update fg.grilles_tarifaires set nom = trim(p_nom), client_id = p_client, valable_du = p_du, valable_au = p_au,
           actif = p_actif, commentaire = nullif(trim(p_commentaire), '')
    where id = gid;
    delete from fg.grilles_tarifaires_tranches where grille_id = gid;  -- les prix partent avec (cascade)
  end if;

  for t in select value from jsonb_array_elements(p_tranches) loop
    insert into fg.grilles_tarifaires_tranches (grille_id, palettes_min, palettes_max, ordre)
    values (gid, (t->>'min')::int, (t->>'max')::int, i) returning id into tid;
    ids := ids || tid;
    i := i + 1;
  end loop;

  insert into fg.grilles_tarifaires_prix (grille_id, tranche_id, departement, prix)
  select gid, ids[(p->>'tranche')::int + 1], upper(trim(p->>'departement')), (p->>'prix')::numeric
  from jsonb_array_elements(coalesce(p_prix, '[]')) p
  where p->>'prix' is not null;
  return gid;
end $$;

create function fg.grille_supprimer(p_id bigint) returns void
language plpgsql security definer set search_path = fg, pg_temp as $$
begin
  perform fg.exiger('tarifs.gerer', 'Vous n''avez pas le droit de modifier les grilles tarifaires.');
  delete from fg.grilles_tarifaires where id = p_id;
end $$;

-- ---------------------------------------------------------------------- prix proposé
-- Cherche d'abord dans la grille du client valable à la date, puis dans la grille générale valable à la date.
-- Rien si le module est désactivé, si le département ou le nombre de palettes manque, ou si l'envoi est hors grille.
create function fg.tarif_proposer(p_donneur bigint, p_departement text, p_palettes int, p_date date)
returns table (prix numeric, grille_id bigint, grille_nom text, grille_client boolean, palettes_min int, palettes_max int)
language sql stable security definer set search_path = fg, pg_temp as $$
  select p.prix, g.id, g.nom, g.client_id is not null, t.palettes_min, t.palettes_max
  from fg.grilles_tarifaires g
  join fg.grilles_tarifaires_tranches t on t.grille_id = g.id
  join fg.grilles_tarifaires_prix p on p.tranche_id = t.id
  where exists (select 1 from fg.modules m where m.code = 'grilles_tarifaires' and m.actif)
    and g.actif
    and (g.client_id = p_donneur or g.client_id is null)
    and coalesce(p_date, current_date) between coalesce(g.valable_du, '-infinity'::date) and coalesce(g.valable_au, 'infinity'::date)
    and p.departement = upper(trim(p_departement))
    and p_palettes between t.palettes_min and t.palettes_max
  order by (g.client_id is null), g.valable_du desc nulls last
  limit 1
$$;

revoke all on function fg.grille_enregistrer(bigint, int, text, bigint, date, date, boolean, text, jsonb, jsonb),
  fg.grille_supprimer(bigint), fg.tarif_proposer(bigint, text, int, date) from public;
grant execute on function fg.grille_enregistrer(bigint, int, text, bigint, date, date, boolean, text, jsonb, jsonb),
  fg.grille_supprimer(bigint), fg.tarif_proposer(bigint, text, int, date) to fg_app;
