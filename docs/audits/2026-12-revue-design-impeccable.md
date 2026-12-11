# Revue de design des écrans — décembre 2026 (version 1.25.0)

Méthode : « critique » du guide Impeccable (évaluation A seule : le logiciel est une application Windows, l'outil
automatique de détection et les captures en navigateur ne s'appliquent pas). Lecture des écrans dans le code (XAML),
sans affichage réel : tout est à confirmer sur le PC (`--verifier-ecrans`, écran 1366×768).
Écrans revus : styles communs, fenêtre principale, Accueil, Dossiers, fiche dossier, Plannings, Tiers, À facturer,
Suivi des factures.

## Note globale : 28 / 40 (heuristiques de Nielsen)

| # | Critère | Note |
|---|---|---|
| 1 | On voit ce qui se passe | 3 |
| 2 | Langage du métier | 3 |
| 3 | Liberté d'annuler, de revenir | 3 |
| 4 | Cohérence entre écrans | 2 |
| 5 | Prévention des erreurs | 3 |
| 6 | Reconnaître plutôt que se souvenir | 3 |
| 7 | Rapidité pour les habitués | 3 |
| 8 | Sobriété | 2 |
| 9 | Messages d'erreur utiles | 3 |
| 10 | Aide | 3 |

Points forts : couleurs bien contrastées pour le texte ; saisie au clavier très travaillée (Entrée = champ suivant,
raccourcis de dates, Ctrl+D, F2) ; verrous et modifications des collègues annoncés en clair.

## Corrigé dans la version 1.25.0

| Réf. | Problème | Correction |
|---|---|---|
| F2 | Sur un portable, la fenêtre dossier (880 px) dépasse de l'écran : titre et boutons inaccessibles | Toute fenêtre est ramenée dans l'écran |
| F9 | Texte agrandi (Ctrl +) : lignes des tableaux coupées | Hauteur des lignes qui suit le texte |
| F21 | Pastilles de statut : texte blanc peu lisible sur vert ou orange | Noir ou blanc selon le meilleur contraste (testé) |
| F19, F20 | Repère du clavier peu visible (bouton, onglets, cases) | Anneau foncé autour du bouton, cadre jaune sur l'onglet, trait bleu sur les cases |
| F22 | Contour des champs presque invisible ; « jj/mm/aaaa » trop pâle | Contour plus foncé, indication plus lisible |
| F6 | Champs non modifiables qui ressemblent à des champs modifiables | Gris plat sans contour, curseur normal |
| F7 | Tableaux modifiables : on ne voit pas la case active | Case active encadrée en bleu |
| F8 | Ombre des cartes : texte moins net, défilement ralenti | Ombre retirée des cartes |
| F1 | Onglets sur deux rangées qui échangent leur place au clic | Onglets plus serrés, plus d'échange de rangées |
| F24 | Montants alignés à gauche | Toutes les colonnes de chiffres à droite (74 colonnes) |
| F25 | « Générer les factures » noyé au milieu de 7 boutons | Groupe à droite : Quinzaine, Aperçu, puis Générer |
| F13 | Bandeau « dossier bloqué » rouge ici, orange ailleurs | Orange partout (rouge = erreurs) |
| F14, F16 | Deux boutons principaux dans la fiche tiers ; survol perdu dans la liste des tiers | Corrigés |
| F18 | Bouton grisé (droits) sans explication | L'infobulle s'affiche même grisé |

## Reste à faire (prochaines versions)

- F5 : listes déroulantes au même dessin que les champs (modèle complet, à tester sur le PC).
- F3, F4 : bandeau du haut et barre d'outils plus bas pour gagner 4 à 5 lignes de tableau ; à montrer avant.
- F10 : titres qui grandissent avec le texte (Ctrl +).
- F11 : ordre de saisie au clavier dans le dossier (dates et référence d'enlèvement plus tôt) — **question à Ludovic** :
  dans quel ordre tapez-vous un dossier dans Winfret ?
- F17 : message « Aucune ligne avec ces filtres » et « Chargement… » dans les tableaux.
- F23 : infobulle en clair sur les entêtes Winfret (DO_Code, Date_C, MetreL…).
- F26, F27, F28 : textes d'aide repliables, actions du Suivi des factures groupées, filtres « plus de filtres ».
- F29 à F32 : petits détails (statut en double dans le dossier, « Ce qui arrive » → « Nouveautés », tuiles sans
  animation, vraies icônes).
- Gros chantiers, à décider avec Ludovic : un accueil « à faire aujourd'hui » ; une seule façon de naviguer (menus,
  barre d'outils, onglets et tuiles font aujourd'hui doublon) — **question** : quels écrans servent tous les jours ?
