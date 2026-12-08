-- Requête de lecture Winfret prévue par défaut. Les noms de colonnes de Winfret sont à confirmer avec
-- l'analyse de la base (bouton « Analyser la base Winfret ») ; une version adaptée se règle dans
-- Paramètres > Reprise Winfret : requêtes, sans changer le logiciel. Lecture seule : SELECT uniquement.
SELECT Facture AS facture_cle, Ligne AS ordre, Dossier AS dossier_cle, Dossier AS dossier_numero, Article AS article,
       Libelle AS libelle, Qte AS quantite, PU AS prix_unitaire, Montant_HT AS montant_ht, Taux_TVA AS taux_tva
FROM Factures_Detail
