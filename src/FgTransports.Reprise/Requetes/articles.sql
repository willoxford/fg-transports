-- Requête de lecture Winfret prévue par défaut. Les noms de colonnes de Winfret sont à confirmer avec
-- l'analyse de la base (bouton « Analyser la base Winfret ») ; une version adaptée se règle dans
-- Paramètres > Reprise Winfret : requêtes, sans changer le logiciel. Lecture seule : SELECT uniquement.
SELECT Code AS cle, Code AS code, Libelle AS libelle, Taux_TVA AS taux_tva, Cpt_Vente AS compte_vente, Cpt_Achat AS compte_achat, Prix AS prix
FROM Param_Articles
