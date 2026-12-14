-- 1.32.2 — Retour de test n°46 (14/12/2026) : noms des plannings voulus par Ludovic.
-- Distribution Bordeaux, Distribution Lille, Traction vers Bordeaux, Traction vers Lille, Affrètement.
-- Les codes ne changent pas ; les noms restent modifiables dans Paramètres.
update fg.types_planning set libelle = 'Distribution Bordeaux' where code = '01';
update fg.types_planning set libelle = 'Distribution Lille' where code = '02';
update fg.types_planning set libelle = 'Traction vers Bordeaux' where code = '03';
update fg.types_planning set libelle = 'Traction vers Lille' where code = '04';
update fg.types_planning set libelle = 'Affrètement' where code = '05';
