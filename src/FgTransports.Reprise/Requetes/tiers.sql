-- Requête de lecture Winfret prévue par défaut. Les noms de colonnes de Winfret sont à confirmer avec
-- l'analyse de la base (bouton « Analyser la base Winfret ») ; une version adaptée se règle dans
-- Paramètres > Reprise Winfret : requêtes, sans changer le logiciel. Lecture seule : SELECT uniquement.
SELECT Code AS cle, Code AS code, Nom AS raison_sociale,
       Adresse1 AS adresse1, Adresse2 AS adresse2, Adresse3 AS adresse3, CP AS code_postal, Ville AS ville, Pays AS pays,
       Tel AS telephone, Portable AS portable, Fax AS fax, Email AS email,
       Siren AS siren, TVA_Intra AS tva_intra, Contact AS contact,
       Memo_Interne AS memo_interne, Memo_BL AS info_documents, Ref_Sur_Facture AS ref_facture_obligatoire,
       Cpt_cgen AS compte_general_client, Cpt_Cauxil AS compte_auxiliaire_client,
       Cpt_Fgen AS compte_general_fournisseur, Cpt_Fauxil AS compte_auxiliaire_fournisseur,
       Latitude AS latitude, Longitude AS longitude,
       CASE WHEN Etat_Tiers IN ('I', 'INACTIF', '0') THEN 0 ELSE 1 END AS actif,
       Date_C AS date_creation
FROM Tiers
