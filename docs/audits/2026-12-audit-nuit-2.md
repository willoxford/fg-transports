# Audit de nuit n°2 — 10 décembre 2026 (version 1.13.0)

Deuxième relecture complète, en quatre parties :
1. une contre-relecture des corrections de la version 1.12.0 ;
2. la sécurité, le paramétrage et le temps réel ;
3. les palettes, la hausse gasoil, les statistiques et les documents imprimés ;
4. la reprise Winfret.

Chaque défaut retenu a été vérifié dans le code. Il a été corrigé puis couvert par un test automatique quand c'est possible : 31 cas de test ont été ajoutés.

Bilan : **51 constats**.
- 40 sont corrigés.
- 8 ne sont pas corrigés, pour une raison donnée dans le tableau.
- 3 sont des questions pour Ludovic.

Aucun ne touche la base Winfret, qui reste lue en lecture seule.

Légende : ✅ corrigé · ⏸ non corrigé (raison donnée) · ❓ question métier pour Ludovic

---

## 1. Contre-relecture des corrections de la version 1.12.0

| # | Défaut | Conséquence possible | État |
|---|---|---|---|
| R1 | Avoir total sur une facture qui a aussi une ligne sans dossier (ligne libre, facture reprise de Winfret) | l'avoir est refusé avec une erreur technique | ✅ les lignes sans dossier sont créditées, et seuls les vrais dossiers repassent « à facturer » |
| R2 | Le fuseau horaire « Europe/Paris » n'était jamais réglé sur la base, faute de droits suffisants | une date « du jour » pouvait être fausse la nuit (échéances, dates de facture) | ✅ le réglage est fait avec le compte administrateur, et refait après chaque restauration |
| R3 | Une restauration ne remettait pas les réglages de la base (fuseau, accès fermés au public) | réglages perdus après un retour arrière | ✅ ils sont remis à chaque restauration |
| R4 | Si la remise en état automatique après une mise à jour interrompue échouait, tous les boutons échouaient à leur tour | logiciel bloqué, sans issue | ✅ le message dit quelle sauvegarde remettre. « Restaurer une sauvegarde » débloque la situation |
| R5 | Mise à jour interrompue sans sa sauvegarde : l'incident était oublié sans rien dire | base à moitié transformée sous l'ancienne version | ✅ refus clair, avec la marche à suivre |
| R6 | « Lancer » pendant une mise à jour pouvait défaire la mise à jour en cours | version manquante, ou base et logiciel désaccordés | ✅ un verrou empêche de lancer pendant une mise à jour ou un retour arrière |
| R7 | Restauration d'une ancienne sauvegarde : l'échange avec la base actuelle se faisait **avant** la mise à niveau, et il y avait un instant sans base | si la mise à niveau échouait, les données actuelles n'étaient plus en place | ✅ la mise à niveau est faite d'abord dans la base temporaire. L'échange se fait ensuite par renommage, sans instant sans base |
| R8 | Après une mise à jour interrompue, la remise en état ne remettait pas les outils (Sauvegarder, Restaurer…) | outils dans la nouvelle version, base dans l'ancienne | ✅ les outils précédents sont remis |
| R9 | Installation interrompue pendant que la base tournait : on ne pouvait ni réinstaller ni désinstaller | blocage, intervention à la main | ✅ la base abandonnée est mise de côté (rien n'est effacé) et l'installation repart |
| R10 | Restaurer ou réinitialiser arrêtait toutes les autres fenêtres FG Transports et ne relançait pas les sauvegardes programmées | sauvegardes programmées arrêtées jusqu'au lancement suivant | ✅ seul le planificateur est arrêté, puis relancé à la fin |
| R11 | Un règlement pointé autrefois en partie sur un avoir (compensation) était compté deux fois depuis la 1.12.0 | facture affichée « avoir à rembourser » et avoir affiché « dû », alors que tout est soldé | ✅ un avoir et ses pointages sont imputés sur sa facture d'origine |
| R12 | Le zéro ajouté devant un code postal à 4 chiffres (1.12.1) arrivait après le calcul de l'adresse normalisée | doublons d'adresse non détectés | ✅ ordre corrigé, adresses existantes recalculées |
| R13 | Une facture « avoir à rembourser » : un remboursement au client ne peut pas être enregistré comme un règlement négatif | le remboursement se note à la main | ✅ 1.16.0 : bouton « Rembourser un avoir… » dans Règlements clients, ligne « Remboursement » et historique (réponse de Ludovic) |

## 2. Sécurité, paramétrage, temps réel

Rappel : le mot de passe technique de la base est enregistré sur chaque PC. Les protections ci-dessous valent donc aussi
pour quelqu'un qui contournerait le logiciel et interrogerait directement la base.

| # | Défaut | Conséquence possible | État |
|---|---|---|---|
| S1 | La pose d'un statut de dossier ne contrôlait ni la connexion ni les droits si elle se disait « automatique » | n'importe quel statut posé sur un dossier, même sans être connecté (par exemple « Livré », qui envoie le dossier en facturation) | ✅ un poste ne pose qu'un statut « à la main », avec ses droits. Les statuts automatiques (document joint) passent par une fonction interne |
| S2 | Écran « Droits par type de compte » : l'enregistrement remplaçait tout le tableau | un changement fait par un autre administrateur entre-temps était annulé. Les droits d'un type désactivé ou créé depuis l'ouverture de l'écran étaient effacés | ✅ seules les cases cochées ou décochées sont enregistrées. L'écran se relit après l'enregistrement |
| S3 | Désactiver un type de compte ne coupait pas l'accès de ses utilisateurs | un intérimaire « coupé » pouvait encore se connecter | ✅ connexion refusée et droits retirés |
| S4 | Après une coupure du réseau ou du VPN, les changements faits pendant la coupure n'apparaissaient jamais | plannings et listes périmés à l'agence Nord, alors que le témoin affichait « temps réel actif » | ✅ au retour de la liaison, chaque écran ouvert relit ses données |
| S5 | Pas de contrôle de droits dans la base sur les étapes de planning, les distances mémorisées, les documents joints et l'historique des impressions | un utilisateur en lecture seule pouvait vider les plannings ou effacer des distances | ✅ droits exigés (groupages, paramètres, dossiers) |
| S6 | Plusieurs fonctions de la base répondaient sans connexion | la clé Google lisible sans mot de passe. Un poste pouvait prendre un numéro de facture à vide, ce qui laisse un trou dans la numérotation légale | ✅ connexion exigée. Les numéros de facture ne sont pris qu'à l'émission. Les fonctions internes (calculs gasoil, totaux, reprise) ne sont plus appelables par les postes |
| S7 | Écran de paramétrage : pendant un enregistrement, les changements d'un collègue sur la même table étaient ignorés | liste périmée, sans bandeau d'avertissement | ✅ ils sont repérés, puis la liste est relue ou le bandeau s'affiche |
| S8 | Enregistrement raté dans le paramétrage : les nouvelles lignes gardaient un numéro inventé | « Mot de passe… » sur un utilisateur pas encore créé affichait « réussi » | ✅ les numéros ne sont posés qu'une fois tout enregistré |
| S9 | Message « Impossible de supprimer : fiche utilisée ailleurs » affiché aussi quand on enregistre une fiche dont un élément choisi a été supprimé entre-temps | message trompeur | ✅ message juste dans les deux cas |
| S10 | Les sessions n'expirent jamais. Un changement de mot de passe ne déconnecte pas les autres postes. Le mot de passe provisoire n'est imposé que par le logiciel | sur un PC volé, la session reste ouverte | ✅ 1.17.0 : expiration (2 h sans signe de vie, 16 h au plus, réglables), autres postes et Claude coupés au changement de mot de passe, mot de passe provisoire imposé par la base |
| S11 | Blocage après 5 erreurs : le message diffère selon que l'identifiant existe ou non | on peut deviner les identifiants, ou bloquer l'administrateur exprès | ✅ 1.17.0 : même réponse que l'identifiant existe ou non ; un PC habituel n'est pas bloqué par les erreurs faites ailleurs |
| S12 | Listes déroulantes du paramétrage (agence, type de compte…) chargées une seule fois. Elles proposent aussi les éléments désactivés | un élément créé par un collègue n'apparaît qu'au redémarrage | ⏸ gêne mineure, prévue avec les prochains écrans de paramétrage |

## 3. Palettes, hausse gasoil, statistiques, documents imprimés

| # | Défaut | Conséquence possible | État |
|---|---|---|---|
| P1 | Deux hausses gasoil appliquées en même temps sur un même client et une même période passaient toutes les deux | hausse facturée deux fois sur chaque dossier | ✅ une seule application à la fois : la seconde attend, puis est refusée |
| P2 | Un dossier enregistré pendant qu'une hausse est appliquée peut garder une ligne gasoil calculée sur l'ancien montant | petit écart, corrigé dès que le dossier est enregistré de nouveau | ⏸ rare. Un verrou sur chaque enregistrement de dossier ralentirait tout le monde |
| P3 | Confirmation d'affrètement : les achats sans sous-traitant étaient comptés pour **chaque** sous-traitant | prix faux envoyé au sous-traitant, et révélation du prix d'un autre | ✅ même règle que les factures fournisseurs attendues |
| P4 | Récapitulatif palettes Europe : avec beaucoup de mouvements, le solde final sortait de la page | client sans solde lisible | ✅ le solde passe sur une page de plus si besoin |
| P5 | Lettre de relance : la liste s'arrêtait après environ 16 factures, mais le total comptait tout | total différent de la liste, sur une mise en demeure | ✅ toutes les factures sont listées, sur plusieurs pages |
| P6 | Étiquettes : le gros numéro était simplement le début du code postal | Corse « 20 », outre-mer « 97 », Bruxelles 1000 → « 10 » (Aube) : colis dans le mauvais couloir | ✅ département exact en France (2A/2B, 971…), code du pays à l'étranger (« BE ») |
| P7 | Statistiques : le cumul N / N-1 compte le mois en cours à moitié pour N et en entier pour N-1 | évolution cumulée un peu pessimiste en cours de mois | ⏸ nécessite des chiffres au jour près pour N-1. Prévu avec le prochain lot statistiques |
| P8 | CMR : textes anglais des cases 3 et 4 inversés ; numéros de case 12 et 13 en double | CMR non conforme | ✅ textes remis à leur place. Réserves en case 18 (comme la CMR officielle) ; les mètres linéaires n'ont pas de numéro |
| P9 | Deux grilles tarifaires actives créées en même temps pour la même période | prix proposé au hasard entre les deux | ✅ une seule création à la fois |
| P10 | Assistant gasoil : l'aperçu calculait avec le pourcentage tapé (4,12345 %), la base avec 3 décimales | aperçu et montants appliqués différents | ✅ arrondi à 3 décimales dès l'aperçu |
| P11 | Appliquer une hausse à un seul client met à jour la liste mémorisée des clients soumis | la liste habituelle est remplacée par la dernière sélection | ✅ 1.16.0 : on ajoute / retire des clients à la hausse du mois ; appliquer une hausse ne décoche plus les autres clients |
| P12 | Le texte par défaut des conditions de paiement (« Paiement à réception de facture… ») contredit l'échéance imprimée (jusqu'à 30 jours) | deux délais différents sur la même facture | ✅ 1.16.0 : le texte suit l'échéance de la facture (« {echeance} ») |

