-- Requête de lecture Winfret prévue par défaut. Les noms de colonnes de Winfret sont à confirmer avec
-- l'analyse de la base (bouton « Analyser la base Winfret ») ; une version adaptée se règle dans
-- Paramètres > Reprise Winfret : requêtes, sans changer le logiciel. Lecture seule : SELECT uniquement.
SELECT Facture AS cle, Facture AS numero, Type AS nature, Client AS client_code, Date_Facture AS date_facture,
       Date_Echeance AS date_echeance, Total_HT AS total_ht, Total_TVA AS total_tva, Total_TTC AS total_ttc
FROM Factures
