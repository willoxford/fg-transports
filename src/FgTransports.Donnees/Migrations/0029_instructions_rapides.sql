-- Cases à cocher qui préremplissent les instructions d'un dossier (demande de Ludovic, 11/12/2026).
-- Paramétrables : libellé de la case, texte ajouté (« {date_livraison} » est remplacé par la date de livraison),
-- cochée d'office sur un nouveau dossier, ordre.
create table fg.instructions_rapides (
  id bigint generated always as identity primary key,
  code text not null unique,
  libelle text not null,
  texte text not null,
  coche_defaut boolean not null default false,
  ordre int not null default 0,
  actif boolean not null default true,
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz
);
call fg.equiper_table('fg.instructions_rapides', 'parametres.modifier', 'parametres.modifier', 'parametres.modifier');

insert into fg.instructions_rapides (code, libelle, texte, coche_defaut, ordre) values
  ('DATE_LIV', 'Date de livraison', 'LIVRAISON LE {date_livraison}', true, 1),
  ('PORTEUR', 'Porteur', 'PORTEUR', false, 2),
  ('HAYON', 'Hayon', 'HAYON', false, 3),
  ('TP', 'TP (transpalette)', 'TRANSPALETTE', false, 4);
