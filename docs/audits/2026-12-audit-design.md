# Audit design — FG Transports 1.11.0 (décembre 2026)

Audit visuel statique de l'interface WPF (`src/FgTransports.Client` : thème `Themes/Styles.xaml`, écrans `Vues/`, contrôles).
Contrastes calculés selon la formule WCAG 2.2 sur les vraies valeurs de couleur. Les corrections sont dans la version 1.11.1.

## Bilan
**Note : 8/10.** La charte est cohérente : une palette nommée (bleu FG, accent ambre, rouge / ambre / vert d'état
avec leurs fonds), une seule famille d'icônes (Segoe Fluent / MDL2), des boutons principaux pleins et secondaires
neutres, le bouton de suppression rouge et séparé, des statuts qui montrent toujours la couleur ET le libellé, et une
taille de texte réglable. Les défauts trouvés sont des écarts ponctuels à la charte.

- **Premier regard :** le bandeau bleu puis le bouton principal de chaque fenêtre — c'est le bon ordre.
- **Ordre de lecture :** clair (bandeau, barre d'outils, liste ou fiche, barre d'état).
- **Bruit visuel :** faible.

## Constats et corrections

| N° | Gravité | Constat | Correction (1.11.1) |
|---|---|---|---|
| D1 | Important | Tiers inactifs en gris `#8A94A3` : contraste 3,07:1 sur blanc, 2,38:1 sur la ligne survolée (minimum 4,5:1). | Couleur du thème « TexteDiscret » `#5C6878` : 5,67:1 sur blanc, 4,39:1 au survol, en italique comme avant. |
| D2 | Important | Voyant « temps réel » coupé en rouge `OrangeRed` sur le bandeau bleu : 2,4:1 (minimum 3:1 pour un voyant). Son info-bulle disait toujours « actif ». | Rouge clair `#FFB3A7` : 4,8:1. L'info-bulle indique « Liaison interrompue : reconnexion en cours… ». Le texte de la barre d'état reste là (pas d'information par la couleur seule). |
| D3 | Important | Numéro de version de l'écran de connexion en `#9FB6D6` 11 pt sur le bleu : 3,98:1. | `TexteSurPrimaire` `#C8D8EE` (5,7:1) en 12 pt. |
| D4 | Amélioration | 9 couleurs écrites directement dans les écrans au lieu de la palette (`#6B7684`, `#8A94A3`, `#B42318`, `#FDECEC`, `#F7FAFE`, `#C8D8EE`, `#9FB6D6`, `#7FE39A` et une couleur dans le code). | Toutes remplacées par des couleurs nommées du thème (nouvelles : `TexteSurPrimaire`, `VoyantOk`, `VoyantKo`, `FondMisEnAvant`). Il ne reste qu'un voile blanc transparent sur le bandeau. |
| D5 | Amélioration | Textes à 11 pt (étiquettes CA / Coût / Marge / Mètres linéaires, « créé par… », jours du calendrier, type dans la recherche) : trop petits pour une lecture prolongée et en dessous de l'échelle du thème. | Minimum porté à 12 pt partout. |
| D6 | Important (accessibilité) | Boutons de la barre d'outils et tuiles de l'accueil : aucun repère quand on y arrive au clavier (Tab). | Cadre bleu de 2 px au focus clavier, comme les autres boutons et les champs. |

## Contrastes vérifiés

| Élément | Texte | Fond | Rapport | AA |
|---|---|---|---|---|
| Texte courant | `#1C2430` | `#F3F5F9` | 14,3:1 | Oui |
| Texte discret | `#5C6878` | `#FFFFFF` | 5,7:1 | Oui |
| Bouton principal | `#FFFFFF` | `#1B4F8C` | 8,3:1 | Oui |
| Onglet actif | `#1B4F8C` | `#E9F0FA` | 7,2:1 | Oui |
| Bandeau danger | `#B42318` | `#FDECEA` | 5,8:1 | Oui |
| Bandeau alerte | `#8A5A00` | `#FFF6DB` | 5,5:1 | Oui |
| Bandeau succès | `#1E7B34` | `#E7F5EA` | 4,7:1 | Oui |
| Texte sur l'accent | `#1C2430` | `#F2A900` | 7,8:1 | Oui |
| Tiers inactif (avant → après) | `#8A94A3` → `#5C6878` | `#FFFFFF` | 3,1 → 5,7:1 | Non → Oui |
| Voyant coupé (avant → après) | `OrangeRed` → `#FFB3A7` | `#1B4F8C` | 2,4 → 4,8:1 | Non → Oui |
| Version, connexion (avant → après) | `#9FB6D6` → `#C8D8EE` | `#1B4F8C` | 4,0 → 5,7:1 | Non → Oui |

L'ambre `#F2A900` n'est jamais utilisé pour du texte sur fond clair (2,0:1) : il sert de fond ou de cadre seulement. À garder ainsi.

## Pistes pour plus tard (non faites)
1. Les tailles fixes (12, 14, 16 pt) ne suivent pas le réglage « Taille du texte » ; on pourrait les rendre proportionnelles.
2. Pas de thème sombre : rien à vérifier pour l'instant.
