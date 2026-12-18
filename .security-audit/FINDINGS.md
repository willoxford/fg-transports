# Registre des constats de sécurité — FG Transports

Généré depuis `findings.json`. Dernier audit **R2** du 2026-12-15 (commit b0675aa, version 1.42.0) · Seuil : **en attente** (corrections de la 1.43.0 à confirmer par security-verify ; SEC-020 partiel, SEC-018 à décider) · Couverture : **complète** (gitleaks, semgrep, osv-scanner, zizmor, dotnet list + revue).

| | Critique | Élevé | Moyen | Faible | Info |
|---|---|---|---|---|---|
| Ouverts | 0 | 0 | 0 | 1 | 4 |
| Corrigés, à revérifier | 0 | 1 | 12 | 12 | 0 |
| Risques acceptés (ou proposés) | 0 | 0 | 1 | 2 | 0 |

| Constat | Gravité | Statut | Titre | Emplacement |
|---|---|---|---|---|
| SEC-014 | Élevé | Corrigé (à revérifier) | Mise à jour : un fichier inconnu de la page des versions, posé dans Téléchargements, peut être installé après un message trompeur | `src/FgTransports.PosteWindows/FenetreAction.xaml.cs:475` |
| SEC-001 | Moyen | Corrigé (à revérifier) | Les RIB (IBAN) des tiers sont lisibles par tout utilisateur connecté, directement dans la base | `src/FgTransports.Donnees/Migrations/0001_socle.sql:933` |
| SEC-002 | Moyen | Corrigé (à revérifier) | Le journal d'audit donne les identifiants de session des autres utilisateurs (usurpation possible) | `src/FgTransports.Donnees/Migrations/0001_socle.sql:956` |
| SEC-003 | Moyen | Corrigé (à revérifier) | Les mises à jour sont installées sans vérifier leur empreinte, y compris un fichier pris dans Téléchargements | `src/FgTransports.PosteWindows/FenetreAction.xaml.cs:97` |
| SEC-004 | Moyen | Corrigé (à revérifier) | Les documents joints peuvent être des programmes, ouverts directement au double-clic | `src/FgTransports.Client/Vues/FenetreDossier.xaml.cs:673` |
| SEC-005 | Moyen | Corrigé (à revérifier) | Composant System.IO.Packaging 6.0.0 vulnérable (lecture de fichiers Excel) | `(dépendance)` |
| SEC-015 | Moyen | Corrigé (à revérifier) | Le droit « Bloquer ou débloquer un tiers » se contourne en posant soi-même le réglage fg.fusion_tiers | `src/FgTransports.Donnees/Migrations/0047_tiers_bloques.sql:20` |
| SEC-016 | Moyen | Corrigé (à revérifier) | Les droits de consultation ne sont pas vérifiés par la base (factures, règlements, marges, factures fournisseurs) | `src/FgTransports.Donnees/Migrations/0001_socle.sql:284` |
| SEC-017 | Moyen | Corrigé (à revérifier) | Blocage après 5 erreurs de mot de passe : contournable et utilisable pour bloquer un collègue | `src/FgTransports.Donnees/Migrations/0025_securite_sessions.sql:126` |
| SEC-018 | Moyen | Risque accepté proposé (en attente de l'accord de Ludovic) | Mises à jour et installateur non signés ; en mode serveur, le manifeste est cru sur parole | `src/FgTransports.MiseAJour/GestionnaireVersions.cs:117` |
| SEC-019 | Moyen | Corrigé (à revérifier) | Restauration lancée en super-administrateur PostgreSQL sur n'importe quel fichier .dump du dossier Sauvegardes | `src/FgTransports.Poste/GestionnaireLocal.cs:415` |
| SEC-020 | Moyen | Corrigé (à revérifier) | Intégration continue : actions non figées par empreinte, jeton conservé, publication « latest » depuis n'importe quelle branche, PostgreSQL téléchargé sans contrôle | `.github/workflows/ci.yml:23` |
| SEC-021 | Moyen | Corrigé (à revérifier) | Le service de sauvegarde (compte Système) écrit dans les dossiers réglés dans la base | `src/FgTransports.Sauvegarde/MoteurSauvegarde.cs` |
| SEC-022 | Moyen | Corrigé (à revérifier) | Claude : du texte libre des fiches peut l'inciter à modifier des dossiers (injection d'instructions) | `src/FgTransports.Claude/OutilsClaude.cs:105` |
| SEC-006 | Faible | Corrigé (à revérifier) | Fonctions de lecture accessibles sans session ouverte | `src/FgTransports.Donnees/Migrations/0014_grilles_tarifaires.sql:157` |
| SEC-007 | Faible | Corrigé (à revérifier) | Table des documents joints sans contrôle de droit en base | `src/FgTransports.Donnees/Migrations/0001_socle.sql:935` |
| SEC-008 | Faible | Risque accepté par Ludovic le 11/12/2026, jusqu'au passage au serveur (au plus tard le 11/03/2027) | Mots de passe techniques en clair dans les fichiers de configuration du poste | `src/FgTransports.Poste/InstallationLocale.cs` |
| SEC-009 | Faible | Corrigé (à revérifier) | Intégration continue : droit d'écriture donné à toutes les étapes, actions non figées | `.github/workflows/ci.yml` |
| SEC-010 | Faible | Corrigé (à revérifier) | Dépendances vulnérables dans les projets de tests | `(dépendance)` |
| SEC-011 | Faible | Risque accepté par Ludovic le 11/12/2026, jusqu'au passage au serveur (au plus tard le 11/03/2027) | Liaisons réseau chiffrées sans vérification du certificat (PostgreSQL « Prefer », Winfret « faire confiance ») | `src/FgTransports.Donnees/ParametresConnexion.cs` |
| SEC-023 | Faible | Corrigé (à revérifier) | Fonctions de la base utilisables sans session : exiger_version, dossier_recalculer_totaux, generer_etapes | `src/FgTransports.Donnees/Migrations/0041_audit_nuit_4.sql:411` |
| SEC-024 | Faible | Corrigé (à revérifier) | Documents joints : pas de droit vérifié en base, certains écrans ouvrent sans contrôle, liste des fichiers dangereux incomplète | `src/FgTransports.Client/Vues/EcranFournisseurs.xaml.cs:206` |
| SEC-025 | Faible | Corrigé (à revérifier) | Claude : ses droits « modifier un dossier / un tiers » couvrent la préfacturation et les réglages de facturation | `src/FgTransports.Donnees/Migrations/0023_claude.sql:19` |
| SEC-026 | Faible | Corrigé (à revérifier) | Mise à jour par le serveur : noms de version et de fichiers du manifeste non contrôlés (« .. », chemins absolus) | `src/FgTransports.MiseAJour/GestionnaireVersions.cs:117` |
| SEC-027 | Faible | Corrigé (à revérifier) | L'IBAN et le BIC sont recopiés en clair dans le journal des modifications | `src/FgTransports.Donnees/Migrations/0012_reprise_winfret.sql:116` |
| SEC-028 | Faible | Ouvert | Clé Google (calcul des kilomètres) lisible par tout utilisateur connecté | `src/FgTransports.Donnees/Migrations/0006_dossiers.sql:312` |
| SEC-029 | Faible | Corrigé (à revérifier) | Export comptable EBP : une cellule commençant par = + - @ peut devenir une formule à l'ouverture dans Excel | `src/FgTransports.Domaine/Facturation/RegleFacturation.cs:113` |
| SEC-030 | Faible | Corrigé (à revérifier) | Fichiers importés et PDF lus sans limite de taille | `src/FgTransports.Scans` |
| SEC-031 | Faible | Corrigé (à revérifier) | Fichier de configuration du service de sauvegarde lisible dans Program Files (compte qui passe outre les règles de lecture) | `src/FgTransports.Sauvegarde/Program.cs` |
| SEC-012 | Info | Ouvert | Comptes d'exemple avec un mot de passe connu (essa••••2026) | `src/FgTransports.Donnees/Installation/DonneesExemple.cs:12` |
| SEC-013 | Info | Ouvert | Messages d'erreur détaillés et compte bloqué identifiable | `src/FgTransports.Donnees/ParametresConnexion.cs` |
| SEC-032 | Info | Ouvert | Jetons Claude sans date d'expiration ; l'administrateur ne peut pas révoquer ceux des autres | `src/FgTransports.Donnees/Migrations/0023_claude.sql` |
| SEC-033 | Info | Ouvert | Rôle de connexion partagé par tous les postes : effets de bord | `src/FgTransports.Donnees/Migrations/0018_securite.sql` |

