# Plan de mise en service de FG Transports

*Rédigé le 15/12/2026, après l'échange avec Abacom. Les dates sont des **propositions** : elles bougent selon vos retours.*

## L'idée générale

1. On termine d'abord le travail pour arriver **au niveau de Winfret**. C'est vous qui dites quand on y est.
2. On rend le logiciel **solide pour durer** : outils à jour, une personne de secours, une facture électronique en règle.
3. On l'installe sur le serveur, puis on le fait tourner **à côté de Winfret**, d'abord en petit, puis en entier.
4. Winfret reste en **secours pendant au moins un an** après la bascule. On ne l'arrête que lorsque tout est prouvé.

À chaque étape, il y a une **porte** : une liste de conditions à remplir avant de passer à la suite. Si une condition n'est pas remplie, on ne passe pas.

---

## Étape 1 — Arriver au niveau de Winfret (décembre 2026 → février 2027)

**Où on en est :** les lots 1 à 9 du cahier des charges sont faits (dossiers, plannings, groupages, documents, palettes, hausse gasoil, facturation client et fournisseur, reprise Winfret, travail à plusieurs). La version 1.41.0 est publiée.

**Ce qu'il reste :**

| N° | Tâche | Qui |
|---|---|---|
| 1.1 | Tester la version 1.41.0 : la reprise de vos 59 659 tiers et le blocage des tiers | Vous |
| 1.2 | Faire le tri des doublons de tiers (environ 4 800 groupes proposés) | Vous, Compta, Secrétariat |
| 1.3 | Répondre aux 5 questions métier de l'audit de nuit n°5 | Vous et votre comptable |
| 1.4 | Obtenir l'accès en **lecture seule** à la base Winfret, avec un compte en lecture seule fourni par Abacom, pour reprendre les dossiers et l'historique | Abacom, à demander dans la réponse à Thierry |
| 1.5 | Faire une journée « comme d'habitude » : refaire dans FG Transports le travail d'une vraie journée de Winfret, avec de fausses données | Vous, puis un exploitant |
| 1.6 | Corriger tout ce qui manque ou diffère de Winfret | Claude |
| 1.7 | Récupérer les éléments encore manquants : facture de quinzaine, lettre de relance, export EBP, lettrage | Compta |

**Porte 1 :** vous dites par écrit « on est au niveau de Winfret ». Rien d'autre ne passe avant.

---

## Étape 2 — Rendre le logiciel solide pour durer (janvier → mars 2027, en même temps que l'étape 1)

C'est la réponse directe aux inquiétudes d'Abacom. Ces tâches sont techniques : je les fais sans vous demander de choix.

| N° | Tâche | Pourquoi |
|---|---|---|
| 2.1 | ✅ **Fait en 1.42.0** — Passer à la nouvelle version de la boîte à outils Microsoft (.NET 10), suivie jusqu'en novembre 2028 | La version précédente (.NET 8) n'est plus suivie par Microsoft depuis novembre 2026 |
| 2.2 | ✅ **Vérifié en 1.42.0** — PostgreSQL 16 est suivi jusqu'en novembre 2028 : on le garde, changement à prévoir en 2028 (noté dans le dossier de passation) | Même raison |
| 2.3 | ✅ **Fait en 1.42.0** (`docs/passation.md`) — **Dossier de passation** : comment le logiciel est construit, comment le modifier, le publier, réparer la base | Pour qu'un développeur qui ne me connaît pas puisse reprendre la main en une semaine |
| 2.4 | Faire un audit de sécurité complet avant l'installation sur le serveur — **fait le 15/12/2026** (audit R2, `.security-audit/`), corrections en 1.43.0 ; restent : signature des programmes (achat d'un certificat), actions GitHub figées, chiffrement vérifié de la liaison (au passage serveur) | Comptes, mots de passe, droits, sauvegardes |
| 2.5 | ✅ **Fait en 1.42.0**, refait automatiquement à chaque version — Restauration complète « catastrophe » : PC mort, on réinstalle tout depuis une sauvegarde | Prouver que les sauvegardes marchent vraiment |
| 2.6 | Prévoir un mode « lecture seule de secours » : si le logiciel ne démarre plus, on peut quand même sortir la liste des dossiers du jour | Ne jamais bloquer l'exploitation |

