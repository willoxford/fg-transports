# Nouveautés de Winfret V.6 (mail d'Abacom du 16/12/2026) — que reprendre dans FG Transports ?

Étude faite par cinq relecteurs indépendants (stratégie, conformité, architecture, utilisateurs, risques), puis mise en
commun. Rien n'a été développé : c'est une proposition à valider par Ludovic.

## Résumé en une phrase

Une seule nouveauté est importante et urgente : la **préparation à la facture électronique** (n°06), parce que c'est la
loi. Deux autres font gagner du temps pour peu d'effort (**n°14** qui a envoyé la dernière confirmation, **n°09** export
des documents d'une période). Les autres sont déjà dans FG, inutiles pour Mazzariol, ou à décider par Ludovic.

## Les 14 nouveautés, une par une

| N° | Ce que c'est | Dans FG aujourd'hui | Avis |
|---|---|---|---|
| 01 | Deux adresses mail de la société : Vente et Achat | Une adresse de facturation | **Si vous avez deux boîtes** (question 1) : petit travail |
| 02 | Document joint tout seul aux mails selon le tiers (ex. plan d'accès joint à chaque confirmation d'affrètement pour ce lieu d'enlèvement) | Non | **Plus tard** : vrai gain pour l'affrètement, travail moyen. Le document serait gardé dans FG (pas un chemin réseau qui peut changer sans qu'on le voie) |
| 03 | Glisser un mail ou une pièce jointe depuis Outlook | **Déjà fait** (dossier, groupage, tiers, attente CMR, fournisseurs) | Petite amélioration possible : prendre plusieurs pièces jointes glissées d'un coup |
| 04 | Choisir les destinataires d'un mailing | Pas de mailing dans FG | **Inutile** pour l'instant |
| 05 | Démarrage plus rapide | — | **Rien à reprendre** : on surveille la vitesse en continu |
| 06 | Facture électronique : SIREN contrôlé, adresse électronique de facturation (vente / achat), case « hors réforme » (client étranger, particulier, organisme public), liste des SIREN en anomalie | SIREN avec contrôle de clé, Factur-X déjà émis | **À faire en priorité** : il manque l'adresse électronique de facturation, la case « hors réforme » et la liste d'ensemble des SIREN manquants ou faux |
| 07 | Nouvelles façons d'envoyer les mails (Outlook « OLE », Microsoft Graph) | **Déjà fait** façon OLE (brouillon Outlook) | Petit plus : garder la signature Outlook dans le brouillon. **Graph écarté** : il ouvrirait un accès vers Microsoft que la règle n°1 interdit |
| 08 | Nouvel écran Planning (même chose, plus rapide) | FG a ses plannings | **Rien à reprendre** |
| 09 | Exporter d'un coup tous les documents d'une période (CMR signées pour un contrôle DREAL, factures fournisseurs pour le comptable) | Non (document par document) | **À prendre** : des heures gagnées le jour d'un contrôle. Travail petit à moyen, réservé aux bons droits et noté au journal |
| 10 | SIRET réservé à l'EDI | Pas d'EDI | **Inutile** sauf si un client l'exige |
| 11 | Factures de la facturation automatique marquées (utilisateur + « A ») | FG garde déjà qui a émis chaque facture | **Plus tard** : au plus une colonne « Auto » dans le suivi, sans jamais toucher au numéro |
| 12 | Paramétrage comptable dans le logiciel | Comptes sur la fiche tiers, export EBP | À voir avec le module Pennylane |
| 13 | Appeler un numéro en un clic (logiciel de téléphone type 3CX) | Non | **Seulement si vous avez un tel logiciel** (question 2) : petit travail |
| 14 | Nom de l'affréteur qui a envoyé la dernière confirmation d'affrètement | L'information est déjà enregistrée, pas affichée | **À prendre** : très peu de travail, utile à deux agences |

## Proposition d'ordre (après les corrections en cours)

1. **n°06** facture électronique : onglet sur la fiche tiers (adresse électronique de facturation vente et achat, case
   « hors réforme »), liste des SIREN manquants ou faux. Le SIREN faux reste une alerte, jamais un blocage.
2. **n°14** dernier affréteur, affiché dans le dossier et le planning d'affrètement.
3. **n°09** export des documents d'une période (par type de document, en dossier ou en fichier ZIP).
4. Puis, selon vos réponses : n°01, n°13, n°02.

Ces fonctions existent désormais dans Winfret : les reprendre reste dans la règle « d'abord faire comme Winfret ».

## Questions pour Ludovic

1. Avez-vous une adresse mail pour la vente et une autre pour l'achat ?
2. Utilisez-vous un logiciel de téléphone sur les PC (3CX ou autre) ?
3. Quelle plateforme agréée allez-vous utiliser pour les factures électroniques ? Reçoit-elle déjà les factures des
   sous-traitants depuis septembre ? (À voir avec l'expert-comptable, qui confirmera aussi que l'émission devient
   obligatoire pour Mazzariol en septembre 2027.)
4. Avez-vous des clients particuliers ou des organismes publics ?
5. Avez-vous déjà dû sortir toutes les CMR d'une période (contrôle DREAL) ?

## Réponses de Ludovic (16/12/2026)

1. Plusieurs adresses mail : oui. Reste à savoir de quelle boîte doivent partir les factures et les confirmations
   d'affrètement (n°01).
2. Téléphonie : Webex, par Orange. L'appel en un clic (n°13) peut passer par Webex : FG ne fait que transmettre le
   numéro à Webex sur le PC, rien ne sort de la base.
3. Plateforme agréée : sans doute Pennylane, pas encore en place. La réception des factures électroniques est
   obligatoire depuis le 01/09/2026 : point à voir vite avec l'expert-comptable. Côté FG, la préparation (n°06) reste
   utile ; l'envoi passera par le module Pennylane déjà prévu.
4. Pas de particuliers ni d'organismes publics : la case « hors réforme » ne sert que pour les clients étrangers.
5. Contrôle DREAL déjà vécu, avec des archives papier en secours : n°09 reste utile mais passe après n°13.

Ordre révisé : n°06, n°14, n°13 (Webex), n°09, puis n°01 selon la réponse sur les boîtes mail.

## Réalisé (version 1.51.0)

Ludovic a validé (« Lancer les quatre ») : n°06 (préparation facture électronique), n°14 (« Confirmé par »), n°13 (appel
en un clic, Webex) et n°09 (export des documents d'une période, en ZIP). Restent à décider : n°01 (de quelle boîte mail
partent factures et confirmations), n°02, n°11.