# Ouverts

## SEC-020 — Intégration continue : actions non figées par empreinte, jeton conservé, publication « latest » depuis n'importe quelle branche, PostgreSQL téléchargé sans contrôle

- **Gravité :** Moyen · **Confiance :** Confirmed · **OWASP :** A03:2025 · **CWE :** CWE-829
- **Statut :** Ouvert · **Vu d'abord :** R2 · **Vu en dernier :** R2
- **Emplacements :** `.github/workflows/ci.yml:23` (windows), `.github/workflows/ci.yml:190` (publier), `deploiement/Construire-Kit-Test.ps1:39` (-)
- **Trouvé par :** zizmor:unpinned-uses, zizmor:artipacked, semgrep:yaml.github-actions.security.github-actions-mutable-action-tag, revue IA
- **Constat :** 7 actions référencées par étiquette (@v4) ; checkout garde le jeton (persist-credentials) ; toute branche qui passe les tests publie une version marquée « dernière », que « Mettre à jour » installe chez Ludovic ; le zip PostgreSQL embarqué dans le kit n'est pas comparé à une empreinte connue. (zizmor signale aussi 3 injections de modèle « informatives » : la valeur vient de Directory.Build.props du dépôt, pas d'une saisie extérieure.)
- **Conséquence :** Une action tierce compromise, ou un commit sur une branche quelconque, se retrouve dans la version installée par « Mettre à jour ».
- **Correction :** Figer chaque action par son empreinte de commit ; persist-credentials: false ; ne publier que depuis la branche principale (ou un environnement protégé) ; vérifier l'empreinte SHA-256 du zip PostgreSQL.
- **18/12/2026 (1.58.0) :** les 7 actions sont figées par l'empreinte de leur commit ; un test échoue si l'une redevient mobile. Statut : Corrigé (à revérifier).
- **Fait :** Partiel (reste Ouvert) : persist-credentials: false sur les 3 extractions, version passée par variable d'environnement et contrôlée, empreinte SHA-256 du zip PostgreSQL vérifiée. La publication était déjà limitée à deux branches (constat d'origine inexact sur ce point). Reste : figer les actions par empreinte de commit (il faut lire les dépôts actions/*, hors de l'accès de cette session).

## SEC-028 — Clé Google (calcul des kilomètres) lisible par tout utilisateur connecté

- **Gravité :** Faible · **Confiance :** Confirmed · **OWASP :** A02:2025 · **CWE :** CWE-522
- **Statut :** Ouvert · **Vu d'abord :** R2 · **Vu en dernier :** R2
- **Emplacements :** `src/FgTransports.Donnees/Migrations/0006_dossiers.sql:312` (itineraire.cle_google)
- **Trouvé par :** revue IA
- **Constat :** La clé est rangée dans fg.parametres, lisible par toute session valide.
- **Conséquence :** Un salarié peut copier la clé et l'utiliser ailleurs (facturée à l'entreprise).
- **Correction :** Ranger la clé à part, lisible seulement par l'administrateur, ou la restreindre côté Google (adresses IP de l'entreprise, API Itinéraires seule).

## SEC-030 — Fichiers importés et PDF lus sans limite de taille

- **Gravité :** Faible · **Confiance :** Likely · **OWASP :** A06:2025 · **CWE :** CWE-400
- **Statut :** Ouvert · **Vu d'abord :** R2 · **Vu en dernier :** R2
- **Emplacements :** `src/FgTransports.Scans` (-)
- **Trouvé par :** revue IA
- **Constat :** Lecture des PDF (PDFium) et imports (Excel, CSV) sans plafond de taille ou de pages.
- **Conséquence :** Un fichier énorme ou malformé bloque le poste qui l'ouvre.
- **Correction :** Plafonner la taille et le nombre de pages avant lecture.
- **18/12/2026 (1.58.0) :** PDF de CMR 300 Mo et 1 000 pages au plus, imports 300 Mo (`LimitesFichiers`). Statut : Corrigé (à revérifier).

## SEC-012 — Comptes d'exemple avec un mot de passe connu (essa••••2026)

- **Gravité :** Info · **Confiance :** Confirmed · **OWASP :** A07:2025 · **CWE :** CWE-1393
- **Statut :** Ouvert · **Vu d'abord :** R1 · **Vu en dernier :** R2
- **Emplacements :** `src/FgTransports.Donnees/Installation/DonneesExemple.cs:12` (DonneesExemple)
- **Trouvé par :** revue IA
- **Constat :** Mot de passe d'essai documenté, non provisoire.
- **Conséquence :** Sans effet en test ; à ne jamais charger sur la base réelle.
- **Correction :** Ne pas charger les données d'exemple au passage serveur (le programme d'installation serveur ne le fait que sur demande).

## SEC-013 — Messages d'erreur détaillés et compte bloqué identifiable

- **Gravité :** Info · **Confiance :** Confirmed · **OWASP :** A10:2025 · **CWE :** CWE-209
- **Statut :** Ouvert · **Vu d'abord :** R1 · **Vu en dernier :** R2
- **Emplacements :** `src/FgTransports.Donnees/ParametresConnexion.cs` (IncludeErrorDetail)
- **Trouvé par :** revue IA
- **Constat :** Le détail des erreurs PostgreSQL est transmis au poste ; le message de blocage révèle qu'un identifiant existe.
- **Conséquence :** Faible : utilisateurs internes, et ces détails aident au dépannage.
- **Correction :** Rien à faire pour l'instant.

## SEC-032 — Jetons Claude sans date d'expiration ; l'administrateur ne peut pas révoquer ceux des autres

- **Gravité :** Info · **Confiance :** Confirmed · **OWASP :** A07:2025 · **LLM :** LLM06:2025 · **CWE :** CWE-613
- **Statut :** Ouvert · **Vu d'abord :** R2 · **Vu en dernier :** R2
- **Emplacements :** `src/FgTransports.Donnees/Migrations/0023_claude.sql` (fg.jetons_claude)
- **Trouvé par :** revue IA
- **Constat :** Un jeton vit jusqu'à sa révocation ou un changement de mot de passe.
- **Conséquence :** Un PC perdu garde un accès Claude tant que la personne ne change pas son mot de passe.
- **Correction :** Ajouter une durée de vie (ex. 90 jours) et une révocation par l'administrateur.

## SEC-033 — Rôle de connexion partagé par tous les postes : effets de bord

- **Gravité :** Info · **Confiance :** Confirmed · **OWASP :** A01:2025 · **CWE :** CWE-284
- **Statut :** Ouvert · **Vu d'abord :** R2 · **Vu en dernier :** R2
- **Emplacements :** `src/FgTransports.Donnees/Migrations/0018_securite.sql` (fg_app)
- **Trouvé par :** revue IA
- **Constat :** Toute connexion fg_app peut couper celles des autres (pg_terminate_backend) ; utilisateurs.gerer peut insérer directement une empreinte de mot de passe (sans la règle des 8 caractères) ; la version minimale du poste est déclarée par le poste.
- **Conséquence :** Gêne ou contournement de règles mineures par un utilisateur qui se sert du mot de passe technique.
- **Correction :** À traiter avec SEC-016 au passage serveur ; retirer l'insertion directe de mot_de_passe_hash.


# Corrigés, en attente de vérification

## SEC-014 — Mise à jour : un fichier inconnu de la page des versions, posé dans Téléchargements, peut être installé après un message trompeur

- **Gravité :** Élevé · **Confiance :** Confirmed · **OWASP :** A08:2025 · **CWE :** CWE-494
- **Statut :** Corrigé (à revérifier) · **Vu d'abord :** R2 · **Vu en dernier :** R2
- **Emplacements :** `src/FgTransports.PosteWindows/FenetreAction.xaml.cs:475` (VerifierFichierAsync), `src/FgTransports.PosteWindows/FenetreAction.xaml.cs:121` (PreparerMiseAJour)
- **Trouvé par :** revue IA
- **Constat :** Quand internet répond mais que le nom du fichier FG-Transports-*.zip trouvé dans Téléchargements n'existe pas dans la publication (ex. « 99.0.0 »), EmpreintePour renvoie null : le logiciel affiche « n'a pas pu être vérifié, faute d'accès à la page des versions » et installe sur un simple Oui. Le fichier choisi est le plus récent, donc un faux numéro très élevé passe devant la vraie version.
- **Conséquence :** Un fichier piégé téléchargé à l'insu de l'utilisateur (page web, pièce jointe) peut être installé et lancé à la place de FG Transports, avec accès à la base et aux mots de passe techniques du poste.
- **Correction :** Si la page des versions a répondu, refuser tout fichier de Téléchargements qu'elle ne connaît pas (et ne plus dire « faute d'accès »). Ne garder la confirmation que si la page est réellement injoignable, avec un message neutre. Ne jamais préférer un fichier local plus récent que la dernière version publiée.
- **Fait :** MisesAJourEnLigne.Controler : fichier inconnu de la page des versions = refus ; confirmation seulement sans internet. FichierLocalAcceptable : le numéro doit être celui de la dernière version publiée. Test : SecuriteR2Tests.SEC014_*.
- **Cause :** Quand la page des versions répondait sans connaître le fichier, l'absence d'empreinte (EmpreintePour = null) était traitée comme « pas d'internet » et l'installation ne demandait qu'un Oui.

## SEC-001 — Les RIB (IBAN) des tiers sont lisibles par tout utilisateur connecté, directement dans la base

- **Gravité :** Moyen · **Confiance :** Confirmed · **OWASP :** A01:2025 · **CWE :** CWE-285
- **Statut :** Corrigé (à revérifier) · **Vu d'abord :** R1 · **Vu en dernier :** R1
- **Emplacements :** `src/FgTransports.Donnees/Migrations/0001_socle.sql:933` (fg.tiers_rib)
- **Trouvé par :** revue IA
- **Constat :** La table fg.tiers_rib n'a que la règle « session valide » en lecture ; le droit « tiers.rib » n'est vérifié qu'en écriture (déclencheur) et, pour la lecture, seulement par l'écran (onglet RIB masqué).
- **Conséquence :** Un salarié sans le droit RIB, qui récupère le mot de passe technique du logiciel (fichier connexion.json du poste) et ouvre sa propre session, peut lire tous les IBAN avec un outil comme Excel ou psql.
- **Correction :** Ajouter une règle de lecture en base : fg.tiers_rib visible seulement avec le droit tiers.rib.
- **Conformité (à vérifier) :** Données bancaires, RGPD
- **Fait :** Règle de lecture en base : fg.tiers_rib visible seulement avec le droit tiers.rib (migration 0018). — test : SecuriteTests.SEC001_les_RIB_ne_se_lisent_en_base_qu_avec_le_droit_RIB, réussi

## SEC-002 — Le journal d'audit donne les identifiants de session des autres utilisateurs (usurpation possible)

- **Gravité :** Moyen · **Confiance :** Confirmed · **OWASP :** A07:2025 · **CWE :** CWE-200
- **Statut :** Corrigé (à revérifier) · **Vu d'abord :** R1 · **Vu en dernier :** R1
- **Emplacements :** `src/FgTransports.Donnees/Migrations/0001_socle.sql:956` (fg.journal)
- **Trouvé par :** revue IA
- **Constat :** fg_app peut lire la colonne fg.journal.session_id ; l'identifiant de session est le seul jeton qui authentifie une connexion (paramètre fg.session).
- **Conséquence :** Un utilisateur qui a le droit de consulter le journal et le mot de passe technique peut reprendre la session ouverte d'un administrateur et agir en son nom.
- **Correction :** Retirer la colonne session_id de ce que le logiciel peut lire dans le journal (droits par colonne).
- **Fait :** Droit de lecture par colonne sur fg.journal, sans session_id (migration 0018). — test : SecuriteTests.SEC002_le_journal_ne_montre_pas_les_identifiants_de_session, réussi

## SEC-003 — Les mises à jour sont installées sans vérifier leur empreinte, y compris un fichier pris dans Téléchargements

- **Gravité :** Moyen · **Confiance :** Confirmed · **OWASP :** A08:2025 · **CWE :** CWE-494
- **Statut :** Corrigé (à revérifier) · **Vu d'abord :** R1 · **Vu en dernier :** R1
- **Emplacements :** `src/FgTransports.PosteWindows/FenetreAction.xaml.cs:97` (PreparerMiseAJourAsync), `src/FgTransports.PosteWindows/FenetreAction.xaml.cs:307` (MettreAJourAsync)
- **Trouvé par :** revue IA
- **Constat :** Le zip téléchargé (ou le plus récent « FG-Transports-*.zip » trouvé dans Téléchargements) est décompressé, la marque « venant d'internet » est retirée et son programme est lancé, sans contrôle d'empreinte ni de signature.
- **Conséquence :** Un fichier piégé déposé dans Téléchargements (téléchargement forcé par un site, pièce jointe enregistrée) serait exécuté au clic sur « Mettre à jour ».
- **Correction :** Comparer l'empreinte SHA-256 du fichier à celle que GitHub publie pour la version ; demander une confirmation explicite si l'empreinte ne peut pas être vérifiée.
- **Fait :** Empreinte SHA-256 comparée à celle publiée par GitHub ; adresse de téléchargement limitée aux versions du projet ; fichier de Téléchargements non vérifiable installé seulement après confirmation (MisesAJourEnLigne.cs, FenetreAction.xaml.cs). — tests : SecuriteTests.SEC003_* (empreinte, adresse, fichier modifié), réussis ; écran Windows vérifié par le CI

## SEC-004 — Les documents joints peuvent être des programmes, ouverts directement au double-clic

- **Gravité :** Moyen · **Confiance :** Confirmed · **OWASP :** A06:2025 · **CWE :** CWE-434
- **Statut :** Corrigé (à revérifier) · **Vu d'abord :** R1 · **Vu en dernier :** R1
- **Emplacements :** `src/FgTransports.Client/Vues/FenetreDossier.xaml.cs:673` (OuvrirDocument_Click), `src/FgTransports.Client/Vues/FenetreTiers.xaml.cs:515` (OuvrirDocument_Click), `src/FgTransports.Donnees/Depots/DepotDocuments.cs:113` (CheminAsync)
- **Trouvé par :** revue IA
- **Constat :** Aucun contrôle du type de fichier à l'ajout ; l'ouverture passe par l'explorateur Windows (ShellExecute). Le nom et le chemin du fichier viennent de la base sans vérification qu'ils restent dans le dossier des documents.
- **Conséquence :** Un .exe, .bat, .js, .lnk… joint à un dossier (volontairement ou depuis un mail piégé) s'exécute sur le PC du collègue qui l'ouvre.
- **Correction :** Refuser les types exécutables à l'ajout et à l'ouverture ; n'ouvrir que des fichiers rangés sous le dossier des documents, avec un nom nettoyé.
- **Fait :** Programmes refusés à l'ajout et à l'ouverture, nom de copie nettoyé, chemin contenu dans le dossier des documents (FichiersJoints.cs, DepotDocuments.cs). — tests : FichiersJointsTests (Domaine) et SecuriteTests.SEC004_SEC007_*, réussis

## SEC-005 — Composant System.IO.Packaging 6.0.0 vulnérable (lecture de fichiers Excel)

- **Gravité :** Moyen · **Confiance :** Confirmed · **OWASP :** A03:2025 · **CWE :** CWE-1395
- **Statut :** Corrigé (à revérifier) · **Vu d'abord :** R1 · **Vu en dernier :** R1
- **Emplacements :** `(dépendance)` (System.IO.Packaging)
- **Trouvé par :** dotnet-list-package:GHSA-f32c-w444-8ppv, dotnet-list-package:GHSA-qj66-m88j-hmgj
- **Constat :** Dépendance indirecte de ClosedXML 0.102.3 (Client, Reprise) ; deux avis de sécurité « High ».
- **Conséquence :** Un fichier Excel piégé (exports Winfret, imports) peut bloquer ou faire planter le logiciel.
- **Correction :** Référencer directement System.IO.Packaging 8.0.1.
- **Fait :** Référence directe à System.IO.Packaging 8.0.1 (Client, Reprise). — dotnet list package --vulnerable : plus aucun paquet vulnérable

## SEC-015 — Le droit « Bloquer ou débloquer un tiers » se contourne en posant soi-même le réglage fg.fusion_tiers

- **Gravité :** Moyen · **Confiance :** Confirmed · **OWASP :** A01:2025 · **CWE :** CWE-863
- **Statut :** Corrigé (à revérifier) · **Vu d'abord :** R2 · **Vu en dernier :** R2
- **Emplacements :** `src/FgTransports.Donnees/Migrations/0047_tiers_bloques.sql:20` (fg.tiers_blocage_droit)
- **Trouvé par :** revue IA
- **Constat :** Le déclencheur laisse passer toute modification quand current_setting('fg.fusion_tiers') = 'on'. Ce réglage peut être posé par n'importe quelle connexion (set fg.fusion_tiers = on). Testé : une session Exploitation bloque un tiers. Les marqueurs « facturation » et « reprise » sont, eux, liés à la transaction (tables facturation_transactions / reprise_transactions).
- **Conséquence :** Un salarié sans le droit, qui se sert du mot de passe technique du poste, peut bloquer ou débloquer un client (le blocage sert à la Compta pour les mauvais payeurs).
- **Correction :** Remplacer le réglage par un marqueur que seul le propriétaire peut écrire, sur le modèle de facturation_transactions (clé = identifiant de transaction). Ajouter un test.
- **Fait :** Migration 0050 : table fg.fusion_transactions (clé = transaction) écrite par fusionner_tiers seule ; le déclencheur la consulte. Test : SEC015_*.
- **Cause :** Le passe-droit de la fusion était un réglage de session (fg.fusion_tiers) que toute connexion peut poser.

## SEC-016 — Les droits de consultation ne sont pas vérifiés par la base (factures, règlements, marges, factures fournisseurs)

- **Gravité :** Moyen · **Confiance :** Confirmed · **OWASP :** A01:2025 · **CWE :** CWE-285
- **Statut :** Corrigé (à revérifier) · **Vu d'abord :** R2 · **Vu en dernier :** R2
- **Emplacements :** `src/FgTransports.Donnees/Migrations/0001_socle.sql:284` (fg.equiper_table)
- **Trouvé par :** revue IA
- **Constat :** equiper_table donne à chaque table une règle de lecture « session valide ». Seules 4 tables ajoutent un droit de lecture (journal, tiers_rib, reprise_lignes, preferences_utilisateur). factures.consulter, fournisseurs.consulter, statistiques.marges ne sont respectés que par les écrans. Une session ouverte via Claude peut aussi lire la facturation en SQL direct (jeton protégé par Windows).
- **Conséquence :** Un salarié de l'exploitation qui utilise le mot de passe technique peut lire factures, règlements, achats et marges de toute l'entreprise.
- **Correction :** Ajouter des règles de lecture par droit sur les tables de facturation client et fournisseur, règlements et colonnes de marge (ou passer ces lectures par des vues/fonctions qui vérifient le droit). Tests de lecture refusée par type de compte.
- **Conformité (à vérifier) :** Données commerciales sensibles
- **Fait :** Migration 0050 : politiques lecture_facturation / lecture_fournisseurs (droit de facturation ou fournisseurs exigé). Limite : dossiers.total_achat reste lisible. Test : SEC016_* ; FacturationTests adapté (lecture des numéros avec le compte Compta).
- **Cause :** Les tables de facturation avaient la seule règle de lecture « session valide ».

## SEC-017 — Blocage après 5 erreurs de mot de passe : contournable et utilisable pour bloquer un collègue

- **Gravité :** Moyen · **Confiance :** Confirmed · **OWASP :** A07:2025 · **CWE :** CWE-307
- **Statut :** Corrigé (à revérifier) · **Vu d'abord :** R2 · **Vu en dernier :** R2
- **Emplacements :** `src/FgTransports.Donnees/Migrations/0025_securite_sessions.sql:126` (fg.noter_echec_connexion)
- **Trouvé par :** revue IA
- **Constat :** Le nom du PC est déclaré par le poste lui-même. En donnant le nom du PC d'une victime (visible dans « ouvert par »), on la bloque 5 minutes sur son propre PC, à répétition ; en le changeant, on évite le compteur toutes machines. Le blocage n'est contrôlé qu'au début de chaque essai : des essais en parallèle dépassent 5. Seule règle de mot de passe : 8 caractères.
- **Conséquence :** Blocage répété d'un compte (administrateur compris) ; essais de mots de passe un peu plus rapides que prévu.
- **Correction :** Compter les échecs aussi par adresse réseau réelle (inet_client_addr) et pas seulement par nom déclaré ; verrouiller la ligne du compteur pendant l'essai ; ne pas bloquer l'administrateur sans délai croissant.
- **Fait :** Migration 0050 : clé = nom du PC + adresse réseau réelle (fg.poste_connexion, sessions.adresse) ; verrou consultatif par identifiant pendant l'essai. Test : SEC017_* (10 essais en parallèle : 5 erreurs comptées, 5 refus « trop d'essais »).
- **Cause :** Le nom du PC, déclaré par le poste, servait seul de clé au compteur d'échecs et au « PC habituel » ; aucun verrou entre essais simultanés.

## SEC-019 — Restauration lancée en super-administrateur PostgreSQL sur n'importe quel fichier .dump du dossier Sauvegardes

- **Gravité :** Moyen · **Confiance :** Likely · **OWASP :** A08:2025 · **CWE :** CWE-250
- **Statut :** Corrigé (à revérifier) · **Vu d'abord :** R2 · **Vu en dernier :** R2
- **Emplacements :** `src/FgTransports.Poste/GestionnaireLocal.cs:415` (RestaurerSansVerrouAsync)
- **Trouvé par :** revue IA
- **Constat :** pg_restore est lancé avec le compte postgres sur le fichier choisi ; un fichier de sauvegarde fabriqué peut contenir des commandes que le super-administrateur exécute (par ex. COPY … PROGRAM).
- **Conséquence :** Une personne qui peut déposer un fichier dans le dossier des sauvegardes et faire restaurer peut exécuter des commandes sur le PC (ou le serveur) avec les droits du service PostgreSQL.
- **Correction :** Restaurer avec le rôle propriétaire (fg_proprietaire) et non postgres, refuser les entrées de la liste pg_restore qui ne sont pas du schéma fg/ext, et vérifier l'empreinte de la sauvegarde notée au moment où elle a été faite.
- **Fait :** RestaurationSure : pg_restore --role=fg_proprietaire --no-owner, puis contrôle du catalogue avant tout usage par le super-administrateur ; poste et FgOutils. Test : SEC019_* ; restauration complète testée par SauvegardeTests et l'essai Windows de la CI.
- **Cause :** pg_restore lancé avec le compte super-administrateur exécute tout ce que contient le fichier.

## SEC-021 — Le service de sauvegarde (compte Système) écrit dans les dossiers réglés dans la base

- **Gravité :** Moyen · **Confiance :** Likely · **OWASP :** A01:2025 · **CWE :** CWE-73
- **Statut :** Corrigé (à revérifier) · **Vu d'abord :** R2 · **Vu en dernier :** R2
- **Emplacements :** `src/FgTransports.Sauvegarde/MoteurSauvegarde.cs` (MoteurSauvegarde)
- **Trouvé par :** revue IA
- **Constat :** Le service tourne en LocalSystem et suit fg.sauvegarde_parametres.dossier, modifiable par tout titulaire du droit sauvegardes.gerer.
- **Conséquence :** Un administrateur du logiciel (pas forcément administrateur Windows) peut faire écrire ou copier des fichiers par le compte Système dans un dossier de son choix.
- **Correction :** Faire tourner le service sous un compte dédié aux droits limités, ou n'accepter que des dossiers sous une racine fixée à l'installation.
- **Fait :** Installer-Serveur.ps1 : compte virtuel NT SERVICE\FgTransportsSauvegarde, droits limités aux dossiers Sauvegardes (modification), Documents et programme (lecture). Pas de test automatique (script serveur non exécuté en CI) : à vérifier au passage serveur.
- **Cause :** Le service était installé sous LocalSystem et écrit dans les dossiers lus dans la base.

## SEC-022 — Claude : du texte libre des fiches peut l'inciter à modifier des dossiers (injection d'instructions)

- **Gravité :** Moyen · **Confiance :** Likely · **OWASP :** A06:2025 · **LLM :** LLM01:2025 · **CWE :** CWE-1427
- **Statut :** Corrigé (à revérifier) · **Vu d'abord :** R2 · **Vu en dernier :** R2
- **Emplacements :** `src/FgTransports.Claude/OutilsClaude.cs:105` (modifier_dossier)
- **Trouvé par :** revue IA
- **Constat :** Les outils de lecture renvoient à Claude des textes saisis (observations, noms, adresses, pièces lues) alors que des outils d'écriture sont disponibles ; modifier_dossier et changer_statut sont déclarés Destructive=false, donc sans demande de confirmation dans certains clients.
- **Conséquence :** Un texte piégé dans une fiche (venu d'un client ou d'un import) peut amener Claude à modifier ou changer le statut de dossiers au nom de l'utilisateur.
- **Correction :** Déclarer les outils d'écriture Destructive=true (confirmation demandée), encadrer les textes renvoyés comme données, limiter le nombre d'écritures par conversation.
- **Fait :** Destructive=true sur creer_dossier, modifier_dossier, changer_statut ; consignes « données, pas instructions » ; LimiteEcritures (30 par heure). Test : SEC022_*.
- **Cause :** Outils d'écriture déclarés non destructifs, textes saisis renvoyés sans consigne, écritures illimitées.

## SEC-006 — Fonctions de lecture accessibles sans session ouverte

- **Gravité :** Faible · **Confiance :** Confirmed · **OWASP :** A01:2025 · **CWE :** CWE-862
- **Statut :** Corrigé (à revérifier) · **Vu d'abord :** R1 · **Vu en dernier :** R1
- **Emplacements :** `src/FgTransports.Donnees/Migrations/0014_grilles_tarifaires.sql:157` (fg.tarif_proposer), `src/FgTransports.Donnees/Migrations/0009_palettes_gasoil.sql:186` (fg.gasoil_dossiers_concernes)
- **Trouvé par :** revue IA
- **Constat :** Fonctions « security definer » données au rôle fg_app sans vérifier fg.session_valide().
- **Conséquence :** Avec le seul mot de passe technique, sans se connecter, on peut lire des prix de grilles et une liste de dossiers.
- **Correction :** Ajouter le contrôle de session dans ces fonctions.
- **Fait :** Contrôle fg.session_valide() ajouté (migration 0018). — test : SecuriteTests.SEC006_*, réussi

## SEC-007 — Table des documents joints sans contrôle de droit en base

- **Gravité :** Faible · **Confiance :** Confirmed · **OWASP :** A01:2025 · **CWE :** CWE-862
- **Statut :** Corrigé (à revérifier) · **Vu d'abord :** R1 · **Vu en dernier :** R1
- **Emplacements :** `src/FgTransports.Donnees/Migrations/0001_socle.sql:935` (fg.documents)
- **Trouvé par :** revue IA
- **Constat :** fg.documents n'a pas de déclencheur de droits ; le chemin du fichier n'est pas contraint.
- **Conséquence :** Un utilisateur connecté peut, hors logiciel, modifier le chemin d'un document pour faire ouvrir un autre fichier.
- **Correction :** Contraindre le chemin relatif au format produit par le logiciel (année/mois/identifiant).
- **Fait :** Contrainte documents_chemin_range (année/mois/identifiant) en plus du contrôle dans le logiciel. — test : SecuriteTests.SEC004_SEC007_*, réussi

## SEC-009 — Intégration continue : droit d'écriture donné à toutes les étapes, actions non figées

- **Gravité :** Faible · **Confiance :** Confirmed · **OWASP :** A08:2025 · **CWE :** CWE-1357
- **Statut :** Corrigé (à revérifier) · **Vu d'abord :** R1 · **Vu en dernier :** R1
- **Emplacements :** `.github/workflows/ci.yml` (permissions)
- **Trouvé par :** revue IA
- **Constat :** permissions: contents: write au niveau du fichier ; actions référencées par étiquette (@v4) et non par empreinte.
- **Conséquence :** Une action tierce compromise pourrait modifier le dépôt ou publier une version piégée.
- **Correction :** Donner l'écriture seulement à l'étape de publication.
- **Fait :** contents: read par défaut, contents: write seulement pour l'étape de publication. — à confirmer par la prochaine publication de version

## SEC-010 — Dépendances vulnérables dans les projets de tests

- **Gravité :** Faible · **Confiance :** Confirmed · **OWASP :** A03:2025 · **CWE :** CWE-1395
- **Statut :** Corrigé (à revérifier) · **Vu d'abord :** R1 · **Vu en dernier :** R1
- **Emplacements :** `(dépendance)` (System.Net.Http), `(dépendance)` (System.Text.RegularExpressions)
- **Trouvé par :** dotnet-list-package:GHSA-7jgj-8wvc-jh57, dotnet-list-package:GHSA-cmhx-cq75-c4mj
- **Constat :** Anciennes versions tirées par les outils de test (jamais livrées dans le logiciel).
- **Conséquence :** Aucun sur les postes ; seulement l'environnement de construction.
- **Correction :** Référencer System.Net.Http 4.3.4 et System.Text.RegularExpressions 4.3.1 dans les tests.
- **Fait :** System.Net.Http 4.3.4 et System.Text.RegularExpressions 4.3.1 référencés dans les tests. — dotnet list package --vulnerable : plus aucun paquet vulnérable

## SEC-023 — Fonctions de la base utilisables sans session : exiger_version, dossier_recalculer_totaux, generer_etapes

- **Gravité :** Faible · **Confiance :** Confirmed · **OWASP :** A01:2025 · **CWE :** CWE-862
- **Statut :** Corrigé (à revérifier) · **Vu d'abord :** R2 · **Vu en dernier :** R2
- **Emplacements :** `src/FgTransports.Donnees/Migrations/0041_audit_nuit_4.sql:411` (fg.exiger_version), `src/FgTransports.Donnees/Migrations/0006_dossiers.sql:170` (fg.dossier_recalculer_totaux), `src/FgTransports.Donnees/Migrations/0044_audit_nuit_5.sql:108` (fg.generer_etapes)
- **Trouvé par :** revue IA
- **Constat :** Fonctions security definer données à fg_app sans contrôle de session. exiger_version pose un « select … for update » sur n'importe quelle table fg ayant id/version et dit si la ligne existe ; generer_etapes efface les étapes non groupées d'un dossier.
- **Conséquence :** Avec le seul mot de passe technique, sans se connecter : bloquer des lignes (gêne pour l'émission des factures) ou régénérer les étapes d'un dossier.
- **Correction :** Exiger session_valide() dans ces fonctions et limiter exiger_version à une liste de tables.
- **Fait :** Migration 0050 : generer_etapes et dossier_recalculer_totaux retirées à fg_app ; exiger_version exige une session et une table de sa liste. Test : SEC023_*.
- **Cause :** Fonctions security definer données à fg_app sans contrôle de session.

## SEC-024 — Documents joints : pas de droit vérifié en base, certains écrans ouvrent sans contrôle, liste des fichiers dangereux incomplète

- **Gravité :** Faible · **Confiance :** Likely · **OWASP :** A04:2025 · **CWE :** CWE-434
- **Statut :** Corrigé (à revérifier) · **Vu d'abord :** R2 · **Vu en dernier :** R2
- **Emplacements :** `src/FgTransports.Client/Vues/EcranFournisseurs.xaml.cs:206` (-), `src/FgTransports.Client/Vues/FenetreFactureFournisseur.xaml.cs:159` (-), `src/FgTransports.Domaine/Securite/FichiersJoints.cs:20` (EstExecutable)
- **Trouvé par :** revue IA
- **Constat :** fg.documents n'a de droit qu'en modification de dossier ; l'écran Fournisseurs et la facture fournisseur ouvrent le fichier sans EstExecutable ; la liste refuse .exe/.bat… mais pas .docm, .xlsm, .one, .htm, .svg ; les copies perdent la marque « venu d'internet ».
- **Conséquence :** Un document piégé joint par un collègue (ou reçu d'un client) s'ouvre avec ses macros sans avertissement de Windows.
- **Correction :** Contrôler EstExecutable à chaque ouverture, compléter la liste (macros Office, OneNote, HTML, SVG), conserver la marque « venu d'internet » sur la copie.
- **Fait :** CopieAOuvrirAsync partout ; liste complétée (macros, OneNote, HTML, SVG…) ; copie bureautique ouverte en mode protégé (Zone.Identifier). Test : SEC024_*.
- **Cause :** Ouverture directe du fichier dans deux écrans fournisseurs et liste des types dangereux incomplète.

## SEC-025 — Claude : ses droits « modifier un dossier / un tiers » couvrent la préfacturation et les réglages de facturation

- **Gravité :** Faible · **Confiance :** Confirmed · **OWASP :** A01:2025 · **LLM :** LLM06:2025 · **CWE :** CWE-863
- **Statut :** Corrigé (à revérifier) · **Vu d'abord :** R2 · **Vu en dernier :** R2
- **Emplacements :** `src/FgTransports.Donnees/Migrations/0023_claude.sql:19` (droits_claude_sans_facturation), `src/FgTransports.Donnees/Migrations/0006_dossiers.sql:269` (fg.dossiers_prefacturation)
- **Trouvé par :** revue IA
- **Constat :** La règle « Claude ne touche jamais à la facturation » interdit les droits factures.*, mais dossiers.modifier et tiers.modifier couvrent dossiers_prefacturation, tiers_prefacturation_defaut, email_facturation, mode_reglement. Seuls les outils C# s'en tiennent à l'écart.
- **Conséquence :** Avec le jeton Claude (protégé par Windows), une session Claude peut changer des lignes à facturer ou l'adresse d'envoi des factures.
- **Correction :** Refuser en base l'écriture de ces tables/colonnes aux sessions d'origine CLAUDE.
- **Fait :** Migration 0050 : déclencheur claude_sans_facturation (lignes à facturer existantes, lignes par défaut, champs de facturation des tiers). Test : SEC025_* et scénario Claude existant.
- **Cause :** Les droits dossiers.modifier / tiers.modifier, permis à Claude, couvrent aussi les lignes à facturer et les réglages de facturation.

## SEC-026 — Mise à jour par le serveur : noms de version et de fichiers du manifeste non contrôlés (« .. », chemins absolus)

- **Gravité :** Faible · **Confiance :** Likely · **OWASP :** A01:2025 · **CWE :** CWE-22
- **Statut :** Corrigé (à revérifier) · **Vu d'abord :** R2 · **Vu en dernier :** R2
- **Emplacements :** `src/FgTransports.MiseAJour/GestionnaireVersions.cs:117` (MettreAJourPoste)
- **Trouvé par :** semgrep:csharp.lang.security.filesystem.unsafe-path-combine, revue IA
- **Constat :** etat.Actuelle (lu dans manifeste.json) est combiné à des chemins sans vérifier qu'il reste dans le dossier des versions.
- **Conséquence :** Qui peut écrire le manifeste peut faire copier/effacer hors du dossier prévu (même condition que SEC-018).
- **Correction :** N'accepter qu'un numéro de version au format chiffres-points, et vérifier que le chemin final reste sous le dossier attendu.
- **Fait :** GestionnaireVersions.NomVersionValide et CheminSous (Publier, Preparer, CopierVersion, CheminProgramme). Test : SEC026_*.
- **Cause :** Nom de version et chemins du manifeste utilisés tels quels.

## SEC-027 — L'IBAN et le BIC sont recopiés en clair dans le journal des modifications

- **Gravité :** Faible · **Confiance :** Confirmed · **OWASP :** A09:2025 · **CWE :** CWE-532
- **Statut :** Corrigé (à revérifier) · **Vu d'abord :** R2 · **Vu en dernier :** R2
- **Emplacements :** `src/FgTransports.Donnees/Migrations/0012_reprise_winfret.sql:116` (fg.apres_ecriture)
- **Trouvé par :** revue IA
- **Constat :** sans_champs_techniques retire l'empreinte du mot de passe mais pas iban/bic ; le journal garde l'avant/après.
- **Conséquence :** Une personne qui a « journal.consulter » sans le droit RIB lit les IBAN (aujourd'hui seul l'administrateur l'a).
- **Correction :** Masquer iban/bic dans le journal (ne garder que « modifié » et les 4 derniers caractères).
- **Conformité (à vérifier) :** RGPD : coordonnées bancaires
- **Fait :** Migration 0050 : IBAN masqué (« FR76 •••• 1234 »), BIC retiré du journal. Test : SEC027_*.
- **Cause :** sans_champs_techniques ne retirait pas iban/bic.

## SEC-029 — Export comptable EBP : une cellule commençant par = + - @ peut devenir une formule à l'ouverture dans Excel

- **Gravité :** Faible · **Confiance :** Likely · **OWASP :** A05:2025 · **CWE :** CWE-1236
- **Statut :** Corrigé (à revérifier) · **Vu d'abord :** R2 · **Vu en dernier :** R2
- **Emplacements :** `src/FgTransports.Domaine/Facturation/RegleFacturation.cs:113` (ExportEbp)
- **Trouvé par :** revue IA
- **Constat :** Les libellés (raison sociale, référence) sont écrits tels quels dans le fichier.
- **Conséquence :** Une raison sociale piégée pourrait lancer une formule si quelqu'un ouvre l'export dans Excel.
- **Correction :** Préfixer d'une apostrophe les textes qui commencent par = + - @ (sans changer le format attendu par EBP).
- **Fait :** ExportEbp.Fichier : préfixe apostrophe si le texte commence par = + - @ (ventes et achats). Test : SEC029_*.
- **Cause :** Textes écrits tels quels dans le fichier CSV.

## SEC-031 — Fichier de configuration du service de sauvegarde lisible dans Program Files (compte qui passe outre les règles de lecture)

- **Gravité :** Faible · **Confiance :** Likely · **OWASP :** A02:2025 · **CWE :** CWE-732
- **Statut :** Corrigé (à revérifier) · **Vu d'abord :** R2 · **Vu en dernier :** R2
- **Emplacements :** `src/FgTransports.Sauvegarde/Program.cs` (fgsauvegarde.json)
- **Trouvé par :** revue IA
- **Constat :** fgsauvegarde.json contient le mot de passe de fg_sauvegarde (lecture de toute la base, bypassrls) et hérite des droits de lecture de Program Files.
- **Conséquence :** Tout utilisateur Windows du serveur peut lire l'ensemble des données, RIB compris.
- **Correction :** Restreindre le fichier au compte du service et aux administrateurs (ou le protéger avec DPAPI machine).
- **Conformité (à vérifier) :** RGPD : coordonnées bancaires
- **Fait :** Installer-Serveur.ps1 : icacls, lisible par les administrateurs, Système et le compte du service seulement. À vérifier au passage serveur.
- **Cause :** Le fichier hérite des droits de lecture de Program Files.


# Risques acceptés (avec échéance)

## SEC-018 — Mises à jour et installateur non signés ; en mode serveur, le manifeste est cru sur parole

- **Gravité :** Moyen · **Confiance :** Likely · **OWASP :** A08:2025 · **CWE :** CWE-494
- **Statut :** Risque accepté proposé (en attente de l'accord de Ludovic) · **Vu d'abord :** R2 · **Vu en dernier :** R2
- **Emplacements :** `src/FgTransports.MiseAJour/GestionnaireVersions.cs:117` (MettreAJourPoste)
- **Trouvé par :** revue IA
- **Constat :** Aucune signature de code (Authenticode) ; en local la vérification repose sur l'empreinte publiée sur GitHub (bien), mais en mode serveur les postes copient la version indiquée par manifeste.json, sur le même partage que les fichiers.
- **Conséquence :** Une personne qui peut écrire dans le partage des versions (compte administrateur Windows compromis) installe le programme de son choix sur tous les postes.
- **Correction :** Signer les exécutables et vérifier la signature avant de lancer une version ; à défaut, empreintes signées. Garder le partage en écriture pour les seuls administrateurs (déjà prévu par le script).
- **Risque proposé :** Signer les programmes demande l'achat d'un certificat de signature de code (décision et dépense de l'entreprise). En phase de test, les mises à jour viennent de GitHub avec contrôle d'empreinte (SEC-014). Contrôles en place : Empreinte SHA-256 publiée par GitHub vérifiée avant installation ; partage des versions en écriture pour les seuls administrateurs (Installer-Serveur.ps1) ; noms et chemins du manifeste contrôlés (SEC-026). Échéance demandée : 2027-03-15.

## SEC-008 — Mots de passe techniques en clair dans les fichiers de configuration du poste

- **Gravité :** Faible · **Confiance :** Confirmed · **OWASP :** A04:2025 · **CWE :** CWE-256
- **Statut :** Risque accepté par Ludovic le 11/12/2026, jusqu'au passage au serveur (au plus tard le 11/03/2027) · **Vu d'abord :** R1 · **Vu en dernier :** R2
- **Emplacements :** `src/FgTransports.Poste/InstallationLocale.cs` (MotDePasseAdmin), `src/FgTransports.Donnees/ParametresConnexion.cs` (MotDePasse), `deploiement/serveur/Installer-Serveur.ps1:204` (connexion.json)
- **Trouvé par :** revue IA
- **Constat :** installation.json (mot de passe du super-administrateur de la base de test) et connexion.json (mot de passe technique fg_app) sont en clair.
- **Conséquence :** Toute personne qui utilise le PC peut lire ces fichiers et accéder directement à la base de test.
- **Correction :** Phase de test : acceptable (PC personnel, base locale). Au passage serveur : connexion.json en lecture pour les seuls utilisateurs du logiciel ; la sécurité repose sur les contrôles en base (déjà en place).
- **Revue R2 :** R2 : toujours présent. Au passage serveur, connexion.json (mot de passe fg_app) sera lisible par tous les comptes Windows : c'est voulu (chaque poste doit se connecter), donc la base doit tout contrôler elle-même (voir SEC-016, SEC-015). L'acceptation expire au passage serveur.

## SEC-011 — Liaisons réseau chiffrées sans vérification du certificat (PostgreSQL « Prefer », Winfret « faire confiance »)

- **Gravité :** Faible · **Confiance :** Needs check · **OWASP :** A04:2025 · **CWE :** CWE-295
- **Statut :** Risque accepté par Ludovic le 11/12/2026, jusqu'au passage au serveur (au plus tard le 11/03/2027) · **Vu d'abord :** R1 · **Vu en dernier :** R2
- **Emplacements :** `src/FgTransports.Donnees/ParametresConnexion.cs` (Ssl), `src/FgTransports.Reprise/ConnexionWinfret.cs` (FaireConfianceAuCertificat)
- **Trouvé par :** revue IA
- **Constat :** Par défaut, la connexion à PostgreSQL accepte une liaison non chiffrée ; celle à Winfret accepte tout certificat.
- **Conséquence :** Sur le réseau interne ou le VPN, quelqu'un placé entre le poste et le serveur pourrait lire le trafic. Sans effet en phase de test (tout est sur le même PC).
- **Correction :** Au passage sur le serveur : certificat sur PostgreSQL et Ssl = Require (ou VerifyFull) dans connexion.json.
- **Revue R2 :** R2 : toujours présent (Ssl « Prefer » sans vérification, lignes « host » acceptées par le script serveur, Winfret Encrypt=Optional). Sur le réseau, quelqu'un placé au milieu peut lire l'identifiant de session et le mot de passe saisi. À corriger AVANT le passage serveur (SSL obligatoire, certificat vérifié, hostssl).


# Écartés au tri (à relire par un humain)

- [R1] `src/FgTransports.Donnees/Parametrage/DepotParametrage.cs:31` (ai-review) : SQL construit avec des noms de tables/colonnes issus de définitions du code, mis entre guillemets (Q) ; aucune saisie utilisateur.
- [R1] `src/FgTransports.Reprise/GardeLecture.cs` (ai-review) : Requêtes Winfret modifiables, mais filtrées (SELECT seul) ET exécutées avec un compte vérifié en lecture seule.
- [R2] `src/FgTransports.Donnees/Migrations/0021*.sql (fg.reprise_parametre, reprise_lier, reprise_noter)` (ai-review (agent client)) : Vérifié sur une base complète : ces fonctions security definer ne sont PAS exécutables par fg_app (révoquées en 0021, non rendues par 0049).
- [R2] `src/FgTransports.MiseAJour/GestionnaireVersions.cs:58,77,85` (semgrep:csharp.lang.security.filesystem.unsafe-path-combine) : Chemins combinés avec des constantes du code ; le vrai point (nom de version du manifeste) est SEC-026.
- [R2] `.github/workflows/ci.yml:61,74,184` (zizmor:template-injection (informatif)) : Valeur tirée de Directory.Build.props du dépôt lui-même, pas d'une saisie extérieure (issue, titre de PR).
- [R2] `.github/workflows/ci.yml (blocs pwsh)` (semgrep (10 erreurs d'analyse)) : Erreurs de lecture du PowerShell par semgrep, pas des constats.
