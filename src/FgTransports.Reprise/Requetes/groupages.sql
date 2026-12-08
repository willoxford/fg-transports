-- Requête de lecture Winfret prévue par défaut. Les noms de colonnes de Winfret sont à confirmer avec
-- l'analyse de la base (bouton « Analyser la base Winfret ») ; une version adaptée se règle dans
-- Paramètres > Reprise Winfret : requêtes, sans changer le logiciel. Lecture seule : SELECT uniquement.
SELECT Groupage AS cle, Groupage AS numero, Nature AS nature, Agence AS agence, Chauffeur AS chauffeur_code,
       Correspondant AS correspondant_code, Date_Depart AS date_depart, Date_Arrivee AS date_arrivee, Km AS km, Reference AS reference
FROM Groupages
