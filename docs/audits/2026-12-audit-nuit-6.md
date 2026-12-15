# Audit de nuit n°6 — nuit du 15 au 16/12/2026 (versions 1.41.0 à 1.43.0)

Cinq relectures en parallèle :
- les corrections de sécurité de la 1.43.0 ;
- les tiers bloqués, la reprise de l'export des tiers et les doublons ;
- le passage à .NET 10 ;
- l'installation, les sauvegardes et la restauration ;
- la cohérence métier et les écrans.

Ensuite, vérification de chaque point, corrections et tests. Tout est livré en **1.44.0**.

## Ce qui a été fait

### Tiers, doublons, reprise de Winfret
- **Fusion des doublons.** Elle échouait quand la fiche gardée était bloquée ou le devenait en cours de fusion. Exemple : dans un groupe de 3 fiches, une fiche bloquée est fusionnée en premier, puis une fiche qui a des dossiers.
  - Le problème est corrigé.
  - Un groupe est maintenant fusionné en entier ou pas du tout, jamais à moitié.
  - « Fusionner les groupes cochés » ne s'arrête plus au premier groupe en erreur. Il dit à la fin lesquels n'ont pas été faits, et pourquoi.
- **Faux doublons.** Un SIREN ou un n° de TVA « bidon » venu de Winfret (« NEANT », « EN COURS », « 000000000 », « FR00000000000 ») faisait passer pour « très probables », et cocher d'office, des tiers qui n'ont rien à voir. Ces valeurs ne comptent plus.
- **Codes courts.** Un code de 3 lettres (« DUP ») n'était pas rapproché de « DUPUIS33 » dans la recherche rapide. C'est corrigé, et les cas limites sont ajoutés au test automatique.
- **Rejouer l'export des tiers** effaçait ce que l'export ne contient pas : contact, horaires, adresse de facturation, comptes généraux, coordonnées GPS. Ces informations ne sont plus effacées.
- **Colonnes absentes de l'export.** Une colonne absente (export réglé autrement) était lue comme « non » : par exemple, une reprise sans la colonne « Fiche_Bloque » aurait débloqué tous les tiers.
  - Désormais, une colonne absente ne change rien aux fiches.
  - La liste des colonnes absentes est affichée avant la reprise.
- **Zéros de tête.** Les codes postaux et SIREN qui avaient perdu leur 0 de tête dans Excel (01000 lu 1000) sont réparés.
- **Fiche dossier, tiers bloqué déjà présent.** Si on effaçait puis retapait le code d'un tiers bloqué déjà présent dans le dossier, il disparaissait. Il reste maintenant.
- **Copie d'un dossier.** Si un tiers de la copie est bloqué, on le signale tout de suite et on vide le champ. Avant, on ne le découvrait qu'à l'enregistrement.

### Claude
- Depuis la 1.43.0, Claude ne pouvait plus changer la date d'un dossier soumis à une hausse gasoil : le recalcul automatique de la ligne 999 était pris pour une modification de prix. C'est corrigé.
- Claude ne peut toujours pas changer un prix, ni ajouter une ligne à facturer à un dossier existant.

### Installation, sauvegardes, restauration
- **Restaurer une sauvegarde.**
  - Nouveau bouton « Choisir un autre fichier… ». Il sert à reprendre une copie rangée ailleurs : la copie gardée dans Documents en désinstallant, une clé USB… Avant, elle n'apparaissait pas dans la liste.
  - Si la base actuelle est absente ou abîmée, la copie de sécurité est impossible. Le logiciel propose alors de restaurer quand même. Avant, tout restait bloqué.
- **Réinitialiser les données de test.** En cas d'échec en cours de route, les données d'avant sont remises. On ne se retrouve plus avec une base vide.
- **Revenir à la version précédente.** Le logiciel ne peut plus se retrouver en désaccord avec les données si un fichier est verrouillé (antivirus).
- **Sauvegarde programmée et mise à jour.** Pendant une mise à jour, la sauvegarde programmée s'arrête maintenant pour de bon : avant, la copie en cours continuait.
- **Dossier Téléchargements.** Il est bien trouvé, même s'il a été déplacé (sur D: par exemple).
- **Message pendant une opération.** Quand une autre opération est en cours, le message n'annonce plus à tort « une mise à jour ».
- **Ce qui a été vérifié et fonctionne :**
  - les vieilles sauvegardes (versions 1.35 et suivantes) se restaurent toujours avec la méthode plus sûre de la 1.43.0 ;
  - une mise à jour interrompue à n'importe quelle étape est réparée au lancement suivant.

### .NET 10 et Npgsql 10
- Aucun problème bloquant.
- Deux précautions ajoutées :
  - les heures lues dans la base sont converties comme les dates ;
  - la connexion ne tente plus Kerberos, qui ralentissait chaque connexion sur les PC du domaine Windows.

### Tests
- 349 tests du domaine et 332 tests sur une vraie base PostgreSQL, tous réussis. Les nouveaux sont dans `AuditNuit6Tests` et `RechercheDoublonsTiersTests`.
- L'intégration continue fait la vérification des écrans sous Windows et l'essai « catastrophe ».

