FG TRANSPORTS — NOTICE DE TEST (lots 1 à 10, version 1.10.0)
==================================================

Tout se passe sur votre PC. Rien n'est installé sur le serveur de l'entreprise.
Aucune commande à taper : uniquement des double-clics. Comptez environ 1 heure.


1. INSTALLER (5 minutes, une seule fois)
----------------------------------------
1. Clic droit sur le fichier FG-Transports-Test-x.y.z.zip téléchargé > « Extraire tout ».
2. Dans le dossier extrait, double-cliquez sur « Installer Escale TMS ».
   Si Windows affiche « Windows a protégé votre ordinateur » :
   cliquez sur « Informations complémentaires », puis « Exécuter quand même ».
3. Gardez le dossier proposé (C:\FG-Transports-Test) et cliquez sur « Installer ».
4. À la fin : raccourci « Escale TMS » sur le bureau.

Le dossier C:\FG-Transports-Test contient les fichiers à double-cliquer :
   Lancer Escale TMS              ouvre le logiciel
   Mettre à jour                     installe la dernière version publiée, sans perdre vos données
   Revenir à la version précédente   annule la dernière mise à jour
   Sauvegarder                       copie de sécurité de vos données de test
   Restaurer une sauvegarde          remet les données d'une sauvegarde
   Réinitialiser les données de test efface tout et remet les données d'exemple
   Désinstaller                      retire tout proprement

Comptes d'essai (mot de passe pour tous : essai2026)
   LUDOVIC   administrateur
   COLINE    compta
   FREDDY    secrétariat
   JORDAN    exploitation (Mazères)
   FLORIAN   exploitation (Lesquin)


2. LES TIERS (connectez-vous en JORDAN)
---------------------------------------
- Tapez « beade » dans Rechercher : la liste se filtre pendant la frappe. Ctrl+K y revient de n'importe où.
- Double-clic (ou F2, ou Entrée) sur un tiers : sa fiche s'ouvre. On peut en ouvrir plusieurs à la fois.
- Créez un tiers (bouton Ajouter ou touche Inser) :
    « SARL TRANSPORTS DURAND », 33000, Bordeaux  →  code proposé DURAN33BOR
    « M. MARTIN », 47000, Agen                   →  code proposé MARTI47AGE
    le même tiers une 2e fois                    →  DURAN33BOR1
    « DUPONT », 7000, Mons, pays Belgique        →  DUPON70MON
  Entrée passe au champ suivant, Ctrl+S enregistre, Échap ferme.
- Créez « BEADE TRANSPORTS » à 47450 Colayrac-Saint-Cirq : un bandeau jaune signale le doublon.
- Clic droit sur un titre de colonne : masquer, regrouper, « Enregistrer le modèle » (gardé pour vous).
- Bouton « Export Excel ».


3. LES DROITS
-------------
- En JORDAN : pas d'onglet RIB dans la fiche, pas de bouton Fusionner, pas d'onglet Paramètres.
- En COLINE : l'onglet RIB est là (essayez un IBAN faux : un conseil s'affiche, sans bloquer).
- En LUDOVIC : Paramètres > Droits par type de compte : tout se règle là.


4. FUSION DE DEUX TIERS (LUDOVIC)
---------------------------------
Sélectionnez BEADE47COL et BEADE47COL1 (Ctrl+clic), bouton « Fusionner deux tiers… ».


5. DEUX PERSONNES EN MÊME TEMPS
-------------------------------
Double-cliquez deux fois sur « Escale TMS » et connectez-vous avec deux comptes.
- Modifiez un tiers d'un côté : l'autre fenêtre se met à jour toute seule.
- Ouvrez la même fiche des deux côtés : un bandeau dit qu'elle est « aussi ouverte par… ».
- Modifiez-la des deux côtés et enregistrez : le second est prévenu, rien n'est écrasé.


6. PARAMÈTRES ET JOURNAL (LUDOVIC)
----------------------------------
- Emballages : corrigez le métrage de chaque emballage (80x120 = 0,40 ml).
- Utilisateurs : créez-en un, puis « Changer le mot de passe… » pour lui en donner un.
- Société : vérifiez les mentions (SIRET 347 574 857 00046).
- Sauvegardes : horaires, puis « Sauvegarder maintenant ».
- Onglet Journal : tout ce qui a été fait, par qui, quand.
- Ctrl + et Ctrl − : taille du texte.


7. LES FICHIERS À DOUBLE-CLIQUER
--------------------------------
- « Sauvegarder », puis créez un tiers, puis « Restaurer une sauvegarde » : le tiers a disparu.
- « Réinitialiser les données de test » : retour aux données d'exemple.
- « Mettre à jour » : dit qu'il n'y a rien de nouveau (vous avez la dernière version).


8. NOUVEAU EN 1.1.0
-------------------
- Menus en haut (Fichier, Tiers, Paramètres…) et barre d'outils avec icônes.
- Fichier > Tout enregistrer (Ctrl+Maj+S) : enregistre toutes les fiches ouvertes d'un coup.
- Page d'accueil avec des tuiles.
- En LUDOVIC : Paramètres > Utilisateurs, sélectionnez un utilisateur,
  « Changer le mot de passe… » (bouton Générer, case « devra le changer ») et « Débloquer ».
- Fichier > Se déconnecter.


9. LOT 2 : LES DOSSIERS (version 1.2.0)
---------------------------------------
Pour avoir des dossiers d'exemple : « Réinitialiser les données de test ».
- Onglet Dossiers : filtres en haut (période, utilisateur, agence, tiers, CP/ville, pays), totaux en bas.
- Filtre « Tiers » : tapez un code (ou le début + Entrée) : tous les dossiers où il apparaît, quel que soit son rôle
  (donneur d'ordre, expéditeur, destinataire, enlèvement / livraison par, chauffeur ou correspondant d'un groupage,
  traction). Période « Tout », « Cette année », « Année dernière »… Depuis une fiche tiers : bouton « Voir ses dossiers ».
