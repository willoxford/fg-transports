# Audit de nuit n°3 — 13 décembre 2026 (version 1.27.0)

Troisième relecture complète. Elle couvre tout ce qui a changé depuis la version 1.13 (versions 1.14 à 1.26), en trois parties :
1. la base et les règles métier, contrôlées sur une copie de la reprise réelle (92 072 dossiers, 19 585 tiers) ;
2. l'installation, les mises à jour et les sauvegardes, avec une question précise : comment les tiers repris ont-ils pu « disparaître » (24 tiers à l'écran) ;
3. les écrans modifiés.

Chaque défaut retenu a été vérifié dans le code. Il a été corrigé puis couvert par un test automatique quand c'est possible : 11 cas de test ont été ajoutés. La migration 0032 a été rejouée sur la copie de la reprise réelle : elle prend 4 secondes.

Bilan : **40 constats**.
- 32 sont corrigés.
- 6 ne sont pas corrigés, pour une raison donnée dans le tableau.
- 2 sont des questions pour Ludovic.

Aucun ne touche la base Winfret, qui reste lue en lecture seule.

Légende : ✅ corrigé · ⏸ non corrigé (raison donnée) · ❓ question métier pour Ludovic

---

## 1. Base et règles métier

| # | Défaut | Conséquence possible | État |
|---|---|---|---|
| B1 | Les versions 1.22 et 1.24 (rangement des services et des DEPART) ont recréé des étapes de planning sur des milliers de vieux dossiers déjà livrés et facturés | sur une base reprise avant ces versions : jusqu'à 22 000 lignes « en retard » datées de 2021 dans les plannings | ✅ ces étapes sont retirées ; un dossier livré ou facturé ne reçoit plus jamais d'étapes nouvelles |
| B2 | Doublons de tiers : « même nom, même ville » était jugé « très probable » et coché d'office, même avec des codes postaux différents | sur la reprise réelle, 94 groupes concernés, dont 7 dans des départements différents : deux dépôts fusionnés en un, une seule adresse de livraison | ✅ département différent = pas un doublon ; code postal différent = « à vérifier » ; seuls les « très probables » sont cochés d'office |
| B3 | Instructions : toute ligne commençant par « LIVRAISON LE » était prise pour la case « Livraison le » | « LIVRAISON LE MATIN AVANT 10H » tapé à la main remplacé sans prévenir par une date | ✅ seule une vraie date (jj/mm/aaaa) est reconnue ; les lignes vides sont gardées ; un modèle fait seulement d'une date ne reconnaît plus rien |
| B4 | Chaque reprise recréait le sens « DEPART », actif | DEPART réapparaît dans les listes alors qu'il ne doit plus servir | ✅ recréé inactif ; désactivé s'il ne sert plus |
| B5 | Codes DEPART, LILLE_LIV, BORD_LIV écrits en dur dans la base | renommer un sens casse le rangement sans prévenir | ✅ trois réglages dans Paramètres divers (le statut « FACTURE », plus ancien, reste à traiter : ⏸ aucun écran ne permet de le renommer aujourd'hui) |
| B6 | Après un avoir, un dossier jamais livré passait « LIVRÉ » | il disparaît de « À facturer » et ne peut plus être refacturé simplement | ✅ il garde son statut ; seuls les dossiers vraiment livrés repassent « LIVRÉ » (voir question Q2) |
| B7 | Le tri des services et sens repris (version 1.22) visait tout code dont le libellé égale le code, même créé à la main | un service créé à la main pouvait être désactivé | ⏸ ce tri a tourné une seule fois et ne se rejoue jamais ; rien à corriger après coup |
| B8 | DEPART sans code postal de livraison rangé d'office en Bordeaux livraison | rangement faux, sans alerte | ✅ il reste à ranger à la main |
| B9 | Totaux d'une hausse gasoil faux après un avoir | nombre de dossiers et montant de la hausse faux à l'écran | ✅ les totaux sont recalculés |
| B10 | Dossiers au statut « À FACTURER » sans date de livraison : laissés sur un statut désactivé par la version 1.21 | statut qui n'existe plus dans les listes | ⏸ ❓ voir question Q1 |
| B11 | Un client retiré d'une hausse perdait sa coche « soumis à la hausse », même s'il était dans une autre hausse | la hausse suivante l'oublie | ✅ la coche reste s'il est dans une autre hausse non annulée |
| B12 | Dossier facturé modifié par la Compta : colis, métrage et poids taxable n'étaient pas recalculés en base, mais l'étaient à l'écran | chiffres à l'écran différents de ceux enregistrés | ✅ même règle partout : sur un dossier facturé, ces chiffres restent ceux de la facture. Pour les changer, « Débloquer » d'abord |
| B13 | Activité des doublons : un dossier comptait deux fois si le tiers était à la fois donneur d'ordre et expéditeur | mauvais choix de la fiche à garder | ✅ chaque dossier compte une fois |
| B14 | Publication d'une version sur le serveur : un poste peut se connecter pendant la publication | mise à jour du serveur perturbée | ⏸ le serveur n'est pas encore utilisé ; à reprendre au passage serveur |

## 2. Installation, mises à jour, sauvegardes — et les « 24 tiers »

**Ce que dit la relecture.** Aucun chemin automatique du logiciel ne peut remplacer une base qui contient la reprise par la base d'exemple. Une base d'exemple neuve compte 23 tiers. « 24 » veut donc dire soit une base d'exemple avec un tiers ajouté à la main, soit des tiers repris cachés (inactifs ou fusionnés). La cause la plus probable est une **deuxième installation**. Chaque installation ou mise à jour refaisait le raccourci « FG Transports » du bureau sans rien dire. Le raccourci a donc pu passer d'une installation à l'autre. Les corrections S1 et S2 rendent ce cas visible et protègent la sauvegarde qui contient la reprise.

| # | Défaut | Conséquence possible | État |
|---|---|---|---|
| S1 | Le raccourci du bureau passait en silence d'une installation à une autre | on ouvre une base d'exemple en croyant ouvrir la vraie : données « disparues » | ✅ une mise à jour ne change plus le raccourci s'il pointe ailleurs ; « Installer » prévient si une autre installation existe ; le dossier d'installation s'affiche en bas de la fenêtre |
| S1b | Rien n'indiquait les tiers cachés | on croit des tiers perdus alors qu'ils sont inactifs ou fusionnés | ✅ sous la liste des tiers : nombre d'inactifs, de fusionnés et de dossiers de la base |
| S2 | Les mises à jour suppriment les vieilles sauvegardes « avant mise à jour » (5 gardées) | la dernière sauvegarde qui contient la reprise peut être supprimée | ✅ la plus grosse n'est jamais supprimée |
| S3 | Une restauration interrompue pouvait laisser les vraies données sous un autre nom, et la restauration suivante les effaçait | perte de données après deux incidents de suite | ✅ échange des bases en une seule étape ; une base laissée de côté est remise sous son nom, jamais effacée |
| S4 | Pendant une restauration, le logiciel ou la sauvegarde programmée pouvait se reconnecter | restauration en échec, lancement bloqué | ✅ plus aucune connexion possible pendant l'échange |
| S5 | La mise à jour ne fermait pas un logiciel rouvert entre-temps, et pouvait attendre sans fin | fenêtre « Ne fermez pas » bloquée | ✅ le logiciel rouvert est fermé (après accord) ; une attente de plus de 2 minutes annule la mise à jour, qui revient en arrière |
| S6 | Étapes de planning sur les vieux dossiers | voir B1 | ✅ voir B1 |
| S7 | Les données d'exemple (comptes d'essai, tiers fictifs) restent dans la base après la reprise | comptes « essai2026 » ouverts, totaux mélangés | ⏸ ❓ voir question Q3 |
| S8 | Tri trop large des services et sens repris | voir B7 | ⏸ voir B7 |
| S9 | Une base d'installation interrompue était mise de côté sans trace dans le journal | incident invisible | ✅ noté dans le journal des outils |
| S10 | Restaurer et Réinitialiser pouvaient tourner pendant une mise à jour | base incohérente | ✅ une seule opération à la fois |