## Questions pour vous (métier)
1. **Client bloqué et facturation.** Aujourd'hui, un client bloqué n'est plus facturé : ses dossiers livrés restent dans « À facturer » avec « Client bloqué ». Avec la reprise, tous les clients bloqués dans Winfret arrivent bloqués. Que voulez-vous ?
   - a) le blocage empêche seulement les nouveaux dossiers, et on facture ce qui a été livré ;
   - b) on ne facture pas (comme aujourd'hui) ;
   - c) on facture, avec un simple avertissement.
2. **Blocage hors dossier.** Un tiers bloqué doit-il aussi être refusé à ces endroits :
   - chauffeur ou correspondant d'un groupage ;
   - sous-traitant d'une traction affectée au pré-planning ;
   - sous-traitant d'une ligne d'achat ?

   Aujourd'hui, rien ne le refuse à ces endroits.
3. **Fusion et blocage.** Quand on fusionne une fiche bloquée dans une fiche active, la fiche gardée devient bloquée. Dans Winfret, bloquait-on parfois une fiche *parce que* c'était un doublon (« ne plus utiliser, prendre l'autre ») ? Si oui, faut-il ne pas reporter le blocage, seulement noter le motif au mémo, ou vous poser la question à chaque fusion ?
4. **Claude et le statut LIVRÉ.** Claude peut passer un dossier en LIVRÉ, ce qui l'envoie à facturer, même sans CMR. Vous le laissez faire, comme vous dans le planning, ou seulement les statuts d'avant la livraison ?
5. **Délais de paiement.**
   - **Clients.** Le cahier dit « 30 jours maximum », mais la fiche accepte jusqu'à 120 jours. Que faire au-delà de 30 jours : un avertissement, un refus, ou rien ?
   - **« Fin de mois le 10 ».** Winfret a des codes comme « C030F10T ». Faut-il tenir compte de ce jour-là dans l'échéance ? Que veulent dire les chiffres après le F et la dernière lettre (T/F) ?
   - **Sous-traitants.** L'échéance d'une facture fournisseur prend le délai général (30 jours), pas celui de la fiche du sous-traitant repris de Winfret. Lequel doit compter ?
6. **Mode de règlement sur la facture.** Toutes les factures impriment « Règlement par virement + IBAN », même pour un client qui paie par chèque ou LCR. Que doit-on imprimer ? Une facture Winfret sous la main nous suffirait.
7. **Export des tiers.** Ces colonnes ne sont pas reprises :
   - PAY/FOC (facturable oui/non) ;
   - marchandises habituelles ;
   - agence ;
   - remorque et tracteur ;
   - RIB.

   Faut-il en reprendre certaines ? Et un tiers créé récemment dans Winfret, encore sans dossier, doit-il rester actif à la reprise ?
8. **Certificat de signature** (question d'hier, toujours ouverte) : on attend le passage au serveur pour l'acheter, ou vous préférez l'acheter maintenant ?

Les questions de l'audit n°5 restent ouvertes si vous n'y avez pas encore répondu :
- dates d'un dossier dupliqué ;
- fréquence du rappel « faire l'avoir » ;
- premier n° de facture ;
- annulation d'un règlement saisi par erreur ;
- catégorie Factur-X G ou O (pour votre comptable).

## Reste à faire (technique, sans décision de votre part)
- **Documents joints.** Si le dossier des documents a été changé dans les paramètres, les sauvegardes faites par les raccourcis copient encore l'ancien dossier. La sauvegarde programmée, elle, suit le paramètre. À aligner.
- **Disque plein.** Il n'y a pas de contrôle de la place disque avant une mise à jour ou une restauration, et le message en cas de disque plein est trompeur.
- **Copies abandonnées.** Au démarrage de la sauvegarde programmée, il faut nettoyer les copies abandonnées : fichiers « .encours » et lignes restées « en cours ».
- **Désinstallation.** Arrêter aussi le programme de Claude (FgClaude) avant de désinstaller, sinon le dossier reste verrouillé.
- **Valeurs écrites en dur, à rendre réglables :**
  - TVA proposée à 20 % sur une facture fournisseur ;
  - préfixes 411/401 de secours de l'export EBP ;
  - couleurs du suivi des factures ;
  - langues de la fiche tiers ;
  - noms des agences sur l'écran de connexion ;
  - « LIVRÉ » après le rangement des CMR ;
  - formule de fin de la lettre de relance.
- **Après le passage au serveur.** Les personnes déjà connectées au moment de la mise à jour 1.43.0 n'étaient pas reconnues sur leur « PC habituel » jusqu'à leur connexion suivante. C'est sans effet en phase de test, puisque tout est sur votre PC.
- **Toujours en attente :**
  - SEC-020 : épingler les actions GitHub ;
  - SEC-028 : clé Google ;
  - SEC-030 : tailles maximales ;
  - SEC-011 : chiffrement de la connexion, **avant** le passage au serveur ;
  - vérification de sécurité (security-verify) ;
  - mode « lecture seule de secours » (plan 2.6).
- **Mettre à jour les paquets de test** (xunit), sans effet sur les résultats.
