# Batterie de tests « utilisateurs » — 11/12/2026 (version 1.17.1)

Chaque scénario rejoue une journée réelle sur une vraie base PostgreSQL, avec plusieurs personnes connectées en
même temps (exploitants, compta, Claude). Fichier : `tests/FgTransports.Donnees.Tests/ScenariosUtilisateursTests.cs`.

| # | Scénario | Résultat |
|---|----------|----------|
| 1 | Deux exploitants ouvrent le même dossier : le second est en lecture, aucune modification n'est écrasée | ✅ |
| 2 | Le PC d'un collègue plante, ou il change son mot de passe : la fiche est libérée | ✅ |
| 3 | Mois complet : hausse gasoil, % modifié, facture, avoir, retrait du client, remboursement | ❌ puis ✅ (corrigé) |
| 4 | Claude crée un dossier oublié, mais respecte les fiches ouvertes et les dossiers facturés | ✅ |
| 5 | Chacun ne fait que son métier (exploitant, compta, Claude) | ✅ |
| 6 | Nouvel employé : mot de passe provisoire, erreurs de saisie, blocage | ✅ |
| 7 | Avoir partiel remboursé en deux fois | ✅ |
| 8 | Deux factures lancées en même temps sur le même dossier : une seule passe | ✅ |
| 9 | Fiche tiers ouverte pendant que Claude fait des recherches | ✅ |
| 10 | Fausses manœuvres (supprimer un dossier facturé, refacturer, demandes floues à Claude) : refus clairs, rien de créé | ✅ |

## Anomalie trouvée et corrigée
Un dossier rouvert par un avoir gardait la ligne de hausse gasoil (999) de sa facture, même si le client avait été
retiré de la liste ou la hausse annulée. Corrigé (migration 0026) : le dossier rouvert suit la hausse en vigueur.

Suites complètes après correction : 189 tests base + 271 tests calculs, tous au vert.
