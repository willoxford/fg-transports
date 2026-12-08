-- Requête de lecture Winfret prévue par défaut. Les noms de colonnes de Winfret sont à confirmer avec
-- l'analyse de la base (bouton « Analyser la base Winfret ») ; une version adaptée se règle dans
-- Paramètres > Reprise Winfret : requêtes, sans changer le logiciel. Lecture seule : SELECT uniquement.
SELECT d.Dossier AS cle, d.Dossier AS numero, d.Agence AS agence, d.Sens AS sens, d.Service AS service, d.Terme AS terme,
       d.DO_Code AS donneur_code,
       d.Exp_Code AS expediteur_code, d.Exp_Nom AS exp_nom, d.Exp_Adresse1 AS exp_adresse1, d.Exp_CP AS exp_cp, d.Exp_Ville AS exp_ville, d.Exp_Pays AS exp_pays,
       d.Des_Code AS destinataire_code, d.Des_Nom AS des_nom, d.Des_Adresse1 AS des_adresse1, d.Des_CP AS des_cp, d.Des_Ville AS des_ville, d.Des_Pays AS des_pays,
       d.Qte AS quantite, d.Poids AS poids_kg, d.MetreL AS ml,
       d.Enl_Date AS date_enlevement, d.Enl_Imperatif AS imperatif_enlevement, d.Enl_Ref AS ref_enlevement,
       d.Liv_Date AS date_livraison, d.Liv_Ref AS ref_livraison,
       d.Enl_Ontruck AS enl_on_truck, d.DelivOnTruck AS liv_on_truck, d.Enl_Transbordement AS transbordement,
       d.Enl_Transporteur AS enlevement_par_code, d.Liv_Transporteur AS livraison_par_code,
       d.Evenement AS statut, d.Date_C AS date_creation
FROM Dossiers d
