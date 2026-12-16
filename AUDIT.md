# Audit complet de FG Transports — 16 et 17 décembre 2026

Branche de travail : `audit-2026-12-16`, un enregistrement (commit) par étape, chacun annulable séparément.
**Rien n'est publié** : cette branche ne crée pas de version et ne touche pas votre PC. Rien n'a été fait sur une vraie base de données.

## En bref : l'état de santé du projet
1. **Solide sur l'essentiel.** Les montants sont exacts, une facture émise ne peut pas être modifiée, Winfret n'est lu qu'en lecture seule, et les droits sont contrôlés par la base elle-même. Plus de 890 tests automatiques passent.
2. **Aucun mot de passe ni clé secrète** n'a été trouvé dans le code ni dans son historique. Aucun composant utilisé n'a de faille connue.
3. **Point faible corrigé cette nuit :** quand une erreur arrivait, le logiciel n'en gardait aucune trace. Il tient maintenant un journal technique sur chaque PC.
4. **À surveiller avant la reprise des données Winfret :** trois écrans (factures fournisseurs, suivi des factures, liste « Tout » des dossiers) vont ralentir avec des dizaines de milliers de dossiers. Il faut deux index et une réécriture, qui demandent votre accord (changement de la base).
5. **Données personnelles (RGPD) :** rien n'est jamais effacé (historique, connexions, documents). C'est à décider avec votre comptable avant la mise en service.

## Les problèmes trouvés, du plus grave au moins grave
| Gravité | Quoi | Risque concret pour vous ou vos clients | État |
|---|---|---|---|
| Critique | Corrections de l'audit de nuit n°7 (version 1.57.0, dont la base 0059) pas encore publiées | En mode test, supprimer un avoir pouvait faire **facturer deux fois** un dossier ; des CMR scannées pouvaient s'écraser | **Votre décision** (question 1) |
| Critique | Aucune trace des erreurs sur les PC | Impossible de comprendre une panne après coup | **Corrigé** |
| Critique | Si le service de sauvegarde s'arrête, aucune alerte (seul un échec déclaré s'affiche) | Découvrir trop tard qu'il n'y a plus de sauvegarde | **Votre décision** (question 5) |
| Critique | Lenteurs prévisibles après la reprise Winfret : factures fournisseurs (0,5 s avec 1 seule facture, environ 30 s avec 500), suivi des factures, règlements | Écrans inutilisables le jour de la mise en service | **Votre décision** (question 2 : index dans la base) |
| Critique | RGPD : aucune durée de conservation, rien ne peut être effacé ni anonymisé | Non-conformité si un chauffeur ou un client demande l'effacement | **Votre décision** (question 4) |
| Important | 4 fonctions de la base répondent sans connexion (TVA d'une facture, motif de blocage d'un tiers…) | Quelqu'un qui a le mot de passe technique d'un PC peut lire ces informations sans compte | **Votre décision** (question 2, même changement de base) |
| Important | Les prix d'achat et les marges sont lisibles par tout utilisateur connecté, en passant par le mot de passe technique, même sans le droit « marges » | Un employé débrouillard pourrait voir les marges | **Votre décision** (question 3) |
| Important | Les documents joints (dont les PDF de factures fournisseurs) sont lisibles par tous ; sur le serveur, le dossier partagé sera ouvert à tous | Fuite interne de documents | Plus tard (au passage au serveur) |
| Important | Les sauvegardes ne sont pas chiffrées, et les copies de documents ne sont jamais purgées | Une clé USB de sauvegarde perdue expose tout ; le disque se remplit | Plus tard (au passage au serveur) |
| Important | Connexion perdue (VPN coupé) pendant un enregistrement : message « erreur inattendue » en anglais technique | Incompréhension, ressaisie en double | **Corrigé** |
| Important | Deux personnes qui enregistrent exactement en même temps : message technique | Idem | **Corrigé** (« un collègue modifiait… recommencez ») |
| Important | Le lien d'appel (Webex) acceptait d'autres programmes que le téléphone | Un réglage mal tapé lance un programme inattendu | **Corrigé** (liste de liens autorisés) |
| Important | « Mettre à jour » pouvait chercher pendant 30 minutes si internet était bloqué | Attente sans fin | **Corrigé** (20 secondes) |
| Important | Liste des dossiers sur « Tout » : 2 s pour 92 000 dossiers, plus l'affichage ; recherche Ctrl+K : 0,2 s à chaque touche | Lenteur au quotidien | Plus tard (une partie demande un index : question 2) |
| Important | Un test automatique échouait entre minuit à Paris et minuit en temps universel | Fausse alerte qui masque les vraies | **Corrigé** |
| Confort | Code jamais utilisé (7 morceaux) et un composant inutile | Rien pour vous ; le code est plus simple à maintenir | **Corrigé** (supprimés) |
| Confort | Mise en forme du code non vérifiée | Rien pour vous | **Corrigé** (règle automatique + vérification à chaque envoi) |
| Confort | Composants en retard de version (Npgsql 11, lecture PDF, SQL Server 8, programme Claude 2.x, outils de test) | Aucun risque connu aujourd'hui ; les grosses montées de version demandent des essais | Plus tard |
| Confort | Fiche groupage sans barre de défilement sur un petit écran ; netteté sur deux écrans d'échelle différente | Bas de la fiche caché sur un portable 1366×768 avec agrandissement | Plus tard |
| Confort | Quelques morceaux de code en double (lecture des réglages, saisie des nombres) | Rien pour vous | Plus tard |

