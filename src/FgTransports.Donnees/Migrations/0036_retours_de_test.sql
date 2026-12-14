-- 1.31.0 — Retours de test de Ludovic (14/12/2026), carnet docs/retours/2026-12-14-phase-de-test.md.

-- ---------------------------------------------------------------------- n°4 : description des marchandises par défaut
-- Pour tous les tiers ; quand le tiers est l'expéditeur d'un dossier, chaque nouvelle ligne de marchandise la reprend.
alter table fg.tiers add column description_marchandises text;

-- ---------------------------------------------------------------------- n°10 : sens par défaut d'un groupage
-- Un groupage créé depuis un planning prend le sens réglé sur ce planning (modifiable sur le groupage).
-- Réglage de départ : le sens que toutes les règles d'étapes du planning ont en commun, s'il y en a un.
alter table fg.types_planning add column sens_defaut_id bigint references fg.sens;
update fg.types_planning tp set sens_defaut_id = x.sens_id
  from (select type_planning_id, min(sens_id) as sens_id from fg.regles_etapes
         group by type_planning_id
        having count(distinct sens_id) = 1 and count(*) = count(sens_id)) x
 where x.type_planning_id = tp.id and tp.sens_defaut_id is null;

-- ---------------------------------------------------------------------- n°9 : archivage des dossiers
-- Archiver un dossier l'enlève seulement des plannings : il n'est ni groupé, ni modifié, ni changé de statut.
-- Table à part : un dossier facturé (verrouillé) s'archive aussi, sans toucher à sa fiche.
create table fg.dossiers_archives (
  id bigint generated always as identity primary key,
  dossier_id bigint not null unique references fg.dossiers on delete cascade,
  version int not null default 1, cree_par bigint, cree_le timestamptz not null default now(), modifie_par bigint, modifie_le timestamptz
);
call fg.equiper_table('fg.dossiers_archives', null, null, null, true);

insert into fg.droits (code, libelle, ecran, ordre) values
  ('dossiers.archiver', 'Archiver et désarchiver des dossiers (les enlève des plannings)', 'Dossiers', 455)
on conflict (code) do nothing;
insert into fg.types_compte_droits (type_compte_id, droit_code)
select type_compte_id, 'dossiers.archiver' from fg.types_compte_droits where droit_code = 'dossiers.modifier'
on conflict do nothing;

create function fg.archiver_dossiers(p_dossiers bigint[]) returns int
language plpgsql security definer set search_path = fg, pg_temp as $$
declare did bigint; n int := 0;
begin
  perform fg.exiger('dossiers.archiver', 'Vous n''avez pas le droit d''archiver des dossiers.');
  foreach did in array coalesce(p_dossiers, '{}') loop
    insert into fg.dossiers_archives (dossier_id) select did where exists (select 1 from fg.dossiers where id = did)
    on conflict (dossier_id) do nothing;
    if found then
      n := n + 1;
      perform fg.ecrire_journal('dossiers', did, 'ARCHIVAGE', 'Dossier archivé : retiré des plannings', null);
    end if;
  end loop;
  return n;
end $$;

create function fg.desarchiver_dossiers(p_dossiers bigint[]) returns int
language plpgsql security definer set search_path = fg, pg_temp as $$
declare did bigint; n int := 0;
begin
  perform fg.exiger('dossiers.archiver', 'Vous n''avez pas le droit de désarchiver des dossiers.');
  foreach did in array coalesce(p_dossiers, '{}') loop
    delete from fg.dossiers_archives where dossier_id = did;
    if found then
      n := n + 1;
      perform fg.ecrire_journal('dossiers', did, 'ARCHIVAGE', 'Dossier désarchivé : de retour dans les plannings', null);
    end if;
  end loop;
  return n;
end $$;

revoke all on function fg.archiver_dossiers(bigint[]), fg.desarchiver_dossiers(bigint[]) from public;
grant execute on function fg.archiver_dossiers(bigint[]), fg.desarchiver_dossiers(bigint[]) to fg_app;

-- Les plannings n'affichent plus les étapes des dossiers archivés (le reste de la vue est inchangé, cf. 0033).
create or replace view fg.v_planning with (security_invoker = true) as
select * from fg.v_etapes v
 where not (nature = 'RAMASSE' and enl_on_truck)
   and not (nature = 'LIVRAISON' and liv_on_truck)
   and not (transbordement and nature = 'RAMASSE' and enl_sous_traitant)
   and not (transbordement and nature = 'LIVRAISON' and liv_sous_traitant)
   and not (transbordement and nature = 'TRACTION' and (enl_sous_traitant or liv_sous_traitant))
   and not (nature = 'AFFRETEMENT' and enlevement_par_id is not null and livraison_par_id is not null)
   and not (nature = 'LIVRAISON' and traction_a_grouper and not (transbordement and enl_sous_traitant))
   and not (nature = 'TRACTION' and not enl_on_truck
            and exists (select 1 from fg.etapes r where r.dossier_id = v.dossier_id and r.nature = 'RAMASSE' and r.groupage_id is null))
   and not exists (select 1 from fg.dossiers_archives a where a.dossier_id = v.dossier_id);
