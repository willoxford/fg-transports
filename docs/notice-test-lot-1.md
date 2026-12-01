# Notice de test — Lot 1 (socle)

Cette notice vous guide pour essayer le lot 1 sur **un seul PC**, avec des données d'exemple.
Comptez environ 1 heure. Notez tout ce qui vous surprend : c'est le but du test.

## Ce que contient le lot 1
- connexion avec identifiant et mot de passe personnels ;
- **tiers** : liste, recherche instantanée, fiche complète, code proposé automatiquement, alerte doublons, fusion ;
- **paramètres** : agences, société, utilisateurs, droits, emballages (ml), articles, TVA, véhicules, numérotations,
  sauvegardes… ;
- journal de tout ce qui est fait ;
- temps réel entre postes ; aucune modification écrasée sans prévenir ;
- sauvegardes programmables qui ne bloquent personne ; mise à jour automatique des postes.

Les onglets D-ROUTE, G-ROUTE, Plannings, facturation… sont grisés : ils arrivent aux lots suivants.

## 1. Installer l'essai (15 minutes)
1. Installez **PostgreSQL 16** : https://www.postgresql.org/download/windows/ → « Download the installer ».
   Gardez les choix proposés. **Notez le mot de passe** demandé pour le compte `postgres`.
2. Décompressez le kit `FgTransports-1.0.0-kit.zip` (clic droit > Extraire tout).
3. Clic droit sur **`Installer-Essai.cmd`** > **Exécuter en tant qu'administrateur**.
   - Si Windows affiche « Windows a protégé votre ordinateur » : *Informations complémentaires* > *Exécuter quand même*
     (le logiciel n'est pas encore signé numériquement).
   - Donnez le mot de passe de `postgres`.
4. À la fin, un raccourci **FG Transports** est sur le bureau.

Comptes d'essai (mot de passe pour tous : **essai2026**) :

| Identifiant | Type de compte |
|---|---|
| LUDOVIC | Administrateur |
| COLINE | Compta |
| FREDDY | Secrétariat |
| JORDAN | Exploitation (Mazères) |
| FLORIAN | Exploitation (Lesquin) |

## 2. Les tiers
1. Connectez-vous en **JORDAN**. L'onglet **Tiers** s'ouvre.
2. Tapez `beade` dans *Rechercher* : la liste se filtre pendant la frappe. Essayez aussi une ville, un code postal.
3. **Ctrl+K** place le curseur dans la recherche, depuis n'importe où.
4. Double-cliquez sur un tiers (ou **F2**, ou **Entrée**) : la fiche s'ouvre dans sa propre fenêtre. Ouvrez-en une
   deuxième : les deux restent utilisables en même temps.
5. **Créer un tiers** (bouton *Ajouter* ou touche **Inser**) :
   - tapez la raison sociale `SARL TRANSPORTS DURAND`, le code postal `33000`, la ville `Bordeaux` :
     le code **DURAN33BOR** est proposé (la forme juridique « SARL » est ignorée) ;
   - **Entrée** passe au champ suivant, **Ctrl+S** enregistre, **Échap** ferme ;
   - recréez le même tiers : le code proposé devient **DURAN33BOR1**.
6. **Doublons** : créez `BEADE TRANSPORTS` à `47450 Colayrac-Saint-Cirq` : un bandeau jaune signale les tiers
   ressemblants. À l'enregistrement, le logiciel demande confirmation.
7. Essayez un tiers **étranger** : `DUPONT`, `7000`, `Mons`, pays Belgique → **DUPON70MON**.
8. Une fiche sans code postal ou sans ville est refusée ; un SIREN ou un n° de TVA faux affiche un **conseil** (sans bloquer).
9. Clic droit sur l'en-tête d'une colonne : masquer, afficher, **regrouper**, **Enregistrer le modèle** (votre
   disposition est gardée pour vous). Déplacez et élargissez les colonnes à la souris.
10. *Export Excel* : la liste affichée (filtrée) part dans un classeur Excel.

## 3. Droits
1. En **JORDAN**, ouvrez une fiche : l'onglet **RIB** n'existe pas. Le bouton *Fusionner* non plus.
2. Déconnectez-vous (menu en haut à droite > Quitter), reconnectez-vous en **COLINE** : l'onglet RIB est là.
   Ajoutez un RIB (essayez un IBAN faux : un conseil apparaît).
3. En **LUDOVIC** : *Paramètres > Droits par type de compte*. Donnez le droit RIB à l'Exploitation, enregistrez,
   reconnectez-vous en JORDAN : l'onglet RIB apparaît. (Remettez ensuite le réglage d'origine.)

## 4. Fusion de deux tiers (LUDOVIC)
1. Dans la liste, sélectionnez **BEADE47COL** et **BEADE47COL1** (Ctrl+clic), puis bouton *Fusionner deux tiers…*.
2. Vérifiez lequel est conservé (bouton *Inverser* sinon), puis *Fusionner*.
3. Le doublon disparaît de la liste (case *Afficher les inactifs et fusionnés* pour le revoir).

## 5. Temps réel et modifications simultanées
Pour cet essai, lancez **deux fois** le logiciel sur le même PC (deux raccourcis), avec deux comptes différents.
1. Dans le premier, modifiez le téléphone d'un tiers et enregistrez : la liste du second se met à jour seule.
2. Ouvrez la **même fiche** dans les deux : un bandeau indique « aussi ouverte par… ».
3. Modifiez-la des deux côtés et enregistrez les deux : le second est **prévenu** et rien n'est écrasé.

## 6. Paramètres (LUDOVIC)
- *Emballages* : changez le ml d'une palette, ajoutez un emballage, enregistrez.
- *Articles*, *Taux de TVA*, *Véhicules*, *Numérotations* (le prochain numéro de dossier, pour continuer après Winfret).
- *Utilisateurs* : créez un utilisateur, puis *Mot de passe…* pour lui donner un mot de passe provisoire.
  À sa première connexion, il doit choisir son propre mot de passe.
- *Société* : vérifiez les mentions (voir la question sur le SIRET dans le message qui accompagne ce lot).
- Taille du texte : **Ctrl +** et **Ctrl −** (gardée pour vous).

## 7. Journal (LUDOVIC)
Onglet **Journal** : chaque création, modification, suppression, connexion, export et fusion, avec l'auteur et l'heure.
Cliquez sur une ligne pour voir le détail (valeur avant / après). Personne ne peut modifier le journal.

## 8. Sauvegardes (LUDOVIC)
1. *Paramètres > Sauvegardes* : horaires (par exemple `12:30 ; 18:00 ; 02:00`), dossier, durée de conservation.
2. Cliquez **Sauvegarder maintenant**, continuez à travailler : rien ne se fige. Dans la minute, une ligne « Réussie »
   apparaît dans l'historique, avec la taille du fichier.
3. Pour voir l'alerte d'échec : mettez un dossier impossible (par exemple `Z:\rien`), *Sauvegarder maintenant* :
   un bandeau rouge apparaît en haut. Remettez le bon dossier (`C:\FgTransports-Essai\Sauvegardes`).

## 9. Vos retours
Pour chaque point : **ça va / ça ne va pas / remarque**. En particulier :
- la proposition du code tiers vous convient-elle dans les cas réels ?
- manque-t-il des champs dans la fiche tiers ?
- les noms des droits sont-ils clairs ?
