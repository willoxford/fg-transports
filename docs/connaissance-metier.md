# FG Transports : base de connaissance métier (document de travail)

> Document de travail de Claude pour comprendre l'usage de Winfret chez Transports Mazzariol **avant** d'écrire le cahier des charges et le prompt pour Claude Code.
> Légende : ✅ confirmé par Ludovic · 🔎 déduit (captures, exports, documents) à faire confirmer · ❓ question ouverte · 💭 réflexion / proposition de Claude.
> Dernière mise à jour : 01/12/2026.

---

## 1. Contexte et objectif

- ✅ Transports Mazzariol SAS (3 rue des Acacias, 33210 Mazères, TVA FR 94 347 574 857, capital 110 000 €, APE 4941A). Agence Sud = Mazères (33), agence Nord = Lesquin (59, 390 rue du Calvaire, CRT 1).
- ✅ Logiciel actuel : **Winfret V.6** (Abacom). Utilisé à ~10 %, lent, peu ergonomique.
- ✅ Objectif : un logiciel maison qui **fonctionne sur le même principe que Winfret**, en mieux (plus propre, plus rapide, modulable). D'abord refaire l'existant utile **jusqu'à la facturation**, épurer et améliorer ensuite.
- ✅ Hors périmètre : **maritime et aérien**.
- ✅ Améliorations futures citées : saisie des commandes par IA, EDI, hausse gasoil via l'API du CNR, coût des voyages et contrôle de gestion, statuts de planning plus fins, épuration de la saisie.
- ✅ Démarche voulue : **d'abord tout comprendre, sans questions restantes**, puis écrire un document de référence et un prompt pour Claude Code.

## 2. Technique et environnement

