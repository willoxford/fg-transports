# Registre des constats de sécurité — FG Transports

Généré depuis `findings.json`. Audit R1 du 2026-12-09 (commit bb05c59, version 1.11.0). Couverture : **réduite** (pas d'outil d'analyse de code ni de secrets ; revue + recherche par motifs ; dépendances analysées).

| Constat | Gravité | Statut | Titre | Emplacement |
|---|---|---|---|---|
| SEC-001 | Moyen | Corrigé (à revérifier) | Les RIB (IBAN) des tiers sont lisibles par tout utilisateur connecté, directement dans la base | `src/FgTransports.Donnees/Migrations/0001_socle.sql:933` |
| SEC-002 | Moyen | Corrigé (à revérifier) | Le journal d'audit donne les identifiants de session des autres utilisateurs (usurpation possible) | `src/FgTransports.Donnees/Migrations/0001_socle.sql:956` |
| SEC-003 | Moyen | Corrigé (à revérifier) | Les mises à jour sont installées sans vérifier leur empreinte, y compris un fichier pris dans Téléchargements | `src/FgTransports.PosteWindows/FenetreAction.xaml.cs:97` |
| SEC-004 | Moyen | Corrigé (à revérifier) | Les documents joints peuvent être des programmes, ouverts directement au double-clic | `src/FgTransports.Client/Vues/FenetreDossier.xaml.cs:673` |
| SEC-005 | Moyen | Corrigé (à revérifier) | Composant System.IO.Packaging 6.0.0 vulnérable (lecture de fichiers Excel) | `(dépendance)` |
| SEC-006 | Faible | Corrigé (à revérifier) | Fonctions de lecture accessibles sans session ouverte | `src/FgTransports.Donnees/Migrations/0014_grilles_tarifaires.sql:157` |
| SEC-007 | Faible | Corrigé (à revérifier) | Table des documents joints sans contrôle de droit en base | `src/FgTransports.Donnees/Migrations/0001_socle.sql:935` |
| SEC-008 | Faible | Risque accepté par Ludovic le 11/12/2026, jusqu'au passage au serveur (au plus tard le 11/03/2027) | Mots de passe techniques en clair dans les fichiers de configuration du poste | `src/FgTransports.Poste/InstallationLocale.cs` |
| SEC-009 | Faible | Corrigé (à revérifier) | Intégration continue : droit d'écriture donné à toutes les étapes, actions non figées | `.github/workflows/ci.yml` |
| SEC-010 | Faible | Corrigé (à revérifier) | Dépendances vulnérables dans les projets de tests | `(dépendance)` |
| SEC-011 | Faible | Risque accepté par Ludovic le 11/12/2026, jusqu'au passage au serveur (au plus tard le 11/03/2027) | Liaisons réseau chiffrées sans vérification du certificat (PostgreSQL « Prefer », Winfret « faire confiance ») | `src/FgTransports.Donnees/ParametresConnexion.cs` |
| SEC-012 | Info | Ouvert | Comptes d'exemple avec un mot de passe connu (essa••••2026) | `src/FgTransports.Donnees/Installation/DonneesExemple.cs:12` |
| SEC-013 | Info | Ouvert | Messages d'erreur détaillés et compte bloqué identifiable | `src/FgTransports.Donnees/ParametresConnexion.cs` |


## SEC-001 — Les RIB (IBAN) des tiers sont lisibles par tout utilisateur connecté, directement dans la base

- **Gravité :** Moyen · **Confiance :** Confirmed · **OWASP :** A01:2025 · **CWE :** CWE-285
- **Statut :** Corrigé (à revérifier)
- **Emplacements :** `src/FgTransports.Donnees/Migrations/0001_socle.sql:933` (fg.tiers_rib)
- **Constat :** La table fg.tiers_rib n'a que la règle « session valide » en lecture ; le droit « tiers.rib » n'est vérifié qu'en écriture (déclencheur) et, pour la lecture, seulement par l'écran (onglet RIB masqué).
- **Conséquence :** Un salarié sans le droit RIB, qui récupère le mot de passe technique du logiciel (fichier connexion.json du poste) et ouvre sa propre session, peut lire tous les IBAN avec un outil comme Excel ou psql.
- **Correction :** Ajouter une règle de lecture en base : fg.tiers_rib visible seulement avec le droit tiers.rib.
- **Fait :** Règle de lecture en base : fg.tiers_rib visible seulement avec le droit tiers.rib (migration 0018). — test : SecuriteTests.SEC001_les_RIB_ne_se_lisent_en_base_qu_avec_le_droit_RIB, réussi

