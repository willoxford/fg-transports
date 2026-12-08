-- Requête de lecture Winfret prévue par défaut. Les noms de colonnes de Winfret sont à confirmer avec
-- l'analyse de la base (bouton « Analyser la base Winfret ») ; une version adaptée se règle dans
-- Paramètres > Reprise Winfret : requêtes, sans changer le logiciel. Lecture seule : SELECT uniquement.
SELECT Dossier AS dossier_cle, Ligne AS ordre, Article AS article, Libelle AS libelle, Qte AS quantite,
       PU_Vente AS prix_vente, Taux_TVA AS taux_tva, PU_Achat AS prix_achat, Fournisseur AS sous_traitant_code
FROM TaxationsD
