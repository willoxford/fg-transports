-- =====================================================================================================
-- FG Transports — Type de pièce jointe « Bon de livraison (BL) », demandé par Ludovic.
-- Comme les autres types, il se modifie dans Paramètres > Documents > Types de documents joints, et un statut
-- peut lui être associé (Paramètres > Statuts, colonne « Posé quand on joint »). Aucun statut par défaut.
-- =====================================================================================================
insert into fg.categories_documents (code, libelle, ordre)
select 'BL', 'Bon de livraison (BL)', 3
where not exists (select 1 from fg.categories_documents where code = 'BL');
