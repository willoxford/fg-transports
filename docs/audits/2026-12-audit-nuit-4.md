# Audit de nuit n°4 — 14/12/2026 (version 1.35.0)

Demande de Ludovic : cohérence des données, design et ergonomie, sécurité du travail à plusieurs (cadenas sur toute
modification), tout rendre paramétrable, préparer le serveur, fermer les fiches seulement par Enregistrer ou Annuler.
Quatre relectures indépendantes (cohérence, travail à plusieurs, paramétrage + serveur, ergonomie), puis corrections.

## Corrigé en 1.35.0
| Sujet | Correction |
|---|---|
| Cadenas | Toute action venue d'un poste respecte le verrou (statut, planning, groupage, CMR jointe, hausse gasoil, archivage, fusion) ; seule la facturation passe (décision du 11/12). |
| Coupure réseau | Signe de vie des fiches ouvertes : verrous coincés libérés, main perdue signalée (lecture seule), prise de main impossible → lecture seule. |
| Écrasements | Version contrôlée sur la hausse gasoil, la suppression de grille, l'affectation d'une traction. |
| Livré annulé | Statut remis avant LIVRÉ : le dossier sort de À facturer. |
| Étapes en double | Une étape par nature, règle en double refusée. |
| Totaux gasoil | Toujours recalculés. |
| Groupages | Nature figée dès qu'il y a des lots, pas de lot d'une autre nature, chauffeur retiré proprement, suppression sans laisser d'étapes en l'air. |
| Protections | Instructions rapides utilisées, numérotation des factures, codes porteurs de règles, factures sous-traitants en double. |
| Fermeture des fiches | Croix grisée, « Annuler (Échap) ». |
| Fluidité | Sélection/tri gardés en temps réel, un seul rechargement groupé, plus de fenêtres d'erreur en boucle, double-clic fiable, Entrée ouvre, confirmation avant d'abandonner une saisie. |
| Paramétrage | Ordre logique, alerte CMR réglable, textes d'aide à jour. |
| Serveur | Un seul réglage (« Passer au serveur ») avec retour arrière ; pg_hba, pare-feu, SSL, partage en lecture seule, chemin réseau des documents. |

## Reste à faire (proposé, pas fait cette nuit)
- Natures d'étape (RAMASSE, TRACTION…) dans une table paramétrable (libellés, couleurs).
- Textes imprimés encore fixes (réserves CMR, mention gasoil, formule de relance) → paramètres, avec le texte actuel par défaut.
- « Paramètres divers » : contrôle du type de valeur (oui/non, heure, nombre) et rangement par section.
- Statut FACTURÉ repéré par son code : case « marque facturé » à ajouter.
- Taux de TVA par défaut (20 %) quand un article n'en a pas : à transformer en alerte.
- Écran d'administration « fiches ouvertes / forcer la libération ».
- Menus en double (Nouveau dossier, Nouveau tiers) : laissés comme Winfret.

## Questions pour Ludovic
1. La facturation doit-elle elle aussi attendre qu'un dossier soit fermé (aujourd'hui non, décision du 11/12) ?
2. Le jour du passage au serveur, qui publie les mises à jour : vous (il faudra le mot de passe d'administration de la
   base du serveur) ou le prestataire ?
3. Croix grisée (on voit encore la croix, elle ne fait rien) : cela vous va, ou faut-il qu'elle disparaisse
   complètement (on perd alors aussi les boutons réduire/agrandir de ces fenêtres) ?