**Côté entreprise, à faire par vous :**

| N° | Tâche |
|---|---|
| 2.7 | **Trouver un développeur C# indépendant de secours**, si possible près de chez vous. Il lit le dossier de passation et fait un essai : une petite modification et une publication. On ne l'appelle qu'en cas de coup dur. [Proposition : un petit contrat d'assistance à la demande] |
| 2.8 | Référent FG Transports : **Ludovic** (décision du 15/12/2026). C'est lui qui envoie les retours et qui sait faire une sauvegarde ou une restauration |

**Porte 2 :** le dossier de passation existe, le développeur de secours a réussi son essai, et la restauration « catastrophe » a fonctionné.

---

## Étape 3 — Facture électronique (janvier → juin 2027)

**Le calendrier légal :**
- depuis le **1er septembre 2026**, toute entreprise doit pouvoir **recevoir** des factures électroniques ;
- le **1er septembre 2027**, une PME comme la vôtre devra aussi **envoyer** ses factures par une plateforme agréée.

**Où on en est :** FG Transports fabrique déjà des factures au format Factur-X, le format accepté par la réforme. Ce qui manque, c'est l'envoi automatique par la plateforme agréée.

| N° | Tâche | Qui |
|---|---|---|
| 3.1 | **Choisir et ouvrir la plateforme agréée au plus vite** : Pennylane est prévu, mais l'entreprise n'en a pas encore (point au 15/12/2026). Or la réception est obligatoire depuis le 1er septembre 2026. Vérifier que la plateforme choisie figure sur la liste officielle des plateformes agréées (site impots.gouv.fr) | Vous, avec votre comptable — **urgent** |
| 3.1 bis | Rendez-vous Crédit Coopératif (« Ebix ») : demander si c'est une **plateforme agréée de facture électronique**. Si c'est **EBICS**, c'est seulement un canal sécurisé entre l'entreprise et la banque (virements, prélèvements, relevés) : utile, mais ça ne remplace pas la plateforme agréée | Vous |
| 3.2 | Faire valider par le comptable le contenu de nos factures : mentions, catégories de TVA, question « G ou O » de l'audit n°5 | Comptable |
| 3.3 | Brancher l'envoi des factures vers la plateforme, avec un bouton à allumer par l'administrateur | Claude |
| 3.4 | Envoyer des factures de test sur l'espace d'essai de la plateforme | Claude, puis Compta |
| 3.5 | Recevoir les factures fournisseurs depuis la plateforme dans la facturation fournisseur (lot 7) | Claude |

**Porte 3 :** au moins une quinzaine de factures de test acceptées par la plateforme, et l'accord du comptable. **Échéance : 30 juin 2027**, deux mois avant l'obligation.

---

## Étape 4 — Installation sur le serveur (quand vous le demandez, vers mars 2027)

| N° | Tâche | Qui |
|---|---|---|
| 4.1 | Vérifier le serveur interne : place libre, Windows à jour, qui y a accès | Vous et votre prestataire informatique |
| 4.2 | Installer la base sur le serveur interne, **jamais ouverte sur internet** | Claude, avec un guide pas à pas |
| 4.3 | Régler les postes : le seul réglage à changer est l'adresse de la base | Claude |
| 4.4 | Relier l'agence Nord par le VPN et vérifier le temps réel entre les deux agences | Prestataire informatique, puis Claude |
| 4.5 | Mettre en place les sauvegardes automatiques sur le serveur et la copie chez OVH | Claude, une fois le compte OVH fourni |
| 4.6 | Créer les comptes nominatifs de chaque salarié, avec ses droits | Vous (écran Paramètres) |

**Porte 4 :** deux postes, un à chaque agence, travaillent en même temps sur la base du serveur, et une sauvegarde puis une restauration ont été faites sur le serveur.

---

## Étape 5 — Marche à côté de Winfret (avril → juin 2027)

On avance en trois temps. **Winfret reste l'outil officiel pendant les temps A et B.**

