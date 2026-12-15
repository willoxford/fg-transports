# FG Transports — Dossier de passation (pour un développeur)

*À jour de la version 1.42.0 (décembre 2026). Ce document s'adresse à un développeur C# qui doit reprendre le
logiciel sans aide : le comprendre, le modifier, le publier et le réparer. Il renvoie aux autres documents plutôt que
de les recopier.*

## 1. En une page

- **Quoi** : le logiciel de gestion de transport (TMS) de Transports Mazzariol SAS, qui remplace Winfret V.6 d'Abacom.
  Dossiers de transport, plannings, groupages, documents (CMR…), palettes, hausse gasoil, facturation client et
  fournisseur, reprise des données Winfret.
- **Qui** : le référent est **Ludovic Gagnerot** (co-gérant, responsable d'exploitation). Il n'est pas développeur : il
  décide du métier, pas de la technique. Le logiciel a été écrit avec Claude Code ; les instructions qui lui sont données
  sont dans `CLAUDE.md` et valent aussi pour un développeur humain.
- **Technique** : C# / .NET 10 (version longue durée), écrans WPF sous Windows, base PostgreSQL 16, accès par Npgsql +
  Dapper. Aucun service en ligne obligatoire : la base est sur le PC (phase de test) puis sur le serveur interne.
- **Documents à lire, dans l'ordre** :
  1. `docs/cahier-des-charges.md` — ce que le logiciel doit faire (la référence métier) ;
  2. `CLAUDE.md` — les règles non négociables (rien en dur, factures jamais modifiées, base Winfret en lecture seule…) ;
  3. `docs/conception.md` — comment il est construit (modèle de données, sécurité, choix, et un historique par version) ;
  4. `docs/exploitation.md` — installer, mettre à jour, sauvegarder, restaurer, passer au serveur ;
  5. `docs/plan-mise-en-service.md` — où en est le projet et ce qui reste à faire ;
  6. `docs/notice-test.md` et `deploiement/notes/` — ce que chaque version a changé, vu par l'utilisateur.

## 2. Préparer son poste de développeur

| Outil | Version | Remarque |
|---|---|---|
| SDK .NET | 10.0.x | Les écrans WPF ne tournent que sous Windows ; le reste (et les tests) se compile aussi sous Linux avec `-p:EnableWindowsTargeting=true`. |
| PostgreSQL | 16 | Pour les tests de la base. Extensions `pgcrypto`, `pg_trgm`, `unaccent` (paquet *contrib*). |
| Git | récent | Le dépôt est sur GitHub ; les versions sont publiées sur sa page *Releases*. |

```bash
dotnet build FgTransports.sln
```

```bash
dotnet test tests/FgTransports.Domaine.Tests
```

```bash
dotnet test tests/FgTransports.Donnees.Tests
```

Les tests de la base créent chacun une base `fgtest_…` jetable sur le PostgreSQL désigné par la variable
`FG_TEST_PG_ADMIN` (par défaut `Host=localhost;Username=postgres;Password=postgres`), puis la suppriment.
Comptez environ 1 min 30 pour les ~300 tests de la base, quelques secondes pour les ~340 tests des règles.

Lancer le logiciel sur une base d'essai : installer la version de test (voir `docs/exploitation.md` §0), ou construire le
kit avec `deploiement/Construire-Kit-Test.ps1` sous Windows.

## 3. Comment c'est construit

Les projets sont décrits dans `docs/conception.md` §2. En complément :

| Projet | Rôle |
|---|---|
| `FgTransports.Documents` | Fabrication des PDF (CMR, factures Factur-X, étiquettes…). |
| `FgTransports.Reprise` | Reprise des données Winfret (base SQL Server en lecture seule, ou exports Excel). |
| `FgTransports.Scans` | Lecture des CMR scannées (code-barres, reconnaissance de texte Windows). |
| `FgTransports.Claude` | Programme de liaison avec Claude (protocole MCP), éteint par défaut. |

**Le point essentiel : la plupart des règles sont dans la base, pas dans le C#.** Les écrans et les dépôts appellent
la base ; c'est elle qui refuse ce qui est interdit, même si un écran oublie de vérifier. Concrètement :

- **Sessions** : chaque connexion du logiciel porte `fg.session` (voir `Base.cs`). Sans session valide, la base refuse
  tout (sécurité de ligne, *row level security*).
- **Droits** : tables `fg.droits` et `fg.types_compte_droits` ; fonctions `fg.a_droit(code)` et `fg.exiger_droit(code)`.
  Un droit nouveau = une ligne dans `fg.droits` + son attribution aux types de compte, dans une migration.
- **Refus métier** : les déclencheurs lèvent une erreur avec le code `FG001` et un message en français destiné à
  l'utilisateur ; `TraductionErreurs` le transforme en `ErreurMetier`, que les écrans affichent tel quel.
- **Journal d'audit** : `fg.journal`, alimenté par les déclencheurs ; personne ne peut le modifier.
- **Temps réel** : la base prévient les postes par `NOTIFY` ; une fiche ouverte est verrouillée (`fg.verrous`).
- **Reprise Winfret** : `fg.en_reprise()` désactive certains contrôles seulement pendant une reprise en cours.
- **Nouvelle table** : `call fg.equiper_table(...)` lui ajoute sécurité de ligne, droits, horodatage, journal et temps réel.
- **Comptes de la base** : `fg_proprietaire` (possède tout, ne se connecte pas), `fg_app` (le logiciel),
  `fg_sauvegarde` (le service de sauvegarde). Les comptes des personnes sont dans `fg.utilisateurs`, pas dans PostgreSQL.

## 4. Faire une modification

1. **Comprendre la règle métier.** Si elle est floue, la demander à Ludovic, ne jamais l'inventer. Tant que Ludovic n'a
   pas dit qu'on a atteint le niveau de Winfret, on reproduit Winfret, sans « amélioration ».
2. **Écrire le test d'abord** : règle pure dans `tests/FgTransports.Domaine.Tests`, règle de la base dans
   `tests/FgTransports.Donnees.Tests` (s'inspirer d'un fichier existant, par exemple `TiersBloquesTests.cs`).
3. **Si la base change : une nouvelle migration** `src/FgTransports.Donnees/Migrations/NNNN_nom.sql` (numéro suivant).
   - Ne **jamais** modifier une migration déjà publiée : son empreinte est vérifiée, et elle est déjà appliquée chez
     l'utilisateur.
   - Chaque migration s'exécute en une seule transaction, avec le rôle `fg_proprietaire`.
   - **Depuis la version 1.42.0 (migration 0049), une nouvelle fonction n'est appelable par personne** : il faut
     écrire `grant execute on function fg.ma_fonction(...) to fg_app;` (et `fg_sauvegarde` si le service en a besoin).
     Une fonction interne ne se donne à personne.
   - Une liste métier (statuts, services, sens…) ne s'écrit jamais en dur : c'est une table paramétrable.
4. **Si un écran change** : le lancer avec `FgTransports.Client.exe --verifier-ecrans` (fait aussi par GitHub) et relire
   contrastes, alignements et densité. Écrans compacts, tableaux denses, détail sur un clic.
5. **Version** : augmenter `<Version>` dans `Directory.Build.props`, écrire `deploiement/notes/X.Y.Z.md` (court, en
   français, pour Ludovic), ajouter une section à `docs/notice-test.md` et une section « ### Version X.Y.Z » dans
   `docs/conception.md`.
6. **Commit en français**, puis envoi sur GitHub.

## 5. Publier une version

À chaque envoi sur GitHub, `.github/workflows/ci.yml` :

1. lance tous les tests sous Linux, avec un vrai PostgreSQL 16 ;
2. sous Windows, construit le kit (`deploiement/Construire-Kit-Test.ps1`, logiciel autonome : rien à installer chez
   l'utilisateur), vérifie tous les écrans, puis fait l'**essai complet comme l'utilisateur** : installer, lancer,
   sauvegarder, mettre à jour, revenir en arrière, réinitialiser, restaurer, **catastrophe** (désinstallation complète,
   réinstallation, restauration d'une sauvegarde rangée ailleurs : les données doivent être identiques), désinstaller ;
3. si tout est vert **et** que le numéro de version est nouveau, publie la version sur la page *Releases*.

Les PC récupèrent alors la version par « Mettre à jour ». Une version déjà publiée n'est jamais republiée : pour
corriger, on publie le numéro suivant.

## 6. Réparer

| Situation | Que faire |
|---|---|
| Une mise à jour s'est mal passée | Double-clic « Revenir à la version précédente » : version **et** données d'avant la mise à jour. |
| Données abîmées ou supprimées par erreur | « Restaurer une sauvegarde » (une copie de l'état actuel est faite avant). Sauvegardes dans `Sauvegardes\`, celles d'avant chaque mise à jour dans `Sauvegardes\Avant mises a jour\`. |
| PC perdu | Réinstaller la dernière version, recopier le dossier « Sauvegardes » gardé ailleurs dans le nouveau dossier « Sauvegardes », puis « Restaurer une sauvegarde » (ou `FgPoste --restaurer --fichier <chemin>`) ; les documents joints rangés à côté reviennent aussi. C'est l'essai « catastrophe » de GitHub. |
| Le logiciel refuse de démarrer | Lire `systeme\journaux\outils.log` et `postgres.log` dans le dossier d'installation. |
| Message « version trop ancienne » | Un poste n'est pas à jour : « Mettre à jour » sur ce poste. |
| Une fiche reste « ouverte par quelqu'un » | Le verrou tombe seul environ 3 minutes après que le poste qui la tient a cessé de signaler sa présence (logiciel fermé, PC arrêté). |
| Sur le serveur | Voir `docs/exploitation.md` §2 à §7 (`FgOutils`). |

Pour regarder la base à la main : `systeme\pgsql\bin\psql.exe`, port et mot de passe dans
`systeme\config\installation.json` (ce fichier ne doit jamais quitter le PC). Ne jamais modifier une facture émise,
ni le journal.

## 7. Pièges connus

- **Dates** : Npgsql 10 lit les colonnes `date` en `DateOnly`. Un convertisseur Dapper (`DateTimeTypeHandler`, dans
  `Base.cs`) garde `DateTime` partout ; de même `time` (lu en `TimeOnly`) est rendu en `TimeSpan` (`TimeSpanTypeHandler`).
  Une lecture sans Dapper (`DataTable`, `GetValue`) recevrait `DateOnly`/`TimeOnly`. Non couverts : `date[]` (lu en
  `DateOnly[]`) et une `date` lue dans un `string` (refusée par Dapper) : convertir côté SQL (`::timestamp`, `to_char`).
- **Droits par défaut de PostgreSQL** : un `alter default privileges … in schema …` ne retire rien de ce qui est donné
  globalement (c'était le cas avant la migration 0049).
- **Rôles partagés par tout le serveur** : plusieurs bases de test en parallèle créent les mêmes rôles ; l'amorçage
  (`Migrateur.AmorcerAsync`) est sérialisé et recommence en cas de collision.
- **Ne jamais** mettre dans le dépôt un mot de passe, une adresse de serveur, ou des données réelles de clients
  (les tests utilisent des données inventées). La base Winfret se lit **uniquement** avec un compte en lecture seule.
- **Montants** : toujours `decimal` en C# et `numeric` dans la base, jamais `double`.
- **Contrôles de droits** : jamais fondés sur un réglage `current_setting('fg.…')` (n'importe quelle connexion peut le
  poser) ; utiliser une table de marques liée à la transaction (`facturation_transactions`, `fusion_transactions`).
  Toute nouvelle table lisible doit dire **qui** peut la lire (politique RLS avec `fg.a_droit`), pas seulement
  « session valide ». Registre de sécurité : `.security-audit/FINDINGS.md`.

## 8. Échéances techniques

| Élément | Suivi jusqu'à | À prévoir |
|---|---|---|
| .NET 10 | novembre 2028 | Passer à la version longue durée suivante (.NET 12, attendue fin 2027) dans le courant de 2028. |
| PostgreSQL 16 | novembre 2028 | Passer à une version plus récente avec `pg_upgrade` ou sauvegarde / restauration, avant fin 2028. |
| Npgsql 10 | — | Mettre à jour en même temps que .NET (voir le piège des dates, §7). |

## 9. Accès à transmettre

- Le dépôt GitHub (lecture et écriture) et le droit de publier des versions.
- Le PC de Ludovic (phase de test), puis le serveur interne et le VPN de l'agence Nord : **demandés à l'entreprise**,
  jamais notés dans le dépôt.