## 3. Écrans

| # | Défaut | Conséquence possible | État |
|---|---|---|---|
| E1 | Nouveau dossier : passer dans les instructions avant de saisir la date décochait « Livraison le » | la ligne « LIVRAISON LE … » manquait sur la CMR et la confirmation | ✅ la case reste cochée tant que la date n'est pas saisie |
| E2 | Maj+Tab depuis un écran pouvait changer d'onglet principal | on se retrouve dans un autre écran sans le vouloir | ✅ les onglets ne forment plus qu'un seul arrêt de tabulation |
| E3 | Une fenêtre ouverte sur un deuxième écran sautait sur l'écran principal | gêne au quotidien sur deux écrans | ✅ chaque fenêtre reste sur son écran et y tient entièrement |
| E4 | Mise à jour publiée : le logiciel pouvait se relancer alors qu'une fiche non enregistrée le retenait ouvert | deux logiciels ouverts, mise à jour en échec | ✅ la relance attend la fermeture réelle, avec un message clair |
| E5 | En consultation seule (un collègue a la main), on pouvait changer le statut, joindre un fichier ou débloquer | le collègue perd sa saisie | ✅ ces commandes sont grisées |
| E6 | Dossier facturé : le métrage et le poids taxable étaient recalculés à l'écran | enregistrement refusé pour un simple changement de référence | ✅ plus de recalcul sur un dossier facturé ; boutons de lignes grisés quand les lignes sont bloquées |
| E7 | La liste des tiers proposés pouvait se rouvrir après avoir quitté la case | un clic de trop choisit un mauvais tiers | ✅ elle ne s'ouvre que si l'on est encore dans la case |
| E8 | Doublons : groupes « probables » cochés d'office, « Tout cocher » cochait aussi les « à vérifier » | fusion d'entreprises différentes en un clic | ✅ voir B2 |
| E9 | Rouvrir un groupage juste après l'avoir fermé ne faisait rien | clic sans effet | ✅ corrigé (le cas très rare d'une fermeture et réouverture à la même seconde reste ⏸) |
| E10 | Plannings : un glisser pouvait démarrer tout seul en repassant sur un titre | ordre des plannings changé sans le vouloir | ✅ corrigé |
| E11 | Reprise : la zone de requête SQL était limitée à 150 points de haut | requête difficile à lire | ✅ elle prend toute la place |
| E12 | Le contour de focus reste visible après un clic de souris | contour inutile après un clic | ⏸ purement visuel, sans risque |
| E13 | Nombres alignés à droite, mais à gauche pendant la saisie | le chiffre saute en entrant dans la case | ✅ alignés à droite aussi en saisie |
| E14 | À facturer : avec un texte agrandi (Ctrl +), une partie de la barre peut sortir de l'écran | bouton caché sur petit écran | ⏸ ne se produit pas à la taille normale |
| E15 | Vérification de mise à jour sur le serveur au démarrage : peut figer l'écran si le partage réseau est lent | attente au démarrage | ⏸ ne concerne que le passage serveur |