- ✅ **Pas de web.** Serveur interne (racks) ; l'agence Nord accède au réseau du Sud ; le logiciel doit tourner « comme Winfret ».
- 🔎 Winfret est **installé sur chaque PC** (`C:\Winfret V.6\WIN_V6.exe`, Delphi 7 + modèles Crystal Reports), mis à jour par copie depuis partage réseau du serveur ; base de données sur le serveur (connexion brouillée dans `Config.cfg`, type de base inconnu).
- 🔎 Dispositions de colonnes par utilisateur dans `Modele_<UTILISATEUR>\*.ini` (utilisateurs vus : COLINE, EXPLOIT, FREDDY, JORDAN, LUDOVIC, FLORIAN).
- 🔎 Environ 200 modèles d'impression dans `Editions v.6` (beaucoup obsolètes, dont aérien).
- 🔎 **Base de données Winfret de Mazzariol** (lu dans les modèles d'impression .rpt) : **Microsoft SQL Server**, base **`MAZZA_V6`**, à l'adresse **publique [adresse masquée]**, connexion avec le compte administrateur **`SA`**. Un modèle plus récent (confirmation d'affrètement 2015 MAZZA) pointe vers une **autre adresse : [adresse masquée]** → ❓ où est réellement la base aujourd'hui (serveur interne exposé, ou hébergée chez Abacom) ? Tables vues : `Tiers`, `Dossiers`, `Dossiers_Detail`, `Dossiers_Sous`, `Groupages`, `LiensTD`, `LiensGD`, `Factures`, `Factures_Detail`, `Factures_TVA`, `TaxationsD`, `Param_Societes`, `Param_Numerotation`, `Param_Postes`, `Param_Impressions_Memo`, `Param_Mode_Regl`, `Numeros`, `Z_COMPLEX` (étiquettes). Champs dossier vus : `Enl_Quai`, `Enl_Ontruck`, `Enl_Transbordement`, `Enl_Imperatif`, `Enl_Ref`, `Lieu_Prevu_Livraison`, `DelivOnTruck`… Champs tiers : RIB, comptes comptables (`Cpt_cgen`, `Cpt_Cauxil`, `Cpt_Fgen`, `Cpt_Fauxil`), plafonds/soldes, `Ref_Sur_Facture`, `Article_Facturation1..3`, `Tracteur`, `Remorque`, `Marchandises_ADR`, `Latitude`/`Longitude`, `Etat_Tiers`, `Memo_Interne`, `Memo_BL`. Les autres bases citées dans certains modèles (WIN_V6, LUMA_V6, EDTRANS_V6…) sont celles d'autres clients d'Abacom ayant servi à fabriquer les modèles.
- ⚠️ **Sécurité** : une base SQL Server ouverte sur internet avec le compte `SA` est une cible classique d'attaques (rançongiciels). C'est probablement ainsi que l'agence Nord accède à Winfret. 💭 À vérifier avec le prestataire informatique (pare-feu, mot de passe, accès limité à l'IP de Lesquin). Pour le nouveau logiciel : **liaison sécurisée (VPN) entre les agences**, jamais de base ouverte sur internet.
- 💭 Reprise des données : on lira `MAZZA_V6` en lecture seule, avec un compte dédié en lecture (pas `SA`).
- 🔎 Les fichiers .rpt sont des modèles Crystal Reports (binaires) : on peut en tirer la liste des champs, pas la mise en page. Pour reproduire les documents, **un PDF imprimé de chaque document réel** reste la meilleure référence.
- ✅ Coupure réseau : aujourd'hui le Nord n'a plus accès, rien ne tient → pas de mode hors ligne exigé.
- ✅ **Sauvegardes** : sur le serveur, plusieurs fois par jour (ex. 3), **horaires programmables par lui**. Aujourd'hui les « sauvegardes intempestives » de Winfret sont pénibles : ✅ **le logiciel se fige ~5 minutes avec une pop-up « sauvegarde en cours », 2 à 3 fois par jour, en pleine journée de travail.** Souhait : des sauvegardes à des heures choisies (ex. 12h30, 18h00).
- ✅ Exigence : **une sauvegarde ne doit jamais bloquer les utilisateurs**. 💭 Faisable : la base PostgreSQL se sauvegarde à chaud, sans interruption ; horaires réglables par l'Admin (ex. 12h30, 18h00 + une la nuit).
- 💭 Choix technique proposé : PostgreSQL sur le serveur + client Windows C#/.NET 8 WPF + mise à jour automatique depuis un partage réseau, PDF générés par le logiciel.

- ✅ **Exigence forte : l'outil doit être ENTIÈREMENT PARAMÉTRABLE par Ludovic, sans développeur** : créer, renommer, supprimer des statuts (avec leur couleur et ce qui les déclenche), des plannings, des services, des sens, des emballages, des articles, des types de compte… 💭 Principe de conception : aucune liste métier codée en dur, tout dans un écran Paramètres réservé à l'Admin.

- ✅ **Exigence forte : logiciel MODULAIRE** : on doit pouvoir **insérer des modules** plus tard (modules Fairfret (grilles tarifaires / juste prix), IA de saisie des commandes, EDI, dispatch automatique, envoi CMR, SMS de prévenance, API CNR…). 💭 Principe de conception : un socle (tiers, dossiers, plannings, groupages, facturation) + des modules branchables qui s'activent dans les Paramètres, avec des points d'entrée prévus (création de dossier, calcul de prix, événements de statut, documents).

- ✅ **Envoi des mails : Winfret crée un brouillon dans Outlook** (pièces jointes incluses), puis l'utilisateur clique sur Envoyer. À reproduire à l'identique. 💭 Le nouveau logiciel prépare le mail dans Outlook avec les pièces jointes (facture, CMR, confirmation d'affrètement), l'utilisateur n'a plus qu'à cliquer sur Envoyer ; envoi direct en lot possible plus tard (factures de quinzaine).

## 3. Utilisateurs et droits

- ✅ Types de compte : **Admin, Compta, Secrétariat, Exploitation**, etc.
- ✅ Seuls **Compta / Secrétariat** peuvent toucher un dossier facturé (débloquer, corriger, avoirs).
- ✅ La facturation est faite par « les filles » (compta/secrétariat).
- 🔎 Chaque dossier/groupage garde le « Poste » (utilisateur créateur) : STEVENLA, JEREMY, JULIEN, GREG…
- 🔎 Code agence dans Winfret : `MA0`.

## 4. Volumes

- ✅ **200 à 300 commandes (dossiers) par jour** en moyenne.
- ✅ Groupages : beaucoup moins (ramasse, livraison, traction), variable.

## 5. Tiers

- ✅ Code tiers = 5 premières lettres de la raison sociale + département + 3 premières lettres de la ville (ex. `BEADE47COL`).
- ✅ Obligatoires : raison sociale, CP, ville. Le reste (téléphones, adresse de facturation, etc.) est facultatif.
- ✅ Rôles utilisés en pratique : **donneur d'ordre** et **chauffeur**, parfois **sous-traitant** (souvent aussi donneur d'ordre). Le reste peu utilisé.
- ✅ Saisie d'un code incomplet → pop-up de choix parmi les tiers correspondants.
- 🔎 Fiche tiers (capture) : pays, raison sociale, adresse (3 lignes), bouton adresse de facturation, CP/ville, horaires d'ouverture, téléphone, télécopie, portable, mail, site, SIREN, n° TVA, APE ; cases Donneur d'ordre / Correspondant / S/S traitant / Compagnie / Chauffeur / Prospect ; infos publiques imprimées sur documents ; info en infobulle dans les dossiers ; état du tiers ; blocage ; onglets Gestion des dossiers, Comptabilité client, Comptabilité fournisseur, RIB, Infos transport, Documents liés, Traçabilité ; valeurs par défaut (service, terme, langue, mode d'envoi, « référence à indiquer dans la facture », hayon, palettes Europe, marchandises dangereuses, assuré, COD).
- 🔎 Nos agences et relais sont des tiers : `MAZZA33CAZ` (Mazères), `MAZZA59VIL` (Lesquin), `RELAI45ORL` (Orléans), `MOUHE36M`…
- 🔎 Les chauffeurs sont des tiers avec un code du même type : `CHRIS33CAZ`, `EDDYL59LES`, `DAVID33LAN`, `JEANP59FRE`…
- ✅ **Gros problème de doublons** dans Winfret : des tiers en double partout.
- 💭 Proposition :
  - **à la reprise** : outil de détection des doublons (même SIREN / n° TVA, raison sociale proche + même CP/ville, même adresse) → liste de groupes « probablement le même tiers » → **validation humaine** (✅ validé par Ludovic) → fusion (tous les dossiers, factures et soldes palettes rattachés au tiers conservé) ;
  - **au quotidien** : à la création d'un tiers, alerte « un tiers ressemblant existe déjà » avec proposition d'utiliser l'existant ; fonction « fusionner deux tiers » réservée à l'Admin.
- ✅ Tiers `NON_AFFECTE` : selon Ludovic, **héritage d'une ancienne migration** de TMS (commandes reprises sans tiers reconnus). À la reprise Winfret, recréer/relier les vrais tiers à partir des données.
- ✅ **Adresse ponctuelle** : dans un champ tiers (expéditeur/destinataire), les exploitants tapent **« * » puis Entrée** → petite pop-up pour saisir **nom, adresse, CP, ville** (le minimum) **sans créer de fiche tiers**. Le dossier porte alors le code `NON_AFFECTE`. Utilisé surtout pour les **expéditeurs ou destinataires particuliers** vus une seule fois, pour ne pas alourdir la base de tiers (jamais pour le donneur d'ordre). **À garder.**
- 💭 Dans le nouveau logiciel : l'adresse ponctuelle est stockée sur le dossier (imprimée sur CMR/manifeste), avec un bouton « transformer en tiers » si elle revient souvent. À la reprise : conserver ces adresses telles quelles.

## 6. Dossier (D-ROUTE, n° 106xxxxx)

✅ **Un dossier = un lot = un voyage.** Plusieurs lots → plusieurs dossiers (même si même lieu de chargement ; le prix est découpé par lot, « notre tambouille »).
✅ Création par **Alt+A**. Commandes reçues par **mail, PDF, Word, Excel ou texte du mail**, **toutes tapées à la main** aujourd'hui.

Ordre de saisie (✅ décrit + 🔎 capture) :
1. **Sens** (voir §7).
2. **Service** (voir §7).
3. **Termes** : seuls **PAY** (va en facturation) et **FOC** (ne va pas en facturation, ex. transport de service) servent.
4. **Donneur d'ordre**, **Expéditeur**, **Destinataire** (codes tiers, bouton + pour créer).
5. **Quantité** + **Emballage** : emballages créés par nous (palette 80x120, 100x120, gerbée, spécifiques client…), chacun avec un **métrage plancher** → **ml calculé automatiquement** (80x120 = 0,40 ml ; 3 → 1,20 ml).
6. **Poids** (saisi) → **poids taxable** calculé (🔎 1,2 ml → 1 200 kg). Volume affiché mais non utilisé.
7. **Date d'enlèvement**, **référence d'enlèvement** (importante), **date de livraison**. 🔎 Aussi : impératifs d'enlèvement/livraison, références de livraison, immatriculation.
8. 🔎 Cases **Enl. Ontruck / Liv. à quai / Liv. Ontruck / Enl. à quai**.
9. **Enlèvement par / Livraison par** : remplis automatiquement par les groupages (modifiables).
10. **Commentaires** : date de livraison, options (hayon, porteur, transpalette…), contact sur place. Imprimés en « instructions » sur la CMR et le manifeste (ex. `03/12 - HAY`, `03/12 - 7H30-12H - 06 19 94 02 65`, `PRENDRE RDV …`, `02/12 - RETOUR 649228`).
11. **Écotaxe / CO2** : véhicule toujours le même (« ensemble articulé 40 t PTRA march. divers/LD »), indice CO2 86, **km total via API Google, mémorisé par trajet**, CO2 calculé (997 km → 44,5858 kg).
12. Marchandise, valeur marchande, assurance ad valorem, COD : **non utilisés**.
13. **Préfacturation** : lignes d'articles par défaut venant du tiers (ex. **301 TRANSPORT/FREIGHT**, **328 HAYON**, **319 FRAIS ADMINISTRATIFS/DOSSIER**) ; prix de vente, TVA, prix d'achat (si affrété), transporteur ; **marge** calculée (montant et %). Équivalent des lignes d'un devis.
14. 🔎 Dernier événement (ex. `OTCLIENT`), date/heure d'alarme, transbordement ; onglets Détail de la position, Détail de la CMR, Détail du groupage, Détail des SAV.
15. 🔎 Boutons : Imprimer, Préfacturer, Facturer, Actions, Ajouter un nouveau dossier, Recopier, BDF (F11), Annuler, Sortir/Valider.

À ajouter (✅ souhaité) :
- Possibilité de **plusieurs emballages / lignes de marchandise** dans un dossier (pas le cas aujourd'hui, « ça serait bien »).
- **ADR** (matières dangereuses) sur le dossier, imprimé sur la CMR.

Prix (✅) : le prix est **noté sur la commande du donneur d'ordre**, qu'on joint au dossier. Pas de grille tarifaire automatique.

Pièces jointes et statut (✅) :
- La commande du donneur d'ordre est **jointe au dossier**.
- Une fois la **CMR signée insérée** dans le dossier → passage automatique en **« À FACTURER »** (et statut Livré) → apparaît dans l'onglet de la compta.
- Si le lot n'est pas « Livré » (CMR non insérée), il ne part pas en facture : aux exploitants d'y veiller.

Annulations (✅) : un lot annulé est **facturé quand même** (on garde le prix) ; on coche **ON TRUCK** en enlèvement et/ou livraison pour qu'il n'apparaisse plus dans les plannings ; un commentaire précise « à facturer car annulé ».

Litiges, relivraisons, retours (✅) : soit on garde la commande, soit on en crée une autre. Pas de règle particulière.

Colonnes de la liste D-ROUTE (🔎 capture) : Dossier, DO_Code, Enl_Ref, Enlèvement, Exp_Cp, Exp_Ville, Des_CP, Des_Ville, Livraison, Qté, Poids, MetreL, Transporteur, Correspondant, Événement, CA, Coût, Marge, Poste, Date_C, Service, Exp_Code, Exp_Pays, Des_Code, Des_Pays, Compagnie, Dossier_Nature. Filtres : Utilisateur, Période (« dans le mois »), Agence, Tiers, CP ou ville, Pays. Onglets : D-ROUTE, G-ROUTE, Facturation client, Facturation fournisseur, Règlement client, Règlement fournisseur, Lettrage, Cotation, Prospection. Menus : Fichier, Paramètres, Rechercher, Statistiques, Comptabilité, Contrôle de gestion, Planning, EDI, Facturation automatisée, Affichage, Family Fret.

## 7. Sens et services (✅ confirmé)

**Le sens = la zone de LIVRAISON.** `LILLE_LIV` = livré dans la zone Nord ; `BORD_LIV` = livré dans la zone Sud.
**Le service = les étapes.** On tractionne quand on change de région, pas sinon.

| Sens | Service | Étapes | Plannings traversés |
|---|---|---|---|
| LILLE_LIV | STANDARD | ramasse → traction → livraison | distri Bordeaux (ramasse) → traction depuis les quais de Bordeaux → distri Lille (livraison) |
| BORD_LIV | STANDARD | ramasse → traction → livraison | distri Lille (ramasse) → traction depuis les quais de Lille → distri Bordeaux (livraison) |
| BORD_LIV | REGIONAL | ramasse + livraison | distri Bordeaux uniquement (2 lignes) |
| LILLE_LIV | REGIONAL | ramasse + livraison | distri Lille uniquement (2 lignes) — ex. Lille → Arras |
| BORD_LIV | STOCK IN | ramasse seule | distri Bordeaux |
| BORD_LIV | STOCK OUT | livraison seule (au départ de Bordeaux) | distri Bordeaux |
| LILLE_LIV | STOCK IN | ramasse seule | distri Lille |
| LILLE_LIV | STOCK OUT | livraison seule (au départ de Lille) | distri Lille |
| (indifférent) | AFFRÈTEMENT | affrètement (enlèvement + livraison par sous-traitant(s)) | planning Affrètement uniquement, jusqu'à attribution du chargeur et du livreur |
| (indifférent) | PRESTA (ex-STOCK) | aucune étape | aucun planning, directement en facturation |

- ✅ **LILLEINTRA** = ancien équivalent du régional Lille → **inutile, abandonné** (on utilise LILLE_LIV + REGIONAL). À convertir lors de la reprise des données.
- ✅ **STOCK** (sans IN/OUT) = **aucune étape de transport** : sert à créer un dossier uniquement pour **facturer des prestations complémentaires** (passage à quai, etc.). Le sens n'a pas d'importance. Le dossier n'apparaît dans aucun planning, il va directement en facturation. ✅ **Renommé « PRESTA »** dans le nouveau logiciel (les anciens dossiers STOCK seront convertis en PRESTA à la reprise).
- 💭 Ce tableau devient une **table de paramétrage** (sens + service → étapes → plannings), pas du code en dur.

## 8. Plannings

- ✅ Chaque ligne de planning = **une étape d'une commande** avec son statut. Un régional apparaît deux fois dans le même planning (chargement + livraison).
- ✅ **Parcours (Ludovic, 14/12/2026)** : un nouveau dossier arrive d'abord en **ramasse** (sauf stock out : livraison
  seule). Une fois la ramasse groupée, il passe dans le planning du **quai** (traction). Une fois la traction groupée, il
  arrive dans le planning de **livraison**.
- ✅ Après mise en groupage de traction, le lot passe dans le planning de livraison de l'autre zone.
- ✅ Le statut est modifiable depuis le planning (ex. « À CHARGER ») — détail à voir plus tard.
- 🔎 Types de planning (liste déroulante) : `01-` ? , `02- PLANNING DISTRI BORDEAUX`, `03- PLANNING DISTRI LILLE`, `04- PLANNING TRACTION DESTINATION BORDEAUX`, `05- PLANNING TRACTION DESTINATION LILLE`, `06- PLANNING AFFRETEMENT`. ✅ **Il n'y a pas de planning 01** aujourd'hui (seulement 02 à 06) ; Ludovic est d'accord pour renuméroter à partir de 01. Liste paramétrable, on pourra en ajouter.
- 🔎 Code de ligne : lettre (E = enlèvement, L = livraison, ❓ lettre pour la traction) + année (2) + jour de l'année (3) + département + 2 lettres de la ville. Ex. `E2633632CO` = enlèvement 02/12/2026, dép. 32, Condom. Case du code colorée selon le statut : ✅ **jaune = OTCLIENT** (commande glissée dans le dossier), ✅ **vert = À CHARGER**.
- 🔎 Filtres : CP/Ville, Pays, « ou », Sens, Date (+ « Date exacte »), Type de planning ; bouton Rechercher ; rafraîchissement automatique ; boutons « Ajouter un nouveau dossier », « Dépose appel d'offre », « Actions ».
- 🔎 Colonnes : CODE, Dossier, DO_Code, Expéditeur, Impératif, Enlèvement, CP, Ville, Des_CP, Ville_Info, Livraison, Chauffeur, Qté, Poids, MetreL, CA, date_T, Exp_Cp, Com, Exp_Code, Exp_Pays, Des_Code, Des_Pays, Compagnie, Dossier_Nature, Dossier_Agence. Totaux en bas (nb lignes, poids, ml, CA).

- ✅ **Sélection multiple** dans le planning : Ctrl+clic (lignes non contiguës) ou maintenir et glisser la souris ; les lignes sélectionnées sont surlignées ; puis **clic droit**.
- ✅ **Menu clic droit, à garder** :
  - **Créer un groupage** avec les lignes sélectionnées ;
  - **Insérer dans un groupage existant** → liste des derniers groupages (avec le nom du chauffeur, etc.) ;
  - **Affecter un chauffeur / sous-traitant** → renseigne « Enlèvement par » ou « Livraison par » (sert surtout au **pré-planning**, voir ci-dessous) ;
  - **Événement dossier** → passer en **OTCLIENT, À CHARGER, LIVRÉ** (le plus utilisé : « À charger » depuis le planning, la case passe en vert). **« Annulé » à ne pas reprendre** (il sort le dossier de toutes les listes, non voulu) ;
  - **Enregistrer le modèle** → mémorise l'ordre et la largeur des colonnes **pour l'utilisateur** (à chaque session).
- ✅ **À ne pas reprendre** : envoyer ce dossier, traiter par, numérisation, téléphoner, tout déployer / tout replier.
- ✅ **Méthode de travail des exploitants dans le planning** :
  1. passer en **À charger** les lots du lendemain (vert) ;
  2. **pré-planning** (facultatif, confort) : affecter « Enlèvement par » tel ou tel chauffeur, pour voir comment se dessinent les tournées ;
  3. **grouper** (créer le groupage ou insérer dans un groupage existant).
  💭 Le pré-planning pourrait pré-remplir le chauffeur du groupage créé.
- ✅ Colonnes utiles du planning : dossier, donneur d'ordre, expéditeur, impératifs, date d'enlèvement, CP et ville d'enlèvement, CP et ville de destination, date de livraison, chauffeur affecté, quantité, poids, métrage, CA, date de création, code et pays de l'expéditeur. Beaucoup d'autres colonnes sont inutiles. **La colonne « Code » (E…/L…) ne lui sert à rien** : 💭 la garder en interne seulement (masquée par défaut), la question de la lettre de traction devient sans objet.

## 8 bis. Statuts (✅ confirmé)

- **Aucun statut** à la création de la commande.
- **OTCLIENT** : posé automatiquement quand on **insère le fichier de la commande** (PDF, mail…) dans le dossier. C'est le statut « de base ».
- **LIVRÉ** : posé automatiquement quand on **insère la CMR signée** (fait par « les filles »).
- **À CHARGER** : posé **à la main** par les exploitants, uniquement pour **la couleur** : la veille, ils passent en « à charger » tous les lots à charger le lendemain pour mieux les voir dans les plannings.
- Il n'existe **pas de statut « À facturer »** aujourd'hui, mais Ludovic est d'accord pour en avoir un. 💭 Il serait automatique : livré + facturable + non facturé.
- 💭 Donc : le **type du fichier joint** (commande client / CMR signée) déclenche le statut. Chaque statut a sa couleur dans les plannings.
- ✅ **Pas d'autres statuts** utilisés (ni litige, ni à quai, ni chargé).

## 9. Groupages (G-ROUTE, n° 115xxxxx)

- ✅ Types : **ramasse**, **livraison**, **traction** (+ affrètement).
- ✅ Relais d'**Orléans** = **échange de remorque**, pas de coût à suivre.
- ✅ Le **coût d'un voyage** n'est pas géré dans le contrôle de gestion pour l'instant (plus tard).
- ✅ Le **chef de quai** reçoit les groupages de traction et de livraison (manifeste imprimé) ; on lui note **à la main** ce qui part et à quel quai. Pas de PC/douchette à quai.
- 🔎 Liste G-ROUTE : Groupage, Type (BORD_LIV / LILLE_LIV), Cor_Code (relais), Chauffeur, Depart_Date, Arrivee_Date, Exp_Nom, Des_Nom (MAZZARIOL 33 / 59), Tracteur, Remorque (immatriculations), Depart_Ref, Poste, Date_C, Groupage_Nature, Groupage_Agence, codes et villes.
- 🔎 Fiche groupage : Sens, Expéditeur, Destinataire, Notify, Compagnie, Correspondant, Chauffeur, Tracteur, Remorque, Date de départ, Date d'arrivée, Kms effectués, Kms supp, V/Ref, N/Ref, Port payé, Clôturé ; liste des dossiers avec **Sens (ordre d'enlèvement)** et **Sens_Liv (ordre de livraison)** ; boutons Insérer, Décharger, Insert SP, Ajouter, Export XLS, Recherche une réf ; totaux colis, poids, volume, ml, poids taxables ; préfacturation (marge, totaux) ; onglets Détail du groupage, Détail de la CMR, Détail des documents liés ; boutons Imprimer, Cost and Profit, Actions, Modifier, Exporter documents liés.
- ✅ **Gestion des impressions** du groupage (capture) : liste de documents avec cases Imprimer / Visualiser, Destinataire, Exemplaires, Nom d'imprimante, Dernière utilisation ; boutons Historique des impressions, Annuler, Valider. Documents : CMR GROUPAGE, 01° PREALERTE, 02° GROUPAGE LISTE DE CHARGEMENT, 03° GROUPAGE MANIFESTE, 04° CMR, 05° RECEP'S DU GROUPAGE, 050 CMR COLISAGE, 06° CONFIRMATION AFFRETEMENT - MULTI LOTS COR, 07° CONFIRMATION AFFRETEMENT - MULTI LOTS COM, 08- ETIQUETTES GRP, 08° DOSSIER BON ENLEVEMENT, 09° DOSSIER BON LIVRAISON, 10° GROUPAGE COST & PROFIT.
- ✅ Un dossier STANDARD Sud → Nord passe par **3 groupages** : ramasse (→ quai de Mazères), traction (Mazères → Lesquin, éventuellement via relais Orléans), livraison (au départ de Lesquin). Inverse pour Nord → Sud.
- ✅ **Pas d'exception** : même un gros lot chargé chez le client et tractionné directement reste en STANDARD et passe par un groupage de ramasse **puis** un groupage de traction (même chauffeur ou non). Grouper deux fois est accepté : cas irréguliers, et ça permet de changer de chauffeur.
- ✅ Tracteurs et remorques : **choisis dans une liste de véhicules**, mais en pratique rarement renseignés.
- ✅ **Important pour les tractions** : noter au moins la **semi (remorque)**. Une fois chargée, la marchandise ne change pas de semi (sauf dégroupage). Le matin, le quai d'arrivée regarde la traction de la nuit dans le logiciel et sait **dans quelle semi est chaque lot**, sans ouvrir les portes. Pour les groupages de ramasse et de livraison : pas utile.
- ✅ **Rien d'obligatoire**, seulement **conseillé** : simple rappel visuel discret si la semi n'est pas renseignée sur une traction.
- 💭 Proposition : écran « arrivages du matin » par agence : tractions arrivées, liste des semis et, pour chaque semi, les lots à décharger.
- 💭 Dans le nouveau modèle, un groupage contient des **étapes** (pas des dossiers), ce qui permet au même dossier d'être dans un groupage de ramasse puis de traction puis de livraison.

## 10. Affrètement / sous-traitance

- ✅ On « vend » une commande à un sous-traitant : **ordre d'affrètement** reprenant le **prix d'achat** saisi dans le dossier, **envoyé par mail directement** depuis le logiciel.
- 🔎 Modèles existants : confirmation d'affrètement (enlèvement par, livraison par, multilots…).
- ✅ **L'affrètement ne passe pas par un groupage** (on ne groupe qu'avec nos propres moyens). On saisit le **prix d'achat** demandé par le sous-traitant dans la préfacturation, puis on met le sous-traitant dans **« Enlèvement par »**, dans **« Livraison par »**, ou dans les deux, selon ce qu'il fait : tout le transport, seulement l'enlèvement ou seulement la livraison. On sait alors qui fait le lot, et la facture fournisseur se contrôle avec ça. **La confirmation d'affrètement s'édite en fonction** : confirmation « enlèvement par », « livraison par », ou les deux (cf. modèles Winfret CONF AFFRET ENLPAR / LIVPAR).
- ✅ **Service AFFRÈTEMENT + planning Affrètement** (créé par Ludovic pour un futur **affréteur** dédié) : l'affréteur saisit ses commandes avec le **service « Affrètement »**. Elles n'apparaissent **dans aucun planning de distribution ni de traction**, seulement dans **son planning Affrètement**. Dès qu'il a attribué un **chargeur (Enlèvement par)** et un **livreur (Livraison par)** (parfois le même sous-traitant), la commande **sort de son planning**.
- ✅ Case **« Transbordement »** dans le dossier = **« attention : malgré le service (standard ou autre), fie-toi à Enlèvement par et Livraison par »**. Elle permet aussi d'indiquer le quai concerné (Mazères ou Nord). Sert quand on mélange nos moyens et un sous-traitant (ex. on ramasse, le sous-traitant livre depuis notre quai).
- ✅ **Mise en groupage** : le chauffeur du groupage est **automatiquement recopié** dans « Enlèvement par » (groupage de ramasse / étapes d'enlèvement) ou « Livraison par » (étapes de livraison) de chaque commande du groupage.
- ✅ **Confirmé** : sans transbordement, les étapes viennent du service ; avec transbordement, les étapes faites par un sous-traitant **sortent de nos plannings**, celles faites par nous y restent. Ex. Bordeaux → Lille standard, notre chauffeur ramasse, sous-traitant livre depuis Mazères → le dossier n'apparaît **qu'en ramasse** dans Distri Bordeaux, ni en traction ni en livraison.
- ❓ Quand un sous-traitant est mis en « Enlèvement par », la ligne de ramasse disparaît-elle du planning de distribution (pour aller dans le planning 06 Affrètement) ? Et s'il fait tout (enlèvement + livraison) sur un STANDARD, l'étape traction disparaît-elle ?
- ❓ Le sous-traitant fait-il tout le transport ou une partie ? → ✅ les deux cas existent (voir ci-dessus). Contrôle des factures sous-traitants : dans Winfret ou ailleurs ? Exemple PDF d'ordre d'affrètement à récupérer.

## 11. Documents imprimés

✅ Imprimés chaque jour : **CMR, groupages (manifestes), étiquettes, factures, récaps palettes Europe**.

- **CMR** (✅ modèle fourni, dossier 10676340) : en-tête nom du donneur d'ordre + « CMR N° » = n° de dossier + code-barres ; 1 Expéditeur ; 2 Destinataire ; ✅ (14/12, retour n°44) 3 Lieu et date de prise en charge + « Enlèvement le » + réf. d'enlèvement ; 4 Lieu prévu pour la livraison + « Livraison le » + réf. de livraison (inversé par rapport à Winfret) ; bloc Mazzariol (adresse, tél, TVA) ; 12 Réserves au chargement (cases : emballage insuffisant, abîmé, marchandises abîmées, cartons ouverts, mouillés, palettes instables, points de sanglage non protégés, conditionnement non adapté, palettes cassées, accès quai interdit, espace entre palettes, qualité/quantité non contrôlable, chargé par exp.) ; V/REF = référence d'enlèvement ; marques / nb colis / emballage / nature / poids / cubage / ml ; détail du colisage ; tableau **Palettes Europe** (chargées, rendues à l'expéditeur, livrées, reçues du destinataire) ; réserves de chargement et déchargement ; 13 Instructions (= commentaires) ; 14 heures de chargement ; 21 heures de livraison ; 22-23 signatures. ✅ Ajouter l'**ADR**.
- **Manifeste de groupage** (✅ modèle fourni, groupage 11578069) : code chauffeur en gros (CHRIS33CAZ), « Manifeste : G-ROUTE/ MA0 n° » + code-barres ; destinataire (agence) ; ETD, ETA, nb colis, poids, ml ; tableau Client + n° dossier / Expéditeur / Destinataire / Détail (emballage, kg, m3, ml) / Instructions / cases Livré et Reprise ; pied de page société.
- **Étiquettes** : ✅ par dossier **et pour tout un groupage d'un coup**.
- Autres (🔎) : préalerte, liste de chargement, récépissé, CMR colisage, bons d'enlèvement/livraison, cost & profit, confirmations d'affrètement, factures, relances, relevés, remise en banque.

### Documents reçus en PDF (dans `docs/reference/`)

- **Étiquette** (`etiquette-exemple.pdf`, dossier 10676341) : en haut, **gros numéro de département de destination** (« 33 ») + « TRANSPORTS MAZZARIOL » + tél ; **code-barres « n° dossier / code destinataire »** (10676341 / CDISC33CES0E) ; **Expéditeur** (nom, CP ville, référence BL) ; cadre **Destinataire** (nom, adresse, CP ville, **COMMANDE N° = référence d'enlèvement**) ; **ville de destination en gros** ; pied « TRANSPORTS MAZZARIOL SAS / TEL » + **numéro de colis « 1 / 1 »** (une étiquette par colis/palette : 1/3, 2/3, 3/3). Format demi-page A4 (en haut à gauche).
- **Confirmation d'affrètement** (`confirmation-affretement-exemple.pdf`, n° = n° de dossier 10676341) : logo Mazzariol ; **FM** = exploitant (nom, tél, mail logistique33@…) ; **TO** = sous-traitant (nom, tél, fax) ; alerte rouge **« ATTENTION x PALETTES EUROPES »** si palettes consignées ; colonne de **conditions générales** (re-affrètement interdit, réglementation sociale, loi 92-1445, assurance, stationnement sécurisé…) ; bloc **Expéditeur** + date d'enlèvement + réf + horaires d'ouverture (ici l'info du tiers, ex. solde palettes) ; bloc **Destinataire** + date de livraison + réf + horaires ; **détail** (emballage, kg, ml) ; **instructions** ; mention **« PRIX DE GRÉ À GRÉ INCLUANT L'INDEXATION GASOIL »** ; consignes de facturation (« nos agences sont des entités distinctes… », « toute facture non accompagnée des preuves de livraison… », « règlements en fin de mois, factures reçues avant le 06 ») ; pied de page société (SIRET imprimé : 347 674 857 00046, faux ; le bon est 347 574 857 00046, confirmé par Ludovic). ✅ Le **prix d'achat doit apparaître** sur la confirmation (absent de l'exemple uniquement parce qu'il n'avait pas été saisi).
- **CMR avec palettes Europe** (`cmr-exemple-palettes-europe.pdf`) : tableau Palettes Europe rempli (Chargées 1, Livrées 1) ; la référence BL de l'expéditeur s'imprime à côté de la date de prise en charge.
- Toujours à recevoir (pas sous la main de Ludovic, à demander au secrétariat / à la compta) : **facture de quinzaine**, **lettre de relance**. 💭 Non bloquant : sans exemple, on conçoit la facture à partir des mentions légales et de la préfacturation. ✅ **Pas d'exemple de récap palettes Europe** : 💭 on le conçoit nous-mêmes (par donneur d'ordre : période, liste des dossiers avec palettes chargées / rendues / livrées / reçues, solde final).

## 12. Palettes Europe

- ✅ **Hyper important**, à suivre.
- 🔎 Sur la CMR : chargées, rendues à l'expéditeur, livrées, reçues du destinataire. Récap palettes Europe imprimé.
- ✅ **À la commande** : le client doit dire si ce sont des palettes Europe (consignées) ou non ; l'exploitant le **note dans le dossier** (palettes consignées oui/non + nombre).
- ✅ **Au retour de la CMR signée** : quand **les filles** joignent la CMR, elles lisent si les palettes Europe ont bien été échangées et **saisissent ce qui s'est passé** (chargées, rendues, livrées, reçues).
- 💭 Proposition : au moment de joindre la CMR d'un dossier « palettes consignées », le logiciel ouvre directement la petite grille palettes Europe à remplir.
- ✅ **Solde suivi avec le donneur d'ordre.**
- ✅ **Récap palettes : gardé en interne, envoyé au donneur d'ordre sur demande** (impression / mail depuis le logiciel).

## 13. Hausse gasoil (✅ nouvelle fonction)

- Article **999 « Hausse Gasoil »**.
- Onglet : sélection des **tiers** concernés → **% du mois** (saisi mensuellement par le chef d'exploitation ; plus tard via API CNR) → **article de base** (en général **301 Transport**) → **période** (date de début / date de fin, sur la **date d'enlèvement**).
- S'applique **automatiquement à toutes les commandes de la période, passées et futures**.
- **Vente uniquement**, pas d'achat.
- **Jamais sur un dossier déjà facturé.**
- Si on **modifie le % d'un mois**, on **relance le recalcul** de toute la période, toujours sans toucher au facturé.
- ✅ (Ludovic, 11/12/2026) Un dossier **rouvert par un avoir** redevient « non facturé » et suit la hausse en vigueur : si la hausse a été **annulée** (ou le client retiré de la liste), la nouvelle facture se fait **sans la hausse**.
- 💭 Propositions : aperçu avant validation (dossiers touchés, montant par client), pas de doublon si relancé, pas sur un dossier FOC, journal de chaque application, recalcul si le prix de la 301 change. Arrondi au centime.

## 14. Facturation client

- ✅ Les commandes « À FACTURER » (CMR insérée) arrivent dans un onglet de la compta.
- ✅ (Ludovic, 11/12/2026) Un dossier livré **reste au statut « LIVRÉ »** dans Dossiers ; il apparaît dans l'écran « À facturer » parce qu'il est livré (pas de changement automatique vers un statut « À FACTURER »).
- ✅ Facturation **à la quinzaine**, **générée automatiquement** par la compta.
- ✅ **Une seule société** facture (Transports Mazzariol).
- ✅ **Une fois facturé, le dossier est bloqué** ; seuls Compta/Secrétariat peuvent y toucher.
- ✅ Correction (rare) : la compta débloque, change le montant, fait des **lignes négatives (avoir)** puis refacture sur une autre ligne.
- ✅ Conditions de paiement : **conditions légales**.
- ✅ TVA **à l'encaissement**. **Clients et sous-traitants étrangers** existent → attention à la TVA (autoliquidation, n° TVA intracom).
- ✅ Ils ont **déjà une plateforme agréée** de facture électronique (❓ nom).
- ✅ Comptabilité sous **EBP Compta**.
- 🔎 Winfret : facturation automatisée, facture par dossier / périodique / par ligne, relevés, lettres de relance 1-2-3, lettres traite, remise en banque, plusieurs modèles de facture Mazza (cascade, avec/sans entête).
- ✅ À la quinzaine : **une seule facture par client** regroupant **tous ses lots livrés non encore facturés** à la date de facturation (une ligne par dossier).
- ✅ **La facture et les CMR signées partent ensemble** (envoi groupé).
- 💭 À surveiller : avec la facture électronique via la plateforme, certains clients veulent la facture **sans** les CMR (cf. projet envoi CMR) → ✅ **le choix « CMR jointes ou non » se fait au moment de générer les factures** (option dans l'écran de génération ; 💭 avec éventuellement une valeur par défaut par client). (cf. projet envoi CMR : les clients veulent la facture électronique **sans** les CMR, envoyées à part.)
- ✅ **Tableau de suivi des factures** (onglet facturation dans Winfret) : une ligne par facture avec date d'envoi, **relance 1, 2, 3, 4** (dates de chaque relance), date de lettrage / lettrée ou non, etc. À reprendre. ✅ C'est bien le suivi des factures **clients**.
- ✅ **Règlements clients et relances : dans Winfret** (à reprendre dans le nouveau logiciel).
- ✅ **Lettrage : fait dans les deux** (Winfret et EBP), doublon ; **le plus important est EBP Compta**. Ludovic n'est pas sûr que le lettrage Winfret serve vraiment : ❓ à vérifier avec la compta. 💭 Le lettrage du nouveau logiciel peut rester simple (pointage des règlements sur les factures pour savoir ce qui est payé et relancer), EBP restant la référence comptable.
- 💭 Légal : une facture émise ne doit plus être modifiée → le « déblocage » doit produire un avoir + nouvelle facture, jamais modifier la facture émise. Numérotation continue sans trou. Factur-X. Mentions obligatoires (pénalités, 40 €, TVA sur encaissements).

## 15. Facturation fournisseur, règlements, compta

- ✅ Pas de compensation client/fournisseur.
- ✅ **Facturation fournisseur utilisée** : elle sert à voir **les factures qui vont arriver** de nos sous-traitants (attendues d'après les prix d'achat des dossiers affrétés).
- ✅ Pas de pointage aujourd'hui (Ludovic ne sait pas). **Souhait** : dans le tableau des factures attendues, quand la facture du sous-traitant arrive, on **glisse le document (PDF) dans la ligne** et on choisit son état : **pointée, bon montant, payée, litige**…
- 💭 Proposition :
  - états : attendue → reçue → **écart** (si montant ≠ prix d'achat, signalé automatiquement) → validée (bon pour paiement) → payée ; litige possible à tout moment ; ✅ **chaque état a sa couleur** dans le tableau ;
  - **une facture sous-traitant peut couvrir plusieurs dossiers** (relevé mensuel) : on doit pouvoir rattacher un seul PDF à plusieurs lignes attendues ;
  - plus tard : avec la réception obligatoire des factures électroniques via la plateforme agréée, les factures fournisseurs pourraient arriver toutes seules dans ce tableau.
- ✅ Les factures arrivent dans EBP par **import d'un fichier exporté de Winfret**. Le nouveau logiciel devra produire **le même format**.
- ❓ Récupérer un **exemple de fichier d'export** (et savoir où, dans Winfret, la comptable le génère).


### Flux de facturation (Ludovic, 14/12/2026)
- Le dernier groupage est la livraison. Quand le dossier sort des plannings, il passe « à facturer ».
- Les secrétaires scannent toutes les CMR ; le logiciel doit les lire (code-barres ou numéro 106… en haut) et les ranger
  dans le bon dossier. Avec CMR → LIVRÉ ; sans CMR → reste OTCLIENT, et reste dans les plannings. Les dossiers sont en
  106xxxxxx, un jour en 107.
- Envoi par mail de la facture + CMR, ou de la facture seule. Certains clients veulent les CMR à une autre adresse :
  adresses réglées sur chaque tiers (contact, facturation).
- Une fois envoyée, la facture va dans le suivi des factures : colonnes relance 1, 2, 3, huissier… ; ordre des étapes
  inconnu pour l'instant, donc réglable dans l'admin.
- Alerte chaque matin, heure réglable, pour les comptes Compta, Secrétariat et Direction (types réglables dans l'admin).

### Réponses de Ludovic à l'audit n°6 (16/12/2026)
- **Délais** : « la loi impose 30 jours, c'est 30 jours facture ». Tout le monde à 30 jours date de facture, sans fin de mois,
  y compris les fiches de Winfret ; aucun accord à 40 ou 60 jours aujourd'hui, mais on doit pouvoir en mettre un sur une
  fiche. Sous-traitants : 30 jours pour tous. Au-delà de l'échéance : relances 1, 2, 3 avec leurs délais.
  Dans Winfret, « fin de mois le 10 » voulait dire que le client paie le 10 du mois suivant (≈ 40 jours) : plus utilisé.
- **Suivi des factures** : voir d'un coup d'œil, par couleur, les factures en retard de N jours.
- **Mode de règlement** imprimé sur la facture (virement + IBAN, LCR, chèque…), changeable par la Compta. Fiche tiers :
  un onglet « Compta » avec les infos comptables (comptes, mode, délai, RIB) pour les exports EBP puis Pennylane.
- **Client bloqué** : se facture normalement (livré → attente CMR → à facturer). Le blocage ne vaut que pour une **nouvelle**
  commande ; les anciennes restent comme elles sont. Un chauffeur, correspondant ou sous-traitant bloqué n'est pas refusé
  dans un groupage. Débloquer : Compta ou Secrétariat. Fusion avec une fiche bloquée : la fiche gardée est bloquée,
  avec un avertissement.
- **Claude** ne passe jamais un dossier en « livré » : c'est manuel (possible même sans CMR).

## 16. Ce qu'il regarde (pilotage)

- ✅ **Métrages, lots, CA.** (Cf. repères de rentabilité en CA par jour ouvré.)
- ✅ Irritants Winfret : sauvegardes intempestives, rédaction des commandes… « on épurera après ».

## 17. Reprise et bascule

**Principe (Ludovic, 14/12/2026).** Les imports Winfret ne doivent pas modifier le système de base : la reprise se plie
au système, jamais l'inverse. La priorité est de faire comme Winfret ; les améliorations viendront seulement quand Ludovic
dira qu'on y est arrivé.

- ✅ Contrat Winfret annuel (a priori). Date de bascule : plus tard.
- 💭 Numérotation à poursuivre après les derniers n° Winfret (106…, 115…, factures).
- 💭 Lot 0 : analyser la base Winfret en lecture seule ; ne jamais saisir de vrais dossiers dans les deux logiciels à la fois ; période de test avec import de Winfret.
- ✅ **Dossiers annulés** (statuts Winfret Z1-ANNULE et ANNULE) : **gardés tels quels** à la reprise, avec leur statut — ils
  servent de trace, d'autant que certains ont été facturés (réponse de Ludovic, 10/12/2026).
- ✅ **Montants négatifs** du chiffre d'affaires Winfret (414 lignes) : **gardés tels quels** (réponse de Ludovic, 10/12/2026).
- ✅ **Dossiers « Z99-IMPORTE »** (≈ 11 364, poste IMPORT) : ce sont les dossiers importés de l'ancien logiciel vers
  Winfret, comme notre propre reprise. **Repris tels quels**, sans traitement ni nom particulier (réponse de Ludovic, 10/12/2026).

### Décisions du 10/12/2026 (retours sur l'audit de nuit)
- ✅ **Date de facture** : jamais dans le futur, à cause de la facturation électronique (ce n'est pas un réglage).
- ✅ **Avoir** : vient en déduction de sa facture d'origine ; facture déjà payée → « Avoir à rembourser ».
- ✅ **Litige fournisseur** : en sortant du litige, la facture retrouve son état d'avant (validée, payée).
- ✅ **Code postal français à 4 chiffres** : on ajoute un 0 devant (1000 → 01000), partout et aussi sur les données existantes.

---

## 18. Questions ouvertes (restantes)

Toutes les questions de fonctionnement ont reçu une réponse. Il reste des **éléments à récupérer** :
1. **PDF restants** : facture de quinzaine, lettre de relance (récap palettes : pas d'exemple, à concevoir) (✅ reçus : CMR, manifeste, étiquette, confirmation d'affrètement). ✅ prix d'achat affiché sur la confirmation d'affrètement.
2. **Exemple du fichier d'export vers EBP** (et le menu Winfret d'où la comptable le sort).
3. **Nom de la plateforme agréée** de facture électronique.
4. **Lettrage dans Winfret** : vérifier avec la comptable s'il sert vraiment.
5. **Où est la base Winfret** (adresses publiques vues dans les modèles) et accès sécurisé ? À voir avec le prestataire informatique / Abacom.

## 19. Prochaines étapes

1. Ludovic répond aux questions ouvertes.
2. Mise à jour de ce document jusqu'à ce qu'il ne reste plus de ❓.
3. Rédaction du document de référence (cahier des charges) + prompt pour Claude Code.

- ✅ (Ludovic, 11/12/2026) Reprise Winfret : le sens « DEPART » est rangé selon le département de livraison (Nord, Pas-de-Calais, Somme, Aisne, Oise, Belgique → Lille livraison ; le reste → Bordeaux livraison). Services : STANDARD, RÉGIONAL, STOCK IN, STOCK OUT, AFFRÈTEMENT, PRESTA ; sens : Lille livraison, Bordeaux livraison, rien d'autre.
- ✅ (Ludovic, 11/12/2026) Écrans de tous les jours : Dossiers, Plannings, Tiers et À facturer. Seuls ceux-là (avec l'accueil) restent en onglets ; les autres s'ouvrent par les menus (liste réglable).
- ✅ (Ludovic, 14/12/2026) Un seul administrateur (Ludovic), qui voit tout. Les onglets affichés se règlent par **type de compte** dans les droits ; chaque utilisateur reçoit un type de compte à sa création.
- ✅ (Ludovic, 14/12/2026) Le statut LIVRÉ ne sort pas un dossier des plannings : seuls les groupages et l'**archivage** l'en sortent. Archiver ne change rien d'autre (sert surtout aux commandes importées de Winfret). On archive depuis la liste des Dossiers, on désarchive depuis les paramètres administrateur.
- ✅ (Ludovic, 14/12/2026) Groupage : des dates sans heure (départ aujourd'hui, arrivée demain par défaut), pas d'expéditeur ni de destinataire ; le sens reste (tri de la liste) et se met selon le planning.
- ✅ (Ludovic, 14/12/2026) Chaque tiers peut avoir une description des marchandises par défaut, reprise sur chaque nouvelle ligne quand il est l'expéditeur. Le métrage se calcule par l'emballage, ou se tape quand l'emballage n'en a pas.