## SEC-002 — Le journal d'audit donne les identifiants de session des autres utilisateurs (usurpation possible)

- **Gravité :** Moyen · **Confiance :** Confirmed · **OWASP :** A07:2025 · **CWE :** CWE-200
- **Statut :** Corrigé (à revérifier)
- **Emplacements :** `src/FgTransports.Donnees/Migrations/0001_socle.sql:956` (fg.journal)
- **Constat :** fg_app peut lire la colonne fg.journal.session_id ; l'identifiant de session est le seul jeton qui authentifie une connexion (paramètre fg.session).
- **Conséquence :** Un utilisateur qui a le droit de consulter le journal et le mot de passe technique peut reprendre la session ouverte d'un administrateur et agir en son nom.
- **Correction :** Retirer la colonne session_id de ce que le logiciel peut lire dans le journal (droits par colonne).
- **Fait :** Droit de lecture par colonne sur fg.journal, sans session_id (migration 0018). — test : SecuriteTests.SEC002_le_journal_ne_montre_pas_les_identifiants_de_session, réussi

## SEC-003 — Les mises à jour sont installées sans vérifier leur empreinte, y compris un fichier pris dans Téléchargements

- **Gravité :** Moyen · **Confiance :** Confirmed · **OWASP :** A08:2025 · **CWE :** CWE-494
- **Statut :** Corrigé (à revérifier)
- **Emplacements :** `src/FgTransports.PosteWindows/FenetreAction.xaml.cs:97` (PreparerMiseAJourAsync), `src/FgTransports.PosteWindows/FenetreAction.xaml.cs:307` (MettreAJourAsync)
- **Constat :** Le zip téléchargé (ou le plus récent « FG-Transports-*.zip » trouvé dans Téléchargements) est décompressé, la marque « venant d'internet » est retirée et son programme est lancé, sans contrôle d'empreinte ni de signature.
- **Conséquence :** Un fichier piégé déposé dans Téléchargements (téléchargement forcé par un site, pièce jointe enregistrée) serait exécuté au clic sur « Mettre à jour ».
- **Correction :** Comparer l'empreinte SHA-256 du fichier à celle que GitHub publie pour la version ; demander une confirmation explicite si l'empreinte ne peut pas être vérifiée.
- **Fait :** Empreinte SHA-256 comparée à celle publiée par GitHub ; adresse de téléchargement limitée aux versions du projet ; fichier de Téléchargements non vérifiable installé seulement après confirmation (MisesAJourEnLigne.cs, FenetreAction.xaml.cs). — tests : SecuriteTests.SEC003_* (empreinte, adresse, fichier modifié), réussis ; écran Windows vérifié par le CI

## SEC-004 — Les documents joints peuvent être des programmes, ouverts directement au double-clic

- **Gravité :** Moyen · **Confiance :** Confirmed · **OWASP :** A06:2025 · **CWE :** CWE-434
- **Statut :** Corrigé (à revérifier)
- **Emplacements :** `src/FgTransports.Client/Vues/FenetreDossier.xaml.cs:673` (OuvrirDocument_Click), `src/FgTransports.Client/Vues/FenetreTiers.xaml.cs:515` (OuvrirDocument_Click), `src/FgTransports.Donnees/Depots/DepotDocuments.cs:113` (CheminAsync)
- **Constat :** Aucun contrôle du type de fichier à l'ajout ; l'ouverture passe par l'explorateur Windows (ShellExecute). Le nom et le chemin du fichier viennent de la base sans vérification qu'ils restent dans le dossier des documents.
- **Conséquence :** Un .exe, .bat, .js, .lnk… joint à un dossier (volontairement ou depuis un mail piégé) s'exécute sur le PC du collègue qui l'ouvre.
- **Correction :** Refuser les types exécutables à l'ajout et à l'ouverture ; n'ouvrir que des fichiers rangés sous le dossier des documents, avec un nom nettoyé.
- **Fait :** Programmes refusés à l'ajout et à l'ouverture, nom de copie nettoyé, chemin contenu dans le dossier des documents (FichiersJoints.cs, DepotDocuments.cs). — tests : FichiersJointsTests (Domaine) et SecuriteTests.SEC004_SEC007_*, réussis

