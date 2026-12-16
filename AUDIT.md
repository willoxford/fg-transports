# Audit complet de FG Transports — 16 et 17 décembre 2026

(Rapport en cours de rédaction : complété à chaque étape.)

## 1. Inventaire

### Le projet en 5 lignes
- **But** : le logiciel de gestion de transport de Transports Mazzariol. Il remplace Winfret : dossiers, plannings, groupages, CMR, palettes, factures clients et fournisseurs.
- **Technique** : un programme Windows installé sur chaque PC (C# .NET 10, WPF) et une base PostgreSQL 16. Il n'y a pas de site web.
- **Lancement** : des fichiers à double-cliquer (Installer, Lancer, Mettre à jour, Sauvegarder / Restaurer…). Les nouvelles versions sont publiées sur GitHub et récupérées par « Mettre à jour ».
- **Hébergement** : aujourd'hui, tout est sur votre PC (phase de test). Plus tard, la base ira sur le serveur interne de l'entreprise, avec l'agence Nord reliée par VPN. La base n'est jamais ouverte sur internet.
- **Taille** : environ 90 000 lignes de code, 61 écrans, 59 évolutions de la base, plus de 800 tests automatiques.

### Fichiers d'instructions pour l'IA
| Fichier | Taille | Rôle |
|---|---|---|
| `CLAUDE.md` | 4 Ko (42 lignes) | Les règles du projet pour Claude |
| `.claude/settings.json` | 0,3 Ko | Interdit de modifier les skills de design |
| `.claude/skills/` (3 skills + README) | 2 Mo, 182 fichiers | Conseils de design copiés de projets publics |
| `docs/cahier-des-charges.md` | 50 Ko | Le document de référence (le « quoi ») |
| `docs/connaissance-metier.md` | 46 Ko | D'où vient chaque règle métier |
| `docs/conception.md` | 112 Ko | Choix techniques, version par version |
| `docs/notice-test.md` | 75 Ko | Vos fiches de test, version par version |
| `docs/exploitation.md`, `passation.md`, `plan-mise-en-service.md` | 21 + 12 + 11 Ko | Installer, sauvegarder ; dossier pour un futur développeur |
| `docs/audits/`, `docs/retours/`, `docs/etudes/` | ~120 Ko | Rapports d'audit, vos retours de test, études |

Seuls `CLAUDE.md`, `.claude/settings.json` et les skills sont des instructions pour l'IA. Les autres sont la documentation du projet : ils servent aussi à un humain, donc on les garde.

### Tri des phrases de `CLAUDE.md`
| Phrase | Catégorie | Décision |
|---|---|---|
| « logiciel Windows (C# / .NET 8, WPF) » | Recopie le code, et c'était **faux** (le projet est en .NET 10) | Supprimé |
| « Montants en décimal exact » | Vérifiable par programme | Devenu un test (aucun nombre à virgule flottante pour un montant, ni dans la base ni dans le code) ; phrase raccourcie |
| « Une facture émise ne se modifie jamais » | Déjà vérifiée par la base (refus FG014) et par des tests | Phrase raccourcie, renvoi au test |
| « La base Winfret n'est jamais modifiée… compte en lecture seule » | Vérifiable | Devenu un test : toute requête vers Winfret passe par le contrôle de lecture seule |
| « Aucun identifiant, mot de passe ou adresse de serveur dans le dépôt » | Vérifiable | Devenu un test qui fouille le dépôt. Il a trouvé une adresse d'exemple (192.168.1.10) dans une bulle d'aide : retirée |
| Skills « jamais modifiées à la main » | Déjà bloqué par `.claude/settings.json` | Devenu un test qui vérifie le blocage ; phrase supprimée |
| « vérifier l'écran au lancement (`--verifier-ecrans`) » | Déjà fait par l'intégration continue sous Windows | Phrase supprimée |
| Tenir à jour notes de version, notice et conception | Oubli fréquent, vérifiable | Devenu un test : une version sans ses notes, sa notice ou sa section de conception fait échouer les tests |
| Vous n'êtes pas développeur, je décide de la technique, questions seulement sur le métier | Jugement | Gardé |
| Tout paramétrable, modulaire, temps réel, pas d'écrasement silencieux | Jugement (pas vérifiable par un programme simple) | Gardé |
| « Les imports ne changent pas le système », « D'abord faire comme Winfret » | Jugement | Gardé |
| Phase de test, fichiers à double-cliquer, passage au serveur sur votre demande | Jugement | Gardé |
| Lot par lot, tests pour tous les calculs, documentation et commits en français | Jugement | Gardé |
| Design : compact, tableaux denses, jamais le style d'un autre produit, relire contrastes | Jugement | Gardé |

Les tests ajoutés sont dans `tests/FgTransports.Domaine.Tests/GardeFousDepotTests.cs`. Le test des migrations a aussi trouvé un trou historique dans la numérotation (la n°4 n'a jamais existé). Il est sans conséquence, et il est maintenant le seul admis.
