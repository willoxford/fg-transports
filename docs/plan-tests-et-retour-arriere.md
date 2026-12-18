# Plan de tests face à Winfret, sauvegardes et retour arrière

*Rédigé le 18/12/2026 (version 1.58.0), à la demande de Ludovic. Il complète `docs/plan-mise-en-service.md` (étapes 5 à 7)
et `docs/exploitation.md` (comment sauvegarder et restaurer).*

## En bref

1. **Chaque version** est vérifiée automatiquement avant d'arriver sur votre PC : plus de 900 tests, dont l'essai
   « catastrophe » (PC perdu, tout réinstallé, sauvegarde restaurée, données identiques).
2. **Le 18/12/2026, les 3 vrais exports Winfret** (92 072 dossiers, 2020 à 2026) ont été repris dans une base d'essai
   jetable : **aucun écart** avec Winfret sur le chiffre d'affaires, les coûts, la marge, les poids, les mètres
   linéaires et les quantités, dossier par dossier.
3. **Avant la bascule**, on fait tourner les deux logiciels côte à côte et on compare chaque soir, puis deux quinzaines de
   facturation à blanc. La règle : **zéro écart**, sinon on ne bascule pas.
4. **Si FG Transports ne tient pas après la bascule**, Winfret reprend la main en une journée, en suivant la partie C.

---

## A. Les tests de non-régression face à Winfret

« Non-régression » veut dire : ce qui donnait le bon résultat hier le donne encore aujourd'hui.

### Niveau 1 — Automatique, à chaque version (rien à faire pour vous)

| Ce qui est vérifié | Où |
|---|---|
| Les calculs repris de Winfret : poids taxable (1,20 ml → 1 200 kg), mètres linéaires (80x120 = 0,40 ml), CO2 (997 km, indice 86, 520 kg → 44,5858 kg), marge = vente − achat | `tests/FgTransports.Domaine.Tests/DossiersTests.cs`, `ComparaisonWinfretTests.cs` |
| Facturation : TVA, arrondis, avoirs, quinzaine, hausse gasoil, règlements | `FacturationTests`, `GasoilTests`, `ReglementEtRetardTests`, `ParcoursCompletTests` |
| Une facture émise ne se modifie jamais ; la base Winfret n'est jamais modifiée | `GardeFousDepotTests` |
| La reprise des exports Winfret : totaux identiques à ceux que Winfret écrit en bas de chaque fichier, rapport de contrôle par année | `RepriseExportsTests` |
| Installer, sauvegarder, mettre à jour, revenir en arrière, restaurer, catastrophe | intégration continue sous Windows |

Une version dont un seul test échoue **n'est pas publiée** : « Mettre à jour » ne la voit jamais.

### Niveau 2 — Sur les vrais exports Winfret

Fait le 18/12/2026 dans une base d'essai jetable (effacée ensuite ; aucune donnée réelle n'est entrée dans le dépôt) :

| Contrôle | Winfret | FG Transports | Écart |
|---|---|---|---|
| Dossiers lus / repris | 92 072 | 92 072 | 0 |
| Tiers lus / repris | 19 568 | 19 568 | 0 |
| CA HT par année, de 2020 à 2026 | total de chaque année | identique, année par année | 0,00 € |
| Coût (achats) des dossiers, là où Winfret en a un | total | identique | 0,00 € |
| Marge, dossier par dossier | — | vente − achat | 0 dossier en écart |
| Poids, mètres linéaires, quantités | — | — | 0 dossier en écart |

À savoir : dans ces exports, le coût d'achat n'est rempli que sur une petite partie des dossiers. « Aucun écart sur
les coûts et la marge » veut donc dire « FG Transports reprend exactement ce que Winfret contient » ; la marge réelle
(avec les factures des sous-traitants) se vérifiera pendant le côte à côte.

À refaire **la veille de la bascule** avec la dernière reprise (étape 6.2 du plan de mise en service) : l'écran Reprise
affiche le même rapport de contrôle. Tout écart se corrige avant de basculer.

Ce que la comparaison ne couvre pas encore : les **factures** et les **règlements** de Winfret (les exports ne les
contiennent pas). Ils seront comparés quand Abacom aura donné l'accès en lecture seule à la base (tâche 1.4), puis par la
facturation à blanc ci-dessous.

### Niveau 3 — Les deux logiciels côte à côte (étape 5 du plan de mise en service)

