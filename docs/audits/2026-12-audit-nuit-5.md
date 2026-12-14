# Audit de nuit n°5 — nuit du 14 au 15/12/2026 (versions 1.36.0 à 1.40.0)

## Ce qui a été fait

### 1.36.0 — vos 8 réponses de la soirée
- Fiches dossier, groupage, tiers : la croix a disparu (avec réduire/agrandir). On ferme par Enregistrer ou Annuler (Échap).
- Article sans taux de TVA pour un client français : anomalie « Taux de TVA manquant », facture bloquée.
- Date de livraison avant l'enlèvement : refusée. Quantités, poids, mètres, volumes, palettes négatifs : refusés.
- Dossier débloqué après facturation : rappel de faire l'avoir + colonne « Débloqués (avoir à faire) » au suivi.
- Facturation d'un dossier ouvert par un collègue : elle passe toujours (votre décision). Imprimantes : par personne.
- Serveur : c'est vous qui publierez les mises à jour depuis votre PC ; l'installation du serveur prévient s'il manque
  de quoi le faire.

### 1.37.0 — paramétrage de la première connexion (votre demande)
- Tout compte qui n'est pas administrateur règle son compte à sa première connexion : coordonnées, taille des
  caractères, plannings affichés, imprimantes (CMR, étiquettes, manifeste). Ce n'est pas un tutoriel.
- « Plus tard » la fait revenir ; Fichier › « Paramétrer mon compte… » la rouvre ; Paramètres › Utilisateurs ›
  « Refaire le paramétrage » la fait revenir pour la personne choisie.

### 1.38.0 à 1.40.0 — audits de nuit (5 relectures en parallèle, puis corrections)
- Fenêtre de paramétrage : ne change plus rien que la personne n'a pas touché, s'ouvre après l'écran principal,
  ne peut pas écraser une correction de l'administrateur.
- Fiche passée en lecture seule : Annuler propose seulement d'abandonner (le « Oui » ne faisait rien).
- Sécurité : l'exception « facturation » du cadenas ne peut plus être déclenchée hors d'une vraie facturation ;
  règlements uniquement par les écrans prévus (contrôles impossibles à contourner) ; PDF d'une facture seulement à
  son émission.
- Facturation : anomalies « Pays du client inconnu (TVA) » et « N° de TVA intracommunautaire du client manquant » ;
  aperçu de facture sans taux de 20 % inventé ; montants au centime près ; **plusieurs avoirs partiels sur une
  même facture soldent maintenant la TVA au centime près** (avant, un centime pouvait rester dû) ; un avoir « sur le
  reste » reprend tout ce qui n'a pas encore été crédité.
- Dates : la base est toujours à l'heure de Paris (même après une restauration sur un serveur réglé autrement).
  Un test sautait entre minuit et une heure du matin : corrigé.
- Mises à jour : la base se met à jour **d'un seul bloc** (tout ou rien) ; jamais de logiciel ancien sur une base
  plus récente ; une base fermée par une restauration coupée est rouverte au lancement ; le lancement ne peut plus
  croiser une mise à jour. Nouvel essai automatique : une base remplie d'une version précédente reçoit la mise à
  jour sans erreur.
- Divers : suivi des factures plus rapide, plus de faux conflit sur une hausse gasoil, étapes de planning selon la
  règle propre au sens.

Tous les essais automatiques passent (340 règles métier, 276 essais base de données).

## Questions pour vous (métier)
1. **Dupliquer un dossier** : la copie garde les dates du dossier d'origine. Si vous changez seulement la date
   d'enlèvement (plus tard), la livraison se retrouve avant et l'enregistrement est refusé. Que doit faire la copie :
   garder les deux dates, les vider, ou décaler la livraison du même nombre de jours que l'enlèvement ?
2. **Rappel « faire l'avoir »** : il s'affiche à chaque enregistrement d'un dossier débloqué. Une seule fois (au
   premier enregistrement) suffit-il ?
3. **Premier numéro de facture** : par sécurité, personne ne peut changer le compteur des factures depuis le
   logiciel. Le jour du démarrage, le compteur doit-il reprendre la suite de Winfret (la reprise le règle toute
   seule) ou partir d'un numéro que vous choisirez ?
4. **Règlement saisi par erreur** : aujourd'hui on ne peut pas l'annuler. Qui doit pouvoir le faire (Compta seulement ?)
   et faut-il garder une trace de l'annulation (oui par défaut) ?
5. **Pour votre comptable** : factures hors Union européenne, la mention « art. 259-1 du CGI » est imprimée ; le
   fichier Factur-X les classe en catégorie « G » (exportation de biens). Pour une prestation de transport, la
   catégorie « O » (hors champ) serait peut-être plus juste. À lui faire confirmer.

## Reste à faire (technique, sans décision de votre part)
- Publication des versions : si GitHub refuse encore la publication (erreur 403 vue cette nuit sur la 1.38.0), il
  faudra vérifier les droits du dépôt (Settings › Actions › Workflow permissions : « Read and write »).
- Droits d'exécution par défaut des fonctions de la base (réglage hérité, sans risque aujourd'hui).
