# Périmètre de l'audit de sécurité : FG Transports

- **Audité par :** Claude Code · **Date :** 2026-12-09 · **Commit :** bb05c59 (version 1.11.0)
- **Objet et utilisateurs :** logiciel de gestion de transport (TMS) de Transports Mazzariol SAS, remplaçant Winfret V.6. Utilisé par l'exploitation, le secrétariat et la comptabilité des deux agences.
- **Technique :** C# / .NET 8, WPF (postes Windows), PostgreSQL 16 ; outils d'installation et de mise à jour Windows ; intégration continue GitHub Actions.
- **Exposition :** réseau interne uniquement (agence Nord par VPN). Aucun service sur internet. Phase de test : tout sur le PC de Ludovic. Seule sortie internet : consultation et téléchargement des versions sur GitHub.
- **Données :** données personnelles (contacts, chauffeurs), RIB / IBAN des tiers, données commerciales (prix, marges, factures), mots de passe des utilisateurs (empreintes bcrypt).
- **Pays et secteur :** France, transport routier de marchandises (RGPD, facturation électronique Factur-X).
- **Autorisation :** Ludovic Gagnerot (propriétaire du logiciel) a demandé l'audit le 2026-12-09.
- **Dans le périmètre :** tout `src/`, les migrations SQL, `deploiement/`, `.github/workflows/`. **Hors périmètre :** les polices embarquées, le PostgreSQL fourni (binaires), la base Winfret elle-même.
- **Dépôt :** privé (willoxford/fg-transports). Registre versionné : oui (sauf `raw/`).
- **Connecteurs :** aucun (rien envoyé à un service tiers ; seul NuGet a reçu la liste des paquets pour la recherche de vulnérabilités).
- **Seuil (gate) :** par défaut — aucun Critique ou Élevé ouvert ; chaque Moyen corrigé ou accepté par l'approbateur (Ludovic).
- **Couverture :** **Réduite** — pas d'outil d'analyse de code ni de recherche de secrets installé (gitleaks, semgrep absents ; installation non demandée en l'absence de l'utilisateur). Code et secrets : revue humaine (IA) + recherche par motifs. Dépendances : `dotnet list package --vulnerable`.

## Carte de la surface d'attaque
- **Points d'entrée :** écrans WPF (saisie), fichiers importés (exports Winfret .xls/.xlsx/.csv, trajets CSV, documents joints, glisser-déposer), sauvegardes à restaurer, fichiers de mise à jour (GitHub ou Téléchargements), lignes de commande des outils (FgPoste, Installer).
- **Authentification :** `fg.ouvrir_session` (bcrypt, blocage 5 min après 5 échecs) ; ensuite un identifiant de session (GUID) porté par chaque connexion (`fg.session`). Tous les postes partagent le rôle PostgreSQL `fg_app`.
- **Autorisations :** dans la base : RLS « session valide » sur chaque table, déclencheurs `controler_droits` par opération, fonctions `security definer` avec `fg.exiger(...)`. Les écrans masquent en plus ce qui n'est pas permis.
- **Stockage et appels externes :** PostgreSQL ; dossier partagé des documents ; SQL Server Winfret en lecture seule (compte vérifié, garde SELECT) ; api.github.com et téléchargements GitHub.
- **IA :** aucune.
- **Infrastructure / CI :** GitHub Actions (tests, kit Windows, publication de version).
- **Taille :** ~19 900 lignes C#, ~4 300 lignes SQL, ~3 800 lignes XAML.

## Points sensibles revus en priorité
1. Connexion, sessions, mots de passe.
2. Droits en base (RLS, déclencheurs, fonctions `security definer`).
3. RIB et journal d'audit.
4. Documents joints (stockage, ouverture).
5. Mise à jour automatique (téléchargement, exécution).
6. Reprise Winfret (lecture seule garantie).
7. SQL construit dans le code C#.
8. Sauvegarde / restauration, intégration continue.
