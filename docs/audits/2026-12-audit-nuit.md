# Audit de nuit — 9 décembre 2026 (version 1.12.0)

Relecture complète du logiciel en quatre domaines (installation et sauvegardes, exploitation, facturation, écrans), à la
recherche de défauts qui peuvent **perdre des données, fausser un montant ou bloquer le travail**. Chaque défaut retenu a
été vérifié dans le code, corrigé, et couvert par un test automatique quand c'est possible.

Bilan : **51 constats**, **44 corrigés**, **7 non corrigés** (expliqués plus bas). Aucun ne touchait la base Winfret.

Légende : ✅ corrigé · ⏸ non corrigé (raison donnée) · ❓ question métier pour Ludovic

---

## 1. Installation, mise à jour, sauvegardes (poste de test)

| # | Défaut | Conséquence possible | État |
|---|---|---|---|
| I1 | « Installer » acceptait un dossier qui contenait déjà des fichiers | mélange avec des fichiers personnels, supprimés ensuite par « Désinstaller » | ✅ dossier non vide refusé |
| I2 | Une installation qui échoue laissait une base et des dossiers à moitié créés | réinstallation impossible sans aide | ✅ tout est nettoyé en cas d'échec |
| I3 | « Restaurer » effaçait la base actuelle **avant** de lire la sauvegarde | une sauvegarde abîmée = plus aucune donnée | ✅ lecture dans une base temporaire d'abord ; la base actuelle n'est remplacée que si tout va bien |
| I4 | On pouvait restaurer une sauvegarde faite par une version plus récente du logiciel | base incohérente | ✅ refusé avec un message clair |
| I5 | PC éteint pendant une mise à jour : la base restait à moitié transformée | logiciel inutilisable | ✅ réparé automatiquement au lancement suivant (retour à la sauvegarde faite juste avant) |
| I6 | Mise à jour ratée : les outils (Sauvegarder, Restaurer…) restaient en nouvelle version | outils et base désaccordés | ✅ retour arrière complet |
| I7 | Si le retour arrière lui-même échouait, le message ne disait pas où était la sauvegarde | panique, appel au développeur | ✅ le message nomme le fichier de sauvegarde |
| I8 | « Désinstaller » supprimait tout le dossier, même des fichiers ajoutés à la main, et même si la base ne s'arrêtait pas | perte de fichiers personnels | ✅ ne supprime que ce que le logiciel a créé ; ne fait rien si la base ne s'arrête pas |
| I9 | La purge des vieilles sauvegardes supprimait aussi les copies de sécurité (« avant retour à la version… ») | plus de retour possible | ✅ seules les sauvegardes programmées sont purgées |
| I10 | Une sauvegarde enregistrée ailleurs (clé USB) ne contenait pas les documents joints | restauration sans les PDF | ✅ documents copiés à côté |
| I11 | La sauvegarde programmée pouvait démarrer pendant une restauration ou une réinitialisation | sauvegarde d'une base vide | ✅ planificateur arrêté pendant ces opérations |
| I12 | Les sauvegardes « avant mise à jour » s'accumulaient sans fin | disque plein à terme | ✅ les 5 dernières sont gardées |
| I13 | Pas d'empreinte (contrôle) des fichiers de sauvegarde | une sauvegarde abîmée n'est découverte qu'à la restauration | ⏸ la restauration la contrôle désormais sans rien perdre (I3) ; une vérification à l'enregistrement viendra avec le passage au serveur |
| I14 | Si le port 5432 est déjà pris sur le PC (autre PostgreSQL), le lancement échoue | rare sur le PC de test | ⏸ à traiter au passage serveur (réglage unique prévu) |

## 2. Exploitation (dossiers, plannings, groupages, tiers, grilles)

