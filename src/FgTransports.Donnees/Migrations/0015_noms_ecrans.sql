-- =====================================================================================================
-- FG Transports — Noms demandés par Ludovic : « D-ROUTE » devient « Dossiers », « G-ROUTE » devient « Groupages ».
-- =====================================================================================================
update fg.numerotations set libelle = 'Dossiers' where code = 'DOSSIER' and libelle = 'Dossiers (D-ROUTE)';
update fg.numerotations set libelle = 'Groupages' where code = 'GROUPAGE' and libelle = 'Groupages (G-ROUTE)';
