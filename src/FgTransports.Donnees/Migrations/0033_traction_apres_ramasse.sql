-- Parcours d'un dossier STANDARD (Ludovic, 14/12/2026) : il arrive d'abord en ramasse. La traction n'apparaît dans le
-- planning du quai qu'une fois la ramasse groupée ; la livraison, une fois la traction groupée (déjà en place).
-- Sans ramasse à faire par nous (on truck, ou enlèvement sous-traité en transbordement), la traction apparaît tout de suite.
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
            and exists (select 1 from fg.etapes r where r.dossier_id = v.dossier_id and r.nature = 'RAMASSE' and r.groupage_id is null));