| # | Défaut | Conséquence possible | État |
|---|---|---|---|
| E1 | « Dupliquer » recopiait la ligne de hausse gasoil du dossier d'origine | hausse comptée deux fois ou sur la mauvaise période | ✅ la ligne est recalculée pour le nouveau dossier |
| E2 | Transbordement dont l'enlèvement est sous-traité : la livraison n'apparaissait jamais dans les plannings | livraison oubliée | ✅ elle apparaît |
| E3 | Fusion de deux tiers soumis à la même hausse gasoil, ou ayant chacun une facture fournisseur au même numéro | fusion impossible (erreur technique) | ✅ doublon gasoil réglé seul ; numéros en double expliqués clairement |
| E4 | La fusion de tiers oubliait les documents joints à la fiche et la case « soumis à la hausse gasoil » | documents perdus de vue | ✅ repris |
| E5 | La fusion pouvait supprimer les lignes de hausse gasoil des dossiers repris | chiffre d'affaires manquant | ✅ recalculées à la fin de la fusion |
| E6 | Totaux d'un groupage (colis, poids, CA) comptés deux fois pour un dossier ramasse + livraison dans le même groupage | chiffres faux | ✅ chaque dossier compte une fois |
| E7 | Le statut d'un dossier **facturé** pouvait être changé par n'importe qui (et par un document joint) | statut « Facturé » perdu | ✅ seuls Compta et Secrétariat le changent ; un document joint ne le change plus |
| E8 | Retirer une étape d'un groupage laissait le chauffeur inscrit sur le dossier | mauvais chauffeur affiché | ✅ retiré avec l'étape |
| E9 | Deux personnes groupant la même étape en même temps | une des deux opérations ignorée sans message | ✅ verrou |
| E10 | Grille tarifaire : deux tranches identiques n'étaient pas refusées | prix ambigu | ✅ refusé |
| E11 | PAY/FOC en masse ne notait pas le changement de statut dans l'historique du dossier | historique incomplet | ✅ noté |
| E12 | Le fuseau horaire de la base n'était pas fixé | « aujourd'hui » décalé autour de minuit | ✅ Europe/Paris |
| E13 | Code postal à 4 chiffres (zéro perdu par Excel, ex. 1000 pour 01000) : pas de département, donc pas de prix proposé par la grille | prix à saisir à la main | ⏸ ❓ laissé tel quel : « 3361 » peut être 03361 ou 33610 mal tapé ; un mauvais département donnerait un mauvais prix sans prévenir |

## 3. Facturation (clients et sous-traitants)

