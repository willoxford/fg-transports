-- =====================================================================================================
-- FG Transports — Lot 1 — Valeurs de départ. Toutes sont modifiables dans l'écran Paramètres.
-- =====================================================================================================

-- Catalogue des droits du lot 1 (les lots suivants ajouteront les leurs).
insert into fg.droits (code, libelle, ecran, ordre) values
  ('tiers.consulter',      'Consulter les tiers',                          'Tiers', 10),
  ('tiers.creer',          'Créer un tiers',                               'Tiers', 20),
  ('tiers.modifier',       'Modifier un tiers',                            'Tiers', 30),
  ('tiers.supprimer',      'Supprimer un tiers',                           'Tiers', 40),
  ('tiers.fusionner',      'Fusionner deux tiers',                         'Tiers', 50),
  ('tiers.rib',            'Voir et modifier les RIB',                     'Tiers', 60),
  ('parametres.modifier',  'Modifier les paramètres',                      'Paramètres', 100),
  ('utilisateurs.gerer',   'Gérer les utilisateurs et les droits',         'Paramètres', 110),
  ('sauvegardes.gerer',    'Régler et lancer les sauvegardes',             'Paramètres', 120),
  ('journal.consulter',    'Consulter le journal d''audit',                'Journal', 200),
  ('export.excel',         'Exporter les listes vers Excel',               'Listes', 300);

insert into fg.types_compte (nom, est_admin, ordre) values
  ('Administrateur', true, 1), ('Compta', false, 2), ('Secrétariat', false, 3), ('Exploitation', false, 4);

insert into fg.types_compte_droits (type_compte_id, droit_code)
select t.id, d.code from fg.types_compte t
cross join (values ('tiers.consulter'), ('tiers.creer'), ('tiers.modifier'), ('tiers.rib'), ('export.excel')) d(code)
where t.nom in ('Compta', 'Secrétariat');

insert into fg.types_compte_droits (type_compte_id, droit_code)
select t.id, d.code from fg.types_compte t
cross join (values ('tiers.consulter'), ('tiers.creer'), ('tiers.modifier'), ('export.excel')) d(code)
where t.nom = 'Exploitation';

insert into fg.pays (code, nom, union_europeenne) values
  ('FR', 'France', true), ('BE', 'Belgique', true), ('LU', 'Luxembourg', true), ('DE', 'Allemagne', true),
  ('NL', 'Pays-Bas', true), ('ES', 'Espagne', true), ('IT', 'Italie', true), ('PT', 'Portugal', true),
  ('AT', 'Autriche', true), ('IE', 'Irlande', true), ('DK', 'Danemark', true), ('SE', 'Suède', true),
  ('FI', 'Finlande', true), ('PL', 'Pologne', true), ('CZ', 'Tchéquie', true), ('SK', 'Slovaquie', true),
  ('SI', 'Slovénie', true), ('HR', 'Croatie', true), ('HU', 'Hongrie', true), ('RO', 'Roumanie', true),
  ('BG', 'Bulgarie', true), ('GR', 'Grèce', true), ('EE', 'Estonie', true), ('LV', 'Lettonie', true),
  ('LT', 'Lituanie', true), ('CY', 'Chypre', true), ('MT', 'Malte', true),
  ('CH', 'Suisse', false), ('GB', 'Royaume-Uni', false), ('MC', 'Monaco', false), ('AD', 'Andorre', false),
  ('NO', 'Norvège', false), ('MA', 'Maroc', false);

insert into fg.taux_tva (code, libelle, taux, mention, ordre) values
  ('TVA20', 'TVA 20 %', 20.00, null, 1),
  ('TVA10', 'TVA 10 %', 10.00, null, 2),
  ('TVA55', 'TVA 5,5 %', 5.50, null, 3),
  ('AUTOLIQ', 'Autoliquidation (client professionnel UE)', 0.00, 'Autoliquidation — TVA due par le preneur (art. 196 de la directive 2006/112/CE)', 4),
  ('EXO', 'Exonéré', 0.00, null, 5);

insert into fg.articles (code, libelle, taux_tva_id, ordre)
select a.code, a.libelle, (select id from fg.taux_tva where code = 'TVA20'), a.ordre
from (values ('301', 'TRANSPORT / FREIGHT', 1), ('328', 'HAYON', 2), ('319', 'FRAIS ADMINISTRATIFS / DOSSIER', 3),
             ('999', 'HAUSSE GASOIL', 4)) a(code, libelle, ordre);