**Journée témoin (dès maintenant, avec de fausses données) :** refaire dans FG Transports le travail d'une vraie journée
de Winfret (tâche 1.5). Chaque différence de fonctionnement est notée dans `docs/retours/`.

**Pilote (2 à 4 semaines) :** une ou deux personnes saisissent aussi leurs dossiers dans FG Transports. Chaque soir :

| On compare | Comment |
|---|---|
| Les dossiers du jour | même nombre, mêmes clients, mêmes références d'enlèvement |
| Les plannings du lendemain | mêmes enlèvements et livraisons, mêmes chauffeurs |
| Les prix | même prix de vente et d'achat par dossier |
| Les palettes Europe | même solde par client |

**Facturation à blanc (2 quinzaines) :** la facturation est faite dans les deux logiciels ; seules les factures Winfret
partent chez les clients. On compare, client par client : nombre de factures, total HT, TVA, TTC, lignes de hausse gasoil.

**Règle de passage : zéro écart sur deux quinzaines.** Un écart = on cherche la cause, on corrige, on recommence la
quinzaine.

---

## B. Les sauvegardes

| Ce qui existe | Détail |
|---|---|
| Sauvegarde automatique | 3 fois par jour (12:30, 18:00, 02:00), pendant que tout le monde travaille, sans rien bloquer |
| Copie de sécurité | sur un autre disque ou un NAS (réglage « Copie de sécurité ») ; plus tard chez OVH (étape 4.5) |
| Conservation | 30 jours (réglable) |
| Avant chaque mise à jour | une sauvegarde complète, et « Revenir à la version précédente » remet version **et** données |
| Preuve que ça marche | l'essai « catastrophe » refait à chaque version (PC perdu → réinstallation → restauration → données identiques) |
| **Nouveau (1.58.0)** | bandeau rouge chez les administrateurs si **aucune sauvegarde n'a réussi depuis 26 heures** (service arrêté, PC éteint, disque plein). Réglable dans Paramètres > Sauvegardes |

**À faire une fois par mois, à partir de l'installation sur le serveur (5 minutes) :** restaurer la dernière sauvegarde
sur un PC d'essai et ouvrir trois dossiers récents. Une sauvegarde qu'on n'a jamais restaurée n'est pas une sauvegarde.

---

## C. Le plan de retour arrière vers Winfret

Pendant **au moins un an après la bascule**, Winfret reste installé, à jour et sous contrat Abacom (étape 7).

### Quand revenir sur Winfret

Ludovic décide. Le retour se justifie seulement si l'un de ces cas dure **plus d'une journée de travail** malgré l'aide :
- FG Transports ne démarre plus sur la plupart des postes, ou la base est perdue sans sauvegarde utilisable ;
- les factures ne peuvent pas être émises à la date prévue ;
- les plannings du lendemain ne peuvent pas être sortis.

Un incident plus court se règle par « Revenir à la version précédente » ou « Restaurer une sauvegarde », sans quitter
FG Transports.

### Comment revenir (une journée)

| Étape | Quoi | Qui |
|---|---|---|
| 1 | Arrêter toute saisie dans FG Transports ; faire « Sauvegarder » | Ludovic |
| 2 | Sortir de FG Transports la liste des dossiers **non facturés** et des groupages en cours (liste des dossiers, filtre « Tout », export Excel) | Exploitation |
| 3 | Ressaisir ces dossiers dans Winfret, en commençant par ceux qui roulent le lendemain | Exploitation |
| 4 | Les factures déjà émises par FG Transports **restent valables** (elles ne se modifient jamais) : on les suit et on les relance depuis FG Transports, qui reste ouvert en consultation | Compta |
| 5 | Reporter dans Winfret les soldes de palettes Europe par client, depuis l'écran Palettes de FG Transports | Exploitation |
| 6 | Noter la cause ; on ne rebascule qu'après correction et une nouvelle quinzaine à blanc | Ludovic et Claude |

### Questions métier à trancher avant la bascule (pas maintenant)

1. Si on revient sur Winfret, à quel numéro reprend la facturation de Winfret, pour que la suite des numéros reste
   continue entre les deux logiciels ? (à voir avec votre comptable)
2. Pendant la période de secours, faut-il une petite reprise régulière des dossiers de FG Transports vers Winfret (par
   exemple chaque semaine), pour réduire la ressaisie en cas de retour ? Ce serait une **écriture dans Winfret**, ce
   que les règles du projet interdisent aujourd'hui : il faudrait votre accord écrit et celui d'Abacom.