| Temps | Durée | Ce qui se passe |
|---|---|---|
| **A — Pilote** | 2 à 4 semaines | Une ou deux personnes saisissent **aussi** leurs dossiers dans FG Transports. On compare chaque soir : mêmes dossiers, mêmes plannings, mêmes prix. |
| **B — Facturation à blanc** | 2 quinzaines | On fait la facturation dans les deux logiciels et on compare les totaux, ligne par ligne. Seules les factures Winfret partent chez les clients. |
| **C — Formation** | en même temps | Une courte séance par métier (exploitation, compta, secrétariat), avec une fiche d'une page par écran. |

**Porte 5 :**
- zéro écart de facturation sur deux quinzaines ;
- les utilisateurs pilotes disent qu'ils peuvent travailler sans Winfret ;
- vous donnez votre feu vert.

---

## Étape 6 — Bascule (date à choisir, proposition : début juillet 2027)

[Proposition] Basculer **au début d'une quinzaine de facturation**, en période calme. Pas en fin de mois ni en pleine saison.

| N° | Tâche |
|---|---|
| 6.1 | Dernière reprise depuis Winfret, la veille au soir : tiers, dossiers en cours, palettes, factures non réglées |
| 6.2 | Rapport de contrôle de la reprise : nombre de dossiers, soldes de palettes, impayés. Il doit être identique à Winfret |
| 6.3 | Le compteur des factures reprend la suite de Winfret (ou un numéro que vous choisissez : question 3 de l'audit n°5) |
| 6.4 | Winfret passe en **consultation seulement** : plus aucune nouvelle saisie dedans |
| 6.5 | Je reste disponible en priorité les deux premières semaines, avec un point chaque soir |

---

## Étape 7 — Winfret en secours (de la bascule jusqu'à au moins juillet 2028)

- Le contrat Abacom est **maintenu un an au minimum**, comme vous l'avez écrit à Thierry.
- Winfret reste installé et à jour, prêt à reprendre la main.
- **Plan de retour arrière écrit** : si FG Transports ne tient pas, on sait exactement comment revenir sur Winfret et ce qu'il faut ressaisir.
- Point tous les trois mois : incidents, retours, état des sauvegardes. Au bout d'un an, on décide ensemble d'arrêter Winfret ou non.

---

## Étape 8 — Après, seulement quand vous le direz

Ces sujets n'avancent qu'**après** que vous ayez dit qu'on est au niveau de Winfret, et après la bascule :
- Dashdoc, quand l'entreprise l'utilisera ;
- Claude branché sur le compte de chaque personne, avec ses droits, sans jamais toucher à la facturation (c'est déjà préparé, mais ça reste éteint jusque-là) ;
- lecture des commandes reçues par mail ;
- les améliorations par rapport à Winfret que vous aurez notées en route.

---

## Les décisions qui vous reviennent

| Quand | Décision |
|---|---|
| ~~Maintenant~~ | Référent FG Transports : **Ludovic** (décidé le 15/12/2026) |
| Maintenant, urgent | Ouvrir la plateforme agréée (Pennylane prévu) pour recevoir les factures |
| Janvier 2027 | Chercher un développeur de secours : d'accord ? |
| Fin de l'étape 1 | « On est au niveau de Winfret » : oui ou non |
| Étape 4 | Feu vert pour l'installation sur le serveur |
| Étape 5 | Qui sont les utilisateurs pilotes ? |
| Étape 6 | Date de bascule |
| Juillet 2028 | Arrêter Winfret ou le garder encore |

## Le calendrier en un coup d'œil

| Mois | Ce qui se passe |
|---|---|
| Déc. 2026 – fév. 2027 | Tests, reprise des tiers, niveau Winfret (étape 1) ; .NET 10 et dossier de passation (étape 2) |
| Janv. – juin 2027 | Facture électronique (étape 3) |
| Mars 2027 | Installation sur le serveur (étape 4) |
| Avril – juin 2027 | Pilote et facturation à blanc (étape 5) |
| Juillet 2027 | Bascule (étape 6) |
| 1er sept. 2027 | Obligation d'envoyer les factures électroniques : on doit être prêt depuis juin |
| Juillet 2027 – juillet 2028 | Winfret en secours (étape 7) |