- Alt+A (de n'importe où) : nouveau dossier. Tapez au clavier, Entrée passe au champ suivant :
    sens, service, donneur d'ordre (code incomplet + Entrée = petite liste), expéditeur, destinataire
    (« * » puis Entrée = adresse ponctuelle), quantité + emballage (le ml se calcule), poids,
    dates et références, enlèvement par / livraison par, instructions, km.
- Champs date (partout dans le logiciel) : le jour de la semaine s'affiche à côté de la date. Saisie rapide : « 10 » = le 10
  du mois, « 1012 » = le 10/12, « a » = aujourd'hui, « d » = demain, « +3 » = dans 3 jours ; flèches haut / bas = un jour
  de plus / de moins. L'icône calendrier ouvre un grand calendrier avec « Aujourd'hui » et « Effacer ».
- Choisissez un donneur d'ordre qui a des lignes de préfacturation par défaut (ATLAN33MER) :
  elles apparaissent dans l'onglet Préfacturation. Tapez un prix : la marge se calcule.
- Glissez un PDF n'importe où sur le dossier (onglet Commande, Préfacturation…) : une petite fenêtre demande ce que c'est
  (Commande du client, CMR signée, Bon de livraison…). « Commande du client » met le dossier en OTCLIENT, « CMR signée » en
  LIVRÉ. Pour regarder les pièces jointes, ouvrez l'onglet « Pièces jointes ». Les types se règlent dans Paramètres > Documents.
  Puis un autre avec le type « CMR signée » : LIVRÉ puis À FACTURER.
- Dans la liste, clic droit > Changer le statut > À CHARGER (plusieurs dossiers à la fois : Ctrl+clic).
- Ctrl+K : tapez un n° de dossier, une référence ou une ville.
- « Enregistrer et nouveau » (Ctrl+Maj+N) : enchaîner les lots d'un même client. Le dossier enregistré se ferme. S'il manque
  une information essentielle (donneur d'ordre, expéditeur, destinataire, date d'enlèvement, marchandise, prix de vente),
  le logiciel la liste : « Oui » enregistre quand même, « Non » revient compléter.
- Paramètres > Exploitation : sens, services, statuts (couleurs), trajets mémorisés.


10. LOT 3 : PLANNINGS ET GROUPAGES (version 1.3.0)
-------------------------------------------------
Pour avoir des exemples : « Réinitialiser les données de test ».
- Onglet Plannings : cochez « Distribution Bordeaux » et « Traction vers Lille » : ils s'affichent côte à côte.
- Sélectionnez plusieurs lignes (Ctrl+clic), clic droit > Affecter un chauffeur (CHRIS33CAZ) : c'est le pré-planning.
- Clic droit > Créer un groupage : la fiche du groupage s'ouvre avec le chauffeur repris.
- Dans la fiche groupage : choisissez la semi, glissez les lignes pour changer l'ordre, enregistrez.
  Ouvrez un dossier du groupage : « Enlèvement par » est rempli.
- Groupez la traction d'un dossier : sa livraison apparaît dans « Distribution Lille ».
- Clic droit > Changer le statut > À CHARGER : seule la ligne choisie change (pas la livraison du même dossier).
- Dans un dossier, cochez « Enlevé sur la route » : la ramasse disparaît du planning.
- Onglet Groupages : tous les groupages. Onglet Arrivages : choisissez Lesquin, la traction de ce matin et sa semi.


11. LOT 4 : LES DOCUMENTS (version 1.4.0)
-----------------------------------------
- Ouvrez un dossier > « Imprimer… » (Ctrl+P) : cochez « Visualiser » sur la CMR et les étiquettes > Valider.
  Comparez avec vos documents Winfret.
- Dans un dossier, mettez un sous-traitant (ROUTE24PER) en « Livraison par » et un prix d'achat dans la préfacturation,
  enregistrez, puis Imprimer… > Confirmation d'affrètement > « Mail » : un brouillon Outlook s'ouvre avec le PDF.
- Dans un groupage > « Impressions… » : manifeste, CMR et étiquettes de tous les lots. Choisissez l'imprimante et le
  nombre d'exemplaires : c'est gardé pour la prochaine fois. « Historique des impressions » montre qui a imprimé quoi.
- En LUDOVIC : Paramètres > Société > « Logo… » pour mettre le logo Mazzariol sur les confirmations.
  Paramètres divers : taille des étiquettes, textes des conditions générales et du mail.


12. LOT 5 : PALETTES EUROPE ET HAUSSE GASOIL (version 1.5.0)
------------------------------------------------------------
Palettes (connectez-vous en COLINE, secrétariat / compta, ou en LUDOVIC) :
- Ouvrez un dossier avec « Palettes consignées » coché, onglet Pièces jointes : type « CMR signée », joignez un fichier.
  La grille palettes s'ouvre : tapez chargées / rendues / livrées / reçues, Enregistrer.
- Onglet « Palettes Europe » : le solde de chaque client (positif = nous lui devons des palettes), l'historique,
  « Régularisation… » pour des palettes rendues plus tard, l'onglet « Palettes non apurées ».
- « Récapitulatif… » : choisissez le client et la période > Visualiser, Imprimer ou Mail.
Hausse gasoil (en LUDOVIC) :
- Onglet « Hausse gasoil » : cochez les clients, la période (le mois dernier par défaut), tapez le % (ex. 3,5),
  « 4. Aperçu » puis « 5. Valider ». Ouvrez un dossier de la période : la ligne 999 HAUSSE GASOIL est ajoutée (en italique).
- Changez le prix du 301 dans ce dossier et enregistrez : la ligne 999 se recalcule.
- Relancez la même hausse : c'est refusé (pas de doublon). « Modifier le %… » puis « Annuler la hausse » dans la liste.


13. LOT 6 : FACTURATION CLIENT (version 1.6.0)
----------------------------------------------
Connectez-vous en COLINE (compta). Deux factures d'exemple existent déjà : une en retard, une réglée.
- Onglet « À facturer » : les dossiers livrés, regroupés par client ; ceux en anomalie sont en rouge, en haut
  (référence manquante, prix à 0…) : double-clic pour les corriger.
- « Quinzaine : tout sélectionner », puis « Aperçu » : la facture s'ouvre en PDF, marquée APERÇU.
- « Générer les factures » : une facture par client. Le logiciel propose ensuite de préparer les mails dans Outlook
  (facture + CMR signées si la case est cochée). Sans Outlook sur le PC, un message le dit, rien n'est perdu.
- Onglet « Suivi des factures » : l'état en couleur (À échoir, Échue, Relance 1…, Réglée). Double-clic : le PDF tel
  qu'il a été émis. « Faire un avoir… » : choisissez les dossiers et le motif ; ils reviennent dans « À facturer ».
- « Relances… » : les relances du jour (la facture d'exemple en retard doit y être). Visualisez la lettre, préparez le mail.
- « Export comptable EBP… » : enregistre un fichier à donner à la comptable pour l'essayer dans EBP.
- Onglet « Règlements clients » > « Saisir un règlement… » : choisissez le client, tapez le montant, il se répartit
  tout seul sur les factures les plus anciennes (modifiable).
- Essayez d'ouvrir un dossier facturé : il est verrouillé. Essayez de dater une facture avant la précédente : c'est refusé.
- Avant de facturer pour de vrai : Paramètres > Numérotations, mettez le prochain numéro de facture à la suite de Winfret ;
  Paramètres > Société : l'IBAN et le BIC à imprimer sur les factures.


14. LOT 7 : FACTURATION FOURNISSEUR (version 1.7.0)
---------------------------------------------------
Pour avoir les nouveaux exemples (factures clients et sous-traitants) : double-cliquez d'abord sur
« Réinitialiser les données de test ». Connectez-vous ensuite en COLINE (compta), onglet « Facturation fournisseur ».
- Les lignes sont regroupées par sous-traitant : un dossier avec un prix d'achat = une facture « Attendue ».
  Une facture d'exemple d'ARTOIS TRACTION est déjà en « Écart » (15 € de plus que prévu).
- Glissez un PDF (depuis l'explorateur Windows ou un mail Outlook) sur une ligne attendue : la fenêtre de saisie s'ouvre,
  le montant attendu est proposé, la TVA aussi. Tapez le n° de facture, Enregistrer.
- Pour un relevé de plusieurs lots : sélectionnez plusieurs lignes (Ctrl + clic) puis glissez le PDF sur l'une d'elles.
- Tapez un montant différent : la ligne passe en « Écart ». Pour valider quand même, le logiciel demande pourquoi.
- Boutons : Valider (bon pour paiement), Payée, Litige… (avec le motif), Remettre en « reçue », Voir le PDF.
- « Export comptable EBP (achats)… » : le fichier des factures validées, à essayer dans EBP avec la comptable.
- Paramètres > États des factures sous-traitants : changez une couleur, elle change dans le tableau.


15. LOT 8 : REPRISE DES DONNÉES WINFRET (version 1.8.0)
------------------------------------------------------
Réservé à l'administrateur : Paramètres > Reprise Winfret > « Reprise des données Winfret ».
Winfret est seulement LU, jamais modifié. On peut refaire la reprise autant de fois qu'on veut : ce qui a déjà été
repris est mis à jour, rien n'est doublé, et une facture déjà reprise ne bouge plus.

A. Sans accès à Winfret (à faire tout de suite) :
- Onglet « 2. Reprise et contrôle » > « Essayer avec les données de démonstration ». Quelques secondes plus tard :
  le rapport de contrôle (Winfret / Escale TMS, aucun écart attendu) et la liste des anomalies.
- Vérifiez dans Dossiers les dossiers 10500001 à 10500005 :
  10500002 était en LILLEINTRA → il est en LILLE_LIV + REGIONAL ; 10500003 était en STOCK → PRESTA ;
  10500004 était en FOC → non facturable ; 10500005 avait un destinataire NON_AFFECTE → adresse ponctuelle (M. DUPONT).
  Seul 10500005 (en cours) apparaît dans les plannings : l'historique n'encombre pas vos plannings.
- Les tiers repris ont des codes qui commencent par W. WANCIEN75 (aucun dossier depuis 3 ans) est désactivé.
- Onglet « 3. Doublons de tiers » > « Rechercher les doublons » : WCASTEL33 et WCASTEL_33 sont proposés ensemble
  (même SIREN). Choisissez celui à garder, « Fusionner ». Relancez la démonstration : tout va sur le tiers gardé.
- Paramètres > Reprise Winfret > « Conversions des codes Winfret » : LILLEINTRA, STOCK, PAY/FOC… y sont ; vous pouvez
  en ajouter (un code Winfret inconnu est repris tel quel et signalé dans les anomalies).
- « Réinitialiser les données de test » enlève toutes ces données de démonstration.

B. Avec Winfret (quand vous aurez l'accès) :
- Demandez à votre prestataire (ou à Abacom) : l'adresse du serveur SQL Server de Winfret (base MAZZA_V6) et un compte
  en LECTURE SEULE dédié. Jamais le compte « sa » : le logiciel le refuse, comme tout compte qui peut écrire.
- Onglet « 1. Connexion à Winfret » : tapez-les, « Enregistrer et tester ». Ils restent sur votre PC, chiffrés.
- « Analyser la base Winfret » : enregistrez le fichier Excel et ENVOYEZ-LE MOI. Il me sert à régler la lecture
  de Winfret au plus juste (les noms des colonnes de Winfret ne sont pas publics). Une nouvelle version suivra.
- Ensuite seulement : « Lancer la reprise depuis la base Winfret (SQL) », et comparez le rapport de contrôle avec Winfret.
- Rappel : pendant les essais, ne saisissez jamais de vrais dossiers dans les deux logiciels à la fois.

C. Avec les exports Excel de Winfret (version 1.11.0, sans accès à la base) :
- Dans Winfret, exportez la liste des dossiers (fichier « exporte.xls »). Winfret coupe l'export à 65 536 lignes :
  faites-en un par période (par exemple 2020-2021, 2022-2023, 2024 à aujourd'hui).
- Conseillé d'abord : « Réinitialiser les données de test ». Les dossiers d'exemple d'avant la 1.11.0 et ceux que vous
  avez créés en essai portent des numéros (10600001…) que Winfret a déjà utilisés : un dossier d'Escale TMS n'est
  jamais écrasé, mais le dossier Winfret du même numéro n'est alors pas repris (il est listé dans les anomalies).
  Après la réinitialisation, les dossiers d'exemple sont numérotés à part (90000001…), sans conflit possible.
- Onglet « 2. Reprise et contrôle » > « Reprendre l'historique depuis les exports Excel de Winfret » : choisissez les
  fichiers (tous d'un coup, Ctrl + clic). Le logiciel affiche le nombre de dossiers, la période, le chiffre d'affaires,
  et vérifie que les totaux en bas de chaque fichier tombent juste. Confirmez : la reprise dure quelques minutes.
- Rapport de contrôle : « dossiers lus / repris » et « CA des dossiers HT » par année doivent être sans écart
  (un écart = un dossier d'essai du même numéro, voir les anomalies).
- Ce que les exports ne contiennent pas : l'adresse complète, le téléphone… des tiers (seulement nom, code postal,
  ville), les factures et les règlements. Un tiers qui existe déjà dans Escale TMS n'est pas modifié.
- Les dossiers enlevés depuis plus de 30 jours sont considérés comme déjà facturés dans Winfret : ils ne sont pas
  « à facturer » et sont verrouillés (Paramètres > Reprise Winfret, réglage « …considéré comme déjà facturé »).
  Les dossiers en cours (non livrés, des 30 derniers jours) arrivent dans les plannings.
- À vérifier : Dossiers, filtre Tiers + période « Tout » sur un de vos clients ; Statistiques sur 2020-2026.
- Paramètres > Reprise Winfret > « Conversions des codes Winfret » : les emballages courants (PAL 80X120, PAL CONS
  80X120…) et les statuts (LIVRE, BL EMARGE, A CHARGER…) y sont ; ajoutez les autres puis relancez la reprise :
  elle met à jour sans rien doubler.


D. Aussi en 1.11.0 :
- Dossiers : sélectionnez plusieurs dossiers (Ctrl + clic), « Changer le statut » > « Non facturable (FOC) » : ils
  passent en FOC d'un coup (et quittent « À facturer »). « Facturable (PAY) » fait l'inverse. Un dossier facturé ne bouge pas.
- Fiches dossier, groupage, tiers : « Enregistrer et fermer » (ou Ctrl+S) enregistre puis ferme la fiche.

16. LOT 9 : STATISTIQUES (version 1.9.0)
---------------------------------------
Menu Statistiques (ou la tuile « Statistiques » de l'accueil), un onglet avec trois vues. Choisissez la période
(ou une « période rapide »), l'agence, puis « Calculer ». « Export Excel » exporte le tableau affiché.
Règles appliquées partout :
- le CA est celui de la préfacturation des dossiers, facturés ou non, à la DATE D'ENLÈVEMENT ;
- un dossier non facturable (FOC) compte dans les lots, colis, poids et ml, mais pas dans le CA ni la marge ;
- les achats et les marges ne se voient qu'avec le droit « Voir les achats et les marges » : Administrateur, Compta et
  le nouveau type de compte « Direction ». Les autres voient volumes et CA, sans les colonnes de marge.

A. « CA et marge par client » :
- Une ligne par donneur d'ordre : dossiers (dont FOC), colis, poids, ml, CA, part du CA, achats, marge € et %.
  Triée par CA décroissant ; cliquez sur un titre de colonne pour trier autrement ; tapez un nom dans « Client ».
- Cliquez sur un client : ses dossiers de la période s'affichent à droite (FOC, facturé ou non).
  Double-clic sur un dossier : il s'ouvre.
- Contrôle : prenez un client et un mois que vous connaissez, comparez le CA avec Winfret.
B. « Activité par jour » : une ligne par jour d'enlèvement (lots, colis, poids, mètres linéaires, CA, marge), avec
  les filtres Sens et Service en plus. En haut, les totaux et le CA moyen par jour.
C. « Comparaison année N / N-1 » : choisissez l'année. Pour chaque mois : dossiers et CA des deux années, évolution
  en %, cumul depuis janvier (s'arrête au mois en cours pour comparer des périodes égales), marges si vous les voyez.
D. Droits : connectez-vous avec un compte Exploitation : l'onglet s'ouvre sans aucune colonne d'achats ni de marge.
  Paramètres > Droits par type de compte : « Direction » existe ; donnez ce type au compte de qui doit tout voir.
  Ses autres droits de départ : consulter les tiers, dossiers, plannings, palettes, factures (clients et sous-traitants)
  et exporter vers Excel. Vous pouvez les changer.
E. Avec les données de démonstration de la reprise (lot 8), les statistiques portent aussi sur ces dossiers.


17. LOT 10 : GRILLES TARIFAIRES (version 1.10.0)
-----------------------------------------------
Menu Facturation > « Grilles tarifaires… ». Le prix de la ligne Transport (article 301) est proposé dans le dossier
d'après le DÉPARTEMENT DE LIVRAISON et le NOMBRE DE PALETTES, avec un forfait par tranche (1, 2, 3-4, 5-6…).
La grille du client passe avant la grille générale ; s'il n'y a pas de prix pour ce département ou ce nombre de
palettes dans sa grille, la grille générale prend le relais. Hors grille : pas de prix, vous le tapez.

A. Les grilles d'exemple (après « Réinitialiser les données de test ») :
- « Tarif général » de l'année (Sud-Ouest, Nord, Île-de-France) et « Contrat ATLANTIQUE FRET » (10 % moins cher
  vers 59, 62, 80, 02, 60).
- En haut de la fenêtre, « Essayer » : client ATLAN33MER, département 59, 1 palette → 135,00 € (contrat du client).
  Même chose avec GIROF33BRU → 150,00 € (grille générale). Département 13 → hors grille.
B. Dans un dossier (Alt+A) :
- Donneur d'ordre GIROF33BRU, destinataire PLATE59SEC (Seclin, 59), 2 palettes 80x120. Onglet Préfacturation :
  la ligne 301 se remplit toute seule (255,00 €) avec, dessous, la grille et la tranche utilisées.
- Passez à 3 palettes : le prix suit (390,00 €, tranche 3 à 4). Tapez vous-même 400 : votre prix est gardé et le
  logiciel signale en rouge que la grille donne 390,00 €. Un prix tapé n'est JAMAIS remplacé.
- Remplacez les palettes par 12 colis : « envoi sans palette (colis), prix à saisir ».
- Un dossier déjà enregistré n'est pas modifié à l'ouverture : la différence avec la grille est seulement signalée.
C. Créer ou modifier une grille (Administrateur, Compta et Direction ; droit « Créer et modifier les grilles
   tarifaires ») :
- « Nouvelle grille » : nom, « Pour » (grille générale ou un client), dates de validité, tranches. Tapez les prix
  dans le tableau (une ligne par département, une colonne par tranche ; case vide = pas de prix). « Enregistrer ».
- Changer les tranches : tapez-les (ex. 1; 2; 3-4; 5-6; 7-10), puis « Appliquer les tranches ».
- « Exporter vers Excel », modifiez les prix dans Excel, puis « Importer d'Excel… » : c'est le plus rapide pour
  saisir vos vrais tarifs. Ligne 1 : « Département » puis les tranches ; ensuite une ligne par département.
- « Dupliquer » : pour préparer les tarifs de l'année prochaine (changez les dates) ou un autre client.
- Deux grilles actives pour le même client sur la même période sont refusées (on ne saurait pas laquelle prendre).
D. Paramètres > Emballages, nouvelle colonne « Compte pour (palettes) » : palette ou big bag = 1, colis = 0
   (à régler selon vos usages, par exemple une demi-palette = 0,5). Paramètres > Modules : « Grilles tarifaires »
   peut être désactivé (plus aucun prix proposé).


17 bis. SÉCURITÉ (version 1.11.1)
--------------------------------
- Connectez-vous avec JORDAN (exploitation) : fiche d'un tiers, l'onglet RIB n'apparaît pas. Avec COLINE (compta),
  il apparaît.
- Fiche d'un dossier ou d'un tiers, Documents : essayez de joindre un fichier « .exe » ou « .bat » : refusé avec un
  message clair. Un PDF, une photo, un mail se joignent et s'ouvrent comme avant.
- « Mettre à jour » : la recherche, le téléchargement et l'installation se passent comme avant (la vérification du
  fichier est faite en plus, sans rien vous demander). Si vous avez laissé un fichier de version dans
  Téléchargements et que le PC n'a pas internet, le logiciel vous demande votre accord avant de l'installer.
- Affichage : dans Tiers, les tiers inactifs (gris italique) sont plus lisibles. Appuyez sur Tab dans la barre
  d'outils ou sur l'accueil : le bouton sélectionné est encadré en bleu.


17 ter. AUDIT DE NUIT (version 1.12.0)
-------------------------------------
Rien de nouveau à apprendre. Quelques vérifications simples :
- Facturation : faites un avoir total sur une facture. Dans le suivi des factures, elle passe « Annulée par avoir » et
  n'apparaît plus dans les relances.
- Émettez une facture en tapant une date de l'an prochain : refusé, avec un message clair. Rien n'est émis.
- Avec JORDAN (exploitation), ouvrez un dossier facturé et changez son statut : refusé. Avec COLINE (compta) : possible.
- Factures des sous-traitants : validez une facture, mettez-la en litige, puis « Remettre en reçue » : elle redevient
  « validée ».
- Groupages : retirez une étape d'un groupage : le chauffeur disparaît de « Enlèvement par » du dossier.
- Fiche d'un dossier : tapez quelque chose sans enregistrer, changez le statut, puis fermez : le logiciel vous prévient
  toujours que la fiche n'est pas enregistrée.
- (1.12.1) Créez un tiers avec le code postal 1000 : après enregistrement, il devient 01000.
- « Restaurer » : choisissez un fichier qui n'est pas une sauvegarde (un PDF renommé en .dump) : refusé, et vos
  données sont toujours là.

17 quater. AUDIT DE NUIT N°2 (version 1.13.0)
--------------------------------------------
Rien de nouveau à apprendre. Quelques vérifications simples :
- Lettre de relance : pour un client qui a plus de 20 factures impayées, toutes sont listées (sur deux pages s'il le
  faut), et le total correspond à la liste.
- Étiquettes : pour un destinataire en Corse, le gros numéro est 2A ou 2B. Pour un destinataire belge, c'est « BE ».
- Confirmation d'affrètement : sur un dossier avec un sous-traitant à l'enlèvement et un autre à la livraison, chacun
  ne voit que son prix.
- Paramètres > Droits par type de compte : cochez une case, enregistrez. Seule cette case change.
- Paramètres > Types de compte : décochez « Actif » sur un type. Ses utilisateurs ne peuvent plus se connecter.
  Recochez-le ensuite.
- Coupez le Wi-Fi ou le câble réseau une minute pendant que Escale TMS est ouvert, puis rebranchez : les listes se
  remettent à jour toutes seules.
- Récapitulatif palettes Europe d'un client avec beaucoup de mouvements : le solde final est toujours lisible en bas.

17 quinquies. TRAVAIL À PLUSIEURS (version 1.14.0)
-------------------------------------------------
Pour jouer deux personnes sur votre seul PC : double-cliquez deux fois sur « Lancer Escale TMS ».
Connectez-vous avec JORDAN dans la première fenêtre et FLORIAN dans la seconde (mot de passe : essai2026).
Disposez les deux fenêtres côte à côte.

Verrou des fiches
- JORDAN ouvre le dossier d'exemple de votre choix. FLORIAN ouvre le même dossier : un bandeau dit « Ouvert par
  Jordan Exploitation… » et tout est grisé (lecture seule). Le bouton Enregistrer est désactivé.
- JORDAN ferme son dossier : quelques secondes après, chez FLORIAN, le dossier redevient modifiable tout seul
  (message « vous pouvez maintenant le modifier »).
- Même chose avec un groupage et avec une fiche tiers.
- Le verrou ne tombe jamais avec le temps : laissez le dossier ouvert chez JORDAN une heure, il reste à lui.
  Il tombe seulement quand JORDAN ferme le dossier ou le logiciel (ou si son PC s'arrête).
- Les plannings restent utilisables : FLORIAN peut affecter un chauffeur à un dossier ouvert par JORDAN.

Dossier facturé
- JORDAN ouvre un dossier livré. Dans l'autre fenêtre, connectez-vous avec COLINE (la compta) et facturez ce
  dossier : la facture sort normalement, même si JORDAN a le dossier ouvert.
- JORDAN ferme puis rouvre le dossier : la préfacturation, les marchandises, le poids, les palettes et le client sont
  grisés. Mais il peut encore changer les dates, les adresses, les références, les commentaires… et enregistrer.

Mise à jour obligatoire
- Cette partie ne se voit qu'avec le serveur : le matin, à la connexion, un bandeau « Une mise à jour est disponible »
  avec un bouton « Mettre à jour » ; on ne peut pas se connecter avant. Rien à tester pour l'instant sur votre PC.

17 sexies. CLAUDE BRANCHÉ SUR VOTRE COMPTE (version 1.15.0)
-------------------------------------------------------------
Il faut l'application Claude installée sur votre PC (Claude Desktop, sur claude.ai/download).

Allumer (une seule fois, par l'administrateur)
- Connectez-vous avec ADMIN : Paramètres → Système → Modules → cochez « Claude » et enregistrez.
  Tant que ce n'est pas coché, personne ne peut brancher Claude. Si vous le décochez plus tard, tous les Claude
  branchés sont coupés immédiatement.

Brancher
- Connectez-vous à Escale TMS avec JORDAN. Menu Fichier → « Brancher Claude sur mon compte… », puis Oui.
- Fermez complètement Claude (clic droit sur son icône près de l'horloge → Quitter) et rouvrez-le.
- Dans Claude, demandez par exemple :
  « Quels dossiers sont prévus en enlèvement demain ? »
  « Montre-moi le dossier 12345 »
  « Crée un dossier pour le client XXX : enlèvement demain chez YYY, livraison chez ZZZ, 3 palettes, 1 200 kg »
  « Mets la référence de livraison RDV 8H sur le dossier 12345 »
  La première fois, Claude demande la permission d'utiliser Escale TMS : acceptez.
- Vérifiez dans Escale TMS : le dossier est bien là, et son historique dit « JORDAN (via Claude) ».

Ce que Claude ne peut pas faire
- Demandez-lui de facturer un dossier, ou de lire un RIB : il ne peut pas (la base refuse, même avec le compte ADMIN).
- Ouvrez un dossier dans Escale TMS, puis demandez à Claude de le modifier : il répond que le dossier est ouvert
  par vous, en lecture seule. Fermez-le, redemandez : ça passe.
- Avec FLORIAN (qui n'a pas le droit de créer des dossiers, par exemple), Claude n'a pas plus de droits que lui.

Débrancher
- Menu Fichier → « Débrancher Claude de mon compte… ». Tout de suite, Claude ne peut plus rien lire ni modifier
  (il répond « Rebranchez Claude depuis Escale TMS »).

17 septies. AVOIRS REMBOURSÉS, HAUSSE GASOIL, CONDITIONS DE PAIEMENT (version 1.16.0)
-------------------------------------------------------------------------------------
Rembourser un avoir (avec COLINE, la compta)
- Facturez un dossier, saisissez son règlement (Règlements clients → « Saisir un règlement… »), puis faites un avoir
  total sur cette facture. Dans le suivi des factures, elle apparaît « avoir à rembourser ».
- Règlements clients → « Rembourser un avoir… » : choisissez le client, le montant remboursé, le mode (virement…).
  La facture est proposée automatiquement. Enregistrez.
- Dans la liste des règlements, une ligne « Remboursement » apparaît en négatif à côté de l'encaissement.
  La facture est soldée, et son historique dit « Remboursement au client de … € ».

Hausse gasoil (avec ADMIN ou le chef d'exploitation)
- Appliquez une hausse de 10 % sur le mois à quelques clients.
- Sélectionnez cette hausse dans « Hausses appliquées » → « Ajouter / retirer des clients… ». Cochez un client
  oublié → « Enregistrer les clients ». Ses dossiers non facturés du mois reçoivent la ligne 999.
- « Modifier le %… » → 15 : toutes les lignes 999 des dossiers non facturés passent à 15 %, et le prix suit.
- Décochez un client de la hausse : ses dossiers non facturés perdent la ligne. Les dossiers facturés ne bougent jamais.
- Appliquer une hausse ne décoche plus les autres clients de la liste habituelle.

Conditions de paiement
- Aperçu d'une facture d'un client payé à 30 jours : le bas de la facture dit « Paiement au plus tard le … »,
  la même date que l'échéance. Pour un client payé à réception : « Paiement à réception de facture ».
- Le texte se règle dans Paramètres → Paramètres divers → « facture.conditions » ; {echeance} y est remplacé tout seul.

17 octies. SÉCURITÉ DES CONNEXIONS (version 1.17.0)
---------------------------------------------------
- Changer son mot de passe (Fichier → « Changer mon mot de passe… ») ferme ses autres connexions ouvertes ailleurs,
  et débranche son Claude (à rebrancher). Essayez : ouvrez le logiciel deux fois avec JORDAN, changez le mot de passe
  dans l'une : l'autre se ferme dans la minute.
- Un PC resté plus de 2 heures en veille (ou éteint sans se déconnecter) doit se reconnecter. Et au bout de 16 heures,
  il faut se reconnecter de toute façon. Les deux durées se règlent dans Paramètres → Paramètres divers
  (« securite.inactivite_minutes », « securite.duree_session_heures »).
- 5 erreurs de mot de passe bloquent l'identifiant 5 minutes, mais pas sur les PC où la personne se connecte
  d'habitude : quelqu'un d'autre ne peut plus bloquer votre compte ADMIN depuis son poste.

18. VOS RETOURS
--------------
Pour chaque point : ça va / ça ne va pas / remarque. Une capture d'écran aide beaucoup.

17 nonies. HAUSSE GASOIL APRÈS UN AVOIR (version 1.17.1)
1. Mettez une hausse gasoil de 10 % sur un client, livrez et facturez un de ses dossiers (ligne 999 sur la facture).
2. Dans Hausse gasoil, retirez ce client de la liste (« Ajouter / retirer des clients… »).
3. Faites un avoir sur ce dossier : le dossier revient « à facturer » SANS ligne 999.
4. Remettez le client dans la liste à 12 % : la ligne 999 revient sur le dossier, recalculée à 12 %.

18. PLANNINGS DÉPLAÇABLES (version 1.18.0)
1. Onglet Plannings, cochez trois plannings.
2. Attrapez le titre du planning de droite (le curseur devient une croix) et lâchez-le sur la moitié gauche du premier :
   il passe en premier. Lâché sur la moitié droite d'un planning, il se met juste après lui.
3. Fermez puis rouvrez le logiciel : les plannings sont restés dans votre ordre (les cases en haut aussi).

19. DOUBLONS DE TIERS TRIÉS (version 1.19.0)
1. Paramètres > Reprise Winfret > 3. Doublons de tiers > « Rechercher les doublons ».
2. Les premiers groupes (pastille verte) doivent être des doublons évidents ; les derniers (pastille rouge) les plus douteux.
3. Dans chaque groupe, la fiche du haut est celle proposée à garder ; changez-la si besoin (bouton rond).
4. Décochez les groupes qui ne sont pas des doublons (ou « Pas des doublons »), puis « Fusionner les groupes cochés ».

20. DOSSIERS LIVRÉS ET FICHE TIERS DEPUIS UN DOSSIER (version 1.20.0)
1. Dossiers : les commandes que vous aviez passées en LIVRÉ (et devenues « À FACTURER ») sont revenues à « LIVRÉ ».
2. Onglet « À facturer » : elles y sont toutes.
3. Passez une nouvelle commande en LIVRÉ : elle reste « LIVRÉ » et arrive dans « À facturer ».
4. Ouvrez un dossier, double-cliquez sur le code ou le nom du donneur d'ordre : sa fiche s'ouvre. Modifiez-la,
   enregistrez : le nom affiché dans le dossier suit.

21. ONGLETS ET PLANNINGS (version 1.21.0)
1. La rangée Accueil, Dossiers, Groupages… est sur fond bleu ; l'onglet ouvert est clair, souligné de jaune.
2. Plannings : cliquez sur ◀ ou ▶ à droite du titre d'un planning : il change de place. Relancez : l'ordre est gardé.
3. L'onglet « Arrivages » n'apparaît plus.

22. SERVICES, SENS ET PETITS RÉGLAGES (version 1.22.0)
1. Nouveau dossier : la liste Service ne propose que STANDARD, RÉGIONAL, STOCK IN, STOCK OUT, AFFRÈTEMENT, PRESTA ;
   la liste Sens que Lille livraison et Bordeaux livraison.
2. Donneur d'ordre : tapez le début d'un code, cliquez une fois sur le tiers dans la liste : il est choisi.
3. Métrage : la case s'appelle « saisi à la main ». Laissez-la décochée : le métrage se calcule avec la quantité et
   l'emballage (Paramètres > Emballages, colonne « Mètres linéaires par unité »).

23. INSTRUCTIONS PRÉREMPLIES (version 1.23.0)
1. Nouveau dossier : à gauche des instructions, « Date de livraison » est cochée. Choisissez la date de livraison :
   la ligne « LIVRAISON LE … » apparaît, et change si vous changez la date.
2. Cochez Porteur, Hayon, TP : leurs lignes s'ajoutent dans cet ordre. Décochez : la ligne s'en va.
3. Tapez une ligne à vous en dessous (contact sur place…) : elle reste quand vous cochez ou décochez.
4. Paramètres > Instructions rapides : changez un texte ou ajoutez une case, rouvrez un dossier.

24. DOSSIERS « DEPART » ET CHAMPS STABLES (version 1.24.0)
1. Dossiers : filtrez sur le sens. Il n'y a plus de DEPART : ils sont en Lille livraison (02, 59, 60, 62, 80, Belgique)
   ou en Bordeaux livraison (le reste).
2. Cliquez dans un champ : il s'allume en bleu, mais ne grossit pas et ne décale rien.

25. ÉCRANS PLUS LISIBLES (version 1.25.0)
1. Ouvrez un dossier : les contours des champs se voient nettement. Un dossier facturé : ses champs sont gris et plats.
2. Dans Marchandises, déplacez-vous avec Tab ou les flèches : la case active est encadrée en bleu.
3. Dossiers, Suivi des factures : les poids, mètres et montants sont alignés à droite.
4. Appuyez sur Tab plusieurs fois : le bouton ou la case visé est entouré d'un trait foncé.
5. Ctrl + plusieurs fois : le texte grandit, les lignes des tableaux aussi (rien n'est coupé). Ctrl - pour revenir.
6. À facturer : « Générer les factures » est le dernier bouton à droite.
7. Sur un portable : ouvrez un dossier, la fenêtre tient dans l'écran (titre et boutons visibles).

26. MOINS D'ONGLETS (version 1.26.0)
1. Connectez-vous : la rangée d'onglets montre Accueil, Dossiers, Plannings, Tiers, À facturer, et rien d'autre.
2. Menu Facturation > Suivi des factures : l'écran s'ouvre et son onglet apparaît au bout de la rangée.
3. Menu ? > Journal des modifications : le journal s'ouvre.
4. (Remplacé en 1.30.0 par Paramètres > Droits par type de compte > Onglets.) Paramètres > Paramètres divers : « onglets toujours visibles ». Ajoutez « ,GROUPAGES », déconnectez-vous et
   reconnectez-vous : l'onglet Groupages est revenu.


27. AUDIT DE NUIT N°3 (version 1.27.0)
1. Tiers : en bas de la liste, lisez « … tiers — X inactif(s) non affiché(s) · Y fusionné(s) · Z dossier(s) dans la base ».
   Tout en bas de la fenêtre, à droite : la version et le dossier d'installation (C:\FG-Transports-Test).
2. Plannings : remontez quelques jours en arrière. Aucun vieux dossier de 2021 « en retard ».
3. Nouveau dossier : laissez « Livraison le » cochée, tapez dans les instructions, sortez, puis mettez la date de
   livraison : la ligne « LIVRAISON LE … » apparaît bien.
4. Dans les instructions, tapez « LIVRAISON LE MATIN » puis cochez Hayon : votre ligne reste telle quelle.
5. Ouvrez un dossier qu'un collègue a déjà ouvert : le statut, « Joindre un fichier » et « Débloquer » sont grisés.
6. Reprise Winfret > Doublons : seuls les groupes « Très probable » sont cochés ; « Tout cocher » laisse les « À vérifier ».

28. PARCOURS RAMASSE → TRACTION → LIVRAISON (version 1.28.0)
1. Alt+A : nouveau dossier Bordeaux → Lille, service STANDARD. Enregistrez.
2. Plannings : il est dans Distribution Bordeaux (ramasse), et nulle part ailleurs.
3. Groupez sa ramasse : il apparaît dans Traction vers Lille.
4. Groupez sa traction : il apparaît dans Distribution Lille (livraison).
5. Nouveau dossier STOCK OUT : il arrive directement en livraison.

29. CMR SCANNÉES, ENVOI DES FACTURES, RECOUVREMENT (version 1.29.0)
1. Imprimez la CMR d'un dossier livré à faire (ou d'un dossier OTCLIENT), scannez-la en PDF.
2. À facturer › « Ranger les CMR scannées… » › « Choisir le scan… » : la page est reconnue, la colonne Dossier montre
   son numéro. Une page non reconnue : tapez le numéro du dossier dans la colonne Dossier.
3. « Ranger les CMR reconnues » : le dossier passe LIVRÉ et arrive dans À facturer, la CMR est dans ses documents.
4. Fiche d'un client, onglet facturation : mettez un e-mail de facturation et un e-mail de contact différents,
   cochez « CMR dans un mail à part, à l'e-mail du contact ».
5. Générez sa facture. Le bouton « Factures à envoyer (1) » apparaît. Ouvrez-le : les deux adresses sont affichées.
   « Préparer les mails » : deux brouillons Outlook (la facture, puis les CMR).
6. Paramètres › Étapes de recouvrement : Relance 1, 2, 3, Mise en demeure, Huissier. Changez un délai ou un texte.
7. Suivi des factures : une colonne par étape. Choisissez une facture › « Noter une étape… » › Huissier : l'état
   passe « Huissier » en rouge foncé. « Retirer l'étape » pour revenir en arrière.
8. Paramètres › Types de compte : « Alerte recouvrement du matin » est cochée pour Compta, Secrétariat, Direction.
   Paramètres divers › « recouvrement.alerte_heure » : mettez l'heure qu'il est. Connectez-vous avec un compte Compta :
   l'alerte s'affiche (s'il y a des relances à faire), une seule fois dans la journée.

30. ONGLETS PAR TYPE DE COMPTE, COLONNES (version 1.30.0)
1. Connectez-vous en administrateur : tous les écrans sont en onglets.
2. Paramètres › Droits par type de compte : en bas, la rubrique « Onglets ». Cochez « Groupages » pour Compta.
3. Connectez-vous avec un compte Compta : l'onglet Groupages est là. Décochez-le : après reconnexion il a disparu,
   mais Exploitation › Groupages l'ouvre toujours (si Compta a le droit de consulter les groupages).
4. Dossiers : déplacez une colonne, élargissez-en une autre, plusieurs fois : les en-têtes ne sautent plus.

31. RETOURS DE TEST N°3 À 13 (version 1.31.0)
1. Alt+A : choisissez le donneur d'ordre. Aucun bandeau n'apparaît, la page ne bouge pas. Enregistrez sans prix :
   un message « À vérifier : … » s'affiche en bas puis disparaît tout seul.
2. Fiche d'un tiers (ex. NB DRINK) : « Description des marchandises » = BOISSONS ÉNERGISANTES. Enregistrez.
   Nouveau dossier avec ce tiers en expéditeur : la ligne de marchandise est remplie. « Ligne » : la nouvelle aussi.
   Une description tapée à la main n'est jamais remplacée.
3. Marchandise : 3 palettes 80x120 → métrage 1,20 tout seul. Avec un emballage sans métrage : tapez 4,5, il reste.
4. Plus de case « Hayon » ni « saisi à la main » dans Marchandises, plus de case « Immat. » ; les deux références ont
   la même longueur.
5. Dossier déjà groupé : onglet « Groupages » : chaque étape et son groupage. Double-clic : le groupage s'ouvre.
6. Groupez la ramasse d'un dossier avec un chauffeur : « Enlèvement par » du dossier se remplit (n°8).
7. Dossiers › période « Année dernière » › Ctrl+A › « Archiver… » › Oui : ils disparaissent des plannings, leur
   statut ne change pas, colonne « Archivé ». Paramètres › Dossiers archivés › sélection › « Désarchiver… » : ils
   reviennent dans les plannings.
8. Paramètres › Plannings : colonne « Sens des groupages » (déjà remplie quand le planning n'a qu'un sens).
   Créez un groupage depuis ce planning : le sens est mis, départ aujourd'hui, arrivée demain, sans heure, et plus
   d'Expéditeur ni de Destinataire.
9. (1.31.1) Imprimez le manifeste d'un groupage : plus de cadre « Destinataire » en haut ; le tableau garde le
   destinataire de chaque dossier.

32. RETOURS DE TEST N°14 À 26 (version 1.32.0)
1. Ouvrez un dossier : en haut, le statut est un bouton coloré ; cliquez dessus : la liste s'ouvre, choisissez un
   statut. La case « Facturable » est juste à côté, avant le CA.
2. Instructions : cochez date de livraison et hayon, tapez « Code portail 1234 ». Sous le texte, la ligne
   « LIVRAISON LE … • HAYON » s'affiche. Enregistrez, fermez, rouvrez : les cases sont toujours cochées et le texte
   n'a pas bougé. Imprimez la CMR : les deux lignes, puis votre texte.
3. Les dates d'enlèvement et de livraison sont entières (date et jour lisibles) ; « Horaires » ne mord plus dessus.
4. Plus d'onglet « Autres infos » : ses champs sont dans Commande, en bas à droite sous les kilomètres.
5. Connectez-vous avec un compte Exploitation : onglet « Historique » du dossier : le journal est rempli.
6. Fiche d'un groupage : la pastille de statut est en haut de la ligne, comme le reste.
7. « Imprimer… » d'un dossier : un clic coche une case ; « Destinataire du mail » = e-mail du donneur d'ordre.
   Cochez « Visualiser » › Valider : l'aperçu s'ouvre et la fenêtre d'impression se ferme. Groupage : pas de
   destinataire proposé.
8. Dossier ADR : imprimez la CMR : en case 13, « ADR : UN … — classe … » en rouge en premier ; le détail du colisage
   montre la nature de chaque ligne, puis l'ADR complet centré en rouge ; « Réf. enlèvement » à gauche,
   « Réf. livraison » à droite ; « Réserves de chargement supplémentaires » en bas.
9. Dossier LDK Roncq → NB DRINK Bazas, Bordeaux livraison, STANDARD : il est en ramasse dans « Distribution Lille ».
   Groupez la ramasse : il quitte « Distribution Lille » et n'apparaît plus que dans « Traction vers Bordeaux ».
10. Statistiques › Rapport ADR (ou menu Statistiques › Rapport ADR) : choisissez l'année › Calculer : la liste des
   dossiers ADR. « Export Excel » pour le conseiller sécurité. Un compte Exploitation y a accès.
11. (1.32.1) Fiche d'un groupage dont un dossier a plusieurs lignes d'instructions : toutes les lignes du tableau ont
   la même hauteur, seule la première ligne des instructions s'affiche ; laissez la souris dessus pour tout lire.
12. (1.32.2) Imprimez la CMR d'un dossier : case 3 = lieu de prise en charge, « Enlèvement le : » et la réf. d'enlèvement ;
   case 4 = lieu de livraison, « Livraison le : » et la réf. de livraison ; plus de référence sous le destinataire ni
   sous les réserves au chargement. Dossier avec 3 palettes consignées : le tableau Palettes Europe affiche Chargées 3
   et Livrées 3, en gros.
13. (1.32.2 et 1.32.3) Onglet Plannings : « Traction vers Bordeaux » et « Traction vers Lille » ; la colonne Étape est colorée
   (ramasse bleu, traction mauve, livraison vert, affrètement sable).

33. RETOURS DE TEST N°28 À 43 ET 48 (version 1.33.0)
1. Mettez un dossier dans un groupage, puis essayez de le supprimer depuis la liste : « Attention : lot insupprimable,
   il est inséré dans un groupage. » Rien n'est supprimé.
2. Fiche dossier, Marchandises : dans la case Emballage, tapez « PAL » : la liste ne propose que les emballages qui
   correspondent ; Entrée prend le premier.
3. 1 palette 80x80 : le métrage se calcule. Tapez 0,40 dans Métrage, enregistrez, rouvrez : 0,40 est resté. Changez la
   quantité : le métrage se recalcule. Métrage à 0 ou poids vide : la case est rouge pâle.
4. Nouveau dossier sans poids (ou sans sens, service, date de livraison…) › Enregistrer : le logiciel dit ce qui
   manque et n'enregistre pas. Sans prix de vente, il demande seulement confirmation (« Enregistrer et nouveau »).
5. Liste des dossiers : sélectionnez un ou plusieurs dossiers › clic droit › « Insérer dans un groupage » › choisissez
   le groupage : les étapes de même nature y entrent.
6. Fiche d'un groupage : chaque lot tient sur une ligne, toutes les instructions séparées par « • ». Laissez la case de
   référence vide › « Ajouter » : la liste des commandes à grouper s'ouvre, cochez-en plusieurs › « Ajouter les lots
   cochés ». Ctrl+clic sur plusieurs lignes › « Retirer ».
7. À facturer : « Classer » › « Dernières livraisons d'abord » : la date de livraison la plus récente en haut.
8. Nouvel onglet « En attente de CMR » : un dossier dont toutes les étapes sont groupées y apparaît le lendemain de sa
   date de livraison, en rouge à 3 jours. Glissez un PDF sur sa ligne › Oui : il est joint comme CMR signée, le dossier
   passe LIVRÉ et part dans À facturer. « Ranger les CMR scannées… » est aussi ici.
9. Archivez un dossier : il n'est plus dans À facturer, les factures fournisseurs attendues, les palettes non apurées,
   la hausse gasoil, les groupages, ni En attente de CMR ; on ne peut plus l'ajouter à un groupage. Il reste dans Dossiers
   et les Statistiques.
10. Tiers › « Chercher les doublons… » : les paires qui se ressemblent (même TVA ou SIREN en gras). « Fusionner… » ouvre
   la fusion ; « Pas un doublon » ne les propose plus (case « Vérifié : pas un doublon » dans la fiche, onglet Infos et état).
11. Fiche dossier : plus d'onglet Préfacturation ; les lignes sont en bas de l'onglet Commande.
12. Instructions : votre texte tapé vient d'abord, puis les lignes des cases (CMR : la ligne ADR rouge reste en tête).
   Les sens s'appellent « Livraison zone Sud (Bordeaux) » / « Livraison zone Nord (Lille) ».
13. Paramètres › Statuts : cliquez la couleur : une palette s'ouvre avec l'aperçu ; le code reste modifiable.

34. ENVOI DES FACTURES : BILAN ET MAILS DÉCOUPÉS (version 1.34.0)
1. À facturer › « Factures à envoyer » : sélectionnez des factures › Préparer : un bilan s'affiche (factures, clients,
   CMR jointes, mails prévus) avec ce qui est à vérifier (« CMR manquante pour … », client sans e-mail). « Non » : rien
   n'est préparé. « Oui » : les brouillons sont dans Outlook (jamais envoyés tout seuls).
2. Paramètres › Facturation › « taille maximale d'un mail » : mettez 1 (Mo). Préparez les mails d'un client qui a
   plusieurs factures avec CMR : plusieurs brouillons « … (1/2) », « … (2/2) », chaque facture avec ses CMR.
   Remettez 15 ensuite.

35. AUDIT DE NUIT N°4 : CADENAS, COHÉRENCE, FLUIDITÉ (version 1.35.0)
Il faut deux sessions (deux PC, ou deux fois le logiciel avec deux comptes, par exemple LUDOVIC et JORDAN).
1. Fiche dossier, groupage ou tiers : la croix rouge en haut à droite est grisée, Alt+F4 ne fait rien. On ferme par
   « Enregistrer et fermer (Ctrl+S) » ou « Annuler (Échap) » (s'il y a des changements, il demande s'il faut enregistrer).
2. JORDAN ouvre un dossier. LUDOVIC, depuis la liste des dossiers ou un planning, essaie de changer son statut,
   d'affecter un chauffeur, de l'insérer dans un groupage ou de lui joindre une CMR : refusé, « Le dossier … est ouvert
   par Jordan ». JORDAN ferme : tout passe. Même chose pour un groupage ouvert (on ne peut pas y ajouter ni retirer de
   lot depuis un autre poste) et pour une hausse gasoil qui toucherait un dossier ouvert.
3. Exception voulue (décision du 11/12) : LUDOVIC peut facturer un dossier ouvert par JORDAN ; chez JORDAN, la
   préfacturation et les marchandises passent en lecture seule.
4. Débranchez le réseau du PC de JORDAN (ou mettez-le en veille) plus de 3 minutes alors qu'il a un dossier ouvert ;
   LUDOVIC l'ouvre et le modifie. Rebranchez : dans la minute, la fiche de JORDAN passe en lecture seule avec un message.
5. Mettez un dossier LIVRÉ (il est dans À facturer), puis remettez-le « À CHARGER » : il sort de À facturer.
6. Groupage de ramasse avec des lots : changez sa nature en TRACTION › refusé (retirez d'abord les lots).
7. Paramètres : les entrées sont dans un ordre logique (Sens, Services, Statuts, Plannings, Étapes…). Dans Statuts ou
   Numérotations, le code d'une ligne existante ne se modifie plus (il se choisit à la création). La numérotation des
   factures ne se change pas à la main. Exploitation › « En attente de CMR : nombre de jours » : mettez 1, l'onglet
   En attente de CMR passe en rouge plus tôt (colonne Jours : « ⚠ en retard »).
8. Une instruction rapide cochée sur des dossiers ne se supprime plus (décochez « Actif » pour ne plus la proposer).
9. Factures sous-traitants : saisir deux fois la même facture (« fa-12 » puis « FA 12 ») › refusé.
10. À facturer : cochez des lignes, triez une colonne, puis qu'un collègue enregistre un dossier : la sélection et le tri
   restent. Double-cliquer sur un en-tête de colonne n'ouvre plus de dossier ; Entrée ouvre la ligne choisie.
11. Saisie d'une facture sous-traitant ou d'un règlement : Échap après avoir tapé quelque chose demande « Abandonner la
   saisie ? ».
12. Nouveau fichier « Passer au serveur » dans le dossier de test : NE PAS l'utiliser tant que le serveur n'est pas
   installé. Il sert le jour du passage (un seul réglage : le chemin du partage du serveur) ; il propose ensuite
   « Revenir à la base de test ». Tant qu'on ne l'a pas utilisé, rien ne change.

36. RÉPONSES AUX QUESTIONS DE L'AUDIT N°4 (version 1.36.0)
1. Ouvrez un dossier, un groupage, une fiche tiers : il n'y a plus de croix en haut à droite (ni réduire/agrandir).
   On ferme par « Enregistrer » ou « Annuler (Échap) ». Double-clic sur la barre du haut : la fenêtre s'agrandit.
2. Paramètres › Articles : videz le taux de TVA d'un article, mettez-le sur un dossier livré d'un client français :
   À facturer affiche « Taux de TVA manquant » et la facture est refusée. Remettez le taux : le dossier redevient
   facturable.
3. Dossier : mettez une date de livraison avant la date d'enlèvement › Enregistrer : refusé, avec le message.
4. Dossier : mettez un poids, une quantité ou des mètres négatifs › Enregistrer : refusé. Une remise négative en
   préfacturation reste possible.
5. Débloquez un dossier facturé, modifiez-le, enregistrez : un message rappelle de faire l'avoir puis de refacturer.
   Suivi des factures : la colonne « Débloqués (avoir à faire) » montre son numéro sur la ligne de sa facture.

37. PARAMÉTRAGE DE LA PREMIÈRE CONNEXION (version 1.37.0)
1. Connectez-vous avec un compte qui n'est pas administrateur (par exemple JORDAN) : avant l'écran principal, la
   fenêtre « Bienvenue … : réglez votre compte » s'ouvre : coordonnées, taille des caractères (l'écran change tout de
   suite), plannings affichés, imprimantes des CMR, étiquettes et manifestes.
2. « Plus tard » : rien n'est gardé ; la fenêtre revient à la connexion suivante. « Enregistrer » : elle ne revient plus.
   Ouvrez Plannings : seuls les plannings cochés sont affichés. Impressions d'un dossier : les imprimantes choisies
   sont proposées.
3. Un compte administrateur (LUDOVIC) ne voit jamais cette fenêtre. Fichier › « Paramétrer mon compte… » la rouvre
   pour tout le monde, à tout moment.
4. En administrateur : Paramètres › Utilisateurs › sélectionnez JORDAN › « Refaire le paramétrage » : à sa prochaine
   connexion, la fenêtre revient (ses réglages actuels sont proposés).

38. AUDIT DE NUIT N°5 (version 1.38.0)
1. Paramétrer mon compte (Fichier) avec des caractères réglés à la main (Affichage, Ctrl+molette) : changer seulement
   le téléphone puis Enregistrer ne change plus la taille. Les imprimantes non touchées restent celles d'avant.
2. Première connexion d'un compte non administrateur : l'écran principal s'ouvre d'abord, puis la fenêtre de
   paramétrage par-dessus. Après Enregistrer, l'écran Plannings affiche tout de suite les plannings choisis.
3. Pendant que JORDAN a la fenêtre ouverte, changez son téléphone en administrateur (Paramètres › Utilisateurs) :
   quand JORDAN enregistre, un message l'avertit et recharge ses coordonnées (rien n'est écrasé).
4. Fiche dossier ouverte par un collègue puis passée en lecture seule, avec une modification : Annuler propose
   seulement d'abandonner (plus de « Oui » qui ne fait rien).
5. Client dont le pays n'est pas dans la table des pays : À facturer affiche « Pays du client inconnu (TVA) ».

39. AUDIT DE NUIT N°5 : FACTURATION ET MISES À JOUR (version 1.39.0)
1. Client réglé « UE » sans numéro de TVA intracommunautaire, dossier livré : À facturer affiche « N° de TVA
   intracommunautaire du client manquant » et la facture est refusée.
2. Aperçu d'une facture avec un article sans taux de TVA : la ligne indique « (taux de TVA manquant) » au lieu
   d'inventer 20 %.
3. Règlement : un montant à trois décimales (10,005) est arrondi au centime à la saisie, au demi-centime supérieur
   comme en comptabilité.
4. « Revenir à la version précédente » : le message explique comment retrouver la copie de sécurité.
5. Rien à faire : les mises à jour de la base passent maintenant en un seul bloc (tout ou rien).

40. TVA DES AVOIRS (version 1.40.0)
1. Facturez deux dossiers à 10,03 € HT (TVA 20 %) sur une même facture : TVA 4,01 €.
2. Avoir sur le premier dossier seulement : TVA −2,01 €. Puis avoir « sur le reste » (sans choisir de dossier) :
   TVA −2,00 €. Suivi des factures : la facture d'origine est soldée à 0,00 € (avant, un centime restait).
3. Après un avoir partiel, un avoir « sur le reste » reprend aussi les lignes sans dossier (factures reprises).

41. TIERS BLOQUÉS ET REPRISE DES TIERS WINFRET (version 1.41.0)
1. En exploitation (JORDAN) : ouvrez une fiche tiers, onglet de l'état : la case « Bloqué » et son motif sont grisés.
2. En Compta : cochez « Bloqué » sur un client avec le motif « Impayés », enregistrez.
3. En exploitation : nouveau dossier, tapez le code de ce client en donneur d'ordre puis Entrée : un message bloquant
   indique qu'il est bloqué et pourquoi, et le client n'est pas pris. Pareil en expéditeur ou destinataire.
   Un ancien dossier de ce client s'ouvre et s'enregistre normalement ; son nom s'affiche en rouge « BLOQUÉ ».
4. Administrateur : Paramètres › Reprise Winfret › « Reprendre depuis les exports Excel de Winfret (tiers, dossiers) » :
   choisissez l'export de la liste des tiers. Le message annonce le nombre de fiches et vérifie le total de Winfret.
   Après la reprise : les tiers bloqués dans Winfret sont bloqués avec leur remarque ; les comptes 411/401, le SIREN,
   la TVA et le mode de règlement (ex. chèque à 30 jours fin de mois) sont sur les fiches.
5. Puis « Doublons » : les groupes très probables sont cochés d'office ; après « Fusionner les groupes cochés », une
   fiche absorbée qui était bloquée laisse la fiche gardée bloquée, et son compte client est noté au mémo interne.

42. SOLIDITÉ POUR DURER (version 1.42.0)
Rien ne change dans les écrans. Vérifiez simplement que tout marche comme avant :
1. « Mettre à jour », puis lancez Escale TMS : connexion, un dossier, une facture, comme d'habitude.
2. Tiers › « Chercher les doublons » : la liste arrive en quelques secondes (avec vos 59 659 tiers repris, environ
   une dizaine de secondes au lieu d'une minute et demie).
3. Essai « PC perdu » (facultatif) : « Sauvegarder », copiez le dossier « Sauvegardes » sur une clé USB,
   « Désinstaller » (la case « Garder une copie » peut rester cochée), réinstallez depuis le kit, recopiez le contenu du dossier
   « Sauvegardes » de la clé dans le dossier « Sauvegardes » de C:\FG-Transports-Test, puis « Restaurer une sauvegarde »
   et choisissez la plus récente : vos dossiers, tiers et factures reviennent, ainsi que les CMR scannées et les PDF joints.

43. CORRECTIONS DE SÉCURITÉ (version 1.43.0)
Rien ne change dans les écrans. Vérifiez que tout marche comme avant, et quelques nouveautés :
1. « Mettre à jour », puis lancez Escale TMS : connexion, un dossier, une facture, comme d'habitude.
2. Connectez-vous avec un compte Exploitation (par exemple JORDAN) : dossiers, plannings, statistiques fonctionnent
   comme avant ; les écrans de facturation restent invisibles, comme avant.
3. Avec un compte Compta (COLINE) : suivi des factures, règlements, export EBP fonctionnent comme avant.
4. Si Claude est branché : demandez-lui de créer un dossier. Claude Desktop vous demande maintenant de confirmer avant
   d'enregistrer. Demandez-lui de changer le prix d'un dossier : il doit refuser (« Claude ne modifie pas la facturation »).
5. Joignez à un dossier un fichier Word ou Excel ordinaire, puis ouvrez-le : il s'ouvre avec le bandeau jaune
   « Mode protégé » (cliquez « Activer la modification » si besoin). Un fichier .docm ou .xlsm est refusé.
6. « Sauvegarder » puis « Restaurer une sauvegarde » : tout revient, comme avant.

44. CORRECTIONS DE L'AUDIT DE NUIT N°6 (version 1.44.0)
Rien ne change dans les écrans habituels. À vérifier :
1. « Mettre à jour », puis lancez Escale TMS : connexion, un dossier, une facture, comme d'habitude.
2. Tiers bloqué : ouvrez un dossier enregistré dont le client a été bloqué depuis. Effacez son code et retapez-le,
   Entrée : le client reste (pas de message). Faites « Dupliquer » sur ce dossier : un message dit que le client est
   bloqué et le champ est vidé.
3. Reprise Winfret › Doublons (après avoir repris l'export des tiers) : cochez quelques groupes et « Fusionner les groupes
   cochés ». Si un groupe ne peut pas être fusionné, un message le dit à la fin ; les autres sont faits.
4. Si vous rejouez l'export des tiers : ce que vous avez saisi dans Escale TMS et qui n'est pas dans l'export
   (contact, horaires, adresse de facturation…) reste en place.
5. « Restaurer une sauvegarde » : le bouton « Choisir un autre fichier… » permet de prendre une sauvegarde rangée
   ailleurs (par exemple « Escale TMS - copie des données de test » dans Documents).

45. VOS RÉPONSES À L'AUDIT N°6 (version 1.45.0)
1. « Mettre à jour », puis lancez Escale TMS.
2. Client bloqué : bloquez un client qui a un dossier livré (Compta ou Secrétariat). Le dossier est toujours dans
   « À facturer », sans anomalie, et se facture. Essayez de créer une nouvelle commande pour ce client : refusé, avec le motif.
3. Chauffeur bloqué : bloquez un chauffeur, puis mettez-le dans un groupage avec des commandes existantes : c'est accepté.
4. Fusion : dans « Fusionner deux tiers », choisissez une fiche bloquée : la confirmation commence par
   « ATTENTION : fusion avec une fiche bloquée ».
5. Créez un tiers : son délai de paiement est 30 jours (onglet « Compta »), sans fin de mois. L'onglet « Compta »
   regroupe délai, mode de règlement, TVA et comptes client et fournisseur.
6. Mettez le mode « Chèque » sur un client, faites-lui une facture : en bas, « Règlement par chèque à l'ordre de … ».
   Avec « Virement », la ligne donne notre IBAN comme avant.
7. Suivi des factures : colonne « Retard (j) » ; les factures en retard sont sur fond coloré (jaune dès 1 jour, orange
   à 15, rouge à 30, rouge foncé à 45). Les couleurs se changent dans Paramètres › Paramètres divers.
8. Si Claude est branché : demandez-lui de passer un dossier en livré. Il doit refuser ; vous, vous pouvez le faire à la main.

46. ONGLET COMPTA RÉSERVÉ (version 1.46.0)
1. « Mettre à jour », puis connectez-vous avec un compte Exploitation (par exemple JORDAN) : ouvrez une fiche tiers,
   onglet « Compta » : un bandeau jaune dit « Consultation seule » et les champs sont grisés. Le reste de la fiche se
   modifie comme avant, et on peut créer un tiers.
2. Avec un compte Compta (COLINE) ou Secrétariat : l'onglet « Compta » se modifie (délai, mode de règlement, comptes).
3. Administration › Droits : le droit « Modifier les informations comptables d'un tiers (onglet Compta) » est coché pour
   la Compta et le Secrétariat ; vous pouvez le donner à un autre type de compte.


47. NOUVELLE PRÉSENTATION DES DOCUMENTS (version 1.47.0)
1. « Mettre à jour », puis lancez Escale TMS.
2. Ouvrez un dossier et imprimez les étiquettes : le département et le numéro de dossier sont en très gros. Vérifiez que
   la douchette lit toujours le code-barres.
3. Imprimez la confirmation d'affrètement d'un dossier sous-traité (avec des palettes Europe) : l'alerte palettes est
   en haut, les blocs sont encadrés, le prix convenu est à part.
4. Faites l'aperçu d'une facture : « Net à payer TTC » est encadré en gros, Total HT et Total TVA sont alignés.
   Pliez la feuille dans une enveloppe à fenêtre : l'adresse du client doit apparaître dans la fenêtre.
5. Imprimez une lettre de relance et un récapitulatif palettes Europe : « Total dû » et le solde sont encadrés en gros.
6. La CMR et le manifeste de groupage sont les mêmes qu'avant.

48. COLONNES, SÉLECTION, BARRES DE FILTRES (version 1.48.0)
1. « Mettre à jour », puis ouvrez « À facturer » : cliquez sur « Colonnes » dans la barre d'outils. Les colonnes
   s'élargissent à leur contenu et occupent toute la largeur ; leur ordre ne change pas. Même chose sur Dossiers, Tiers…
2. Ajustez une colonne à la main, puis clic droit sur un en-tête › « Enregistrer le modèle (pour moi) » ; fermez et
   rouvrez l'onglet : vos largeurs sont gardées.
3. Onglet Dossiers : cliquez sur une case : toute la ligne du dossier est surlignée, sans cadre autour de la case.
4. Barre Période / Utilisateur / Agence / Tiers : tous les libellés et champs sont alignés au milieu, à la même hauteur.

49. RETOURS DE LA SÉANCE DE DEBUG (version 1.49.0)
1. « Mettre à jour ». Groupages : plus de case ni de colonne « Clôturé ». Plannings : « Quai de Lille » et
   « Quai de Bordeaux » ; la case Étape est colorée sur toute sa hauteur.
2. Les onglets vont dans l'ordre En attente de CMR, À facturer, Suivi, Fournisseurs, Règlements. À facturer : plus de
   « Ranger les CMR scannées », colonne TVA remplie.
3. Nouveau dossier : la liste des sens commence par Bordeaux livraison. Tapez le code d'un tiers qui n'est pas donneur
   d'ordre : il est accepté, en orange, avec « — pas donneur d'ordre ». Aucun bouton « + » de création de tiers.
4. Marchandises : cliquez sur Emballage, la liste s'ouvre tout de suite ; tapez « P » directement : la lettre reste.
   Tapez 0.40 dans le métrage : il devient 0,40. Le fond rouge du poids disparaît dès le premier chiffre.
5. Faites tout le dossier à la touche Entrée : chaque Entrée passe au champ suivant. Tab depuis Instructions va dans
   la préfacturation ; une ligne ajoutée prend le taux de TVA de l'article.
6. Paramètres › Emballages : colonne « Utilisé », un clic coche ou décoche ; essayez « Tout décocher », puis
   « Afficher les non utilisés ».
7. Fiche d'un client, onglet « Préfacturation par défaut » : une 4e ligne est refusée. Nouveau dossier pour ce client :
   ses lignes arrivent ; changez de donneur d'ordre : elles sont remplacées (tant qu'aucun prix n'est tapé).
8. Onglet Tiers : bouton « Nouveau dossier » (le donneur d'ordre est déjà rempli). Onglet Dossiers : les plus récents
   en haut, bouton « Actualiser ».
9. Fiche groupage : colonnes Chargement et Livraison. En attente de CMR : groupages colorés selon leur nature.
10. Suivi des factures : le bouton « Relances » donne le nombre à faire. En administrateur, sélectionnez une facture de
    test, « Supprimer (phase de test) » : elle disparaît et ses dossiers reviennent dans À facturer.


50. AVOIRS PAR LIGNE ET SIGNATURES DES CMR (version 1.50.0)
1. « Mettre à jour ». Suivi des factures : choisissez une facture avec deux dossiers, « Avoir ». Les lignes sont
   rangées par dossier, toutes cochées. Décochez tout, cochez seulement le hayon d'un dossier, motif, Valider.
2. Le dossier reste facturé (le reste de sa facture tient). Refaites un avoir sur la même facture : la ligne déjà
   créditée est grisée « déjà en avoir ». Cochez les autres lignes du dossier : il redevient « à facturer ».
3. À facturer : bouton « Factures et avoirs à envoyer » ; la colonne « Facture / Avoir » distingue les deux.
4. Imprimez une CMR, faites signer seulement la case 22, scannez-la et « Ranger les CMR scannées » : la page est en
   « Anomalie », le compte rendu compte 1 anomalie, le dossier reste dans En attente de CMR avec la colonne
   « Anomalie CMR » remplie.
5. Rescannez-la avec les deux signatures : elle est rangée et l'anomalie disparaît. Ou sélectionnez la page en anomalie
   et « Ranger quand même » après l'avoir regardée.

51. NOUVEAUTÉS DE WINFRET V.6 REPRISES (version 1.51.0)
1. « Mettre à jour ». Ouvrez la fiche d'un client, onglet « Dématérialisation » : l'état dit « Prêt pour la facture
   électronique » ou ce qui manque. Effacez son SIREN : l'état passe en orange « SIREN manquant ».
2. Menu Tiers › « Contrôle des SIREN (facture électronique) » : la liste des fiches à corriger. Double-cliquez une
   ligne, corrigez le SIREN, enregistrez : la ligne disparaît.
3. Fiche d'un tiers avec un téléphone : cliquez ☎. Webex doit proposer l'appel (la première fois, Windows peut demander
   quel logiciel utiliser : choisissez Webex). Liste des tiers : clic droit › « Appeler le téléphone ».
4. Menu Facturation › « Exporter les documents d'une période… » : prenez le mois dernier, cochez « CMR signée »,
   Exporter, enregistrez le ZIP. Ouvrez-le : un dossier par sorte de document, chaque fichier commence par le n° du
   dossier.
5. Envoyez une confirmation d'affrètement par mail depuis un dossier. Onglet Dossiers : la colonne « Confirmé par »
   donne votre nom (la date est dans l'infobulle).

52. PALETTES EUROPE LUES SUR LES CMR SCANNÉES (version 1.52.0)
1. « Mettre à jour ». Prenez un dossier « palettes consignées » (par exemple 26 palettes), imprimez sa CMR : 26 est
   imprimé dans Chargées et Livrées. Faites-la signer (cases 22 et 24), sans rien écrire dans les palettes, scannez-la,
   « Ranger les CMR scannées » : le compte rendu dit « Palettes lues : 1 ». Écran Palettes Europe : le mouvement du
   dossier est là, 26 chargées, 26 livrées.
2. Une autre CMR : le chauffeur écrit à la main « 4 » dans « Rendues à l'expéditeur ». Rangez-la : les palettes sont
   lues (26 / 4 / 26 / 0) si l'écriture est nette.
3. Une autre CMR : raturez un chiffre dans une case, ou écrivez un nombre différent de celui imprimé. Rangez-la : le
   logiciel propose « Palettes à vérifier ». La fenêtre montre l'image des 4 cases ; tapez les bons nombres, Valider :
   le lot suivant s'affiche, et la grille du dossier est enregistrée.
4. Écran Palettes Europe : le bouton « À vérifier (CMR scannées) » donne le nombre de lots en attente et ouvre la même
   fenêtre.
5. Rescannez une CMR déjà rangée dont la grille a été changée à la main : rien n'est écrasé, le lot part en
   vérification avec « grille déjà saisie… différente du scan ».
6. Merci de m'envoyer 5 à 10 vraies CMR signées et scannées avec des palettes écrites par les chauffeurs (y compris des
   ratures) : elles servent à régler la lecture sur vos vraies écritures.

53. LECTURE DES PALETTES RÉGLÉE SUR DE VRAIES CMR (version 1.53.0)
1. « Mettre à jour ». Rescannez les CMR de test déjà envoyées (ou de nouvelles), imprimées depuis FG, palettes écrites
   à la main. « Ranger les CMR scannées ».
2. Les cases nettes sont lues seules (environ 6 sur 10 sur vos 13 pages de test) ; les autres arrivent dans
   « Palettes à vérifier » avec l'image des cases. Vérifiez qu'aucune case lue seule ne porte un mauvais nombre : écran
   Palettes Europe, mouvement de chaque dossier.
3. Imprimez une CMR avec « ajuster à la page » (page un peu réduite) : elle est lue comme une CMR à taille réelle.
4. Écrivez un 4 dont la queue descend sous la case : la case part en vérification (« écriture qui dépasse sous la
   case »).
5. Une croix « X » dans une case : voir §54.

54. UNE CROIX DANS UNE CASE PALETTES VAUT 0 (version 1.54.0)
1. « Mettre à jour ». Imprimez une CMR sans palettes, tracez une croix bien nette dans « Rendues à l'expéditeur »,
   scannez-la, « Ranger les CMR scannées » : la case vaut 0, sans vérification.
2. Tracez une croix vite et de travers : la case part dans « Palettes à vérifier », 0 souvent déjà proposé.
3. Sur une CMR où FG a imprimé 26, tracez une croix sur le 26 : la case part en vérification (rature).

55. MÉTRAGE TAPÉ À LA MAIN (version 1.55.0)
1. « Mettre à jour ». Ouvrez un dossier, tapez un métrage (par exemple 2,40), puis tout de suite « Enregistrer et
   fermer » (ou Ctrl+S) sans changer de case. Rouvrez le dossier : 2,40 est toujours là.
2. Même essai avec une marchandise dont l'emballage n'a pas de métrage (colis…) : le métrage tapé reste.
3. Changez la quantité d'une ligne de palettes : le métrage se recalcule, comme avant.

56. ENLEVER DE TOUS LES GROUPAGES, DOSSIERS ARCHIVÉS (version 1.56.0)
1. « Mettre à jour ». Prenez un dossier mis dans un ou plusieurs groupages. Clic droit dessus dans la liste des
   dossiers > « Enlever de tous les groupages… » : la fenêtre « Attention » liste ses groupages. Validez : il revient
   « à grouper » dans les plannings, les groupages ne le contiennent plus.
2. Sélectionnez deux dossiers (Ctrl+clic) puis clic droit : « Enlever de tous les groupages… » est grisé.
3. Archivez un dossier qui est dans « Palettes à vérifier » : il en sort, le compteur baisse.
4. Scannez la CMR d'un dossier archivé et « Ranger les CMR scannées » : la page reste « à ranger à la main » avec
   « le dossier … est archivé ».
5. Le dossier archivé reste dans la liste des dossiers et s'ouvre normalement.

57. AUDIT DE NUIT N°7 (version 1.57.0)
1. « Mettre à jour ». En mode test, faites un avoir sur une facture, puis supprimez l'avoir (suivi des factures) :
   le dossier revient sur la facture d'origine, il ne réapparaît pas dans « À facturer ».
2. Scannez deux CMR, enregistrez-les avec le même nom de fichier, « Ranger les CMR scannées » : les deux sont rangées.
3. Dans « Palettes à vérifier », videz une case et validez : le message « tapez un nombre » apparaît.
4. Dans un dossier, changez l'article d'une ligne : la TVA suit le nouvel article.
5. Paramétrage > Types de compte : décochez « Actif » sur le dernier type administrateur : c'est refusé.
6. Débranchez le câble réseau (ou coupez le Wi-Fi) puis enregistrez un dossier : message clair « La connexion au serveur
   a été perdue… ». Sur votre PC de test, la base est locale : l'essai ne vaut qu'au passage au serveur.
7. « Mettre à jour » sans internet : le message arrive en 20 secondes au plus.

58. FIABILISATION (version 1.58.0)
1. « Mettre à jour ». Paramètres > Sauvegardes : la ligne « Alerte si aucune sauvegarde réussie depuis (heures) » vaut 26.
   Mettez 1, enregistrez, attendez un peu plus d'une heure sans sauvegarder (ou réglez les horaires sur une heure déjà
   passée) : le bandeau rouge « Aucune sauvegarde réussie depuis… » apparaît. Faites « Sauvegarder maintenant » : il
   disparaît. Remettez 26.
2. Ouvrez une grille tarifaire, changez un prix, enregistrez. Paramètres > Journal, « Sur » = Grilles tarifaires : la
   ligne « PRIX » montre l'ancien et le nouveau prix.
3. Ouvrez « Saisir un règlement », remplissez, appuyez sur Ctrl+S : le règlement est enregistré comme avec le bouton.
4. Ouvrez les grilles tarifaires, appuyez sur Échap : la fenêtre se ferme (elle demande si vous avez des changements
   non enregistrés).
5. Factures fournisseurs, suivi des factures, Ctrl+K : tout s'ouvre comme avant (plus vite avec beaucoup de données).

59. NOUVEAU NOM ET AUDIT DU 18/12 (version 1.59.0)
1. « Mettre à jour ». Sur le bureau, le raccourci s'appelle maintenant « Escale TMS » (l'ancien « FG Transports » a
   disparu). Les fenêtres et les PDF portent le nom « Escale TMS ». Vos dossiers et factures sont toujours là.
2. Accueil : les nombres (dossiers du jour, à facturer, tiers) s'affichent comme avant, plus vite.
3. Liste des dossiers, période « Ce mois » puis « Tout » : mêmes dossiers qu'avant.
4. Ouvrez une fiche tiers, « Voir ses dossiers » : mêmes dossiers qu'avant, plus vite.
5. Faites « Sauvegarder », puis « Restaurer une sauvegarde » avec ce fichier : vous devez vous reconnecter (les connexions
   ne sont plus dans les sauvegardes), puis émettez une facture : elle sort normalement.

60. QUATRE PROTECTIONS DE FACTURATION (version 1.60.0)
1. « Mettre à jour ». Ouvrez « À facturer » sur deux postes (ou deux fenêtres). Sur l'un, changez le prix d'un dossier
   de la liste et enregistrez. Sur l'autre, sans actualiser, générez la facture de ce client : message « Le montant du
   dossier … a changé depuis l'affichage », rien n'est émis. Actualisez puis générez : la facture sort au nouveau montant.
2. Suivi des factures, « Export comptable EBP… », répondez Oui, puis Annuler dans la fenêtre d'enregistrement.
   Recommencez : les mêmes factures sont proposées (elles n'ont pas été marquées exportées). Enregistrez le fichier,
   puis refaites Oui : « Aucune facture à exporter ».
3. Suivi des factures, choisissez une facture qui n'est pas la dernière, « Supprimer (phase de test) » : refusé, message
   « … n'est pas la dernière facture émise ». Supprimez la dernière : elle disparaît ; la facture suivante que vous
   émettez reprend le même numéro.
4. Paramètres > Paramètres divers : « dossiers.limite_liste » vaut 5000.
