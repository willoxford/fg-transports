# FG Transports

Logiciel de gestion de transport (TMS) de Transports Mazzariol, remplaçant de Winfret V.6.

## Documents
- `docs/cahier-des-charges.md` : le document de référence.
- `docs/connaissance-metier.md` : les notes de travail.
- `docs/conception.md` : comment le logiciel est construit (modèle de données, sécurité, choix techniques).
- `docs/exploitation.md` : installer, mettre à jour, sauvegarder, restaurer.
- `docs/notice-test-lot-1.md` : notice de test du lot en cours.
- `docs/reference/` : captures d'écran Winfret et exemples de documents.
- `CLAUDE.md` : les instructions pour Claude Code.

## Code
- `src/` : le logiciel (voir `docs/conception.md` §2).
- `tests/` : tests automatiques. Les tests de base de données ont besoin d'un PostgreSQL 16 :
  variable `FG_TEST_PG_ADMIN` (par défaut `Host=localhost;Username=postgres;Password=postgres`).
- `deploiement/` : construction du kit d'installation Windows et scripts d'installation.

```bash
dotnet test FgTransports.sln
```

Le kit d'installation Windows est construit automatiquement à chaque envoi sur GitHub (onglet *Actions*,
artefact « FgTransports-kit-lot-1 »).