« Mobile » : sans objet. FG Transports est un logiciel Windows, il n'a ni site ni application pour téléphone. Les fenêtres tiennent dans l'écran, même sur un portable.

Appels payants : **aucun**. Le logiciel n'appelle aucune intelligence artificielle payante : Claude passe par l'application Claude installée sur le PC. La lecture des CMR se fait sur le PC. Seul GitHub est contacté, quand vous cliquez sur « Mettre à jour ».

## Ce que j'ai supprimé, et pourquoi
- **Dans le code** (jamais appelés nulle part, vérifié) :
  - un filtre de liste ;
  - une fiche « utilisateur connecté » ;
  - une lecture d'une ligne de planning ;
  - une liste des factures fournisseurs par période ;
  - un format de date et d'heure ;
  - deux fonctions « placer dans la recherche » (Ctrl+F n'a jamais été branché).
- **Le composant CommunityToolkit.Mvvm** : il n'était utilisé par aucun écran.
- **Dans la bulle d'aide de l'écran de reprise Winfret** : une adresse IP d'exemple. La règle « aucune adresse de serveur dans le dépôt » est maintenant vérifiée par un test.
- **Dans `CLAUDE.md`** :
  - « .NET 8 », qui était faux (le projet est en .NET 10) ;
  - les phrases désormais vérifiées par des tests (voir l'annexe A) ;
  - « écrire des tests » et « tenir conception.md à jour ». L'essai à deux sessions (annexe B) montre que Claude le fait de lui-même, en suivant les habitudes du projet.

Rien n'a été supprimé dans vos données ni dans la base.

## Les erreurs qui reviennent deviennent des tests, pas des phrases
Nouveaux tests qui échouent si l'erreur revient :
- un montant en nombre à virgule flottante (non exact) ;
- un mot de passe, une clé ou une adresse de serveur dans le dépôt ;
- une requête vers Winfret qui ne passe pas par le contrôle de lecture seule ;
- une migration de base mal numérotée ;
- une version sans ses notes, sa notice ou sa section de conception ;
- les skills de design déverrouillées ;
- un code qui n'est pas mis en forme (vérifié à chaque envoi) ;
- 64 cas limites de calcul : champ vide, zéro, négatif, très grand nombre, caractères spéciaux ;
- les messages d'erreur clairs et le journal technique.

Une limite reste. L'essai a montré qu'une session de Claude a tranché seule une petite question métier : « que faire si le taux réglé est vide ? ». Elle l'a fait malgré la règle « une règle métier floue se demande ». Aucun programme ne peut vérifier cela. La seule protection est votre relecture des notes de chaque version, où Claude doit écrire les choix qu'il a faits seul.

## Les parcours essentiels et leurs tests
Ces parcours sont testés de bout en bout sur une vraie base. Il n'y a pas de site web, donc pas de test dans un navigateur : les tests jouent le rôle des utilisateurs.
1. **Connexion** : nouvel employé, mot de passe provisoire, essais ratés, droits de chacun (`ScenariosUtilisateursTests`).
2. **Du dossier à la relance** : 100 commandes, saisie, groupage, livraison, facture, règlement, relance (`ParcoursCompletTests`).
3. **Travail à plusieurs** : deux exploitants sur le même dossier, aucun écrasement, fiche libérée si un PC plante.
4. **Avoir et remboursement** : avoir total, avoir partiel, remboursement en deux fois, hausse gasoil sur un mois complet.
5. **Sauvegarde et restauration** : à chaque envoi, l'intégration continue simule la perte du PC, la réinstallation et la restauration, puis compare les données.

**Résultat : 524 tests de calcul et 375 tests sur une vraie base, tous réussis** (et la compilation complète sans erreur).

## Données personnelles (RGPD) : ce qui est gardé, où, et qui y a accès
| Données | Où | Qui peut les voir | Durée |
|---|---|---|---|
| Comptes des employés (nom, téléphone, e-mail, identifiant, mot de passe chiffré) | Base | Administrateur (droit « gérer les utilisateurs ») | Toujours (désactivation seulement) |
| Connexions (PC, heures), essais de connexion ratés | Base | Administrateur | Toujours |
| Tiers et contacts (adresse, téléphones, e-mails, mémo interne, chauffeurs indépendants) | Base | Tout utilisateur connecté ; export Excel de la liste | Toujours (désactivation seulement) |
| RIB (titulaire, IBAN, BIC) | Base | Droit « RIB » seulement ; jamais Claude | Tant que le tiers existe |
| Historique de toutes les modifications | Base | Droit « journal » | **Toujours, impossible à effacer** (voulu pour la traçabilité ; l'IBAN y est masqué) |
| Dossiers (contacts et téléphones d'enlèvement/livraison, immatriculations, chauffeurs) | Base | Utilisateurs avec les droits dossiers | Toujours (archivage) |
| CMR scannées (signatures), pièces jointes, e-mails Outlook | Dossier des documents (sur le serveur plus tard) | Tous les utilisateurs du dossier partagé | Toujours |
| Copies temporaires de PDF | Dossier temporaire de chaque PC | L'utilisateur du PC | Jamais nettoyées |
| Sauvegardes (tout ce qui précède) | Dossier Sauvegardes + copie | Administrateurs | 30 jours pour la base, **toujours** pour les documents ; non chiffrées |
| Envoyé à Claude (si l'administrateur l'allume) | Application Claude du PC | Selon les droits Claude de l'utilisateur | Hors de l'entreprise |
| Journal technique (nouveau) | Chaque PC | L'utilisateur du PC | 6 mois |

## Les décisions qui vous attendent
1. **Publier la version 1.57.0** (corrections de l'audit de nuit n°7, contrôles de cette nuit, journal technique) ? Elle change la base (0059) : ajout de contrôles, aucune donnée effacée. Une sauvegarde est faite avant, et le retour arrière reste possible.
   *Ma recommandation : oui.* Elle corrige un risque de double facturation.
2. **Une évolution de la base « vitesse et sécurité »** (0060) ? Elle contient :
   - 2 index pour le suivi des factures et les règlements ;
   - la réécriture du calcul des factures fournisseurs ;
   - un index pour la recherche et la liste des dossiers ;
   - l'obligation d'être connecté pour 4 fonctions ;
   - le retrait d'une fonction inutilisée.

   Rien ne change à l'écran, sauf la vitesse.
   *Ma recommandation : oui, avant la reprise Winfret.*
3. **Prix d'achat et marges.** Faut-il les cacher, dans la base elle-même, aux utilisateurs sans le droit « marges » ? Ou acceptez-vous ce risque tant que tout est sur votre PC ?
   *Ma recommandation : accepter pendant la phase de test, corriger avant le passage au serveur.*
4. **Durées de conservation (RGPD).** Combien de temps garder les connexions, les essais de connexion ratés, les documents scannés, et les contacts des tiers désactivés ? Faut-il pouvoir anonymiser un chauffeur ou un contact qui le demande ?
   *Ma recommandation : demander à votre comptable. En général, 10 ans pour les pièces comptables et 1 an pour les connexions. Une anonymisation sur demande, qui garde les factures intactes.*
5. **Alerte « pas de sauvegarde ».** Au bout de combien d'heures sans sauvegarde réussie faut-il afficher le bandeau rouge ? Ce sera un réglage modifiable.
   *Ma recommandation : 26 heures* (une sauvegarde par jour, plus une marge).
6. **Skills de design (2 Mo).** L'essai ne portait pas sur un écran, il ne permet donc pas de juger leur utilité.
   *Ma recommandation : les garder, et refaire l'essai lors de la prochaine modification d'écran.*

Les 12 questions métier de l'audit de nuit n°7 sont dans `docs/audits/2026-12-audit-nuit-7.md`.

## Annexe B — Essai à deux sessions des instructions (étape 7)
- **Tâche réelle** : rendre réglable la TVA proposée à 20 % sur les factures des sous-traitants. Elle était écrite en dur dans le code.
- **A** : session neuve avec toutes les instructions. **B** : session neuve avec un `CLAUDE.md` de deux lignes et sans skills.
- **Fichiers ouverts** :
  - Aucune des deux n'a ouvert `connaissance-metier.md`, `exploitation.md` ni les skills.
  - A a seulement cherché un mot dans le cahier des charges ; B ne l'a pas ouvert.
  - `CLAUDE.md` est donné d'office à chaque session, sans qu'elle ait à l'ouvrir.
  - Les deux ont lu le code concerné, les notes de version précédentes, la notice et la conception, pour faire pareil.
- **Résultat** : travail équivalent. Dans les deux cas, il y a un réglage dans « Paramètres divers », une évolution de la base, des tests, les notes de version, la notice, la conception et les commits en français. B a même ajouté plus de contrôles (taux refusé s'il n'est pas entre 0 et 100). Aucune des deux n'a posé de question métier.
- **Conclusion** : A n'est pas nettement meilleur. J'ai retiré de `CLAUDE.md` ce que B a fait sans qu'on le lui dise.
  - J'ai gardé les règles qui n'étaient pas mises à l'épreuve par cette tâche : faire comme Winfret, ne rien installer sur le serveur, les imports ne changent pas le système, vous parler simplement. Elles servent dans des cas plus rares, mais graves.
  - Les deux essais ont été poussés sur des branches à part, jamais publiées : `claude/taux-tva-sous-traitants-…`, `claude/taux-tva-fournisseur-reglable` et `ablation-b-2026-12-16`. Elles pourront être supprimées.

## Annexe A — Inventaire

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
