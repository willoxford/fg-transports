-- Requête de lecture Winfret prévue par défaut. Les noms de colonnes de Winfret sont à confirmer avec
-- l'analyse de la base (bouton « Analyser la base Winfret ») ; une version adaptée se règle dans
-- Paramètres > Reprise Winfret : requêtes, sans changer le logiciel. Lecture seule : SELECT uniquement.
SELECT Reglement AS cle, Client AS client_code, Date_Reglement AS date_reglement, Mode AS mode, Montant AS montant, Reference AS reference
FROM Reglements