| # | Défaut | Conséquence possible | État |
|---|---|---|---|
| F1 | Deux avoirs pouvaient être faits en même temps sur la même facture | client crédité deux fois | ✅ verrou : le second est refusé |
| F2 | Facture fournisseur validée ou payée, mise en litige puis sortie du litige : elle redevenait « reçue », modifiable et supprimable, même exportée | facture comptabilisée puis modifiée | ✅ elle retrouve son état d'avant ; une facture validée ne se modifie plus, même en litige |
| F3 | Un avoir ne venait pas en déduction de sa facture : la facture restait « due » et partait en relance | relance d'un client qui ne doit rien | ✅ l'avoir est imputé sur sa facture ; état « Annulée par avoir » ou « Avoir à rembourser » |
| F4 | Deux règlements pointés en même temps sur la même facture | facture réglée deux fois | ✅ verrou |
| F5 | Export EBP des achats : une facture validée en retard (datée d'un mois plus ancien) n'était jamais exportée | achat absent de la comptabilité | ✅ « non exportées » = toutes, quelle que soit la date |
| F6 | Une facture datée dans le futur (faute de frappe : 2027) bloquait toutes les factures suivantes (numérotation chronologique) | facturation bloquée | ✅ ❓ date future refusée ; réglable (Paramètres, `facture.jours_avance_max`, 0 par défaut) |
| F7 | Un règlement saisi ne peut être ni complété ni annulé | erreur de saisie impossible à corriger | ⏸ c'est une fonction à ajouter (écran), pas une correction : à planifier |
| F8 | Plusieurs avoirs partiels successifs peuvent dépasser la facture d'un centime de TVA (arrondi par avoir) | 1 centime | ⏸ cas rare ; la bonne règle (ajuster le dernier avoir) est à valider avec la comptable |
| F9 | L'avoir « total » oubliait les lignes sans dossier ; un avoir vide était accepté | avoir incomplet ou à 0 € | ✅ |
| F10 | Factur-X : une remise (prix négatif) rendait le fichier non conforme ; motif d'exonération faux pour un taux 0 en France | facture électronique rejetée | ✅ |
| F11 | Le PDF des factures reprises de Winfret est recréé à la demande (il n'existe pas d'original dans FG Transports) | présentation différente de l'original Winfret | ⏸ normal : l'original reste dans Winfret |
| F12 | Signalé : la numérotation des factures pourrait sauter un numéro | trou dans la numérotation | ⏸ non reproduit : le numéro est pris dans la même transaction que la facture (une erreur annule tout) ; le test « sans doublon en accès simultané » le confirme. À surveiller |

## 4. Écrans

| # | Défaut | Conséquence possible | État |
|---|---|---|---|
| C1 | Changer le statut d'un dossier faisait oublier les saisies non enregistrées (plus d'alerte en fermant) | saisie perdue | ✅ |
| C2 | Changer le statut ou joindre un document reprenait en silence la version d'un collègue | ses changements écrasés au prochain enregistrement | ✅ bandeau « modifié par un collègue » |
| C3 | Un enregistrement qui échoue (règle non respectée) laissait la fiche dans un état faux | lignes perdues au second essai | ✅ |
| C4 | « Tout enregistrer » et la fermeture ignoraient les fiches ouvertes depuis une autre fiche | modifications perdues en quittant | ✅ |
| C5 | Liste des dossiers : le temps réel ajoutait des dossiers qui ne répondaient pas aux filtres | liste trompeuse | ✅ |
| C6 | Paramètres : Ctrl+S tapé deux fois enregistrait deux fois | lignes en double | ✅ |
| C7 | Groupage : le champ en cours de frappe était validé chaque seconde | date coupée pendant la saisie | ✅ |
| C8 | Groupage : double clic sur « Enregistrer » ou « Nouveau » | deux groupages vides créés | ✅ |
| C9 | Paramètres : en revenant sur un onglet, le temps réel ne revenait pas | changements des collègues non vus | ✅ |
| C10 | Rechargement automatique (collègue) pendant que l'on tape | frappe écrasée | ✅ |
| C11 | Double-clic rapide : deux fenêtres sur le même dossier ou tiers | deux saisies concurrentes | ✅ |
| C12 | Liste des dossiers : une recherche lente pouvait remplacer une plus récente | mauvais résultats affichés | ✅ |

---

## Réponses de Ludovic (10/12/2026) — version 1.12.1
1. Date future : **jamais** (facturation électronique). Le réglage `facture.jours_avance_max` est retiré (migration 0020).
2. Avoir imputé sur sa facture : **oui**.
3. Sortie de litige vers l'état d'avant : **oui**.
4. Code postal à 4 chiffres : **ajouter le 0** → E13 corrigé ✅ (saisie, adresses ponctuelles, base, données existantes).

## Questions métier (❓) posées le 9/12

1. **Date de facture dans le futur** (F6) : refusée par défaut. Vous arrive-t-il de dater une facture de quelques jours
   à l'avance (par exemple le 31 alors qu'on est le 28) ? Si oui, combien de jours au maximum ? C'est un réglage.
2. **Avoir** (F3) : un avoir vient maintenant en déduction de sa facture d'origine. Si la facture était déjà payée,
   elle apparaît « Avoir à rembourser ». Est-ce bien ainsi que vous le traitez ?
3. **Sortie de litige** (F2) : une facture de sous-traitant validée ou payée retrouve son état en sortant du litige.
   D'accord ?
4. **Codes postaux à 4 chiffres** (E13) : faut-il les compléter d'un zéro automatiquement (1000 → 01000) à la saisie ?

## Tests ajoutés
- `tests/FgTransports.Donnees.Tests/AuditNuitTests.cs` : avoirs, règlements, date future, statut d'un dossier
  facturé, dégroupage, fusion, tranches, litige fournisseur, enregistrement qui échoue, filtres de la liste.
- `PosteLocalTests` : mise à jour interrompue réparée, sauvegarde abîmée ou trop récente sans perte, dossier non vide.
- `SauvegardeTests`, `PlanningsTests`, `DossiersTests`, `FournisseursTests`, tests du domaine (état d'une facture
  avec avoir, Factur-X avec remise).
