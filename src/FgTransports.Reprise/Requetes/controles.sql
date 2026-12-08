-- Requête de lecture Winfret prévue par défaut. Les noms de colonnes de Winfret sont à confirmer avec
-- l'analyse de la base (bouton « Analyser la base Winfret ») ; une version adaptée se règle dans
-- Paramètres > Reprise Winfret : requêtes, sans changer le logiciel. Lecture seule : SELECT uniquement.
-- Chiffres calculés directement dans Winfret, pour vérifier que la reprise donne les mêmes.
SELECT 'NB_TIERS' AS indicateur, '' AS cle, COUNT(*) AS valeur FROM Tiers WHERE Code <> 'NON_AFFECTE'
UNION ALL SELECT 'NB_DOSSIERS', '', COUNT(*) FROM Dossiers
UNION ALL SELECT 'NB_FACTURES', '', COUNT(*) FROM Factures
UNION ALL SELECT 'CA_HT', CAST(YEAR(Date_Facture) AS varchar(4)), SUM(Total_HT) FROM Factures GROUP BY YEAR(Date_Facture)