-- Métrage linéaire : palette 80x120 = 0,40 ml (validé). Les autres valeurs sont à confirmer par Ludovic.
insert into fg.emballages (code, libelle, ml_unitaire, consigne, ordre) values
  ('PAL80120',  'Palette 80x120', 0.400, false, 1),
  ('PAL100120', 'Palette 100x120', 0.500, false, 2),
  ('PALGERB',   'Palette gerbée 80x120', 0.200, false, 3),
  ('PALEUR',    'Palette consignée (Europe) 80x120', 0.400, true, 4),
  ('BIGBAG',    'Big bag', 0.400, false, 5),
  ('COLIS',     'Colis', 0.000, false, 6);

insert into fg.types_vehicule (code, libelle, est_remorque, ordre) values
  ('TRACTEUR', 'Tracteur', false, 1), ('SEMI', 'Semi-remorque', true, 2), ('PORTEUR', 'Porteur', false, 3);

insert into fg.profils_co2 (libelle, indice, par_defaut) values
  ('Ensemble articulé 40 t PTRA marchandises diverses / longue distance', 86, true);

insert into fg.modes_reglement (code, libelle, ordre) values
  ('VIR', 'Virement', 1), ('CHQ', 'Chèque', 2), ('LCR', 'LCR', 3), ('PRLV', 'Prélèvement', 4);

insert into fg.numerotations (code, libelle, prefixe, prochain) values
  ('DOSSIER', 'Dossiers (D-ROUTE)', '', 10600001),
  ('GROUPAGE', 'Groupages (G-ROUTE)', '', 11500001),
  ('FACTURE', 'Factures clients', '', 1);

insert into fg.modules (code, libelle, description) values
  ('fairfret',        'Fairfret',                  'Grilles tarifaires et juste prix'),
  ('saisie_ia',       'Saisie des commandes par IA', 'Lecture automatique des commandes reçues'),
  ('edi',             'EDI',                       'Échange de données avec les clients'),
  ('dispatch_auto',   'Dispatch automatique',      'Proposition de tournées'),
  ('envoi_cmr',       'Envoi automatique des CMR', 'Envoi des CMR signées aux clients'),
  ('sms_prevenance',  'SMS de prévenance',         'Prévenir les destinataires avant livraison'),
  ('indice_cnr',      'Indice gasoil CNR',         'Récupération automatique de l''indice gasoil');

insert into fg.categories_documents (code, libelle, ordre) values
  ('COMMANDE_CLIENT', 'Commande du client', 1),
  ('CMR_SIGNEE', 'CMR signée', 2),
  ('FACTURE_FOURNISSEUR', 'Facture de sous-traitant', 3),
  ('AUTRE', 'Autre document', 9);

insert into fg.parametres (cle, valeur, libelle, groupe) values
  ('code_tiers.mots_ignores', 'SARL, SAS, SASU, SA, EURL, SNC, SCI, GIE, EI, STE, SOCIETE, ETS, ETABLISSEMENTS',
   'Mots ignorés en tête de la raison sociale pour proposer le code tiers', 'Tiers'),
  ('documents.dossier', '', 'Dossier partagé du serveur où sont rangés les documents joints (ex. \\SERVEUR\FgTransports\Documents)', 'Documents');

insert into fg.societes (raison_sociale, forme_juridique, adresse1, code_postal, ville, pays_code, telephone, email,
                         capital, ape, siren, siret, tva_intra, par_defaut)
values ('TRANSPORTS MAZZARIOL', 'SAS', '3 rue des Acacias', '33210', 'Mazères', 'FR', '05 57 31 14 80',
        'logistique33@transportsmazzariol.fr', '110 000 €', '4941A', '347674857', '34767485700046', 'FR94347574857', true);

insert into fg.tiers (code, raison_sociale, adresse1, code_postal, ville, telephone, email, est_agence, est_correspondant)
values ('MAZZA33CAZ', 'TRANSPORTS MAZZARIOL', '3 rue des Acacias', '33210', 'Mazères', '05 57 31 14 80',
        'logistique33@transportsmazzariol.fr', true, false),
       ('MAZZA59VIL', 'TRANSPORTS MAZZARIOL', '390 rue du Calvaire', '59810', 'Lesquin', null, null, true, false),
       ('RELAI45ORL', 'RELAIS D''ORLÉANS', null, '45000', 'Orléans', null, null, false, true);
update fg.tiers set adresse2 = 'CRT 1' where code = 'MAZZA59VIL';

insert into fg.agences (code, nom, societe_id, tiers_id, ordre)
select 'SUD', 'Agence Sud — Mazères', (select id from fg.societes where par_defaut), (select id from fg.tiers where code = 'MAZZA33CAZ'), 1
union all
select 'NORD', 'Agence Nord — Lesquin', (select id from fg.societes where par_defaut), (select id from fg.tiers where code = 'MAZZA59VIL'), 2;

insert into fg.sauvegarde_parametres (horaires, retention_jours) values ('12:30 ; 18:00 ; 02:00', 30);
