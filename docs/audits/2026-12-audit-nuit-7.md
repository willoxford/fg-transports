# Audit de nuit n°7 — nuit du 16 au 17/12/2026 (versions 1.46.0 à 1.56.0)

Cinq relectures en parallèle :
- les tiers, la téléphonie et l'export des documents ;
- la fiche dossier, les groupages et les listes ;
- la lecture des CMR scannées (signatures, palettes) ;
- la facturation et le suivi des factures ;
- les impressions et le paramétrage.

Ensuite, vérification de chaque point, corrections et tests. Tout est prêt en **1.57.0**, mais **pas encore publié** : la version contient un changement de la base (migration 0059). Elle attend votre accord (voir `AUDIT.md`).

## Ce qui a été fait

### Factures
- **Supprimer un avoir en mode test.** Les dossiers de l'avoir n'étaient rattachés à aucune facture : ils repartaient dans « À facturer » alors que la facture d'origine existait toujours. Risque : facturer deux fois. Maintenant, ils reviennent sur la facture d'origine. Si un dossier a déjà été refacturé depuis l'avoir, la suppression est refusée.
- **Affichage de la TVA dans « À facturer ».** Une ligne à prix 0 faisait afficher une TVA qui n'existe pas. Elle ne compte plus.
- **Compteur des relances.** Il ne suivait pas en direct les changements faits par un collègue. C'est corrigé.

### CMR scannées et palettes
- **Deux pages scannées avec le même nom de fichier** s'écrasaient l'une l'autre. Chaque page a maintenant un nom unique.
- **Une page illisible arrêtait tout le rangement.** Elle est maintenant mise de côté, et la liste des pages illisibles s'affiche à la fin.
- **Signatures vues sur une page vierge.** Une CMR scannée un peu réduite (95 à 97 %) faisait croire à une signature. La lecture se cale maintenant sur les traits imprimés de la CMR.
- **Palettes non enregistrées.** Si l'enregistrement des palettes échouait, rien ne le disait. La page l'indique maintenant : « palettes non enregistrées : saisissez-les dans le dossier ».
- **Dossier archivé entre-temps.** La CMR y était quand même rangée. C'est maintenant refusé, avec le motif.
- **« Palettes à vérifier ».**
  - Une case laissée vide comptait pour 0. Il faut maintenant taper un nombre.
  - Deux personnes qui validaient le même dossier en même temps pouvaient s'écraser. La seconde reçoit maintenant un message.
  - Quand la lecture est identique à ce qui était imprimé, le doute est bien effacé.
- **« Anomalie CMR »** ne se mettait pas à jour en direct. C'est corrigé.

### Fiche dossier, groupages, listes
- **TVA d'une ligne.** Quand on changeait l'article d'une ligne, la TVA de l'ancien article restait. Elle suit maintenant le nouvel article.
- **Emballage désactivé.** Un dossier qui en contenait un calculait un mauvais métrage. C'est corrigé.
- **« Enlever de tous les groupages ».** Si un collègue groupait le dossier pendant que la fenêtre « Attention » était ouverte, le nouveau groupage était retiré sans avoir été montré. Maintenant, on reçoit un message et on recommence.
- **Liste des dossiers.** Le message « liste tronquée » pouvait être faux après deux recherches rapides. C'est corrigé.

### Tiers, téléphone, export
- **Dupliquer un tiers sans le droit « comptabilité ».** C'était refusé. C'est maintenant possible : les réglages comptables repartent des valeurs de départ.
- **Lien d'appel (Webex, téléphone).** Un réglage mal tapé pouvait lancer un autre programme. Seuls les vrais liens d'appel sont acceptés.
- **Numéros de téléphone.** Le « (0) » après +33 et les champs qui contiennent deux numéros sont maintenant bien gérés.
- **Facturation électronique.** Une adresse de vente vide était utilisée à la place de l'adresse d'achat. C'est corrigé.
- **Export des documents.**
  - Un fichier bloqué (ouvert ailleurs, droits) arrêtait tout. Il est maintenant listé dans le LISEZ-MOI, et l'export continue.
  - Un numéro de facture avec « / » perdait une partie de son nom.
  - Les noms interdits par Windows (CON, NUL…) et les noms trop longs sont corrigés.
  - L'ancien ZIP n'est remplacé qu'une fois le nouveau terminé.

### Paramétrage et impression
- **« Tout décocher » dans les types de compte.** On pouvait retirer le dernier type administrateur et ne plus pouvoir entrer. C'est maintenant refusé.
- **Case à cocher.** Un clic sur une case puis Échap perdait le clic. C'est corrigé.
- **Textes trop longs** sur les étiquettes, les confirmations et les PDF. Ils étaient coupés sans prévenir. La police se réduit maintenant jusqu'à ce que le texte tienne.

### Tests
- 450 tests du domaine et 368 tests sur une vraie base PostgreSQL, tous réussis.
- Les nouveaux tests sont dans `AuditNuit7Tests`, `TelephonieTests`, `ExportDocumentsTests` et `SignaturesCmrTests`.

## Questions pour vous (métier)
1. **Dupliquer un tiers.** Faut-il recopier ses réglages comptables : délai, mode de règlement, comptes ? Et ses adresses de facture électronique, alors que le SIREN est vidé ?
2. **« Confirmé par ».**
   - L'envoi par mail ouvre seulement un brouillon : cela suffit-il pour compter comme confirmé ?
   - Faut-il l'effacer quand on change de sous-traitant ?
   - La confirmation d'un groupage vaut-elle pour ses dossiers ?
3. **Changer le donneur d'ordre d'un dossier.** Faut-il remplacer les lignes et prix par défaut ? Et demander avant d'effacer des lignes tapées à la main ?
4. **TVA d'une ligne.** Peut-on la forcer à la main, ligne par ligne, ou doit-elle toujours suivre l'article ?
5. **Export des factures clients.** Qui a le droit de le faire ?
6. **Palettes.**
   - Une case vide à la vérification vaut-elle 0, ou faut-il toujours taper un nombre ?
   - Saisir des palettes sur un dossier déjà facturé : c'est acceptable ?
   - Créer une grille de palettes ne demande que le droit de modifier les dossiers : c'est voulu ?
7. **Relances.** Le compteur compte les lettres de relance, pas les factures. C'est bien ce que vous voulez voir ?
8. **Paramétrage.** Décocher « Utilisé » fait disparaître la ligne de la liste : c'est voulu ?
9. **CMR d'un autre modèle.** Elle part toujours en « Anomalie » : c'est voulu ?
10. **Avoir partiel.** Comment refacturer le hayon seul après un avoir partiel ?
11. **Supprimer une facture de test.** Faut-il le refuser si la facture a déjà été envoyée ou exportée ?
12. **Clients hors Union européenne.** Faut-il écrire « Exonéré » ou « TVA non applicable » sur la facture ?

## Reste à faire (technique, sans décision de votre part)
- Avoirs repris de Winfret : ils sont lus comme portant sur le dossier entier.
- Changer de lot dans « Palettes à vérifier » perd ce qui était tapé et pas encore validé.
- Les nombres « imprimés » sont relus sur la grille actuelle, pas sur celle de l'impression.
- Nettoyer les fichiers temporaires des CMR scannées.
- Centrage vertical des étiquettes : il est recalculé trop souvent.