---

## Questions pour Ludovic

**Q1 — Anciens dossiers « À FACTURER » sans date de livraison.** Ces dossiers viennent de Winfret. Ils sont « à facturer » mais n'ont pas de date de livraison. Faut-il les passer « LIVRÉ » (ils apparaîtront alors dans « À facturer »), ou les laisser tels quels pour que vous les regardiez un par un ?

**Q2 — Avoir sur un dossier jamais livré.** Après un avoir, un dossier qui n'avait jamais été marqué livré garde désormais son statut d'avant. Il ne repasse plus « LIVRÉ » tout seul. Est-ce bien ce que vous voulez ?

**Q3 — Données d'exemple dans la base réelle.** Quand vous referez la reprise pour de bon, faut-il retirer d'abord les données d'exemple (comptes d'essai, tiers et dossiers fictifs) ?

Les questions de la relecture qui restent ouvertes :
- Les ~11 300 anciens DEPART déjà facturés (2021) ont été rangés en Lille ou Bordeaux livraison. Fallait-il les laisser en DEPART pour les statistiques ?
- Pays-Bas, Luxembourg, Allemagne : Bordeaux livraison (comme aujourd'hui) ou Lille livraison comme la Belgique ?
- Même nom, même ville, codes postaux différents (deux dépôts d'une enseigne) : deux fiches à garder, ou une seule ?
- Lors d'une fusion, quelle fiche garder : la plus complète (SIREN, adresse), ou celle dont le code est le plus utilisé ?
- Une hausse gasoil créée après la facture d'origine doit-elle s'ajouter lors d'une refacturation après avoir ?