## 4. Reprise Winfret

| # | Défaut | Conséquence possible | État |
|---|---|---|---|
| W1 | Une requête de lecture ratée (par exemple les lignes de factures) n'empêchait pas l'intégration | factures reprises **sans lignes**, et figées pour toujours (une facture ne se modifie jamais) | ✅ les étapes qui dépendent d'une lecture ratée ne sont pas faites. Elles sont signalées en erreur |
| W2 | Reprise rejouée : les dossiers déjà facturés ou verrouillés étaient réécrits, avec leurs marchandises et leur taxation | dossier facturé modifié après coup | ✅ un dossier facturé ne bouge plus |
| W3 | Un dossier ou un groupage saisi dans FG Transports avec le même numéro qu'un dossier Winfret était écrasé | perte d'un dossier saisi dans FG | ✅ refus, signalé en erreur |
| W4 | Pays des adresses ponctuelles : « BELGIQUE » devenait « BE » par hasard, mais « ALLEMAGNE » devenait « AL » (Albanie) | code postal étranger pris pour un code français (zéro ajouté devant) | ✅ conversion paramétrée, code ou nom du pays. Un pays inconnu est signalé en alerte |
| W5 | Nature « avoir » des factures Winfret écrite en dur dans le programme (A, AV, AVOIR) | contraire au « tout paramétrable » | ✅ nouvelle conversion « NATURE_FACTURE » dans Paramètres |
| W6 | Un avoir lu avant sa facture d'origine perdait son lien avec elle | avoir non imputé sur sa facture | ✅ les avoirs sont repris après les factures |
| W7 | Pointage des règlements retrouvé par numéro de facture seulement, sans signaler ce qui n'est pas trouvé | pointage sur la facture d'un autre client, ou perdu sans le savoir | ✅ facture du même client exigée. Un pointage introuvable est signalé |
| W8 | Prix unitaires à plus de 2 décimales (0,085 €) arrondis sans le dire | petit écart sur la taxation | ✅ signalé en alerte |
| W9 | Deux codes Winfret qui donnent le même code FG : le suffixe « _2 » pouvait déjà être pris | reprise arrêtée sur un doublon | ✅ le premier suffixe libre est cherché |
| W10 | Facture Winfret sans date ou datée dans le futur : reprise à la date du jour | toute la facturation FG bloquée (numérotation chronologique) | ✅ facture refusée, signalée en erreur |
| W11 | Dates Winfret lues selon un réglage de la base (ordre jour/mois) | 03/04 lu comme 4 mars | ✅ format ISO ou français reconnu explicitement |
| W12 | Rejouer la reprise réécrit les fiches tiers, même modifiées depuis dans FG | changements faits dans FG perdus | ⏸ voulu tant que Winfret reste la référence. Après la bascule, la reprise ne se rejoue plus |
| W13 | Un tiers créé à la main dans FG avec le même code qu'un tiers Winfret est rapproché de lui | voulu : c'est le même client | ⏸ pas un défaut |
| W14 | Exports Excel de Winfret : détection des lignes de total et doublons | pas encore vérifié sur les vrais fichiers | ⏸ à vérifier lors du prochain essai de reprise sur les vrais exports |