## SEC-005 — Composant System.IO.Packaging 6.0.0 vulnérable (lecture de fichiers Excel)

- **Gravité :** Moyen · **Confiance :** Confirmed · **OWASP :** A03:2025 · **CWE :** CWE-1395
- **Statut :** Corrigé (à revérifier)
- **Emplacements :** `(dépendance)` (System.IO.Packaging)
- **Constat :** Dépendance indirecte de ClosedXML 0.102.3 (Client, Reprise) ; deux avis de sécurité « High ».
- **Conséquence :** Un fichier Excel piégé (exports Winfret, imports) peut bloquer ou faire planter le logiciel.
- **Correction :** Référencer directement System.IO.Packaging 8.0.1.
- **Fait :** Référence directe à System.IO.Packaging 8.0.1 (Client, Reprise). — dotnet list package --vulnerable : plus aucun paquet vulnérable

## SEC-006 — Fonctions de lecture accessibles sans session ouverte

- **Gravité :** Faible · **Confiance :** Confirmed · **OWASP :** A01:2025 · **CWE :** CWE-862
- **Statut :** Corrigé (à revérifier)
- **Emplacements :** `src/FgTransports.Donnees/Migrations/0014_grilles_tarifaires.sql:157` (fg.tarif_proposer), `src/FgTransports.Donnees/Migrations/0009_palettes_gasoil.sql:186` (fg.gasoil_dossiers_concernes)
- **Constat :** Fonctions « security definer » données au rôle fg_app sans vérifier fg.session_valide().
- **Conséquence :** Avec le seul mot de passe technique, sans se connecter, on peut lire des prix de grilles et une liste de dossiers.
- **Correction :** Ajouter le contrôle de session dans ces fonctions.
- **Fait :** Contrôle fg.session_valide() ajouté (migration 0018). — test : SecuriteTests.SEC006_*, réussi

## SEC-007 — Table des documents joints sans contrôle de droit en base

- **Gravité :** Faible · **Confiance :** Confirmed · **OWASP :** A01:2025 · **CWE :** CWE-862
- **Statut :** Corrigé (à revérifier)
- **Emplacements :** `src/FgTransports.Donnees/Migrations/0001_socle.sql:935` (fg.documents)
- **Constat :** fg.documents n'a pas de déclencheur de droits ; le chemin du fichier n'est pas contraint.
- **Conséquence :** Un utilisateur connecté peut, hors logiciel, modifier le chemin d'un document pour faire ouvrir un autre fichier.
- **Correction :** Contraindre le chemin relatif au format produit par le logiciel (année/mois/identifiant).
- **Fait :** Contrainte documents_chemin_range (année/mois/identifiant) en plus du contrôle dans le logiciel. — test : SecuriteTests.SEC004_SEC007_*, réussi

## SEC-008 — Mots de passe techniques en clair dans les fichiers de configuration du poste

