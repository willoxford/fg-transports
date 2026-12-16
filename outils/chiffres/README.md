# Lecture des chiffres manuscrits (palettes Europe des CMR)

`entrainer_chiffres.py` fabrique `src/FgTransports.Domaine/Ressources/chiffres.bin`, les poids du petit réseau de
neurones utilisé par `LecteurChiffres` pour lire les nombres de palettes écrits dans les 4 cases de la CMR scannée.
Le programme FG Transports n'utilise que le fichier de poids : rien ne part sur internet.

## Données (jamais dans le dépôt)
- MNIST (chiffres manuscrits publics, Yann LeCun et Corinna Cortes, licence CC BY-SA 3.0) : les 4 fichiers
  `*-ubyte.gz` dans un dossier à part.
- Les polices Liberation du logiciel (`src/FgTransports.Documents/Polices`) pour les chiffres imprimés.

Le script ajoute des chiffres déformés (taille, pente, épaisseur, flou de scan), des « 1 » à crochet et des « 7 »
barrés (écriture française) et une classe « pas un chiffre » (ratures, tirets, barres, gribouillis).

## Réentraîner (Linux, Python 3 avec numpy et Pillow)
```bash
python3 -I outils/chiffres/entrainer_chiffres.py <dossier MNIST> src/FgTransports.Documents/Polices chiffres.bin
```
Le script affiche, pour plusieurs seuils de confiance, le taux d'erreur parmi les lectures jugées sûres. Copier ensuite
`chiffres.bin` dans `src/FgTransports.Domaine/Ressources/` et relancer les tests `PalettesCmrTests`.
La préparation des images (`Normaliser`) doit rester identique à `LecteurChiffres.Normaliser` en C#.