## 5. Points techniques

- `alter default privileges … in schema fg revoke execute … from public` (dans `Migrateur.AmorcerAsync`) n'a aucun effet : un réglage par schéma ne peut pas retirer un droit accordé globalement. Les fonctions internes sont donc fermées une à une dans la migration 0021, ce qui marque aussi la même chose sur une base neuve. Le modèle reste : un poste exécute les fonctions publiques, chacune contrôle la connexion et les droits.
- Les déclencheurs `gasoil_apres_dossier` et `gasoil_apres_prefacturation` s'exécutent désormais avec les droits du propriétaire, car ils appellent des fonctions internes.

---

## Questions pour Ludovic

1. **Remboursement d'un avoir** (R13). Quand un client a déjà payé une facture qui est ensuite annulée par un avoir, vous lui remboursez la somme. Comment voulez-vous enregistrer ce remboursement dans FG Transports ? Comme un « règlement » négatif (de l'argent qui sort), ou autrement ?
2. **Liste des clients soumis à la hausse gasoil** (P11). Si vous appliquez une hausse à un seul client (un retardataire), faut-il que la liste habituelle des clients cochés reste la même ? Aujourd'hui, elle est remplacée par la dernière sélection.
3. **Texte des conditions de paiement sur les factures** (P12). Le texte par défaut dit « Paiement à réception de facture », alors que la facture imprime aussi une échéance (par exemple à 30 jours). Quel texte voulez-vous ? Vous pouvez aussi le changer vous-même dans Paramètres > Paramètres > « facture.conditions ».
4. **Sécurité au passage sur le serveur** (rappel). Êtes-vous d'accord pour reporter au passage sur le serveur les deux points mineurs SEC-008 et SEC-011 de l'audit de sécurité, ainsi que S10 et S11 ci-dessus ?