- **Gravité :** Faible · **Confiance :** Confirmed · **OWASP :** A04:2025 · **CWE :** CWE-256
- **Statut :** Risque accepté par Ludovic le 11/12/2026, jusqu'au passage au serveur (au plus tard le 11/03/2027)
- **Emplacements :** `src/FgTransports.Poste/InstallationLocale.cs` (MotDePasseAdmin), `src/FgTransports.Donnees/ParametresConnexion.cs` (MotDePasse)
- **Constat :** installation.json (mot de passe du super-administrateur de la base de test) et connexion.json (mot de passe technique fg_app) sont en clair.
- **Conséquence :** Toute personne qui utilise le PC peut lire ces fichiers et accéder directement à la base de test.
- **Correction :** Phase de test : acceptable (PC personnel, base locale). Au passage serveur : connexion.json en lecture pour les seuls utilisateurs du logiciel ; la sécurité repose sur les contrôles en base (déjà en place).
- **Proposition de risque accepté :** Phase de test : base locale sur le PC de Ludovic, seul utilisateur. À revoir au passage serveur (droits du dossier de configuration). (jusqu'au 2027-03-09, accord de Ludovic nécessaire)

## SEC-009 — Intégration continue : droit d'écriture donné à toutes les étapes, actions non figées

- **Gravité :** Faible · **Confiance :** Confirmed · **OWASP :** A08:2025 · **CWE :** CWE-1357
- **Statut :** Corrigé (à revérifier)
- **Emplacements :** `.github/workflows/ci.yml` (permissions)
- **Constat :** permissions: contents: write au niveau du fichier ; actions référencées par étiquette (@v4) et non par empreinte.
- **Conséquence :** Une action tierce compromise pourrait modifier le dépôt ou publier une version piégée.
- **Correction :** Donner l'écriture seulement à l'étape de publication.
- **Fait :** contents: read par défaut, contents: write seulement pour l'étape de publication. — à confirmer par la prochaine publication de version

## SEC-010 — Dépendances vulnérables dans les projets de tests

- **Gravité :** Faible · **Confiance :** Confirmed · **OWASP :** A03:2025 · **CWE :** CWE-1395
- **Statut :** Corrigé (à revérifier)
- **Emplacements :** `(dépendance)` (System.Net.Http), `(dépendance)` (System.Text.RegularExpressions)
- **Constat :** Anciennes versions tirées par les outils de test (jamais livrées dans le logiciel).
- **Conséquence :** Aucun sur les postes ; seulement l'environnement de construction.
- **Correction :** Référencer System.Net.Http 4.3.4 et System.Text.RegularExpressions 4.3.1 dans les tests.
- **Fait :** System.Net.Http 4.3.4 et System.Text.RegularExpressions 4.3.1 référencés dans les tests. — dotnet list package --vulnerable : plus aucun paquet vulnérable

## SEC-011 — Liaisons réseau chiffrées sans vérification du certificat (PostgreSQL « Prefer », Winfret « faire confiance »)

- **Gravité :** Faible · **Confiance :** Needs check · **OWASP :** A04:2025 · **CWE :** CWE-295
- **Statut :** Risque accepté par Ludovic le 11/12/2026, jusqu'au passage au serveur (au plus tard le 11/03/2027)
- **Emplacements :** `src/FgTransports.Donnees/ParametresConnexion.cs` (Ssl), `src/FgTransports.Reprise/ConnexionWinfret.cs` (FaireConfianceAuCertificat)
- **Constat :** Par défaut, la connexion à PostgreSQL accepte une liaison non chiffrée ; celle à Winfret accepte tout certificat.
- **Conséquence :** Sur le réseau interne ou le VPN, quelqu'un placé entre le poste et le serveur pourrait lire le trafic. Sans effet en phase de test (tout est sur le même PC).
- **Correction :** Au passage sur le serveur : certificat sur PostgreSQL et Ssl = Require (ou VerifyFull) dans connexion.json.
- **Proposition de risque accepté :** Phase de test : tout est sur le même PC, rien ne circule sur le réseau. À corriger au passage serveur (certificat PostgreSQL, Ssl = Require). (jusqu'au 2027-03-09, accord de Ludovic nécessaire)

## SEC-012 — Comptes d'exemple avec un mot de passe connu (essa••••2026)

- **Gravité :** Info · **Confiance :** Confirmed · **OWASP :** A07:2025 · **CWE :** CWE-1393
- **Statut :** Ouvert
- **Emplacements :** `src/FgTransports.Donnees/Installation/DonneesExemple.cs:12` (DonneesExemple)
- **Constat :** Mot de passe d'essai documenté, non provisoire.
- **Conséquence :** Sans effet en test ; à ne jamais charger sur la base réelle.
- **Correction :** Ne pas charger les données d'exemple au passage serveur (le programme d'installation serveur ne le fait que sur demande).

## SEC-013 — Messages d'erreur détaillés et compte bloqué identifiable

- **Gravité :** Info · **Confiance :** Confirmed · **OWASP :** A10:2025 · **CWE :** CWE-209
- **Statut :** Ouvert
- **Emplacements :** `src/FgTransports.Donnees/ParametresConnexion.cs` (IncludeErrorDetail)
- **Constat :** Le détail des erreurs PostgreSQL est transmis au poste ; le message de blocage révèle qu'un identifiant existe.
- **Conséquence :** Faible : utilisateurs internes, et ces détails aident au dépannage.
- **Correction :** Rien à faire pour l'instant.

## Écartés au tri

- `src/FgTransports.Donnees/Parametrage/DepotParametrage.cs:31` : SQL construit avec des noms de tables/colonnes issus de définitions du code, mis entre guillemets (Q) ; aucune saisie utilisateur.
- `src/FgTransports.Reprise/GardeLecture.cs` : Requêtes Winfret modifiables, mais filtrées (SELECT seul) ET exécutées avec un compte vérifié en lecture seule.
