# FG Transports — Cahier des charges du TMS maison

> Document de référence à suivre pour construire le logiciel. Il remplace **Winfret V.6** (éditeur Abacom) chez **Transports Mazzariol SAS**.
> Rédigé le 01/12/2026 à partir des explications de Ludovic Gagnerot (co-gérant, responsable d'exploitation), de captures d'écran et de documents Winfret.
> Le détail des échanges et des preuves est dans `docs/connaissance-metier.md`. Les captures et PDF de référence sont dans `docs/reference/`.

---

## 0. Comment lire ce document

- Tout ce qui est écrit ici a été **validé par Ludovic**, sauf les lignes marquées **[Proposition]** (choix de conception à présenter avant de les figer) et **[À récupérer]** (élément pas encore disponible, ne bloque pas le démarrage).
- Ludovic **n'est pas développeur**. Toutes les décisions techniques reviennent au développeur (Claude Code). Les questions posées à Ludovic ne portent **que sur le métier**, en français simple.

---

## 1. Contexte et objectif

**L'entreprise.** Transports Mazzariol SAS, 3 rue des Acacias, 33210 Mazères. Capital 110 000 €, APE 4941A, TVA FR 94 347 574 857, SIRET 347 574 857 00046 (le SIRET imprimé par Winfret, 347 674 857 00046, était faux : corrigé le 01/12/2026).
- **Agence Sud** à Mazères (33), siège.
- **Agence Nord** à Lesquin (59), 390 rue du Calvaire, CRT 1.
- Activité : transport routier de marchandises en groupage et en lots, entre le Sud-Ouest et le Nord, plus du régional dans chaque zone.
- Environ 90 % des clients sont des commissionnaires de transport.
- Volume : **200 à 300 dossiers créés par jour**.

**Le problème.** Winfret marche, mais l'entreprise n'en utilise qu'environ 10 %. Le logiciel est lent, vieillot et chargé de fonctions inutiles. Il **se fige environ 5 minutes, 2 à 3 fois par jour**, pendant ses sauvegardes. Les tiers en double sont nombreux.

**L'objectif.** Construire un logiciel à nous qui **fonctionne sur le même principe que Winfret**, mais qui est plus propre, plus rapide, plus ergonomique, **entièrement paramétrable** et **modulaire**. Première étape : refaire en mieux tout ce qui sert aujourd'hui, **jusqu'à la facturation comprise**. On épurera et on améliorera ensuite.

**Hors périmètre** (ne pas développer) :
- maritime et aérien (LTA, HAWB, waybill, ferry, douane…) ;
- cotation et prospection ;
- EDI et « Family Fret » ;
- statut « Annulé » ;
- coût et rentabilité des voyages.

---

## 2. Règles de base du projet (non négociables)

1. **La base n'est jamais ouverte sur internet.** La base de données tourne sur le serveur interne de l'entreprise. Le logiciel s'installe sur chaque PC Windows des deux agences.
   *Décision du 11/12/2026 :* le logiciel peut **envoyer** des données à quatre services en ligne — copies de sauvegarde chez **OVH** (chiffrées avant de partir), **Pennylane**, **Dashdoc** et **Claude** — uniquement si l'administrateur les a allumés dans les Paramètres. Rien d'extérieur ne peut entrer dans la base.
2. **Tout est paramétrable par l'administrateur, sans développeur.** Aucune liste métier n'est écrite en dur dans le code : statuts (nom, couleur, déclencheur), sens, services, étapes, plannings, emballages, articles, types de compte, numérotations, modèles de documents, horaires de sauvegarde…
3. **Logiciel modulaire.** Un socle (tiers, dossiers, plannings, groupages, documents, facturation), sur lequel on branchera des modules plus tard : Fairfret (grilles tarifaires / juste prix), saisie des commandes par IA (lecture des commandes dans les mails), **Pennylane** (comptabilité), **Dashdoc**, **connexion à Claude**, EDI, dispatch automatique, envoi automatique des CMR, SMS de prévenance, indice gasoil CNR… Chaque module s'active dans les Paramètres. Les points d'entrée sont prévus dès le départ : création d'un dossier, calcul d'un prix, changement de statut, génération d'un document.
4. **Temps réel.** Ce qu'un utilisateur saisit apparaît presque instantanément chez tous les autres, sur les deux agences.
5. **Une sauvegarde ne bloque jamais personne.** Sauvegardes à chaud, horaires choisis par l'administrateur.
6. **Aucune donnée perdue en silence.** Si deux personnes modifient la même fiche, le logiciel le signale : jamais d'écrasement silencieux.

---

## 3. Architecture technique (décidée)

- **Base de données** : PostgreSQL sur le serveur interne.
- **Logiciel client** : Windows, en C# / .NET 8 (WPF), installé sur chaque PC. Les règles métier vivent dans une bibliothèque séparée, couverte par des tests automatiques.
- **Rafraîchissement automatique** des listes quand un collègue modifie quelque chose (par exemple avec LISTEN/NOTIFY de PostgreSQL).
- **Mise à jour automatique** du logiciel sur les PC, à partir d'un dossier partagé du serveur, comme Winfret aujourd'hui. Retour possible à la version précédente. Un client trop ancien est refusé par la base.
  - *Décision du 11/12/2026 :* seul le PC de Ludovic publie les mises à jour (« Mettre à jour »), **le soir**. La publication est refusée tant que quelqu'un est connecté, pour ne couper le travail de personne.
  - La mise à jour est **obligatoire** : le matin, à la connexion, le logiciel affiche « Une mise à jour est disponible » avec un bouton **Mettre à jour** ; une fois à jour, on peut se connecter. Tout le monde a ainsi la même version.
  - Les collègues n'ont que le raccourci du logiciel ; les fichiers Installer / Sauvegarder / Restaurer restent sur le PC de Ludovic (et sur le serveur).
- **Agence Nord** : accès au serveur par une **liaison sécurisée (VPN)**. La base ne doit **jamais** être ouverte sur internet.
- **Sauvegardes** :
  - horaires réglés par l'administrateur dans le logiciel (par exemple 12 h 30, 18 h 00 et une la nuit) ;
  - sans interruption du travail ;
  - alerte si une sauvegarde échoue ;
  - copie possible vers un autre emplacement que le serveur ;
  - copie chez **OVH** à prévoir (réglage rapide dans les Paramètres, éteint par défaut, copie chiffrée). **Durée de conservation** : les données clients sont gardées **5 ans minimum** (décision de Ludovic du 18/12/2026, obligation d'archivage) ; rien n'est effacé automatiquement avant ;
  - procédure de restauration écrite et testée.
- **Documents** : PDF générés par le logiciel. Pas de Crystal Reports.
- **Mails** : le logiciel **crée un brouillon dans Outlook** avec les pièces jointes, puis l'utilisateur clique sur Envoyer. C'est le fonctionnement actuel, à reproduire à l'identique.
- **Divers** :
  - montants stockés en décimal exact, jamais en nombres à virgule flottante ;
  - interface en français, dates au format jj/mm/aaaa, montants en euros ;
  - kilométrage calculé par un service d'itinéraire (Google ou équivalent) et **mémorisé par trajet** : un trajet déjà connu ne déclenche pas de nouvel appel.

---

## 3 bis. Phase de test : tout en local sur le PC de Ludovic (prioritaire)

**Pour l'instant, rien n'est installé sur le serveur de l'entreprise.** Tant que Ludovic n'a pas donné son feu vert, le logiciel et sa base de données tournent **sur un seul PC Windows**, celui de Ludovic, pour les tests.

Ce qu'il doit trouver, dans un seul dossier (par exemple `C:\FG-Transports-Test`), ce sont des **fichiers à double-cliquer**, sans aucune commande à taper :

| Fichier | Ce qu'il fait |
|---|---|
| **Installer** | première installation : installe tout ce qu'il faut (base locale comprise), crée les données d'exemple et un raccourci « FG Transports » sur le bureau. |
| **Lancer FG Transports** | ouvre le logiciel. |
| **Mettre à jour** | récupère la dernière version publiée, la remplace, **met la base à jour sans perdre les données saisies**, et garde la version précédente pour revenir en arrière en cas de problème. |
| **Revenir à la version précédente** | annule la dernière mise à jour. |
| **Sauvegarder / Restaurer** | copie de sécurité de la base de test, et retour à une copie. |
| **Réinitialiser les données de test** | efface tout et remet les données d'exemple, après une confirmation. |
| **Désinstaller** | retire proprement le logiciel et la base de test. |

Règles :
- Ludovic ne doit **jamais** avoir à ouvrir une console, taper une commande ou installer un outil de développement à la main.
- Chaque nouvelle version publiée est accompagnée d'une **courte note en français** : ce qui a changé et quoi tester.
- **Le passage au serveur plus tard ne doit demander qu'un réglage** (où se trouve la base), pas une réécriture. Le logiciel est donc conçu dès le départ pour plusieurs utilisateurs et deux agences, même s'il tourne d'abord sur un seul PC.
- La mise en place sur le serveur (§3) se fera **uniquement quand Ludovic le demandera**.

---

## 4. Utilisateurs, droits et traçabilité

- Les comptes sont **nominatifs**, avec un mot de passe chiffré.
- **Types de compte** (paramétrables) : Administrateur, Compta, Secrétariat, Exploitation… Les droits se règlent par écran et par action.
- Seuls **Compta et Secrétariat** peuvent :
  - toucher un dossier déjà facturé (le débloquer, le corriger, faire un avoir) ;
  - émettre des factures ;
  - modifier un RIB ;
  - **bloquer ou débloquer un tiers** (décision du 15/12/2026). Un tiers bloqué ne peut pas être pris dans un dossier : un message bloquant l'empêche et donne le motif du blocage.
- Chaque dossier et chaque groupage garde son **« Poste »**, c'est-à-dire l'utilisateur qui l'a créé.
- **Journal d'audit non modifiable** : qui a créé, modifié ou supprimé quoi, et quand. Il couvre les dossiers, groupages, factures, règlements, RIB, hausses gasoil, fusions de tiers et exports.
- **Verrou** (décision du 11/12/2026) : le premier qui ouvre un **dossier, un groupage ou une fiche tiers** en a la main. Les autres l'ouvrent **en lecture seule**, avec « Ouvert par X », comme un fichier Word déjà ouvert. Le verrou **ne se libère jamais avec le temps** : seulement quand la personne ferme la fiche ou le logiciel (ou si son PC s'arrête). Au besoin, on va voir la personne.
  - La facturation n'est **pas** bloquée par ce verrou : un dossier ouvert par un exploitant est facturé quand même ; sa partie préfacturation et ses marchandises passent alors en lecture seule chez l'exploitant.

---

## 5. Ergonomie

- **Tout au clavier** :
  - Tab et Entrée pour avancer, Échap pour annuler, Ctrl+S pour enregistrer ;
  - **Alt+A crée un dossier** (raccourci utilisé des centaines de fois par jour) ;
  - F2 pour modifier, Ctrl+D pour dupliquer.
- **Recherche globale** (Ctrl+K) : n° de dossier, référence d'enlèvement, code tiers, ville, n° de groupage.
- **Listes façon tableur** :
  - tri, regroupement par colonne, totaux en bas avec libellés, export Excel ;
  - filtres instantanés, sans bouton « Rechercher » ;
  - colonnes déplaçables et masquables, **mémorisées par utilisateur** (équivalent du « Enregistrer le modèle » de Winfret) ;
  - aucun texte tronqué sans infobulle.
- **Sélection multiple** dans toutes les listes : Ctrl+clic, ou maintenir le clic et glisser. Puis **clic droit** pour les actions.
- **Plusieurs dossiers et groupages ouverts en même temps**, dans des onglets ou des fenêtres qui ne bloquent pas le reste.
- **Couleurs de statut avec libellé ou icône**, jamais la couleur seule.
- **Alertes discrètes**, qui ne bloquent rien : CA à 0, prix d'achat manquant sur un dossier affrété, semi non renseignée sur une traction…
- Suppressions toujours confirmées. Le bouton Supprimer n'est jamais collé au bouton Modifier.
- **Rien d'obligatoire au-delà du strict nécessaire** : on conseille, on ne bloque pas.
- Interface moderne et sobre, taille de police réglable.

---

## 6. Écran principal

- **Filtres compacts** : utilisateur, période (« dans le mois »…), agence, tiers, CP ou ville, pays.
- **Onglets** :
  - D-ROUTE (dossiers) ;
  - G-ROUTE (groupages) ;
  - Plannings ;
  - À facturer / Facturation client ;
  - Suivi des factures ;
  - Facturation fournisseur ;
  - Règlements clients ;
  - Palettes Europe ;
  - Hausse gasoil ;
  - Paramètres.
- **Colonnes utiles de la liste D-ROUTE** : Dossier, DO_Code, Enl_Ref, Enlèvement, Exp_CP, Exp_Ville, Des_CP, Des_Ville, Livraison, Qté, Poids, MetreL, Transporteur (enlèvement / livraison par), Statut, CA, Coût, Marge, Poste, Date de création, Service, Exp_Code, Des_Code.
- **Boutons** : Ajouter, Modifier, Supprimer, Imprimer, Export Excel.

---

## 7. Tiers

- **Code tiers** proposé automatiquement : 5 premières lettres de la raison sociale + département + 3 premières lettres de la ville. Exemple : BEADE TRANSPORT, 47450 Colayrac-Saint-Cirq → `BEADE47COL`. Le code reste modifiable et doit être unique.
- **Champs obligatoires** : raison sociale, code postal, ville, pays (France par défaut).
- **Autres champs** :
  - adresse sur 3 lignes, adresse de facturation distincte ;
  - téléphone, portable, e-mails (dont celui de facturation) ;
  - SIREN, n° TVA intracommunautaire, APE ;
  - horaires d'ouverture, contact ;
  - infos imprimées sur les documents ;
  - info affichée en infobulle dans les dossiers (ex. « solde palettes au… ») ;
  - état et blocage du tiers ;
  - latitude et longitude (pour les futurs modules).
- **Rôles**, plusieurs possibles : Donneur d'ordre, Sous-traitant, Chauffeur, Correspondant / relais, Agence. Nos agences sont des tiers : `MAZZA33CAZ` (Mazères) et `MAZZA59VIL` (Lesquin). Le relais d'Orléans aussi : `RELAI45ORL`. Les chauffeurs sont des tiers dont le code suit le même principe (`CHRIS33CAZ`, `EDDYL59LES`…).
- **Valeurs par défaut reprises dans les nouveaux dossiers** : service, facturable oui/non, langue, « référence à indiquer sur la facture », hayon, palettes Europe, marchandises dangereuses, **lignes de préfacturation par défaut** (articles et prix).
- **Onglets** :
  - comptabilité client : conditions de paiement, comptes comptables ;
  - comptabilité fournisseur ;
  - RIB, modifiable seulement par Compta et Secrétariat ;
  - documents liés.
- **Choix d'un tiers dans un dossier** : si le code tapé est incomplet ou ambigu, une petite liste propose les tiers correspondants. Un bouton **+** permet de créer un tiers sans quitter le dossier.
- **Adresse ponctuelle** : dans un champ expéditeur ou destinataire, taper **« * » puis Entrée** ouvre une petite fenêtre (nom, adresse, CP, ville). L'adresse est enregistrée **dans le dossier seulement**, sans créer de fiche tiers. Ça sert pour les particuliers qu'on ne verra qu'une fois, et jamais pour le donneur d'ordre. L'adresse s'imprime normalement sur les documents. **[Proposition]** Ajouter un bouton « transformer en tiers ».
- **Doublons** :
  - à la création d'un tiers, le logiciel prévient s'il en existe un qui ressemble (même SIREN ou n° de TVA, nom proche avec la même ville, même adresse) et propose de l'utiliser ;
  - fonction **« fusionner deux tiers »**, réservée à l'administrateur : elle rattache au tiers conservé ses dossiers, factures, soldes de palettes et règlements.

---

## 8. Dossier (D-ROUTE, numéros 106xxxxx)

**Principe : un dossier = un lot = un transport.** Plusieurs lots donnent plusieurs dossiers, même s'ils partent du même endroit.

### 8.1 Saisie

La saisie est rapide, au clavier, dans cet ordre :

1. **Sens** : la **zone de livraison** (voir §9).
2. **Service** : les **étapes** suivies par le dossier (voir §9).
3. **Facturable oui/non**. Remplace les « termes » de Winfret : PAY = facturable, FOC = non facturable (par exemple un transport de service).
4. **Donneur d'ordre**, **Expéditeur**, **Destinataire** : codes tiers ou adresse ponctuelle.
5. **Lignes de marchandise** : quantité + **emballage**.
   - Les emballages sont paramétrables : palette 80x120, 100x120, palette gerbée, palette consignée 80x120, big bag, emballages propres à un client…
   - Chaque emballage a son **métrage linéaire unitaire**. Le ml du dossier se **calcule tout seul** : palette 80x120 = 0,40 ml, donc 3 palettes = 1,20 ml. On peut le corriger à la main.
   - Aujourd'hui, Winfret n'accepte qu'un emballage par dossier. **Souhaité : plusieurs lignes possibles.**
6. **Poids**, saisi à la main, et **poids taxable**, calculé selon une règle paramétrable (dans Winfret, 1,2 ml donne 1 200 kg taxables). Le volume existe mais il est masqué par défaut.
7. **Palettes Europe** : case « palettes consignées » et nombre. C'est le client qui le précise à la commande (voir §13).
8. **ADR** (matières dangereuses) : une case, puis n° ONU, classe, groupe d'emballage, désignation et quantité. Ces informations s'impriment sur la CMR.
9. **Dates et références** : date d'enlèvement, impératifs d'enlèvement (horaires), **référence d'enlèvement** (importante, imprimée en « V/REF » et en « COMMANDE N° »), date de livraison, impératifs de livraison, référence de livraison, immatriculation.
10. **Cases « Enlèvement ON TRUCK » et « Livraison ON TRUCK »** : l'étape cochée **disparaît des plannings**. On s'en sert surtout pour un **lot annulé, qui est quand même facturé**, avec un commentaire.
11. **Enlèvement par / Livraison par** : remplis automatiquement par les groupages (§11), ou à la main pour un sous-traitant ou un chauffeur (§12). Modifiables.
12. **Case « Transbordement »** (§12) et quai concerné (Mazères ou Lesquin).
13. **Commentaires / instructions** : date de livraison, options (hayon, porteur, transpalette…), contact sur place. Ils s'impriment en « Instructions » sur la CMR, le manifeste et la confirmation d'affrètement.
14. **CO2** :
    - véhicule par défaut : « ensemble articulé 40 t PTRA marchandises diverses / longue distance » ;
    - indice CO2 paramétrable (86 aujourd'hui) ;
    - kilométrage calculé automatiquement et mémorisé par trajet ;
    - CO2 en kg = km × indice / 1 000… **[Proposition]** Vérifier la formule sur l'exemple Winfret : 997 km et indice 86 donnent 44,5858 kg.
15. **Préfacturation** : des lignes d'articles, par exemple **301 Transport**, **328 Hayon**, **319 Frais administratifs**, **999 Hausse gasoil**. Chaque ligne a un prix de vente, une TVA, un prix d'achat et un sous-traitant. La **marge** se calcule toute seule, en montant et en %. Les lignes par défaut viennent du donneur d'ordre. **Le prix de vente est celui écrit sur la commande du client** : il n'y a pas de grille automatique pour l'instant (Fairfret viendra plus tard en module).
16. **Pièces jointes** :
    - la **commande du client** (PDF, Word, Excel ou mail Outlook, par glisser-déposer) ;
    - la **CMR signée**.
17. **Champs Winfret non utilisés**, présents mais masqués par défaut : nature et valeur de la marchandise, assurance ad valorem, contre-remboursement.

### 8.2 Statuts

Les statuts sont paramétrables (nom, couleur, déclencheur). Voici les valeurs actuelles :

| Statut | Comment il se pose | Couleur dans les plannings |
|---|---|---|
| *(aucun)* | à la création | — |
| **OTCLIENT** | automatiquement, quand on **joint le fichier de la commande** au dossier | jaune |
| **À CHARGER** | **à la main**, la veille, sur les lots du lendemain (uniquement pour la visibilité) | vert |
| **LIVRÉ** | automatiquement, quand on **joint la CMR signée** (travail du secrétariat) | [Proposition] à définir |
| **À FACTURER** | **nouveau** : automatique quand le dossier est livré, facturable et pas encore facturé | [Proposition] à définir |

- Un dossier qui n'est pas **LIVRÉ** ne part pas en facturation.
- Il n'y a **pas d'autre statut** aujourd'hui (ni litige, ni annulé).
- Chaque changement de statut est historisé, avec la date et l'utilisateur.

### 8.3 Blocage après facturation

Une fois facturé (décision du 11/12/2026), le dossier n'est bloqué **qu'en partie** :
- **bloqués** : la préfacturation (prix, articles) et les lignes de marchandise (colis, poids, palettes), ainsi que le client facturé, pour que le dossier dise toujours la même chose que la facture ;
- **modifiables** : tout le reste (dates, adresses, références, commentaires, documents, statuts, étapes).

Seuls Compta et Secrétariat peuvent débloquer entièrement un dossier facturé (voir §15.4).

---

## 9. Sens, services et étapes

- **Sens = zone de livraison.** `LILLE_LIV` : livré dans la zone Nord. `BORD_LIV` : livré dans la zone Sud.
- **Service = étapes.** On ajoute une traction **quand on change de région**, pas sinon.

Correspondances actuelles. **Elles doivent être stockées dans une table de paramétrage, pas dans le code.**

| Sens | Service | Étapes | Plannings traversés |
|---|---|---|---|
| LILLE_LIV | STANDARD | ramasse → traction → livraison | Distri Bordeaux (ramasse) → Traction vers Lille → Distri Lille (livraison) |
| BORD_LIV | STANDARD | ramasse → traction → livraison | Distri Lille (ramasse) → Traction vers Bordeaux → Distri Bordeaux (livraison) |
| BORD_LIV | REGIONAL | ramasse + livraison | Distri Bordeaux uniquement (deux lignes) |
| LILLE_LIV | REGIONAL | ramasse + livraison | Distri Lille uniquement (deux lignes). Ex. Lille → Arras |
| BORD_LIV | STOCK IN | ramasse seule | Distri Bordeaux |
| BORD_LIV | STOCK OUT | livraison seule, au départ de Bordeaux | Distri Bordeaux |
| LILLE_LIV | STOCK IN | ramasse seule | Distri Lille |
| LILLE_LIV | STOCK OUT | livraison seule, au départ de Lille | Distri Lille |
| (indifférent) | AFFRÈTEMENT | confié à des sous-traitants | Planning Affrètement uniquement, jusqu'à ce que le chargeur et le livreur soient attribués (§12) |
| (indifférent) | **PRESTA** (ancien STOCK) | aucune étape | aucun planning : sert à **facturer une prestation complémentaire** (passage à quai…) |

- **LILLEINTRA** est abandonné : c'était l'ancien équivalent de LILLE_LIV en REGIONAL. À la reprise, ces dossiers deviennent des LILLE_LIV REGIONAL.
- Les anciens dossiers **STOCK** deviennent des **PRESTA**.
- **Ordre d'apparition dans les plannings (STANDARD).** Le dossier arrive d'abord en ramasse. Sa traction n'apparaît dans le
  planning du quai qu'une fois la ramasse groupée ; sa livraison, une fois la traction groupée.
- **Pas d'exception au STANDARD.** Un gros lot chargé chez le client et tractionné directement reste en STANDARD. Il passe par un groupage de ramasse **puis** un groupage de traction, avec le même chauffeur ou non. Ludovic accepte de grouper deux fois : ça permet de changer de chauffeur.

---

## 10. Plannings

**Un planning n'est pas une copie des dossiers. C'est une vue sur les étapes des dossiers.** Chaque ligne correspond à une étape d'un dossier (ramasse, traction ou livraison) et porte son propre statut. Un dossier régional apparaît donc deux fois dans le même planning.

- **Plannings actuels**, paramétrables et renumérotés à partir de 01 :
  1. Distribution Bordeaux : ramasses et livraisons de la zone Sud ;
  2. Distribution Lille : zone Nord ;
  3. Quai de Lille : traction au départ des quais de Lille, vers Bordeaux ;
  4. Quai de Bordeaux : traction au départ des quais de Bordeaux, vers Lille ;
  5. Affrètement : le planning de l'affréteur (§12).
- **Ce qui retire une étape des plannings** :
  - une case ON TRUCK cochée ;
  - un sous-traitant qui fait l'étape, en transbordement (§12) ;
  - le service AFFRÈTEMENT, pour tous les plannings sauf Affrètement ;
  - le service PRESTA.
- **Filtres** : CP / ville, pays, sens, date (avec l'option « date exacte »), type de planning. **[Proposition]** Pouvoir afficher plusieurs plannings en même temps.
- **Colonnes utiles** : dossier, donneur d'ordre, expéditeur, impératifs, date d'enlèvement, CP et ville d'enlèvement, CP et ville de destination, date de livraison, chauffeur affecté, quantité, poids, métrage, CA, date de création, code et pays de l'expéditeur.
  - Couleur et libellé de statut sur la ligne.
  - Totaux en bas : nombre de lignes, poids, ml, CA.
  - Rafraîchissement automatique.
  - La colonne « Code » de Winfret (E2633632CO…) ne sert pas à l'utilisateur : la garder seulement en interne, masquée.
- **Menu clic droit** sur une sélection de lignes. Seules ces actions sont à reprendre :
  - **Créer un groupage** ;
  - **Insérer dans un groupage existant**, depuis la liste des derniers groupages avec le nom du chauffeur ;
  - **Affecter un chauffeur ou un sous-traitant** : remplit « Enlèvement par » ou « Livraison par » selon l'étape ;
  - **Changer le statut** : OTCLIENT, À CHARGER, LIVRÉ ;
  - **Enregistrer le modèle** : disposition des colonnes, par utilisateur.
- **Méthode de travail des exploitants** :
  1. passer en **À CHARGER** les lots du lendemain ;
  2. **pré-planning** facultatif : affecter un chauffeur à chaque lot pour voir comment se dessinent les tournées ;
  3. **grouper**.
  - **[Proposition]** Si tous les lots sélectionnés sont pré-affectés au même chauffeur, le groupage créé reprend ce chauffeur.

---

## 11. Groupages (G-ROUTE, numéros 115xxxxx) = voyages

- **Types** : ramasse, traction, livraison.
- Un dossier STANDARD passe par **trois groupages** :
  1. une **ramasse** vers le quai de départ ;
  2. une **traction** Mazères ↔ Lesquin, parfois avec un relais à Orléans (`RELAI45ORL`, échange de remorque, sans coût à suivre) ;
  3. une **livraison** au départ du quai d'arrivée.
- **Un groupage contient des étapes, pas des dossiers.** C'est ce qui permet au même dossier d'être dans trois groupages successifs.
- **En-tête du groupage** :
  - sens ;
  - expéditeur et destinataire (nos agences, ou un client) ;
  - correspondant / relais ;
  - **chauffeur** ;
  - **tracteur et remorque (semi)**, choisis dans la liste des véhicules ;
  - date de départ (ETD) et d'arrivée (ETA) ;
  - km effectués, références, clôturé oui/non.
- **La semi en traction est conseillée, jamais obligatoire.** Si elle manque sur une traction, un rappel discret s'affiche. Elle sert le matin : le quai d'arrivée voit dans quelle semi se trouve chaque lot de la traction de la nuit, sans ouvrir les portes. **[Proposition]** Un écran « arrivages du matin » par agence : tractions arrivées, semis, et lots de chaque semi.
- **Contenu** : liste des étapes, avec un **ordre d'enlèvement** et un **ordre de livraison** modifiables au glisser-déposer. On peut insérer ou retirer une étape et rechercher une référence.
- **Totaux** : lots, colis, poids, ml, poids taxable, CA.
- **Effets automatiques** quand on met une étape dans un groupage :
  - le chauffeur du groupage s'inscrit dans « **Enlèvement par** » pour une étape de ramasse, ou dans « **Livraison par** » pour une étape de livraison ;
  - la ligne de planning se met à jour ;
  - après la traction, le dossier apparaît dans le planning de livraison de l'autre zone.
- **Le chef de quai** reçoit le manifeste imprimé des tractions et des livraisons. Il n'a ni PC ni douchette à quai, et note à la main le quai de départ.
- **Gestion des impressions du groupage**, comme dans Winfret (capture `69d58efe-image.png`) :
  - liste des documents, avec les cases Imprimer et Visualiser, le destinataire du mail, le nombre d'exemplaires, l'imprimante et la date de dernière utilisation ;
  - historique des impressions ;
  - réglages mémorisés par utilisateur.

---

## 12. Affrètement (sous-traitance) et transbordement

- **L'affrètement ne passe jamais par un groupage** : on ne groupe qu'avec nos propres moyens.
- **Pour affréter un dossier** :
  1. saisir le **prix d'achat** du sous-traitant dans la préfacturation ;
  2. mettre le sous-traitant dans « **Enlèvement par** », dans « **Livraison par** », ou dans les deux, selon ce qu'il fait.
- La **confirmation d'affrètement** s'édite en conséquence (enlèvement, livraison, ou les deux) et part par mail, en brouillon Outlook.
- **Case « Transbordement »**. Elle veut dire : *quel que soit le service, fie-toi à « Enlèvement par » et « Livraison par »*. On indique aussi le quai concerné (Mazères ou Lesquin). Avec cette case cochée, les étapes faites par un sous-traitant **sortent de nos plannings**, et celles faites par nous **y restent**.
  - Exemple : un Bordeaux → Lille STANDARD avec transbordement. Notre chauffeur ramasse, puis un sous-traitant livre au départ de Mazères. Le dossier n'apparaît **qu'en ramasse** dans Distri Bordeaux, ni en traction ni en livraison.
- **Service AFFRÈTEMENT**, pour un futur affréteur dédié :
  - ses commandes n'apparaissent dans aucun planning de distribution ou de traction, seulement dans **son planning Affrètement** ;
  - dès qu'il leur a attribué un **chargeur** et un **livreur** (parfois le même), elles **sortent** de ce planning.

---

## 13. Palettes Europe (très important)

1. **À la commande** : le client dit si les palettes sont consignées (Europe). L'exploitant le note dans le dossier, avec le nombre.
2. **Au retour de la CMR signée** : en joignant la CMR, le **secrétariat** saisit ce qui s'est passé : palettes chargées, rendues à l'expéditeur, livrées, reçues du destinataire. **[Proposition]** Pour un dossier « palettes consignées », la grille s'ouvre d'elle-même au moment où l'on joint la CMR.
3. **Le solde est suivi par donneur d'ordre**, avec l'historique de tous les mouvements.
4. **Récapitulatif palettes Europe** : il sert en interne et part chez le donneur d'ordre **sur demande** (impression ou brouillon de mail). Il n'existe pas d'exemple : **[Proposition]** pour un donneur d'ordre et une période, la liste des dossiers avec les palettes chargées, rendues, livrées et reçues, puis le solde final.
5. Liste des palettes non apurées.
6. **Sur la confirmation d'affrètement**, une alerte rouge « ATTENTION x PALETTES EUROPES » s'affiche quand des palettes sont consignées.

---

## 14. Hausse gasoil

- Elle passe par l'article **999 « Hausse Gasoil »** (paramétrable).
- **Onglet dédié**, sous forme d'assistant :
  1. **tiers concernés** : sélection multiple, avec une liste mémorisée des tiers soumis à la hausse ;
  2. **période** : date de début et date de fin, appliquées à la **date d'enlèvement** du dossier ;
  3. **pourcentage** du mois, saisi chaque mois par le chef d'exploitation, et **article de base** (301 Transport par défaut, modifiable) ;
  4. **aperçu** : dossiers concernés, montant par client et total ;
  5. validation.
- **Règle de calcul** : ligne 999 = % × montant de l'article de base. Arrondi au centime.
- La ligne s'ajoute à **tous les dossiers de la période**, déjà créés comme à venir : un dossier créé plus tard dans la période la reçoit automatiquement.
- **Restrictions** :
  - **jamais sur un dossier déjà facturé** ;
  - **vente uniquement**, jamais côté achat ;
  - pas sur un dossier non facturable ;
  - pas de doublon si on relance l'opération.
- **Si on modifie le % d'un mois**, on relance le recalcul de toute la période, toujours sans toucher aux dossiers facturés.
- Si le montant de l'article de base change dans un dossier, sa ligne 999 se recalcule.
- **Chaque application est journalisée** : qui, quand, quel %, quelle période, combien de dossiers, quel montant. On peut l'annuler en une fois, sauf pour les dossiers facturés entre-temps.
- **Plus tard** : récupération de l'indice par l'API du CNR (en module, prévoir l'emplacement).

---

## 15. Facturation client

### 15.1 Onglet « À facturer »

Il liste les dossiers **LIVRÉS** (CMR signée jointe), facturables et pas encore facturés, regroupés par client. Les anomalies sont en tête : CA à 0, référence client obligatoire manquante…

### 15.2 Facturation à la quinzaine

- Elle est **générée automatiquement** par la compta.
- **Une seule facture par client**, qui reprend **tous ses lots livrés et pas encore facturés**, un dossier par ligne. On peut aussi faire une facture pour un seul dossier.
- **Au moment de générer**, on choisit si les **CMR signées sont jointes** à la facture. Aujourd'hui, la facture et les CMR partent ensemble.
- Déroulé : aperçu, puis génération en lot, puis **brouillons Outlook**, un par client, avec la facture et les éventuelles CMR.

### 15.3 Règles légales

- **Une seule société émettrice** : Transports Mazzariol SAS. Prévoir tout de même un champ « société » pour plus tard.
- **Numérotation** chronologique et continue, sans trou, attribuée **au moment de l'émission** : deux utilisateurs ne peuvent jamais obtenir le même numéro (à couvrir par un test en accès simultané).
- **Une facture émise ne se modifie plus.**
- **Mentions obligatoires** :
  - identités, adresses, SIREN et n° de TVA du vendeur et du client ;
  - dates d'émission et de prestation ;
  - désignation, quantités ;
  - HT, taux et montant de TVA, TTC ;
  - date d'échéance, pénalités de retard, indemnité forfaitaire de recouvrement de 40 €, conditions d'escompte ;
  - mention « TVA acquittée sur les encaissements » (option de l'entreprise) ;
  - « référence à indiquer sur la facture » si le tiers l'exige.
- **Délais de paiement** : conditions légales du transport (30 jours maximum).
- **Décision de Ludovic (16/12/2026)** : tout le monde est à **30 jours date de facture**, sans fin de mois (la loi impose 30 jours), clients comme sous-traitants, y compris les fiches reprises de Winfret (la reprise n'importe pas les délais Winfret). Un accord différent reste possible fiche par fiche (onglet « Compta » de la fiche tiers). Au-delà de l'échéance, c'est la procédure de recouvrement (relances 1, 2, 3…). Le **suivi des factures** montre d'un coup d'œil, par couleur, les factures en retard de N jours (tranches réglables). Le **mode de règlement du client** (virement avec IBAN, LCR, chèque…) est imprimé sur la facture ; la Compta le change dans l'onglet « Compta » de la fiche, qui regroupe toutes les informations comptables (comptes, mode, délai, RIB) pour les exports EBP puis Pennylane. **Seules la Compta et le Secrétariat modifient cet onglet** (décision du 16/12/2026 ; droit réglable par type de compte).
- **Décision de Ludovic (16/12/2026)** : un **client bloqué** se facture normalement (un lot livré passe en attente CMR puis à facturer). Le blocage ne concerne que l'exploitation : un tiers bloqué ne peut pas être pris dans une **nouvelle** commande ; les commandes existantes restent comme elles sont, et un chauffeur, correspondant ou sous-traitant bloqué reste utilisable dans un groupage. Fusion avec une fiche bloquée : la fiche gardée devient bloquée, avec un avertissement avant. **Claude ne passe jamais un dossier en « livré »** : c'est manuel (possible même sans CMR).
- **TVA déduite automatiquement du tiers** (pays + n° de TVA) :
  - client français : 20 % ;
  - client professionnel d'un autre pays de l'UE (Belgique…) : facture HT, mention d'autoliquidation, n° de TVA du client ;
  - sous-traitant étranger : autoliquidation à l'achat.
  - **Ces règles doivent être validées par Ludovic et la comptable avant d'être figées.**
- **Facture électronique** : générer les factures au format **Factur-X** (PDF/A-3 + XML) et les conserver 10 ans dans leur format d'origine. L'entreprise a déjà une plateforme agréée [À récupérer : son nom]. Prévoir le branchement à cette plateforme et l'e-reporting, sans les développer maintenant.
- **Modèle de facture** [À récupérer : un exemple PDF auprès de la compta]. En attendant, on la conçoit à partir des mentions légales et de la préfacturation.

### 15.4 Corrections

Les corrections sont rares, et réservées à Compta et Secrétariat :
1. débloquer le dossier ;
2. faire un **avoir**, avec des lignes négatives, rattaché à la facture d'origine ;
3. refacturer.

La facture émise reste intacte.

### 15.5 Suivi des factures clients

- Un tableau donne une ligne par facture : date d'envoi, **relance 1, 2, 3 et 4** (date de chaque relance), réglée ou non, date de lettrage. Une couleur par état.
- **Décision de Ludovic (14/12/2026)** : la procédure de recouvrement est **paramétrable dans l'admin** (étapes, ordre, délai, texte de la lettre) : par défaut relance 1, 2, 3, mise en demeure, huissier. Chaque étape est une colonne du tableau. Une **alerte chaque matin**, à une heure réglable, prévient les comptes dont le type est coché (par défaut Compta, Secrétariat, Direction). Délais par défaut confirmés par Ludovic le 14/12/2026 : relances à +7, +15, +30 jours, mise en demeure à +45 jours après l'échéance ; huissier noté à la main.
- **Envoi (14/12/2026)** : une facture émise reste « à envoyer » jusqu'à son envoi, puis passe au suivi. Elle part à l'adresse de facturation du client ; les CMR partent avec elle ou, si la fiche du client le demande, dans un mail à part à l'adresse de contact.
- **CMR scannées (14/12/2026)** : les CMR signées sont scannées en un PDF ; un bouton lit chaque page (code-barres et/ou numéro de dossier 106… en haut de page) et la range dans son dossier, qui passe LIVRÉ. Un dossier sans CMR reste OTCLIENT et reste dans les plannings.
- **Paramétrage de la première connexion (14/12/2026)** : chaque compte hors administrateur règle son compte à sa première connexion (coordonnées, taille des caractères, plannings affichés, imprimantes) ; ce n'est pas un tutoriel. L'administrateur peut le faire revenir pour un utilisateur (Paramètres › Utilisateurs).
- **Contrôles décidés par Ludovic (14/12/2026)** : un article sans taux de TVA bloque la facture d'un client France (anomalie « Taux de TVA manquant ») ; une date de livraison avant l'enlèvement est refusée ; quantités, poids, mètres, volumes et palettes négatifs sont refusés (les remises restent possibles) ; un dossier débloqué après facturation rappelle de faire l'avoir et apparaît dans le suivi des factures. La facturation passe même si le dossier est ouvert par un collègue. Imprimantes réglées par personne. Après le passage au serveur, c'est Ludovic qui publie les mises à jour depuis son PC.
- Les **lettres de relance** se génèrent par lots [À récupérer : un exemple de lettre].
- **Règlements clients** : saisie des règlements et pointage sur les factures, pour savoir ce qui est payé et qui relancer. **[Proposition]** Un lettrage simple, puisqu'EBP Compta reste la référence comptable. [À vérifier avec la comptable : le lettrage dans Winfret sert-il vraiment ?]

### 15.6 Export comptable

La comptable **importe dans EBP Compta** un fichier exporté de Winfret. Le nouveau logiciel doit produire **le même format** [À récupérer : un exemple du fichier et le menu Winfret d'où il sort]. En attendant, **[Proposition]** utiliser le format d'import standard d'EBP.

---

## 16. Facturation fournisseur (sous-traitants)

- Un tableau des **factures attendues**, construit à partir des prix d'achat des dossiers affrétés.
- **Quand une facture arrive** :
  - on **glisse le PDF** sur la ou les lignes concernées. Une facture de sous-traitant couvre souvent plusieurs lots : un même PDF peut donc être rattaché à plusieurs lignes ;
  - on choisit son état : **attendue → reçue → écart → validée (bon pour paiement) → payée**, avec un état **litige** possible à tout moment ;
  - **chaque état a sa couleur**.
- **Écart détecté automatiquement** quand le montant de la facture diffère du prix d'achat.
- **Plus tard** : réception automatique des factures électroniques des sous-traitants depuis la plateforme agréée.

---

## 17. Documents à produire (PDF, impression, brouillon Outlook)

Les en-têtes et pieds de page reprennent la société : nom, adresse, tél. 05 57 31 14 80, mail logistique33@transportsmazzariol.fr, capital, APE, TVA, SIRET, logo.

| Document | Référence | Contenu clé |
|---|---|---|
| **CMR** (par dossier) | `docs/reference/cmr-exemple.pdf`, `cmr-exemple-palettes-europe.pdf` | **reproduire la mise en page**. En-tête : nom du donneur d'ordre + « CMR N° » = n° de dossier + code-barres. Cases 1 à 23 de la lettre de voiture (1 expéditeur, 2 destinataire, **3 lieu et date de prise en charge** avec « Enlèvement le : » et la réf. d'enlèvement, **4 lieu prévu pour la livraison** avec « Livraison le : » et la réf. de livraison — cases 3 et 4 volontairement inversées par rapport à Winfret —, réserves au chargement à cocher, colis / emballage / poids / cubage / ml, détail du colisage). Chaque référence n'est imprimée qu'une fois. Sur tous les documents : « Enlèvement » et « Livraison », jamais « Chargement le ». Tableau **Palettes Europe** (chargées, rendues, livrées, reçues). Réserves, instructions, heures, signatures. **+ ADR**. |
| **Manifeste de groupage** | `docs/reference/manifeste-groupage-exemple.pdf` | **reproduire la mise en page**. Code chauffeur en gros, « Manifeste : G-ROUTE / n° » + code-barres, destinataire (agence), ETD, ETA, nb de colis, poids, ml. Puis une ligne par dossier : client + n° de dossier, expéditeur, destinataire, détail (emballage, kg, m3, ml), instructions, cases Livré / Reprise. |
| **Étiquettes** | `docs/reference/etiquette-exemple.pdf` | **une étiquette par palette ou colis**, numérotée « 1 / n ». Gros n° de département de destination, nom et tél. Mazzariol, code-barres « n° dossier / code destinataire », expéditeur + réf. BL, destinataire + « COMMANDE N° » (réf. d'enlèvement), ville de destination en gros. Impression **pour un dossier ou pour tout un groupage d'un coup**. Format demi-page A4 (à confirmer selon les imprimantes). |
| **Confirmation d'affrètement** | `docs/reference/confirmation-affretement-exemple.pdf` | **reproduire la mise en page**. N° = n° de dossier. FM = l'exploitant (nom, tél., mail), TO = le sous-traitant. Alerte rouge « ATTENTION x PALETTES EUROPES ». Colonne de conditions générales (re-affrètement interdit, réglementation sociale, loi 92-1445, assurance, stationnement sécurisé…). Expéditeur + date d'enlèvement + réf. + horaires / infos du tiers. Destinataire + date de livraison. Détail. Instructions. **Prix d'achat** (obligatoire quand il est saisi). Mention « prix de gré à gré incluant l'indexation gasoil ». Consignes de facturation (agences à facturer séparément, preuves de livraison obligatoires, paiement en fin de mois, factures reçues avant le 06). Versions enlèvement, livraison ou les deux, et multi-lots. |
| Préalerte, liste de chargement, récépissé de groupage, CMR colisage, bons d'enlèvement et de livraison, cost & profit | capture `69d58efe-image.png` | liste des documents du groupage dans Winfret ; reproduire les plus utilisés. |
| **Factures, avoirs, lettres de relance** | [À récupérer] | voir §15. |
| **Récapitulatif palettes Europe** | aucun exemple | voir §13. |

---

## 18. Paramétrage (écran Paramètres, réservé à l'administrateur)

- agences ;
- utilisateurs, types de compte et droits ;
- sens, services, étapes et **règles sens + service → étapes → plannings** ;
- types de planning ;
- statuts (nom, couleur, déclencheur, ordre) ;
- emballages et leur ml unitaire ;
- articles (code, libellé, TVA, compte comptable) ;
- règle du poids taxable ;
- véhicules (tracteurs, remorques) et indices CO2 ;
- taux de TVA et règles par pays ;
- numérotations (dossiers 106…, groupages 115…, factures), avec des numéros de départ réglables pour **continuer après les derniers numéros Winfret** ;
- modèles de documents (logo, mentions, conditions générales de la confirmation d'affrètement) ;
- imprimantes ;
- paramètres Outlook ;
- horaires et destination des sauvegardes ;
- activation des modules.

---

## 19. Reprise des données Winfret

- **Base Winfret** : Microsoft SQL Server, base **`MAZZA_V6`**. Tables repérées : `Tiers`, `Dossiers`, `Dossiers_Detail`, `Dossiers_Sous`, `Groupages`, `LiensTD`, `LiensGD`, `Factures`, `Factures_Detail`, `Factures_TVA`, `TaxationsD`, `Param_Societes`, `Param_Numerotation`, `Param_Postes`, `Param_Mode_Regl`, `Z_COMPLEX`.
  - [À récupérer] L'emplacement exact de la base et un **compte en lecture seule** : demander au prestataire informatique ou à Abacom. **Ne jamais utiliser le compte administrateur.**
- **Outil d'import rejouable**, en lecture seule sur Winfret. Il reprend : tiers, emballages, articles, dossiers, groupages, factures, règlements, soldes de palettes Europe.
- **Il produit un rapport de contrôle** : nombre de tiers, de dossiers et de factures, totaux de CA et soldes clients, identiques à Winfret.
- **Conversions à l'import** :
  - LILLEINTRA → LILLE_LIV REGIONAL ;
  - STOCK → PRESTA ;
  - PAY / FOC → facturable oui / non ;
  - destinataires `NON_AFFECTE` → adresses ponctuelles, avec leur nom et leur adresse.
- **Dédoublonnage des tiers à la reprise** :
  1. le logiciel détecte les doublons probables (même SIREN ou n° de TVA, nom proche avec la même ville, même adresse) ;
  2. il présente la liste des groupes ;
  3. **Ludovic valide** ;
  4. le logiciel fusionne, en rattachant tous les dossiers, factures et soldes au tiers conservé.
- **Décisions de Ludovic (17/12/2026), après la proposition d'Abacom** (fichiers Excel fournis sous 72 heures, prestation incluse dans le contrat de maintenance) :
  - on reprend **tout l'historique** des dossiers, **avec le détail de chaque ligne** de facturation (article, quantité, prix de vente, prix d'achat, sous-traitant), et pas seulement le CA et le coût de chaque dossier ;
  - à demander aussi à Abacom : les tiers complets, les factures et avoirs (avec le reste à payer), les soldes de palettes Europe, les derniers numéros atteints. Les groupages ne sont pas nécessaires ;
  - après la bascule, les deux logiciels restent ouverts, mais **les commandes ne sont tapées que dans FG Transports** ;
  - la numérotation de FG Transports démarre **au-dessus** de celle de Winfret, pour les dossiers comme pour les factures (recommandation d'Abacom) : réglage dans Paramètres > Numérotations ;
  - [À décider] qui facture les dossiers saisis dans Winfret et pas encore facturés le jour de la bascule (Winfret ou FG Transports), ce qui fixe le premier numéro de facture de FG Transports. **Décision de Ludovic (18/12/2026)** : à trancher à réception de l'export d'Abacom ;
  - **Décision de Ludovic (18/12/2026)** : pas de recopie régulière de FG Transports vers Winfret ; une fois tout exporté et contrôlé, on passe entièrement sur FG Transports.
- **Pendant la phase de test**, Winfret est réimporté régulièrement pour comparer. **On ne saisit jamais de vrais dossiers dans les deux logiciels à la fois.** La date de bascule sera décidée plus tard.

---

## 20. Ordre de réalisation (lots)

À la fin de chaque lot, livrer à Ludovic une **nouvelle version qu'il installe en double-cliquant sur « Mettre à jour »** (voir §3 bis), avec des données d'exemple réalistes et une notice de test simple. **Tout tourne en local sur son PC tant qu'il n'a pas demandé le passage sur le serveur.** Avancer lot par lot, sans passer au suivant avant son retour.

| Lot | Contenu |
|---|---|
| **1 — Socle** | installation locale de test avec ses fichiers à double-cliquer (§3 bis), base locale, logiciel Windows, connexion et droits, journal d'audit, mise à jour automatique, sauvegardes programmables non bloquantes, écran Paramètres, tiers (code automatique, adresse ponctuelle, alerte doublons, fusion), emballages, articles, véhicules. |
| **2 — Dossiers** | D-ROUTE complet : saisie clavier, Alt+A, lignes de marchandise, ml auto, poids taxable, ADR, palettes consignées, ON TRUCK, transbordement, commentaires, km + CO2, préfacturation, pièces jointes, statuts automatiques, verrou après facturation. Écran principal et recherche globale. |
| **3 — Plannings et groupages** | étapes, plannings paramétrables, clic droit, pré-planning, groupages ramasse / traction / livraison, ordres d'enlèvement et de livraison, recopie automatique de Enlèvement par / Livraison par, semis et arrivages du matin, affrètement et service AFFRÈTEMENT. |
| **4 — Documents** | CMR, manifeste, étiquettes (dossier et groupage), confirmation d'affrètement, autres documents du groupage, gestion des impressions, brouillons Outlook. |
| **5 — Palettes Europe et hausse gasoil** | saisie au retour de la CMR, soldes, récap ; assistant de hausse gasoil avec aperçu, journal et annulation. |
| **6 — Facturation client** | à facturer, quinzaine automatique, Factur-X, avoirs, suivi des factures, relances, règlements, export EBP. |
| **7 — Facturation fournisseur** | factures attendues, rattachement des PDF, états et couleurs, détection des écarts. |
| **8 — Reprise Winfret** | analyse de `MAZZA_V6` en lecture seule (à avancer dès que l'accès est disponible), import rejouable, dédoublonnage, rapport de contrôle, préparation de la bascule. |
| **9 — Travail à plusieurs** | verrou des dossiers, groupages et tiers (lecture seule pour les autres), blocage partiel après facture, mises à jour obligatoires à la connexion, publication le soir, préparation du passage au serveur. |
| **10 — Connexions extérieures** | copie des sauvegardes chez OVH ; Pennylane et Dashdoc (pas encore utilisés par l'entreprise : à brancher quand ils le seront) ; **Claude** : chaque personne branche son propre Claude sur son compte, avec exactement ses droits ; Claude peut chercher, créer et modifier des dossiers pour les exploitants et la direction, mais **ne touche jamais à la facturation** ; le journal note « via Claude ». Puis module de lecture des commandes dans les mails. |

**Tests automatiques obligatoires** pour tous les calculs et toutes les règles :
- ml, poids taxable, CO2, marges ;
- hausse gasoil (période, exclusion du facturé, recalcul, absence de doublon) ;
- TVA ;
- numérotation des factures, y compris en accès simultané ;
- totaux des factures ;
- correspondances sens + service → étapes → plannings ;
- soldes de palettes.

**Documentation d'exploitation** : installer, mettre à jour, sauvegarder, restaurer.

---

## 21. Éléments à récupérer (non bloquants)

1. Exemple PDF d'une **facture de quinzaine** et d'une **lettre de relance**, à demander à la compta.
2. **Exemple du fichier d'export vers EBP**, et le menu de Winfret d'où il sort.
3. **Nom de la plateforme agréée** de facture électronique.
4. **Le lettrage dans Winfret** : à vérifier avec la comptable s'il sert vraiment.
5. **Emplacement de la base Winfret** et accès en lecture seule. Point de sécurité à vérifier avec le prestataire : la base semble accessible par une adresse publique avec le compte administrateur.
