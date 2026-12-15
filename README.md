# FG Transports

Logiciel de gestion de transport (TMS) de Transports Mazzariol, remplaçant de Winfret V.6.

## Documents
- `docs/cahier-des-charges.md` : le document de référence.
- `docs/connaissance-metier.md` : les notes de travail.
- `docs/conception.md` : comment le logiciel est construit (modèle de données, sécurité, choix techniques).
- `docs/exploitation.md` : installer, mettre à jour, sauvegarder, restaurer.
- `docs/passation.md` : tout ce qu'il faut à un développeur pour reprendre le logiciel seul.
- `docs/plan-mise-en-service.md` : le plan jusqu'à la bascule et Winfret en secours.
- `docs/notice-test.md` : notice de test de la version en cours.
- `docs/reference/` : captures d'écran Winfret et exemples de documents.
- `CLAUDE.md` : les instructions pour Claude Code.

## Code
- `src/` : le logiciel (voir `docs/conception.md` §2).
- `tests/` : tests automatiques. Les tests de base de données ont besoin d'un PostgreSQL 16 :
  variable `FG_TEST_PG_ADMIN` (par défaut `Host=localhost;Username=postgres;Password=postgres`).
- `deploiement/Construire-Kit-Test.ps1` : construction de la version de test locale ; `deploiement/notes/` : la note de chaque version.
- `deploiement/serveur/` : installation sur le serveur (pour plus tard).

```bash
dotnet test FgTransports.sln
```

À chaque envoi sur GitHub, la version de test est construite et essayée sur une machine Windows (installation,
mise à jour, retour arrière, sauvegarde, restauration, désinstallation). Si son numéro de version est nouveau
(`Directory.Build.props`), elle est publiée sur la page *Releases* : c'est là que « Mettre à jour » la récupère.
