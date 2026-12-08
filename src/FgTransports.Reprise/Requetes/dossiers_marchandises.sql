-- Requête de lecture Winfret prévue par défaut. Les noms de colonnes de Winfret sont à confirmer avec
-- l'analyse de la base (bouton « Analyser la base Winfret ») ; une version adaptée se règle dans
-- Paramètres > Reprise Winfret : requêtes, sans changer le logiciel. Lecture seule : SELECT uniquement.
SELECT Dossier AS dossier_cle, Ligne AS ordre, Qte AS quantite, Emballage AS emballage, Designation AS description
FROM Dossiers_Detail
