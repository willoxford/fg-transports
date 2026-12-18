# FG Transports — Conception technique

> Document tenu à jour par le développeur. Il explique comment le logiciel est construit et pourquoi.
> Le **quoi** est dans `cahier-des-charges.md`.

## 1. Vue d'ensemble

```
 Postes Windows (Mazères, Lesquin via VPN)                Serveur interne (Mazères)
 ┌───────────────────────────────┐                        ┌────────────────────────────────────────┐
 │ FgTransports.exe (lanceur)    │── copie la version ───▶│ \\SERVEUR\FgTransports                  │
 │   └ FgTransports.Client.exe   │   active au démarrage  │   versions\1.0.0\…  versions\version.json│
 │       (WPF, .NET 10)          │                        │   connexion.json   Documents\  Sauvegardes\│
 │                               │── SQL (port 5432) ────▶│ PostgreSQL 16 : base « fgtransports »   │
 │                               │◀─ LISTEN/NOTIFY ───────│   (temps réel)                          │
 └───────────────────────────────┘                        │ Service « FG Transports - Sauvegarde »  │
                                                          │   (pg_dump à chaud aux horaires réglés) │
                                                          └────────────────────────────────────────┘
```

- Pas de serveur d'application intermédiaire : chaque poste parle directement à PostgreSQL. C'est l'architecture
  de Winfret, avec des protections que Winfret n'a pas (voir §3).
- Les fichiers joints (commandes, CMR…) sont rangés dans le dossier partagé, pas dans la base : la base reste légère
  et rapide à sauvegarder ; les documents sont recopiés à chaque sauvegarde.

### Phase de test (§3 bis)
En phase de test, tout tourne sur le PC de Ludovic : un PostgreSQL 16 privé (binaires EDB allégés, fournis dans le kit)
est lancé par l'utilisateur avec `pg_ctl`, n'écoute que `localhost`, et contient exactement la même base que le futur
serveur. Le logiciel ne voit aucune différence. Le passage au serveur est **un seul réglage**, fait seulement à la demande
de Ludovic par le double-clic « Passer au serveur » : `EtatInstallation.PartageServeur` (chemin du partage du serveur)
dans `installation.json`, vérifié par `PassageServeur.VerifierPartage`. En mode serveur, « Lancer » prend le
`connexion.json` et les versions du partage sans démarrer la base de test, « Mettre à jour » publie sur le serveur
(`PublicationServeur`), Sauvegarder / Restaurer / Réinitialiser refusent avec un message (le serveur s'en charge) ;
« Revenir à la base de test » défait le réglage. Voir `exploitation.md` §0.
Les raccourcis du dossier de test appellent `FgPoste.exe` (projet `FgTransports.PosteWindows`), qui s'appuie sur
`FgTransports.Poste` (installation, mises à jour avec sauvegarde préalable et retour arrière, sauvegardes, réinitialisation,
désinstallation — testé de bout en bout avec un vrai PostgreSQL). Les versions sont publiées automatiquement sur la page
*Releases* du projet par l'intégration continue, après un essai complet des double-clics sur une machine Windows.

## 2. Organisation du code

| Projet | Rôle |
|---|---|
| `FgTransports.Domaine` | Règles métier pures, sans base ni écran : code tiers, doublons, SIREN/TVA/IBAN, horaires de sauvegarde, versions, modules. 100 % testé. |
| `FgTransports.Donnees` | Accès à PostgreSQL (Npgsql + Dapper), migrations SQL, dépôts, écoute temps réel. |
| `FgTransports.Client` | Logiciel Windows (WPF). Aucune règle métier dans les écrans : ils appellent le domaine et les dépôts. |
| `FgTransports.Lanceur` | `FgTransports.exe` sur chaque poste : mise à jour puis lancement. |
| `FgTransports.MiseAJour` | Publication, activation, retour arrière et copie vérifiée des versions. |
| `FgTransports.Sauvegarde` | Service Windows (ou systemd) de sauvegarde à chaud, et restauration. |
| `FgTransports.Poste` | Installation de test locale : base privée, mises à jour, retour arrière, sauvegardes, réinitialisation, désinstallation. |
| `FgTransports.PosteWindows` | `FgPoste.exe` / « Installer FG Transports.exe » : les fenêtres des fichiers à double-cliquer. |
| `FgTransports.Outils` | `FgOutils.exe` : installation, migrations, publication, restauration, données d'exemple. |
| `tests/…Domaine.Tests` | Tests des règles métier. |
| `tests/…Donnees.Tests` | Tests sur une vraie base PostgreSQL créée pour l'occasion (droits, journal, conflits, numérotation simultanée, sauvegarde/restauration, mise à jour). |

## 3. Sécurité et intégrité des données

### Comptes PostgreSQL
| Rôle | Connexion | Usage |
|---|---|---|
| `fg_proprietaire` | non | Propriétaire de tous les objets. Les migrations s'exécutent sous ce rôle. |
| `fg_app` | oui | Utilisé par les postes. Droits limités (pas de modification de structure). |
| `fg_sauvegarde` | oui | Service de sauvegarde : lecture de tout (`pg_read_all_data`, `BYPASSRLS`), écriture de l'historique des sauvegardes. |

Les mots de passe de `fg_app` et `fg_sauvegarde` sont tirés au hasard par l'outil d'installation et écrits dans
`connexion.json` (dossier partagé) et `fgsauvegarde.json` (dossier du service). **Aucun mot de passe n'est dans le dépôt.**

### Sessions
- L'utilisateur se connecte avec son identifiant nominatif : `fg.ouvrir_session()` vérifie le mot de passe
  (chiffré par `pgcrypto`, bcrypt), le compte, et la **version du poste**. Elle renvoie un identifiant de session.
- Chaque connexion du poste porte cet identifiant (`-c fg.session=…`).
- **Toutes les tables métier ont une règle de sécurité de ligne** (`row level security`) : sans session valide,
  `fg_app` ne voit rien et ne peut rien écrire. Connaître le mot de passe de `fg_app` ne suffit donc pas.
- Une session devient invalide si l'administrateur relève la version minimale, ou désactive le compte.
- 5 erreurs de mot de passe bloquent le compte 5 minutes.

### Droits
- Catalogue des droits (`fg.droits`) : un code par écran/action (`tiers.rib`, `parametres.modifier`…).
- Les droits accordés à chaque type de compte se règlent dans **Paramètres > Droits par type de compte**.
- **Les droits sont contrôlés par la base elle-même** (déclencheur `b_droits` sur chaque table), pas seulement par
  les écrans. Par exemple, un poste d'exploitation ne peut pas modifier un RIB, même en contournant l'écran.

### Journal d'audit
- Table `fg.journal`, alimentée par un déclencheur sur chaque table métier : création, modification (avec le détail
  avant/après de chaque champ modifié), suppression, plus les actions notées par le logiciel (connexion, export Excel,
  fusion de tiers, mots de passe).
- **Non modifiable** : le logiciel n'a que le droit de lecture, et un déclencheur refuse toute modification ou
  suppression, même par un administrateur PostgreSQL (`FG006`).

### Pas d'écrasement silencieux
- Chaque fiche a un numéro de `version`, augmenté à chaque modification par la base.
- Une mise à jour se fait `where id = … and version = …` : si quelqu'un a modifié la fiche entre-temps, rien n'est
  enregistré et l'utilisateur est prévenu (« modifiée par X à HH:MM »).
- **Verrou des fiches** (`fg.verrous`, version 1.14.0) : le premier qui ouvre un dossier, un groupage ou un tiers en
  a la main ; les autres l'ont en lecture seule. Le verrou est contrôlé par la base (voir « Version 1.14.0 »).
  Le numéro de version reste la protection de dernier recours.
- Les fiches ouvertes sont averties en direct si un collègue enregistre la même fiche.

### Numérotation
- `fg.prochain_numero(code)` : la ligne de numérotation reste verrouillée jusqu'à la fin de la transaction.
  Deux postes ne peuvent pas obtenir le même numéro, et un numéro n'est consommé que si la transaction aboutit
  (indispensable pour les factures : pas de trou). Testé avec 8 postes simultanés.

## 4. Temps réel
- Après chaque écriture, le déclencheur `z_apres_ecriture` envoie `pg_notify('fg_changements', {table, id, opération, utilisateur})`.
- Chaque poste garde une connexion d'écoute (`LISTEN`), qui se reconnecte seule (indicateur « ● Temps réel » en bas de l'écran).
- Les écrans s'abonnent aux tables qui les intéressent ; les rafales sont regroupées (300 ms) et seules les lignes
  concernées sont relues.

## 5. Paramétrage sans développeur
- Aucune liste métier en dur : agences, pays, types de compte, emballages (ml unitaire), articles, TVA, modes de règlement,
  numérotations, types de véhicule, véhicules, indices CO2, types de documents, modules, paramètres divers.
- L'écran Paramètres est construit à partir de descriptions (`DescripteursTables.cs`) : ajouter une table de
  paramétrage aux lots suivants (sens, services, statuts, plannings…) se fait en quelques lignes.
- Le catalogue des **droits** et la liste des **modules** disponibles dépendent du programme (ils décrivent ce que le
  programme sait faire) ; leur attribution et leur activation se règlent dans les Paramètres.

## 6. Modules
- Interface `IModule` (code, libellé, `Brancher`) et `PointsEntree` : création de dossier, changement de statut,
  génération de document, calcul de prix.
- Un module en panne ne bloque jamais le socle (ses erreurs sont rendues à l'appelant pour être signalées discrètement).
- Activation dans **Paramètres > Modules** (table `fg.modules`).

## 7. Modèle de données (lot 1)

| Table | Contenu |
|---|---|
| `systeme` | version minimale des postes |
| `types_compte`, `droits`, `types_compte_droits`, `utilisateurs`, `sessions` | comptes et droits |
| `journal` | journal d'audit (non modifiable) |
| `verrous` | « ouvert par X » |
| `parametres` | paramètres divers (clé / valeur), dont les mots ignorés pour le code tiers et le dossier des documents |
| `pays`, `societes`, `agences` | société et agences (Mazères, Lesquin) |
| `taux_tva`, `articles`, `modes_reglement`, `numerotations` | facturation |
| `emballages` | emballages et ml unitaire |
| `types_vehicule`, `vehicules`, `profils_co2` | véhicules |
| `categories_documents`, `documents` | documents joints (fichier sur le partage, empreinte SHA-256 en base) |
| `modules` | modules activés |
| `preferences_utilisateur` | disposition des colonnes, taille du texte (chacun ne voit que les siennes) |
| `sauvegarde_parametres`, `sauvegardes` | horaires, dossiers, historique |
| `tiers`, `tiers_rib`, `tiers_prefacturation_defaut` | tiers |

### Lot 2 — Dossiers
| Table | Contenu |
|---|---|
| `sens`, `services` | paramétrage (zone de livraison, étapes) |
| `statuts` | libellé, couleur, déclencheur (type de document joint), choix manuel, `marque_livre`, `a_facturer` |
| `trajets` | km mémorisés par trajet (CP + ville normalisés, dans les deux sens) ; source MANUEL / GOOGLE / IMPORT |
| `dossiers` | un lot ; adresses ponctuelles en `jsonb` ; totaux de préfacturation tenus par la base ; `verrouille` après facturation |
| `dossiers_marchandises`, `dossiers_prefacturation`, `dossiers_statuts` | lignes et historique des statuts |

Règles dans la base : `fg.poser_statut` (historise ; un statut « livré » enchaîne « à facturer » si facturable et non facturé),
déclencheur sur `documents` (le type du document joint pose le statut), verrou des dossiers facturés (droit `dossiers.factures`),
totaux recalculés à chaque ligne de préfacturation. Calculs (ml, poids taxable, CO2 = km × indice × t / 1 000, marge, alertes)
dans `Domaine.Dossiers`, testés. Le poids taxable est une information : le prix est saisi d'après la commande.

### Lot 3 — Plannings et groupages
| Table / vue | Contenu |
|---|---|
| `types_planning` | plannings paramétrables (agence, planning de l'affréteur) |
| `regles_etapes` | sens (ou tous) + service → étapes (RAMASSE, TRACTION, LIVRAISON, AFFRETEMENT) → planning |
| `etapes` | une étape d'un dossier : planning, statut propre (À CHARGER…), groupage, ordres d'enlèvement / de livraison, affectation (traction) |
| `groupages` | voyages : nature, chauffeur, tracteur, semi, relais, ETD / ETA, clôture |
| `v_etapes`, `v_planning` | toutes les étapes / celles affichées dans les plannings (règles du §10 et du §12) |

Règles dans la base : étapes générées à la création du dossier et quand son sens ou son service change (les étapes groupées
sont conservées) ; `fg.grouper` / `fg.degrouper` ; le chauffeur du groupage est recopié dans « Enlèvement par » (ramasse)
ou « Livraison par » (livraison), aussi quand il change ; statut d'étape (`fg.poser_statut_etapes`, un statut « livré »
s'applique aussi au dossier) ; une livraison qui suit une traction n'apparaît qu'une fois la traction groupée.

### Lot 4 — Documents
- Projet `FgTransports.Documents` : chaque document est un gabarit (`IGabarit`) dessiné en millimètres sur un `ITraceur`.
  Le même dessin produit le PDF (`PdfTraceur`, PDFsharp, licence MIT, polices Liberation intégrées) et l'impression
  directe (`TraceurWpf`, impression Windows). Codes-barres Code 128 dessinés par le logiciel (testés).
- `DepotImpressions` prépare les données (CMR, étiquettes, confirmation d'affrètement, manifeste) et note chaque impression
  (table `impressions`, affichée dans l'historique). Textes et formats dans `parametres` (groupe Documents), logo dans `societes`.
- Mail : brouillon Outlook par automatisation (`Outlook.Application`), pièce jointe PDF, l'utilisateur envoie.
- Pièces jointes du dossier (1.10.4) : dépôt n'importe où sur la fiche (`PreviewDrop` au niveau de la fenêtre, avant les
  cases de texte) ; `FenetreTypeDocument` demande le type pour chaque fichier (`DepotListes.TypesDocumentsAsync`, avec le
  statut que le type pose via `statuts.categorie_document_id`). Type « BL » ajouté par la migration 0016.

### Lot 5 — Palettes Europe et hausse gasoil
- `palettes_mouvements` : un mouvement par dossier (grille saisie au retour de la CMR, `dossier_id` unique) ou une
  régularisation sans dossier. Le donneur d'ordre suit celui du dossier (déclencheurs). Solde = Σ (chargées − rendues).
  Vues `v_palettes_soldes` et `v_palettes_non_apurees`. Récapitulatif : gabarit `GabaritRecapPalettes`.
- `hausses_gasoil` (+ `hausses_gasoil_tiers`) : une opération par période ; `dossiers_prefacturation.hausse_gasoil_id`
  marque la ligne ajoutée. Toute la règle est dans la base (`fg.gasoil_recalculer_dossier`), appelée à l'application,
  à la modification du %, à l'annulation, et par déclencheurs quand un dossier ou sa préfacturation change :
  dossier facturable, non facturé, donneur d'ordre soumis, date d'enlèvement dans la période ; montant = arrondi(base × % / 100, 2).
  Pas de chevauchement de deux hausses actives pour un même client (refus). Journal : APPLICATION, MODIFICATION, ANNULATION.
- Droits : `palettes.consulter`, `palettes.saisir`, `gasoil.consulter`, `gasoil.appliquer`.

### Lot 6 — Facturation client
- `factures` (nature FACTURE ou AVOIR) + `factures_lignes` + `factures_fichiers` (le PDF Factur-X tel qu'émis, avec son empreinte SHA-256).
  Le client est copié dans la facture (`client` jsonb : adresse, SIREN, TVA, compte) : la facture ne change pas si la fiche change.
- Émission par `fg.emettre_facture(client, dossiers, date, cmr_jointes)` : contrôle des anomalies (`v_a_facturer`), numéro pris
  dans la série « FACTURE » (`fg.prochain_numero`, verrou de ligne, sans trou), date jamais antérieure à la dernière facture
  (`fg.exiger_date_chronologique`), lignes reprises de la préfacturation, dossiers verrouillés et passés au statut FACTURÉ.
  Le PDF est produit et enregistré **dans la même transaction** : si le PDF échoue, rien n'est émis, aucun numéro n'est perdu.
- Immuabilité : déclencheurs `facture_immuable` / `ligne_facture_immuable` ; seules les colonnes de suivi (envoi, relances,
  export) peuvent changer. Une erreur se corrige par `fg.emettre_avoir` (lignes négatives, rattaché à la facture d'origine,
  dossiers remis « à facturer »), jamais en modifiant la facture.
- TVA : `fg.regime_tva_tiers` (fiche : Automatique / France / UE / Hors UE ; automatique = pays + n° de TVA). France : taux de
  l'article ; UE avec n° de TVA : 0 % + mention d'autoliquidation ; hors UE : 0 % + mention. Mentions et conditions de paiement
  en paramètres (`facture.*`). TVA arrondie au centime par taux sur la somme des bases (`RegleFacturation.Tva`).
- Factur-X : `FacturX.Produire` — XML CII profil EN 16931 embarqué dans un PDF/A-3B (fichier `factur-x.xml`, relation Data,
  profil de couleur sRVB, métadonnées XMP). Le branchement à la plateforme agréée viendra plus tard (module).
- Suivi : vue `v_factures_suivi` (réglé, reste dû) ; état et couleur calculés par `RegleFacturation.Etat` ; relances aux
  délais `relance.jours` (7;15;30;45 après l'échéance), lettres `GabaritRelance` (la 4ᵉ = mise en demeure).
- Règlements : `reglements` + `reglements_affectations` (pointage sur les factures, contrôle de dépassement) ; répartition
  proposée sur les plus anciennes.
- Export EBP : `ExportEbp` — journal des ventes (client au débit, ventes par compte et TVA au crédit ; inversé pour un avoir),
  fichier texte « ; » en Windows-1252 ; les factures exportées sont notées (`exportee_le`) pour ne pas les exporter deux fois.
- Droits : `factures.consulter`, `factures.emettre`, `factures.avoir`, `factures.suivre`, `factures.exporter`, `reglements.saisir`.

### Lot 7 — Facturation fournisseur (sous-traitants)
- Attendu : vue `v_achats_attendus` = Σ arrondi(quantité × prix d'achat) par dossier et par sous-traitant. Le sous-traitant
  est celui de la ligne de préfacturation, sinon « Livraison par » / « Enlèvement par » s'il est sous-traitant.
- `factures_fournisseurs` (numéro du sous-traitant unique par sous-traitant, HT, TVA, TTC calculé, état enregistré
  RECUE / VALIDEE / PAYEE / LITIGE) et `factures_fournisseurs_dossiers` (une ligne attendue n'est rattachée qu'à une facture ;
  une facture peut couvrir plusieurs dossiers). Le PDF est un document joint (`objet_type = 'factures_fournisseurs'`).
- État affiché (`fg.etat_affiche_fournisseur`, miroir `RegleFournisseurs.EtatAffiche`) : ATTENDUE sans facture ; ÉCART si
  reçue et HT ≠ attendu au centime ; recalculé à chaque lecture (un prix d'achat corrigé fait disparaître l'écart).
- Tables en lecture seule pour le logiciel : tout passe par `fg.enregistrer_facture_fournisseur`,
  `fg.changer_etat_facture_fournisseur` (valider : droit `fournisseurs.valider`, raison obligatoire si écart ; payer : seulement
  une facture validée ; litige : motif obligatoire ; retour en « reçue » impossible après export), `fg.supprimer_facture_fournisseur`.
  Contrôle de version (pas d'écrasement silencieux) ; journal à chaque opération.
- Libellés et couleurs des états : table `etats_factures_fournisseurs` (Paramètres), codes fixes.
- Export EBP des achats : `ExportEbpAchats` — charge et TVA déductible au débit, fournisseur (TTC) au crédit ;
  sous-traitant UE en autoliquidation : TVA déductible / TVA due au taux paramétré. Comptes en paramètres `ebp.*`.
- Droits : `fournisseurs.consulter`, `fournisseurs.saisir`, `fournisseurs.valider`, `fournisseurs.payer`, `fournisseurs.exporter`.

### Lot 8 — Reprise des données Winfret
- Module à part `FgTransports.Reprise` (dépend de `Microsoft.Data.SqlClient`) : le socle ne connaît pas SQL Server.
- Lecture seule, trois sécurités : (1) le compte est vérifié avant toute lecture (`VerificationCompte` : refus de « sa »,
  sysadmin, db_owner, db_datawriter, db_ddladmin, et de tout droit d'écriture ou d'exécution sur la base ou une table) ;
  (2) `GardeLecture` n'envoie que des SELECT / WITH (sans commentaires ni textes, aucun mot d'écriture, une seule requête) ;
  (3) connexion `ApplicationIntent=ReadOnly`.
- Connexion à Winfret saisie dans l'écran, rangée sur le poste seulement (`%LOCALAPPDATA%\FgTransports\reprise-winfret.dat`,
  chiffrée DPAPI pour l'utilisateur Windows). Jamais dans la base FG ni dans le dépôt.
- Une requête par sorte de données (`Requetes/*.sql`, embarquées) qui renomme les colonnes Winfret en champs FG
  (`Entites.Toutes` : champs reconnus et indispensables). Requête adaptée possible sans nouvelle version : table
  `reprise_requetes` (onglet « 4. Requêtes de lecture »). Une requête en échec est signalée, les autres continuent.
- Lignes lues rangées en JSON (valeurs en texte neutre) dans `reprise_lignes` (par lots de 1 000), puis intégrées par
  `fg.reprise_integrer(execution, entite)` dans l'ordre : emballages, articles, modes de règlement, tiers, dossiers,
  marchandises, taxations, groupages, liens groupage-dossier, factures (+ lignes), règlements (+ affectations),
  soldes de palettes, fin (tiers inactifs, numérotation).
- Rejouable : `reprise_correspondances (entite, cle Winfret) → id FG`. Une reprise suivante met à jour ; marchandises et
  taxations d'un dossier sont remplacées ; une facture déjà reprise n'est jamais touchée (immuable) ; un tiers fusionné
  renvoie vers le tiers conservé (`fg.reprise_tiers` suit `fusionne_dans_id`).
- Mode reprise (`fg.en_reprise()` : variable de transaction + table `reprise_transactions` que seules les fonctions de
  reprise remplissent) : pas de journal ni de signal temps réel ligne à ligne (un résumé par étape et un signal à la fin),
  pas d'étapes de planning automatiques, pas de recalcul gasoil. Étapes créées seulement pour les dossiers en cours
  (non livrés, enlevés depuis moins de `reprise.jours_en_cours` jours) et pour les dossiers groupés dans Winfret.
- Conversions (`reprise_conversions`, Paramètres) : SENS (avec service imposé : LILLEINTRA → LILLE_LIV REGIONAL),
  SERVICE (STOCK → PRESTA), TERME (PAY / FOC → facturable), STATUT, AGENCE, EMBALLAGE, ARTICLE, MODE_REGLEMENT, PAYS,
  NATURE_GROUPAGE. Code inconnu : repris tel quel, créé dans le paramétrage s'il manque, signalé.
  Tiers `reprise.code_non_affecte` (NON_AFFECTE) → adresse ponctuelle du dossier (`exp_*`, `des_*`).
- Factures reprises : totaux de Winfret conservés (écart avec les lignes signalé), avoirs en négatif, marquées envoyées
  et exportées (jamais renvoyées ni réexportées vers EBP), dossiers facturés verrouillés.
- Fin : tiers repris sans dossier ni facture depuis `reprise.annees_inactivite` ans (et créés avant) désactivés ;
  numérotations DOSSIER, GROUPAGE, FACTURE portées après le plus grand numéro repris (jamais en arrière ; pas pour
  la démonstration).
- Contrôle (`fg.reprise_controle`) : lignes lues / reprises par sorte, et chiffres calculés dans Winfret par la requête
  `controles` (NB_TIERS, NB_DOSSIERS, NB_FACTURES, CA_HT par année, SOLDE_CLIENT par client) face aux mêmes chiffres
  calculés sur les données reprises (soldes regroupés par tiers conservé après fusion). Export Excel.
- Doublons : `DetectionDoublons.Regrouper` sur tous les tiers non fusionnés ; fusion par `fg.fusionner_tiers` ;
  groupes écartés mémorisés (`reprise_doublons_ignores`).
- Analyse : classeur Excel (tables et lignes, colonnes, valeurs des colonnes courtes des tables utiles, 5 exemples par table,
  essai de chaque requête) sans adresse ni identifiant.
- Démonstration : `Demonstration.Source()` (source en mémoire) pour essayer sans Winfret et pour les essais automatiques.
- Droit : `reprise.executer` (administrateur).
- **Reprise par les exports Excel (1.11.0)**, sans accès à la base : `SourceExportWinfret` (une autre `ISourceReprise`)
  lit un ou plusieurs exports de la liste des dossiers Winfret (`exporte.xls`, feuille `TmpExportXLSDossier`, 58 colonnes,
  une ligne par dossier ; .xls/.xlsx par ExcelDataReader, ou .csv). Winfret coupe ses .xls à 65 536 lignes : un fichier
  par période, un dossier en double n'est repris qu'une fois. `AnalyseExport` : dates en texte mois/jour/année (sens
  vérifié sur le fichier), codes complétés d'espaces, numéros gardés en texte (zéros de tête), « F 40160 » → CP 40160 et
  pays par la lettre (codes internationaux des véhicules, plus sûrs que la colonne pays), nom = code → nom inconnu.
  Dernière ligne de chaque fichier = total Winfret (nombre, CA) : comparé aux lignes lues avant la reprise (`ResumeExport`).
  Produit : `tiers_partiels` (nom, CP, ville, pays, donneur d'ordre), dossiers (+ commentaire : saisi par, transporteur,
  correspondant, groupages Winfret), une marchandise (quantité, Type_Colis), une taxation (article converti
  `TRANSPORT` → 301 : CA en vente, Coût en achat, transporteur en sous-traitant), contrôles NB_DOSSIERS et CA_DOSSIERS
  par année. Les source choisissent leurs sortes de données et étapes (`EntitesLues`, `EtapesIntegration`,
  `UtiliseRequetes`) ; ordre : tiers_partiels, preparer_exports, dossiers, marchandises, taxations, finir_exports, fin.
- `fg.reprise_integrer_exports` (migration 0017) : `preparer_exports` écarte et signale (ERREUR) un dossier dont le numéro
  existe déjà dans FG sans venir d'une reprise (dossier d'essai : jamais écrasé) et pose « livré » quand le statut converti
  marque le livré (LIVRE, 06.05 BL EMARGE) ; `tiers_partiels` crée les tiers absents et ne fait que relier un tiers
  existant (complète seulement un CP / une ville vides, ajoute le rôle donneur d'ordre) ; `finir_exports` marque
  l'historique (enlevé depuis plus de `reprise.exports_jours_factures` jours) comme facturé dans Winfret
  (`facture_le`, verrouillé, sans facture FG : jamais « à facturer ») et porte la numérotation DOSSIER après le plus grand
  numéro repris. Rapport : rubrique « CA des dossiers HT » par année ; nombres de tiers et de dossiers comptés sur la
  reprise affichée.

- Performances de l'intégration (92 072 dossiers réels : 5 min 30, rejeu 6 min) : `fg.reprise_analyser` (analyze des
  tables de travail) avant chaque étape, et `enable_seqscan = off` + `jit = off` le temps de chaque étape
  (`DepotReprise.IntegrerAsync`). Sans cela : plan prévu pour une petite table alors qu'elle grossit pendant l'étape
  (lecture complète par ligne : des heures), et compilation à la volée de chaque requête.
- Numérotation après les exports : seulement la série D-ROUTE (`nature_winfret`) ; les C-ROUTE de Winfret ont leur série.
- Dossiers en FOC / PAY par lot (`DepotDossiers.ChangerFacturableAsync`, menu « Changer le statut ») : le statut suit
  (À FACTURER ↔ LIVRÉ), les dossiers verrouillés (facturés) sont laissés et comptés.
- Fiches dossier, groupage, tiers : « Enregistrer et fermer » (Ctrl+S) ferme la fiche après un enregistrement réussi ;
  le bouton « Enregistrer » de la barre principale (IEnregistrable) enregistre sans fermer.

### Lot 9 — Statistiques
- Tout est calculé par la base, dans des fonctions `security definer` (pas de recopie, pas de tables d'agrégats :
  les chiffres sont toujours ceux du moment) : `fg.stats_dossiers` (dossiers retenus, règle FOC appliquée),
  `fg.stats_clients`, `fg.stats_dossiers_client`, `fg.stats_jours`, `fg.stats_mois` (12 lignes, années N et N-1).
- Règles : CA = `dossiers.total_vente` (préfacturation, facturée ou non) à la `date_enlevement` ; dossier sans date
  d'enlèvement non compté ; FOC (`facturable = false`) : volumes oui, CA / achats / marge à 0.
- Droits : `statistiques.consulter` (exigé par la base) et `statistiques.marges`. Sans ce dernier, la base renvoie
  achats et marges vides (`fg.stats_voit_marges()`) : masquer les colonnes à l'écran n'est qu'un confort.
  Nouveau type de compte « Direction » (statistiques complètes + consultation).
- Calculs côté logiciel (`Domaine/Statistiques/CalculsStatistiques`) : taux de marge, évolution %, part du CA, périodes
  rapides, cumuls N / N-1 « à date » (les mois à venir de l'année en cours n'entrent pas dans les cumuls).
- Écran `EcranStatistiques` (onglet Statistiques, trois vues), branché sur le menu Statistiques et l'accueil.

### Lot 10 — Module « Grilles tarifaires »
- Tables `grilles_tarifaires` (en-tête : nom, client ou vide = générale, validité, actif), `grilles_tarifaires_tranches`
  (palettes min / max), `grilles_tarifaires_prix` (département × tranche → forfait). Lecture pour tous ; écriture
  uniquement par `fg.grille_enregistrer` (grille entière en une fois, contrôle de version, tranches sans chevauchement,
  une seule grille active par client — ou générale — sur une période) et `fg.grille_supprimer`, droit `tarifs.gerer`.
  Seul l'en-tête est journalisé et signalé en temps réel (les prix sont réécrits en bloc avec lui).
- Prix : `fg.tarif_proposer(donneur, département, palettes, date)` : grille du client valable à la date, sinon grille
  générale ; rien si le module `grilles_tarifaires` est désactivé ou hors grille.
- Règles côté logiciel (`Domaine/Tarifs/GrilleTarifaire`) : département de livraison (FR seulement ; Corse 2A / 2B ;
  outre-mer sur 3 chiffres), nombre de palettes = Σ quantité × `emballages.equivalent_palettes` arrondi au-dessus,
  lecture des tranches et d'un tableau (Excel ou écran), et `Decider` : on ne remplace qu'une ligne Transport vide ou
  un prix que le logiciel vient de proposer dans la même saisie ; un prix tapé n'est jamais écrasé (signalé).
  Un dossier déjà enregistré n'est pas modifié à l'ouverture.
- Article de la ligne proposée : paramètre `tarif.article_transport` (301).
- Écrans : `FenetreGrillesTarifaires` (menu Facturation) et proposition dans `FenetreDossier` (onglet Préfacturation).

Colonnes communes : `id`, `version`, `cree_par`, `cree_le`, `modifie_par`, `modifie_le`.
Montants : `numeric` (décimal exact), jamais de nombres à virgule flottante.

### Tiers
- Code : 5 lettres du nom (formes juridiques ignorées) + département (2 premiers caractères du CP, y compris à l'étranger)
  + 3 lettres de la ville ; chiffre ajouté si le code existe (`BEADE47COL1`). Modifiable, unique.
- Colonnes normalisées (`raison_sociale_norm`, `adresse_norm`, `siren_norm`, `tva_norm`, `ville_norm`) calculées par
  la base, avec index trigrammes, pour la recherche et la détection des doublons.
- Doublons : la base présélectionne vite ; la règle métier (`DetectionDoublons`) décide et explique
  (même SIREN, même TVA, nom proche + même ville, même adresse).
- Fusion (`fg.fusionner_tiers`) : suit **toutes** les clés étrangères vers `tiers`, y compris celles des lots
  futurs (dossiers, factures, palettes…). Le tiers absorbé reste, désactivé, avec `fusionne_dans_id`.
- Adresse ponctuelle : stockée dans le dossier (lot 2) ; `TransformationAdressePonctuelle.VersFiche` prépare
  « transformer en tiers ».

### Check-up de bout en bout (tests/FgTransports.Donnees.Tests/ParcoursCompletTests.cs)
- `Cent_commandes_de_la_saisie_a_la_relance` : 100 commandes (5 clients dont 1 belge, 5 combinaisons sens / service,
  10 affrètements) suivies de la saisie aux plannings, groupages, impressions, CMR signées / livraison, à facturer,
  factures, achat sous-traitant, règlements, relances, statistiques et export EBP. Les montants sont contrôlés à chaque
  étape (CA saisi = factures HT = statistiques). Données tirées au hasard avec une graine fixe (reproductible).
- `Imprevus_conflits_duplication_groupage_avoir_gasoil` : modification simultanée, duplication, retrait / remise en
  groupage, suppression, hausse gasoil puis annulation après facturation, avoir + correction + refacturation, règlement.

### Sécurité — audit R1 (version 1.11.1)
Registre : `.security-audit/` (constats, corrections, preuves). Rapport design : `docs/audits/2026-12-audit-design.md`.
- **RIB** : règle de lecture en base (`fg.tiers_rib` visible seulement avec `tiers.rib`), en plus de l'écran.
- **Journal** : `fg_app` lit le journal colonne par colonne, sans `session_id` (l'identifiant de session est le jeton
  qui authentifie chaque connexion : il ne doit jamais être lisible par un autre utilisateur).
- **Fonctions de lecture** `security definer` : toutes exigent une session valide quand l'appelant est `fg_app`.
- **Documents joints** : `Domaine/Securite/FichiersJoints` (types exécutables refusés à l'ajout et à l'ouverture, nom de
  copie nettoyé, chemin contenu dans le dossier des documents) ; contrainte `documents_chemin_range` en base.
- **Mise à jour** : téléchargement limité à `github.com/willoxford/fg-transports/releases/download/`, empreinte SHA-256
  comparée au `digest` publié par GitHub pour le fichier ; fichier local non vérifiable installé seulement après accord.
- **Dépendances** : `System.IO.Packaging` imposé (8.0.1 à l'époque, 10.0.16 depuis .NET 10) (ClosedXML tirait la 6.0.0 vulnérable).
- **CI** : écriture sur le dépôt réservée à l'étape de publication.
- Restent à faire **au passage serveur** : certificat PostgreSQL et `Ssl = Require`, droits du dossier de configuration.

### Audit de nuit (version 1.12.0, migration 0019)
Rapport : `docs/audits/2026-12-audit-nuit.md`.
- **Restauration en deux temps** (`GestionnaireLocal.RestaurerAsync`) : `pg_restore` dans la base `fgtransports_restauration`,
  contrôle de `fg.migrations` (présente, pas plus récente que le logiciel), puis échange des bases par renommage. Un
  échec ne touche pas la base en service.
- **Mise à jour interrompue** : `etat.json` porte `MiseAJourEnCours` et `SauvegardeMiseAJourEnCours` entre la sauvegarde
  et la fin de la migration ; `ReparerMiseAJourInterrompueAsync` (au lancement et avant « Revenir ») restaure cette
  sauvegarde, remet les outils et supprime la version à moitié copiée.
- **Purge** : `MoteurSauvegarde.Purger` ne touche qu'aux noms `fgtransports_AAAAMMJJ_HHMMSS.dump` (programmées).
- **Avoirs** : `v_factures_suivi.reste` d'une facture = TTC − réglé + avoirs (colonne `avoirs`) ; reste d'un avoir
  rattaché = − réglé. Verrous `for update` dans `emettre_avoir` et `enregistrer_reglement`.
- **Date de facture** : `exiger_date_chronologique` refuse aussi une date au-delà de `current_date +
  facture.jours_avance_max` (paramètre, 0 par défaut).
- **Factures fournisseurs** : sortie de litige vers `etat_avant_litige` ; modification et suppression refusées dès que
  `validee_le` ou `exportee_le` est renseigné.
- **Dossier facturé** : `poser_statut` ignore les statuts automatiques et exige `dossiers.factures` en manuel.
- **PAY/FOC** : fonction `fg.changer_facturable` (historique des statuts).
- **Fusion de tiers** : doublons `hausses_gasoil_tiers` supprimés, doublons de factures fournisseurs refusés avec un
  message, `fg.documents` (objet `tiers`) et `soumis_hausse_gasoil` repris, gasoil recalculé.
- **Plannings** : `v_planning` montre la livraison d'un transbordement dont l'enlèvement est sous-traité.
- **Base** : fuseau `Europe/Paris` fixé au niveau de la base.
- **Écrans** : fenêtres inscrites avant chargement (une par fiche), contrôle de version avant statut/document joint,
  identifiants remis à zéro si un enregistrement échoue (`DepotDossiers.Annulation`), filtre `FiltreDossiers.Ids` pour
  relire en temps réel avec les filtres de la liste.

### Version 1.12.1 (migration 0020)
- **Codes postaux** : `Domaine/Tiers/CodesPostaux.Normaliser` (France ou pays vide, 4 chiffres → 0 devant), appliqué à
  l'enregistrement des tiers et des adresses ponctuelles et dans `GrilleTarifaire.Departement`. En base, `fg.cp_france` et
  les déclencheurs `b_code_postal` sur `fg.tiers` et `fg.dossiers` couvrent tous les chemins (reprise, import) ; les
  données existantes ont été corrigées par la migration.
- **Date de facture** : `exiger_date_chronologique` refuse toute date après `current_date` ; le paramètre est supprimé.
- **Dossiers annulés de Winfret** : repris tels quels (statut conservé), sans traitement particulier.

### Version 1.13.0 (migration 0021, audit de nuit n°2)
- **Avoirs** : `emettre_avoir` ignore les lignes sans dossier pour les statuts (plus de `dossier_id` nul) ; numéro pris
  par `fg.numero_facture()` (interne). `v_factures_suivi.reste` : un avoir rattaché vaut 0 ; la facture d'origine vaut
  TTC − réglé + Σ(avoir TTC − réglé sur l'avoir).
- **Numérotation** : `prochain_numero('FACTURE')` refusé à `fg_app` ; seules `emettre_facture`/`emettre_avoir` numérotent.
- **Sécurité** : `parametre`, `regime_tva_tiers`, `attendu_facture_fournisseur` exigent une session pour `fg_app` ;
  `poser_statut` (publique) force l'origine `MANUEL`, `poser_statut_interne` (non exécutable par `fg_app`) sert à
  `document_statut`. `a_droit`, `session_valide`, `ouvrir_session` exigent `types_compte.actif`. Fonctions internes
  fermées à PUBLIC : `dossier_recalculer_totaux`, `gasoil_hausse_du_dossier`, `gasoil_recalculer_dossier`,
  `gasoil_totaliser`, `facture_totaliser`, `exiger_date_chronologique`, `en_reprise`, `reprise_*`, `generer_etapes`,
  `recopier_chauffeur` (les déclencheurs gasoil passent en `security definer`). Le réglage
  `alter default privileges … in schema fg revoke … from public` n'a pas d'effet : chaque fonction interne est fermée
  explicitement. Déclencheurs `b_droits` sur `etapes` (groupages.modifier), `trajets` (suppression : parametres.modifier),
  `documents` (suppression : dossiers.modifier), `impressions` (modification : parametres.modifier).
- **Verrous** : `pg_advisory_xact_lock` dans `appliquer/modifier/annuler_hausse_gasoil` et `grille_enregistrer` (par client).
- **Codes postaux** : déclencheur renommé `a00_code_postal` (avant `a0_normaliser`), `adresse_norm` recalculée.
- **Reprise** : `reprise_date` (ISO ou JJ/MM/AAAA), `reprise_pays` (conversion, code, nom), domaine de conversion
  `NATURE_FACTURE` ; `reprise_integrer` saute les dossiers facturés/verrouillés et refuse un numéro de dossier ou de
  groupage déjà pris hors correspondances, reprend les avoirs après les factures, refuse une facture sans date ou
  future, pointe les règlements sur une facture du même client (alerte sinon), cherche un suffixe de code libre.
  Côté C#, `Entites.Prealables`/`EtapesASauter` : une étape n'est pas intégrée si une lecture dont elle dépend a échoué.
- **Poste local** : `RestaurerAsync` met à niveau (ou amorce) la base temporaire avant l'échange, puis échange par
  renommage (`_ancienne`). `AmorcerAsync` règle le fuseau `Europe/Paris` avec le compte administrateur. Verrou fichier
  `config/operation.verrou` (mise à jour, retour arrière ; le lancement attend). `EtatInstallation.OutilsRemplacesMiseAJour`.
  Réparation sans sauvegarde ou ratée : message, marqueur gardé ; une restauration choisie par l'utilisateur l'efface.
  Base d'une installation interrompue mise de côté (`systeme/base_abandonnee_…`). Planificateur arrêté par son numéro
  de processus (`config/planificateur.pid`) et relancé après restauration/réinitialisation.
- **Temps réel** : `EcouteurChangements.Rattrapage` après une coupure ; `Contexte` diffuse un changement sans numéro à
  chaque table suivie (les fiches ouvertes vérifient leur version).
- **Paramétrage** : `EnregistrerDroitsAsync(ajouts, retraits)` ; numéros et versions posés après validation de la
  transaction ; signaux d'un collègue repérés pendant un enregistrement ; message de clé étrangère distingué.
- **Documents** : `DepotImpressions.GrosNumeroEtiquette`, `SousTraitantDeLaLigne` (règle de `v_achats_attendus`),
  relance paginée, récap palettes avec page de totaux, libellés CMR.

## 8. Migrations
- Fichiers `src/FgTransports.Donnees/Migrations/NNNN_nom.sql`, appliqués dans l'ordre par `FgOutils migrer`,
  chacun dans une transaction, une seule fois (table `fg.migrations` avec empreinte : une migration déjà appliquée ne
  doit jamais être modifiée ; on en ajoute une nouvelle).
- `fg.equiper_table()` équipe une nouvelle table : sécurité de ligne, droits, horodatage, journal, temps réel.

## 9. Choix et raisons
| Choix | Raison |
|---|---|
| Client lourd WPF + PostgreSQL direct | Demandé (fonctionnement « comme Winfret »), rapide sur réseau local, pas de serveur web à maintenir. |
| Sécurité dans la base (RLS, déclencheurs) | Un client lourd peut être contourné ; la base est le seul endroit fiable. |
| Dapper plutôt qu'un ORM lourd | SQL explicite, lisible, rapide ; les règles de sécurité restent visibles. |
| Logiciel « autonome » (self-contained) | Aucun prérequis à installer sur les postes. |
| Documents sur le partage | Base légère, sauvegardes rapides ; empreinte SHA-256 pour détecter une altération. |
| pg_dump au format « custom » | Sauvegarde cohérente sans bloquer ; restauration sélective possible. |
| Détection des modifications « sans valider » (`SaisieEnCours`) | Ce qui tourne tout seul (indicateur chaque seconde, prix de la grille) ne doit jamais valider la cellule en cours : cela refermait les menus déroulants (corrigé en 1.10.3). Seuls Enregistrer et la fermeture valident la saisie. |

### Version 1.14.0 (migration 0022, lot 9 — travail à plusieurs)
Décisions de Ludovic du 11/12/2026 (cahier des charges §2, §3, §4, §8.3).
- **Verrou des fiches.** `fg.ouvrir_fiche(type, id)` : prend la main si personne ne l'a, sinon renvoie qui l'a.
  Un verrou d'une session fermée ou d'un poste qui ne se signale plus depuis 3 minutes (PC arrêté, plantage) ne compte
  plus ; sinon il ne tombe jamais avec le temps (chaque poste se signale toutes les minutes). Les deux ouvertures
  simultanées sont départagées par un verrou consultatif PostgreSQL.
  - Contrôle à l'écriture : déclencheur `c_verrou_fiche` sur `dossiers`, `dossiers_marchandises`,
    `dossiers_prefacturation`, `groupages`, `tiers`, `tiers_rib`, `tiers_prefacturation_defaut` : une écriture faite
    par `fg_app` sur une fiche tenue par une autre session est refusée (`FG018`, « ouvert par X »).
  - Ne sont **pas** bloqués : les traitements de la base (fonctions `security definer` : facturation, hausse gasoil,
    statuts…) et l'affectation d'un chauffeur depuis le planning (« Enlèvement par » / « Livraison par »).
  - `fg.liberer_verrou` et `fg.fermer_session` envoient `verrous.<type>` en temps réel : la fenêtre en lecture seule
    reprend la main toute seule. L'ancienne `fg.prendre_verrou` suit la même règle (postes pas encore à jour).
- **Dossier facturé, blocage partiel.** `fg.dossier_verrou` ne refuse plus que les changements des champs recopiés sur la
  facture (`fg.dossier_champs_factures` : client, facturable, colis, poids, ml, volume, palettes, totaux, facture) et
  des lignes de marchandise et de préfacturation (une réécriture à l'identique est acceptée). Le droit
  `dossiers.factures` (Compta, Secrétariat) passe outre, comme avant. Le poste ne recalcule plus colis / ml / poids
  taxable d'un dossier facturé.
- **Mises à jour obligatoires.** Le lanceur passe `--lanceur <chemin>` au logiciel. À la connexion, si le serveur
  publie une version plus récente (`versions/version.json`) ou si la base refuse la version (`FG002`), l'écran de
  connexion affiche « Une mise à jour est disponible » et un bouton **Mettre à jour** qui relance le lanceur ;
  la connexion est impossible avant. Un poste resté ouvert pendant la publication est déconnecté et relancé.
- **Publication depuis le PC de l'administrateur** (`FgTransports.Poste.PublicationServeur`) : refus si quelqu'un est
  connecté (sauf confirmation), dépôt des fichiers (inactifs), sauvegarde, migration de la base, puis activation et
  version minimale. Si la migration échoue, rien n'est activé. Le branchement sur le double-clic « Mettre à jour » se
  fera au passage au serveur (il faut l'adresse du serveur et le compte d'administration de la base).

### Version 1.15.0 (migration 0023, lot 10 — Claude branché sur le compte d'une personne)
Décision de Ludovic du 11/12/2026 : Claude peut chercher, créer et modifier des dossiers ; jamais la facturation.
- **Principe.** `FgClaude.exe` est un serveur MCP local (bibliothèque `ModelContextProtocol`, transport stdio) lancé par
  Claude Desktop sur le PC de la personne. Rien n'écoute sur le réseau ; il se connecte à la base comme le logiciel,
  avec le compte `fg_app` et une session ouverte par jeton.
- **Interrupteur (règle 1).** Module `claude` (Paramètres → Modules), éteint par défaut. Éteint : pas de nouveau
  jeton, pas de session Claude, `fg.a_droit` refuse tout à une session Claude, et le déclencheur `claude_eteint`
  ferme les sessions Claude en cours.
- **Jeton.** `fg.creer_jeton_claude(machine)` (seulement depuis une session du logiciel) crée un jeton aléatoire de
  32 octets ; la base n'en garde que l'empreinte SHA-256 (`fg.jetons_claude`) ; un nouveau branchement sur le même PC
  remplace l'ancien. Le poste le garde chiffré par Windows (DPAPI, profil de l'utilisateur) dans
  `%LOCALAPPDATA%\FgTransports\claude\jeton.dat`. `fg.revoquer_jetons_claude` coupe aussi les sessions Claude ouvertes.
- **Session Claude.** `fg.ouvrir_session_claude(jeton, version, machine)` ouvre une session `origine = 'CLAUDE'`
  (machine « Claude <PC> »). Ses droits = droits de la personne ∩ droits marqués `permis_claude` (dossiers, tiers,
  consultations). La contrainte `droits_claude_sans_facturation` interdit de marquer `factures.*`, `fournisseurs.*`,
  `reglements.*`, `dossiers.factures` et `tiers.rib`. `fg.a_droit` applique ce filtre, donc toutes les fonctions de
  la base aussi ; jamais d'administrateur par Claude. Le journal note « LOGIN (via Claude) ».
- **Outils** (`ServiceClaude`) : `rechercher`, `lister_dossiers`, `lire_dossier`, `lire_tiers`, `listes_de_choix`,
  `creer_dossier`, `modifier_dossier`, `changer_statut`. Les tiers se désignent par code ; si un nom correspond à
  plusieurs tiers, l'outil renvoie la liste pour que Claude demande. Les erreurs (droits, verrou de fiche, dossier
  facturé, conflit de modification) reviennent en texte à Claude. Mêmes règles que les fenêtres : verrou des fiches
  (`FG018`), contrôle de version (pas d'écrasement), valeurs par défaut du donneur d'ordre.
- **Branchement** (menu Fichier) : crée le jeton, l'écrit, et déclare `fg-transports` dans
  `claude_desktop_config.json` (emplacement habituel et version Microsoft Store), sans toucher aux autres réglages.
  À chaque démarrage du logiciel, le chemin de `FgClaude.exe` est remis à jour (il change de dossier à chaque mise à
  jour). `FgClaude.exe` est publié en un seul fichier à côté du logiciel (kit de test et kit serveur).

### Version 1.16.0 (migration 0024 — réponses de Ludovic aux questions de l'audit n°2)
- **Remboursement d'un avoir (R13).** `fg.reglements.sens` = `ENCAISSEMENT` (montant > 0) ou `REMBOURSEMENT`
  (montant < 0). `fg.enregistrer_remboursement` : montants saisis en positif, pointés en négatif sur les factures
  dont le reste est négatif (« avoir à rembourser »), total entièrement pointé, entrée `REMBOURSEMENT` au journal de
  chaque facture. `v_reglements` expose `sens` ; « non affecté » reste à 0.
- **Clients d'une hausse gasoil (P11).** `fg.modifier_clients_hausse_gasoil(hausse, tiers[])` : clients ajoutés et
  retirés, contrôle de chevauchement avec les autres hausses, recalcul des dossiers non facturés de la période pour ces
  clients, journal. `fg.appliquer_hausse_gasoil` ne fait plus que cocher ses clients dans la liste habituelle
  (`soumis_hausse_gasoil`) ; un client retiré d'une hausse y est décoché.
- **Conditions de paiement (P12).** `RegleFacturation.Conditions` remplace `{echeance}` dans `facture.conditions` par
  « à réception de facture » ou « au plus tard le JJ/MM/AAAA » (« à l'échéance indiquée » dans une relance). Le texte
  par défaut est passé à « Paiement {echeance}. … » s'il n'avait pas été changé.

### Version 1.60.0 (quatre protections de facturation acceptées le 18/12/2026, migration 0064)
- `DepotFacturation.EmettreAsync(..., totauxAttendus)` : après `fg.emettre_facture` (dossiers verrouillés), relit
  `total_vente` dans la même transaction et lève `ErreurMetier` si un montant diffère de celui affiché (annulation
  complète, aucun numéro consommé). `EcranAFacturer` passe le montant de chaque ligne.
- 0064 : `fg.reserver_export_factures(du, au)` pose `exportee_le = now()` sur les factures non exportées en une seule
  requête (droit `factures.exporter`) ; `fg.annuler_export_factures(ids, reservee_le)` ne remet à vide que celles qui
  portent encore cette date. `DepotFacturation.ReserverExportEbpAsync` réserve et prépare le fichier dans la même
  transaction ; l'écran annule la réservation si le fichier n'est pas enregistré. L'export « toutes » reste sans réservation.
- 0064 : `fg.supprimer_facture_test` verrouille la numérotation `FACTURE` (après les dossiers, ordre de l'émission),
  refuse une facture qui n'est pas `prefixe || (prochain - 1)` ou déjà exportée (`exportee_le`), et rend le numéro (`prochain - 1`).
- 0064 : `dossiers.limite_liste` passe de 100000 à 5000 s'il n'avait pas été changé ; repli du code à 5000.

### Version 1.59.0 (nom « Escale TMS » et audit des trois relecteurs du 18/12/2026, migration 0063)
- Nom affiché « Escale TMS » partout (fenêtres, raccourcis, PDF, titres de version). Les noms internes ne changent pas :
  dossiers d'installation, base, service `FgTransportsSauvegarde`, fichiers `FG-Transports-*.zip` (les anciennes
  versions les cherchent pour se mettre à jour), sel de `ConnexionWinfretLocale`. `OutilsWindows.CreerRaccourcis`
  retire « FG Transports.lnk » du bureau et « Lancer FG Transports.lnk » s'ils ouvraient cette installation (essai CI).
- 0063 : `fg.transaction_terminee(xid8)` (vrai pour un identifiant au-delà de `pg_snapshot_xmax`, venu d'une base
  restaurée) remplace `pg_xact_status` dans le ménage de `debut_facturation` et `fusionner_tiers` ;
  `gasoil_recalculer_dossier` lit le dossier `for update` ;
  `tva_facture`, `ligne_facture_creditee` exigent `peut_lire_factures()`, l'attendu `peut_lire_factures_fournisseurs()` ;
  12 index (tiers liés aux dossiers, étapes, groupages, plannings non groupés, `tiers(code text_pattern_ops)`, dossiers
  à facturer / non livrés, confirmations imprimées).
- Sauvegardes : `MoteurSauvegarde.TablesSansDonnees` (sessions, verrous, échecs de connexion, tables de transactions)
  exclues des deux `pg_dump` ; échec planifié retenté après 30 min ; nom de fichier numéroté s'il existe déjà.
- Restauration et installation serveur : mises à jour d'après restauration sous `set local role fg_proprietaire`.
- Mises à jour : une réponse d'erreur de GitHub donne `VersionPubliee.SansReponse` (aucun fichier local accepté).
- Liste des dossiers : filtre de période réécrit pour utiliser les index ; accueil : comptages par la base.
- Relecture : le `for update` de `gasoil_recalculer_dossier` peut, très rarement, croiser une émission de facture
  sur les mêmes dossiers (ordres de verrouillage différents) : PostgreSQL annule alors l'une des deux (40P01), qu'il
  suffit de relancer. Accepté : c'est visible, alors qu'avant la hausse pouvait manquer sur la facture sans message.
- Désinstallation : l'ancien raccourci « FG Transports » n'est retiré que s'il ouvrait cette installation ; la
  restauration cherche aussi « FG Transports - copie des données de test » ; la purge garde le format `-N.dump`.

### Version 1.58.0 (fiabilisation du 18/12/2026, migrations 0060 à 0062)
- 0060 « vitesse et sécurité » (question 2 de l'audit complet) : `fg.attendu_facture_fournisseur` calcule directement sur
  les dossiers de la facture (même règle que `fg.v_achats_attendus`, test d'équivalence `VitesseSecuriteTests`) au lieu
  d'agréger toute la vue à chaque facture ; index `factures(facture_origine_id)`, `reglements_affectations(reglement_id)`,
  `dossiers_prefacturation(sous_traitant_id)`, `dossiers(numero text_pattern_ops)`, `tiers(ville_norm text_pattern_ops)`.
  `tva_facture`, `tiers_bloque_message`, `gasoil_base`, `verrou_detenteur`, `ligne_facture_creditee` (et l'attendu)
  ne répondent qu'avec `session_user <> 'fg_app' or fg.session_valide()`.
- 0061 : `fg.grille_enregistrer` devient une enveloppe de `fg.grille_enregistrer_sans_journal` (retirée à `fg_app`) qui
  compare `fg.grille_prix_instantane` avant/après et écrit `PRIX` au journal (`{ "2-3 palettes / 33": {avant, apres} }`) ;
  `fg.grille_supprimer` journalise tous les prix de la grille supprimée.
- 0062 : `sauvegarde_parametres.alerte_heures` (0 à 720, 26 par défaut). `AlerteSauvegarde.Message` (Domaine) ;
  `DepotSauvegardes.DerniereReussiteAsync` ; `FenetrePrincipale` revérifie toutes les 15 minutes.
- `LimitesFichiers` (SEC-030) : 300 Mo et 1 000 pages pour les PDF de CMR, 300 Mo pour les imports.
- `Clavier.InstallerCtrlS` : gestionnaire de classe `KeyDown` sur `Window` ; sans `KeyBinding` Ctrl+S propre, Ctrl+S
  actionne le bouton `IsDefault` visible. `ClavierEcransTests` vérifie Échap et Ctrl+S sur toutes les fenêtres.
- Actions GitHub figées par empreinte de commit (SEC-020), vérifié par `GardeFousDepotTests`.
- Non-régression face à Winfret : `ComparaisonWinfretTests` et `docs/plan-tests-et-retour-arriere.md`.

### Version 1.57.0 (audit de nuit n°7, migration 0059)
- `fg.garder_un_type_admin()` : trigger de contrainte différé sur `fg.types_compte`, FG013 s'il ne reste aucun type
  `est_admin` et `actif`.
- `fg.degrouper_dossier(dossier, etapes_confirmees bigint[])` : FG001 si les étapes groupées ont changé depuis la
  confirmation ; `DepotGroupages.RetirerDossierAsync(dossier, etapes)`.
- `fg.palettes_depuis_cmr` / `fg.valider_palettes_cmr` : dossier verrouillé (`for update`), refus d'un dossier archivé
  (FG013), IDENTIQUE efface le doute, validation conditionnée à la version de la grille (FG003).
- `fg.supprimer_facture_test` : pour un AVOIR, les dossiers reviennent sur `facture_origine_id` (FG015 s'ils ont été
  refacturés). `DepotScansCmr.JoindreAsync` refuse un dossier archivé.
- Client : `Telephonie.ModeleSur` (liste blanche de schémas d'URL), `FichiersJoints.NomSur` (noms réservés Windows,
  120 caractères), export ZIP écrit en `.en-cours` puis renommé, `SignaturesCmr` calé sur les traits imprimés,
  `PdfTraceur`/`TraceurWpf` réduisent la police jusqu'à 60 % pour faire tenir un texte.
- Audit complet (`AUDIT.md`) : `JournalTechnique` (Donnees ; un fichier par mois, 6 mois) alimenté par `Dialogues.Erreur`,
  `UnobservedTaskException`, `AppDomain.UnhandledException` et `TraductionErreurs`. `Base` traduit toute `NpgsqlException`
  (connexion perdue → `ErreurMetier("RESEAU")`) ; 40001 / 40P01 / 55P03 → message « un collègue modifiait… ».
  `Telephonie.ModeleSur` : liste blanche de schémas. `GardeFousDepotTests` vérifie les règles du dépôt ; `.editorconfig`
  et `dotnet format whitespace --verify-no-changes` en intégration continue.

### Version 1.56.0 (debug n°36 et n°37, migration 0058)
- `fg.degrouper_dossier(dossier)` (security definer, droit `groupages.modifier`) : rassemble les étapes groupées du
  dossier, appelle `fg.degrouper` (mêmes effets : chauffeur posé par le groupage retiré), écrit `DEGROUPAGE` au journal
  du dossier, renvoie le nombre d'étapes. `DepotGroupages.RetirerDossierAsync`. Menu de la liste des dossiers, actif
  seulement avec une ligne sélectionnée, confirmation qui nomme les groupages.
- Dossiers archivés (`fg.dossiers_archives`) exclus en plus de : `DepotPalettes.AVerifierAsync` / `NombreAVerifierAsync`,
  `DepotGroupages.ArrivagesAsync`. `DossierPourCmr.Archive` : l'écran de rangement des CMR traite un dossier archivé
  comme introuvable, avec le motif. Restent visibles exprès : factures émises et fournisseurs reçues (`v_achats` pour
  les lignes déjà rattachées), soldes et historique palettes, statistiques, recherche globale.

### Version 1.55.0 (debug n°35 — métrage tapé à la main, sans migration)
- `FenetreDossier.SynchroniserLignes` (appelé à chaque enregistrement) : après la validation de la case en cours,
  recalcul éventuel si les lignes ont changé, puis `MetrageTape` : `ml_force` = « le métrage affiché n'est pas celui du
  calcul ». Avant, un métrage validé seulement à l'enregistrement (Ctrl+S dans la case) gardait `ml_force = false` et
  `DepotDossiers.CalculerAsync` le remplaçait par le calcul (0 sans emballage à métrage).

### Version 1.54.0 (une croix dans une case palettes vaut 0, sans migration)
- `LecteurChiffres.Croix` = classe 11 (réseau 784-256-128-12) ; `entrainer_chiffres.py` génère des croix à la main
  (`Croix()`, 4 styles) et un chiffre recouvert d'une croix reste « pas un chiffre ». Seuil 0,98 : 97,9 % des croix
  lues sûres ; chiffres pris pour une croix sûre : 0,02 % (MNIST), 0 (stylo).
- `PalettesCmr.DeciderCase` : croix seule, sans nombre imprimé → 0 sûr si ≥ 0,98, sinon doute avec 0 proposé ; tout
  autre signe non chiffre (classe ≥ 10) → doute. Tests : décision, et croix écrites sur une CMR scannée.
- Essai d'un apprentissage avec des croix « < » croisées près d'un bout : les vraies croix devenaient « croix »
  (≈ 0,8–0,9, donc doute) mais trois cases chiffrées sûres repassaient en doute : non retenu.

### Version 1.53.0 (lecture des palettes réglée sur de vraies CMR scannées, sans migration)
- `PalettesCmr.Caler` : chaque case est recalée sur ses propres traits (haut du bandeau, haut et bas de la case, bords
  gauche et droit) dans une fenêtre autour de la position attendue ; l'échelle d'impression en sort (≈ 0,96 quand
  l'imprimante « ajuste à la page »). La zone lue est convertie avec ce calage.
- `RepereCmr.Extraire` ne borne plus la zone à l'image : le hors-image est blanc, la zone garde sa position (sinon la
  case Chargées d'une page réduite était décalée de 2 mm).
- `LireCase` : la zone va jusqu'au bord droit (nombre imprimé collé au bord) ; bords verticaux effacés
  (`EffacerBords`) ; on écarte poussières (< 1,2 mm), encre restée dans le bandeau gris, restes de traits ; libellé
  toléré jusqu'à +2 mm (encre qui bave) ; encre qui touche le bas de la zone = gêne « écriture qui dépasse sous la
  case ».
- `LecteurChiffres.Lire` : six vues (telle quelle, ±8°, inclinée ±0,25, épaissie) ; classe et probabilité = moyenne des
  vues ; `ProbabiliteDirecte` (vue telle quelle) sert seulement à reconnaître le nombre imprimé attendu (≥ 0,6).
- Poids réentraînés avec des chiffres « au stylo » (gabarits de tracés par chiffre, lissés, épaisseur et inclinaison
  variables) en plus de MNIST, des chiffres imprimés et des 1/7 français. Seuil 0,98 : 99,2 % des chiffres au stylo
  lus sûrs, 0,06 % d'erreurs parmi eux. Sur les 13 vraies CMR de test : 32 cases sur 52 lues sûres, 0 erreur.
- Tests : page réduite à 96 % (200 dpi), chiffre qui descend sous la case.

### Version 1.52.0 (migration 0057 — palettes Europe lues sur les CMR scannées, debug n°33)
- `Domaine.Dossiers.RepereCmr` : repérage commun de la CMR scannée (code-barres FG, orientation, recalage), extrait de
  `SignaturesCmr` ; `Extraire` rend une zone en mm à l'endroit.
- `Domaine.Dossiers.LecteurChiffres` : petit réseau de neurones (784-256-128-11, classe 10 = « pas un chiffre »),
  poids en ressource `Ressources/chiffres.bin` (format FGCH1), entraîné par `outils/chiffres/entrainer_chiffres.py`
  sur MNIST (manuscrit public, CC BY-SA 3.0), chiffres imprimés Liberation, « 1 » à crochet et « 7 » barré français,
  et ratures. `Normaliser` reproduit exactement la préparation du script. Rien ne sort du poste.
- `Domaine.Dossiers.PalettesCmr` : `LireCases` (zone de chaque case + bandeau au-dessus, traits du cadre effacés,
  composantes d'encre, libellés imprimés écartés, écriture sur le libellé = gêne, morceaux d'un même chiffre fusionnés,
  trait > 11 mm = rature) puis `Decider` (retire le nombre imprimé attendu, à droite et de la taille du 11 pt gras ;
  introuvable = doute ; puis un seul nombre de 1–2 chiffres, chaque chiffre ≥ 0,98 de confiance, ≤ 66, égal à
  l'imprimé s'il y en a un). Testé sur de vraies CMR rendues, écrites au « stylo » et scannées (décalées, à l'envers).
- `LectureScans.PageLue.Palettes` + `ImagePalettes` (PNG du bandeau). `DepotPalettes.ImprimeesAsync` (même règle que
  l'impression), `DepuisCmrAsync` → `fg.palettes_depuis_cmr` (security definer, droit `dossiers.modifier`) :
  RIEN / IDENTIQUE / ENREGISTRE / A_VERIFIER ; une grille existante différente n'est jamais écrasée.
- Table `fg.palettes_a_verifier` (une par dossier, image PNG) ; `fg.valider_palettes_cmr` (droit `palettes.saisir`,
  contrôle de version du lot et de la grille, journal PALETTES_CMR). `FenetrePalettesAVerifier`, bouton dans
  `EcranPalettes`, proposition à la fin du rangement dans `FenetreScanCmr`.

### Version 1.51.0 (migration 0056 — nouveautés Winfret V.6 n°06, 09, 13, 14)
- n°06 : `tiers.demat_adresse_vente/achat`, `hors_reforme`, `hors_reforme_motif` (onglet « Dématérialisation ») ;
  `agences.adresse_facturation_electronique` (descripteur Agences). Règle `Domaine.Tiers.Dematerialisation.Anomalie`
  (testée : étranger et hors réforme exclus, SIREN manquant / clé fausse / fictif / différent de la TVA, une adresse
  électronique suffit si le SIREN manque). `DepotTiers.AnomaliesSirenAsync` + `FenetreControleSiren`.
- n°09 : `DepotExportDocuments` (catégories de `fg.documents` + PDF émis de `fg.factures`), noms par
  `Domaine.Systeme.ExportDocuments` (un sous-dossier par catégorie, jamais d'écrasement), sortie ZIP, fichiers
  introuvables listés dans LISEZ-MOI.txt. Droit `documents.exporter` (Compta, Secrétariat, Direction) vérifié en base par
  `fg.noter_export_documents`, qui écrit le journal (objet « documents », opération EXPORT).
- n°13 : `Domaine.Systeme.Telephonie` (numéro réduit aux chiffres, lien selon `telephonie.lien`, « tel:{numero} » par
  défaut) ; `Services.Appel` ouvre le lien par Windows. Paramètre `telephonie.actif`.
- n°14 : `DossierLigne.ConfirmationPar/Le` : dernière ligne `fg.impressions` CONFIRMATION hors APERCU (jointure latérale).

### Version 1.50.0 (migration 0055 — avoirs par ligne, signatures CMR)
- `factures_lignes.ligne_origine_id` : une ligne d'avoir pointe la ligne qu'elle crédite. `fg.ligne_facture_creditee`
  (les anciens avoirs, sans lien, sont lus par dossier). `fg.avoir_sur_lignes` (cœur, non accordé à fg_app) ;
  `fg.emettre_avoir` (par dossiers, même signature) et `fg.emettre_avoir_lignes` passent par lui. Un dossier n'est
  rouvert (facture_id, verrouille, statut à facturer) que si toutes ses lignes de la facture sont créditées.
- `FenetreAvoir` : lignes à cocher groupées par dossier (`DepotFacturation.LignesPourAvoirAsync` / `AvoirLignesAsync`).
- « Factures et avoirs à envoyer » : colonne `TypeDocument`.
- `SignaturesCmr` (Domaine, testé sur un vrai rendu de CMR scanné) : repère le code-barres FG, détecte l'orientation,
  recale en hauteur, puis mesure l'encre (pixels < 140, en ‰) dans les cases 22 et 24. Seuil `cmr.seuil_signature`
  (3 par défaut). `LectureScans.PageLue.Signatures`.
- Table `fg.cmr_anomalies` (une par dossier, effacée au rangement de la CMR) ; `fg.noter_anomalie_cmr` ; colonne
  « Anomalie CMR » dans En attente de CMR ; bouton « Ranger quand même ».

### Version 1.49.0 (migration 0054 — séance de debug du 16/12/2026)
- Groupages : `cloture` gardée en base mais toujours faux (déclencheur `groupage_jamais_cloture`) ; filtre, colonne,
  case et bandeau retirés. `FiltreGroupages` n'a plus `InclureClotures`.
- `types_planning.affiche_par_defaut` (paramétrable) remplace le test « libellé commence par Traction » ; 03 et 04
  renommés « Quai de Lille » / « Quai de Bordeaux » s'ils n'avaient pas été changés. `fg.sens` : BORD_LIV avant
  LILLE_LIV si l'ordre d'origine n'avait pas été touché.
- `SelecteurTiers` : `AccepteCodeHorsRole` (code exact hors rôle accepté, affiché en orange) et `CreationPermise`.
- Fiche dossier : navigation par Entrée (`Fenetre_PreviewKeyDown`, `Clavier.Traiter`), édition en un clic du tableau
  Marchandises, TVA de l'article reprise sur les lignes de préfacturation.
- `SaisieNombre` (Domaine, testé) + `SaisieDecimale` (gestionnaire de classe sur `TextBox.PreviewTextInput`) : « . »
  devient « , » quand la propriété liée est décimale.
- `EditeurTable` : booléens en `ColonneCase`, barre « Utilisé » (tout cocher / décocher / afficher les non utilisés ;
  filtre `actif or actif is null`).
- `PrefacturationDefaut` (Domaine, testé) : 3 lignes au plus (déclencheur différé `prefacturation_defaut_maximum`,
  à l'insertion seulement pour ne jamais bloquer une fusion de tiers) ; remplacement au changement de donneur d'ordre
  d'un nouveau dossier tant qu'aucun prix ni gasoil n'est saisi.
- Dossiers : tri `cree_le desc`, limite `dossiers.limite_liste` (100 000) avec avertissement quand la liste est coupée.
- `LigneAFacturer.Tva`, `GroupageColore` (Attente CMR), compteur de relances.
- `fg.supprimer_facture_test` (SECURITY DEFINER) : administrateur hors Claude, `facturation.suppression_test = 'oui'`
  (mis à « non » par l'installation du serveur) et `fg.base_locale()` ; refus si avoir ou règlement. Les déclencheurs
  d'immuabilité laissent passer la suppression seulement avec le réglage de session `fg.suppression_facture_test`
  posé par cette fonction (`current_user <> session_user`) ; un `delete` direct reste refusé (testé).

### Version 1.48.0 (sans migration — retours de test du 16/12/2026)
- `GrilleTableur.AjusterColonnes` : largeur `Auto` sur les colonnes visibles, mesure, puis `LargeurColonnes`
  (Domaine/Ecrans, testé) borne chaque colonne (40–360 px) et répartit la place libre au prorata. Bouton « Colonnes »
  de la barre d'outils (toutes les grilles visibles de l'onglet), menu Fichier et menu des en-têtes. Rien n'est
  enregistré automatiquement : la disposition reste celle du modèle de l'utilisateur.
- `CentrageVertical.Actif` (propriété attachée), posée par le style implicite de `WrapPanel` : les enfants à
  l'alignement vertical par défaut (étiré) sont centrés ; un alignement choisi dans l'écran est respecté.
- `ListeDossiers` : `CellStyle` sans cadre sur la case active, sélection d'un bleu un peu plus franc sur toute la ligne.

### Version 1.47.0 (sans migration — nouvelle présentation des documents)
- Maquettes refaites par Ludovic (avec ChatGPT) et validées le 16/12/2026 pour l'étiquette, la facture / l'avoir, la
  relance, la confirmation d'affrètement et le récapitulatif palettes. CMR (document réglementé, maquette avec textes
  superposés) et manifeste (la maquette passait en portrait, trop étroit pour une tournée) inchangés.
- `Habillage` (Gabarits.cs) : en-tête commun (logo ou raison sociale, titre 19 pt, ligne de références), coordonnées de la
  société à gauche, blocs encadrés à barre de titre grise `#EEEEEE`, cases d'en-tête de tableau, pied de page.
- Aucune donnée imprimée n'est ajoutée ni retirée ; le code-barres de l'étiquette garde la valeur « dossier / code
  destinataire ». Les règles de pagination (facture, relance, récap palettes) sont celles d'avant, vérifiées par
  `MiseEnPageTests`.

### Version 1.46.0 (migration 0053 — onglet Compta réservé)
- Droit `tiers.compta` (Compta et Secrétariat d'office, réglable par type de compte). Déclencheur `b_compta_droit`
  (`tiers_compta_droit`) : pour une session du logiciel sans ce droit, refus (FG001) de tout changement des délais,
  fin de mois, modes de règlement, régime de TVA et comptes client / fournisseur ; à la création, seules les valeurs de
  départ (30 jours, rien d'autre) passent. Un texte vide vaut « rien ». La reprise et la fusion ne sont pas concernées.
- `FenetreTiers` : `ContenuCompta` grisé et `BandeauCompta` affiché sans le droit (`Droits.TiersCompta`).

### Version 1.45.0 (migration 0052 — réponses de Ludovic à l'audit n°6)
- **Client bloqué** : `v_a_facturer` n'a plus l'anomalie « Client bloqué » (le blocage ne concerne que les nouvelles
  commandes). `dossier_tiers_bloques` : à la création, les 5 tiers sont contrôlés ; en modification, seuls donneur d'ordre,
  expéditeur et destinataire (le groupage pose librement son chauffeur dans `enlevement_par_id` / `livraison_par_id`).
  `FenetreDossier` : « Enlèvement par » / « Livraison par » refusent un tiers bloqué seulement sur un nouveau dossier.
  Fusion avec une fiche bloquée : avertissement (`FenetreFusion.AvertissementBloquees`, `DepotTiers.CodesBloquesAsync`).
- **Délai de paiement** : défaut de `tiers.delai_paiement_jours` à 30 (et `FicheTiers`). Migration : fiches à 0, en fin de
  mois ou reprises de Winfret → 30 jours sans fin de mois (fournisseur reprise → 30). `reprise_integrer` (étape tiers) et
  `reprise_tiers_complements` n'écrivent plus de délai ; `AnalyseExport` ne lit plus que la lettre du mode de règlement.
- **Mode de règlement sur la facture** : `modes_reglement.mention_facture` ({IBAN}, {BIC}, {SOCIETE}) et `code_facturx`
  (UNTDID 4461 : 58 virement SEPA, 20 chèque, 59 prélèvement, 1 LCR non précisé). `factures.reglement` (jsonb) est posé par
  le déclencheur `facture_reglement` à l'émission (figé ensuite). `ReglementFacture.Mention` / `CodeFacturX` (Domaine) ;
  `FactureDoc.Reglement` / `CodePaiement`, `RelanceDoc.Reglement` ; sans mode : virement sur notre IBAN comme avant.
  Factur-X : le compte (IBAN) n'accompagne que les codes de virement.
- **Fiche tiers** : onglet « Compta » (comptabilité client + fournisseur) ; l'onglet « Fournisseur » est supprimé.
- **Suivi des factures** : paramètre `suivi.tranches_retard` (« 1:#F59E0B;15:#EA580C;30:#DC2626;45:#7F1D1D »,
  « aucune » = pas de couleur) lu par `RetardFactures` ; colonne « Retard (j) » et fond de ligne `RetardFactures.Teinte`.
  `LigneSuiviFacture.Procedure` crée une case vide par étape dans `DatesEtapes` (plus d'erreurs de liaison).
- **Claude et « livré »** : déclencheur `claude_sans_livraison` sur `dossiers` (statut `marque_livre` ou `livre_le` posé par
  une session Claude → refus FG005) ; `ServiceClaude` refuse et ne propose pas ces statuts.

### Version 1.44.0 (migration 0051 — corrections de l'audit de nuit n°6)
Rapport : `docs/audits/2026-12-audit-nuit-6.md`.
- **Fusion et tiers bloqués** : `dossier_tiers_bloques` laisse passer les écritures de la fusion (`fg.en_fusion_tiers()`) :
  rattacher des dossiers à une fiche gardée bloquée n'est pas un choix de tiers. `fusionner_tiers` retire sa marque de
  `fusion_transactions` en fin de fonction (elle restait valable jusqu'à la fin de la transaction).
  `DepotTiers.FusionnerGroupeAsync` fusionne un groupe dans une seule transaction (tout ou rien).
- **Identifiants « bidon »** : `Identifiants.SirenComparable` / `TvaComparable` (SIREN valide et pas un seul chiffre répété ;
  TVA valide, avec des chiffres) servent aux deux recherches de doublons. Clé « code » de la recherche rapide : 3 caractères
  (les codes sont proches dès 3 caractères communs). Le test d'équivalence couvre codes courts, accents, valeurs bidon.
- **Reprise de l'export des tiers** : `AnalyseExport` retire d'une fiche les champs dont la colonne est absente du fichier
  (`ColonnesDesChamps`), et `ResumeExport.ColonnesTiersAbsentes` les liste. L'étape `tiers` de `reprise_integrer` n'écrit
  une colonne que si la clé est présente dans la ligne (`case when j ? 'cle' …`) : la reprise par la base donne toujours
  toutes les clés (valeurs nulles comprises), rien ne change pour elle. Zéros de tête remis (code postal 4 chiffres et SIREN
  8 chiffres lus comme nombres). « -1 » et « O » valent « oui ».
- **Claude et la hausse gasoil** : `claude_sans_facturation` laisse passer les écritures faites par les déclencheurs de la base
  (`pg_trigger_depth() > 1`) et la suppression d'une ligne de hausse (refaite aussitôt). L'ajout de lignes n'est permis qu'à un
  dossier créé dans la même opération (`xmin` **et** `cree_le = now()`).
- **Écrans** : `SelecteurTiers.Choisir` (chargement par le programme) retient le tiers déjà enregistré, qui peut être re-choisi
  même bloqué ; le bouton « + » passe par le contrôle du blocage. `FenetreDossier.RetirerTiersBloquesDeLaCopie` à la
  duplication. `EcranReprise` : fusion des groupes cochés sans arrêt au premier échec.
- **Poste** : `ReinitialiserAsync` remet la copie de sécurité en cas d'échec ; `CopieAvantImpossibleException` permet de
  restaurer sans copie (après confirmation) quand la base est absente ou abîmée ; bouton « Choisir un autre fichier… » ;
  `RevenirAsync` écrit l'état avant de recopier l'outil ; planificateur arrêté avec ses processus enfants (pg_dump) ;
  `Telechargements` lu par `SHGetKnownFolderPath` ; `pg_terminate_backend(pid, 5000)` avant l'échange de bases.
  `Restauration` (FgOutils) supprime la base cible si la restauration échoue ou est refusée.
- **Npgsql** : `GssEncryptionMode = Disable` (pas de tentative Kerberos à chaque connexion), `TimeSpanTypeHandler`
  (`time` → `TimeSpan`).

### Version 1.43.0 (migration 0050 — corrections de l'audit de sécurité R2)
Registre : `.security-audit/` (SEC-014 à SEC-033). Principe rappelé : chaque poste connaît le mot de passe de `fg_app`,
la base doit donc contrôler seule chaque droit, en lecture comme en écriture.
- **Mises à jour (SEC-014)** : `MisesAJourEnLigne.Controler` décide pour un fichier : identique à l'empreinte publiée,
  différent, inconnu de la page des versions (refusé) ou « à confirmer » (seulement quand la page est injoignable).
  `FichierLocalAcceptable` : un fichier de Téléchargements doit porter exactement le numéro de la dernière version publiée.
- **Fusion de tiers (SEC-015)** : le passe-droit du déclencheur `tiers_blocage_droit` est une ligne de
  `fg.fusion_transactions` (clé = transaction), écrite seulement par `fusionner_tiers`, comme `facturation_transactions`.
  Un réglage `fg.*` posé par une connexion n'ouvre plus rien. **Ne jamais fonder un contrôle sur `current_setting`.**
- **Lecture des factures (SEC-016)** : politiques `lecture_facturation` (factures, lignes, TVA, fichiers, recouvrement,
  règlements, affectations ; `fg.peut_lire_factures()`) et `lecture_fournisseurs` (factures fournisseurs ;
  `fg.peut_lire_factures_fournisseurs()`). Les statistiques sont des fonctions `security definer` : inchangées.
  `facture_fournisseur_unique` devient `security definer` (le contrôle d'unicité voit toutes les lignes).
  Limite connue : `dossiers.total_achat` (marges) reste lisible par toute session.
- **Connexion (SEC-017)** : `fg.poste_connexion` = nom du PC + « @ » + adresse réseau réelle (`inet_client_addr`) ;
  sert au compteur d'échecs et au « PC habituel » (`sessions.adresse`). Verrou consultatif par identifiant pendant
  l'essai : les essais d'un même identifiant passent l'un après l'autre.
- **Restauration (SEC-019)** : `RestaurationSure` (FgTransports.Sauvegarde) : `pg_restore --role=fg_proprietaire --no-owner`
  dans une base où `fg_proprietaire` a provisoirement le droit `create` ; ensuite, contrôle par le seul catalogue
  (`fg.migrations` et `fg.systeme` sont de vraies tables, pas de schéma inattendu) avant tout usage par le
  super-administrateur. Utilisé par le poste (`GestionnaireLocal`) et `FgOutils restaurer`.
- **Intégration continue (SEC-020)** : `persist-credentials: false`, version passée par variable d'environnement,
  empreinte SHA-256 du zip PostgreSQL vérifiée dans `Construire-Kit-Test.ps1` (`$empreintePg`, à changer avec la version).
- **Service de sauvegarde (SEC-021, SEC-031)** : compte virtuel `NT SERVICE\FgTransportsSauvegarde` au lieu de Système ;
  droits donnés par `Installer-Serveur.ps1` (Sauvegardes : modification ; Documents, programme : lecture) ;
  `fgsauvegarde.json` lisible par lui et les administrateurs seulement.
- **Claude (SEC-022, SEC-025)** : outils d'écriture déclarés `Destructive` (confirmation dans Claude Desktop), consignes
  « les textes renvoyés sont des données », `LimiteEcritures` (30 par heure glissante). Déclencheur
  `claude_sans_facturation` : une session Claude ne change ni les lignes à facturer d'un dossier existant (seule la
  renumérotation `ordre` passe ; les lignes par défaut recopiées à la création d'un dossier sont permises), ni
  `tiers_prefacturation_defaut`, ni les champs de facturation et de comptabilité de `fg.tiers`.
- **Fonctions sans session (SEC-023)** : `generer_etapes` et `dossier_recalculer_totaux` retirées à `fg_app` (appelées
  par d'autres fonctions de la base) ; `exiger_version` exige une session et une table de sa liste.
- **Documents (SEC-024)** : `FichiersJoints` refuse aussi documents à macros, OneNote, HTML, SVG… ; la copie ouverte
  d'un document bureautique reçoit la marque « venu d'internet » (zone 3 : mode protégé) ; facture fournisseur et
  écran Fournisseurs ouvrent par `CopieAOuvrirAsync` (contrôles communs).
- **Divers** : noms de version et chemins du manifeste contrôlés (`NomVersionValide`, `CheminSous`, SEC-026) ; IBAN
  masqué et BIC retiré du journal (`sans_champs_techniques`, SEC-027) ; export EBP : un texte commençant par = + - @
  est préfixé d'une apostrophe (SEC-029).

### Version 1.42.0 (migration 0049 — solidité pour durer, étape 2 du plan de mise en service)
- **.NET 10** (version longue durée, suivie jusqu'en novembre 2028) pour tous les projets ; paquets Microsoft 10.0.x,
  **Npgsql 10**. Npgsql 10 lit les colonnes `date` en `DateOnly` : `DateTimeTypeHandler` (Dapper) garde `DateTime`
  partout ; les réglages Dapper sont faits par un `ModuleInitializer` de `FgTransports.Donnees` (`ReglagesDapper`).
  PostgreSQL reste en 16 (suivi lui aussi jusqu'en novembre 2028).
- **Migration 0049** : le retrait des droits par défaut posé à l'amorçage (`… in schema fg revoke execute … from public`)
  était sans effet (un retrait par schéma n'annule pas le droit global). Retrait global pour `fg_proprietaire` ; chaque
  fonction alors ouverte à tous (hors déclencheurs et procédures) est donnée nommément à `fg_app`, puis tout est retiré à
  `public`. **Désormais, toute nouvelle fonction doit être donnée explicitement** (`grant execute … to fg_app`).
- **Doublons de l'écran Tiers** (`RechercheDoublonsTiers.Chercher`) : tiers préparés une fois (trigrammes numérotés et
  triés), borne de Jaccard par les tailles, chaque paire examinée une seule fois (dans le groupe de sa première clé
  commune), groupes traités en parallèle. Résultat identique (test d'équivalence avec la règle `Comparer`).
- **Restauration** (`GestionnaireLocal.RestaurerSansVerrouAsync`) : remet les documents joints rangés à côté de la
  sauvegarde (`<dossier du fichier>\documents`, `Sauvegardes\documents`) ; un dossier des documents ou des sauvegardes
  enregistré dans la base mais absent du PC reprend celui de l'installation.
- **Essai « catastrophe »** dans la vérification GitHub : `FgPoste --silencieux --empreinte` (nombre de lignes et md5 du
  contenu de chaque table, hors tables « vivantes » : sessions, verrous, journal, sauvegardes…), sauvegarde copiée hors du
  dossier, désinstallation, réinstallation, restauration : empreintes identiques et logiciel fonctionnel.
- **Dossier de passation** pour un développeur : `docs/passation.md`.

### Version 1.41.0 (migrations 0047 et 0048 — tiers bloqués, reprise de l'export des tiers)
- Droit `tiers.bloquer` (Compta et Secrétariat par défaut, réglable par type de compte). Déclencheur `b_blocage_droit`
  sur `fg.tiers` : changer `bloque` ou `motif_blocage` sans ce droit est refusé (sauf reprise et fusion).
- Déclencheur `b_tiers_bloques` sur `fg.dossiers` : un tiers bloqué ne peut pas devenir donneur d'ordre, expéditeur,
  destinataire, enlèvement par ou livraison par (message avec le motif, `fg.tiers_bloque_message`). Seul un changement
  de tiers est contrôlé : un dossier qui l'avait déjà reste modifiable. Écran : `SelecteurTiers.RefuseTiersBloques`
  (champs tiers de la fiche dossier) refuse le choix avec un message bloquant et affiche « BLOQUÉ » en rouge.
- `fusionner_tiers` : la fiche gardée devient bloquée si l'absorbée l'était (motifs réunis) ; SIREN, TVA, comptes
  comptables, téléphone, portable, fax et e-mails vides sont complétés par l'absorbée ; deux comptes auxiliaires
  différents, ou un mémo de l'absorbée : notés dans le mémo interne de la fiche gardée.
- Reprise : `SourceExportWinfret` reconnaît aussi l'export de la liste des tiers (`TmpExportXLSTiers`, 60 colonnes ;
  colonnes Tiers, Nom, DO, Correspondant). Une ligne = une fiche complète (entité `tiers`) ; dernière ligne = nombre de
  tiers donné par Winfret (contrôle `NB_TIERS`). Correspondances : Fournisseur → sous-traitant, DO → donneur d'ordre,
  NTVA → TVA, SIRET → SIREN, cpt_Cauxil / cpt_Fauxil → comptes auxiliaires, Memo_BL → infos documents,
  Fiche_Bloque + Etat_Tiers → blocage et motif (remarque d'un tiers non bloqué → mémo interne), code de règlement
  « C030F00T » → lettre du moyen (convertie par `reprise_conversions`, domaine MODE_REGLEMENT : C chèque, V virement,
  L LCR, T traite), délai (030) et fin de mois (F). Colonnes laissées de côté (sans équivalent ou inutilisées) :
  Lieu, Prospect, Compagnie, affacturage (Facto_C, plus utilisé), devises, articles par défaut, Fond, Info4, Solde_C.
- Étape `tiers_complements` (`fg.reprise_tiers_complements`) après `tiers` : blocage, hayon / palettes Europe / ADR
  par défaut, service par défaut (conversion SERVICE, AFFT → AFFRETEMENT), mode et délai de règlement fournisseur.
  Seul, l'export des tiers ne fait pas l'étape `fin` (sans dossiers repris, tous les tiers deviendraient inactifs) ;
  avec des exports de dossiers, il passe avant eux (les tiers des dossiers se relient aux fiches complètes).
- Essai sur l'export réel (en mémoire, rien d'enregistré) : 59 659 fiches lues en 3 s, total Winfret conforme ;
  4 817 groupes de doublons probables (13 277 tiers) trouvés en 30 s.

### Version 1.40.0 (migration 0046 — TVA des avoirs)
- Nouvelle table `fg.factures_tva` (facture, taux, base, montant) remplie par `facture_totaliser` à l'émission et figée
  ensuite (déclencheur d'immuabilité). Un avoir qui solde un taux (base d'origine moins tous ses avoirs = 0) prend
  comme TVA de ce taux exactement la TVA restante (TVA d'origine moins celle des avoirs précédents) : plus d'écart
  d'un centime après plusieurs avoirs partiels. `fg.tva_facture(id)` rend la TVA par taux (enregistrée si elle
  porte sur la même base que les lignes, sinon recalculée comme à l'émission : factures plus anciennes, reprises).
  Le document (PDF, Factur-X) lit cette TVA au lieu de la recalculer en C#.
- `emettre_avoir` sans liste = « le reste » : dossiers et lignes sans dossier qui n'ont pas encore eu d'avoir.
- À noter : sur l'avoir qui solde un taux, la TVA peut différer d'un centime de « base × taux » (règle BR-CO-17 de
  la norme EN 16931) ; c'est le prix de l'exactitude du solde.

### Version 1.39.0 (migration 0045 — audit de nuit n°5, facturation et déploiement)
- `v_a_facturer` : anomalie « N° de TVA intracommunautaire du client manquant » (régime UE sans `tva_intra`).
- `enregistrer_reglement` refuse plus de deux décimales ; `fg_app` n'écrit plus directement dans `reglements` et
  `reglements_affectations` (seulement par les fonctions qui contrôlent reste dû, client et signe).
- `enregistrer_pdf_facture` : seulement pendant l'émission (`en_facturation()` et facture créée dans la transaction).
- Aperçu de facture : plus de taux de 20 % par défaut ; ligne marquée « (taux de TVA manquant) ».
- Saisie des montants (règlements, factures sous-traitants) arrondie au centime « demi vers le haut », comme SQL.
- `Migrateur.MigrerAsync` : toutes les migrations en attente dans **une seule transaction** (tout ou rien : plus de
  base à moitié mise à jour sur le serveur) ; refus d'une base déjà mise à jour par une version plus récente ;
  empreinte acceptée en fins de ligne Windows ou Linux.
- `Restauration` (serveur) : `Migrateur.AmorcerAsync` après `pg_restore` (droits du rôle de sauvegarde, connexion,
  heure de Paris). Poste : le lancement garde le verrou d'opération pendant la remise en état et rouvre une base
  laissée fermée par une restauration interrompue. CI : seules `main` et la branche de livraison publient.
- Reste à traiter (noté dans le rapport) : arrondi de TVA de plusieurs avoirs partiels sur une même facture (écart
  d'un centime possible), catégorie Factur-X hors UE, avoir des lignes sans dossier après un avoir partiel,
  annulation d'un règlement saisi par erreur, essai de mise à jour depuis la version précédente dans la CI.

### Version 1.38.0 (migration 0044 — audit de nuit n°5)
- Exception « facturation » du cadenas : `fg.debut_facturation()` exige le droit d'émettre (factures ou avoirs) et
  note la transaction dans `fg.facturation_transactions` (table non journalisée, écrite par le propriétaire seul) ;
  `fg.en_facturation()` vérifie cette table (un `set_config` posé à la main ne suffit plus).
- `fg.enregistrer_mon_compte(…, p_version)` : contrôle de version (`exiger_version`) et session valide ;
  `FenetreParametrageCompte` recharge les coordonnées en cas de conflit (FG019).
- Index `dossiers (facture_id)` pour la colonne « Débloqués » du suivi des factures.
- `v_a_facturer` : anomalie « Pays du client inconnu (TVA) » quand `regime_tva_tiers` ne trouve pas le pays.
- `gasoil_totaliser` n'écrit la hausse que si ses totaux changent (plus de faux conflit de version).
- `generer_etapes` : la règle propre au sens remplace l'étape non groupée créée par une règle « tous sens ».
- Heure : chaque connexion passe `Timezone=Europe/Paris` (Npgsql) ; la restauration remet le réglage de la base ;
  `NoterSuiviAsync` envoie l'heure en UTC. Fenêtre de paramétrage : ouverte après l'écran principal (surveillance
  de session active), taille et imprimantes écrites seulement si la personne les change, défilement sur petit écran,
  e-mail vérifié avant tout enregistrement ; l'écran Plannings relit les choix. Fiches en lecture seule : Annuler
  propose seulement d'abandonner. Paramètres › Utilisateurs relit la liste après « Refaire le paramétrage » et
  « Débloquer ».

### Version 1.37.0 (migration 0043 — paramétrage de la première connexion)
- Demande de Ludovic (14/12/2026) : à la première connexion, chaque compte hors administrateur règle SON compte
  (pas un tutoriel). Colonne `utilisateurs.parametrage_fait_le` (null = à faire). `fg.parametrage_a_faire()` (faux pour
  un type de compte `est_admin`), `fg.enregistrer_mon_compte(nom, prénom, téléphone, e-mail)` (sa propre fiche
  uniquement, e-mail vérifié, journalisé), `fg.reinitialiser_parametrage(utilisateur)` (droit `utilisateurs.gerer`).
- `FenetreParametrageCompte` : ouverte par `App` entre la connexion et l'écran principal (jamais bloquante en cas
  d'erreur) ; rouvrable par Fichier › Paramétrer mon compte. Réglages écrits dans `preferences_utilisateur` avec les
  clés déjà utilisées par les écrans : `affichage.taille_police`, `plannings.affiches`, `impressions.dossiers` et
  `impressions.groupages` (même imprimante pour un dossier et un groupage). Le drapeau n'est posé qu'en dernier.
- Paramètres › Utilisateurs : bouton « Refaire le paramétrage ».

### Version 1.36.0 (migration 0042 — réponses de Ludovic à l'audit n°4, 14/12/2026)
- `fg.v_a_facturer` : nouvelle anomalie « Taux de TVA manquant » (client au régime FRANCE, ligne de préfacturation non
  nulle dont ni la ligne ni l'article n'ont de taux) ; `emettre_facture` refuse déjà les dossiers en anomalie.
- Déclencheurs `b_valeurs` sur `dossiers` (`fg.dossier_valeurs_coherentes`) et `dossiers_marchandises` : date de
  livraison avant l'enlèvement refusée (à la création ou quand une date change) ; quantité, poids, ml, volume, palettes
  négatifs refusés quand ils changent (les dossiers anciens restent modifiables ailleurs). Ignorés pendant la reprise.
- `fg.v_factures_suivi.dossiers_debloques` : numéros des dossiers débloqués après facturation (colonne du suivi) ;
  `FenetreDossier` rappelle de faire l'avoir après l'enregistrement d'un dossier débloqué déjà facturé.
- `FermetureParBoutons` retire `WS_SYSMENU` : la croix et les boutons réduire/agrandir disparaissent des fiches dossier,
  groupage et tiers.
- `Installer-Serveur.ps1` prévient si `-PostesAdministration`/`-ComptesPublication` manquent (publication depuis le PC
  du gérant).

### Version 1.35.0 (migration 0041 — audit de nuit n°4)
- **Cadenas sur toute modification** (demande de Ludovic, 14/12 : « on cadenasse les modifications quand une personne
  est sur une modification en cours, qu'importe la modification »). `fg.controle_verrou_fiche` teste désormais
  `session_user = 'fg_app'` (et non plus `current_user`) : les fonctions `security definer` appelées depuis un poste
  (statut, `grouper`/`degrouper`, `recopier_chauffeur`, hausse gasoil, fusion, CMR jointe…) sont soumises au verrou comme
  les écritures directes. L'exception du planning (« Enlèvement par » / « Livraison par » modifiables sur un dossier
  ouvert) est supprimée. Nouveaux contrôles : `fg.exiger_fiche_libre(type, id)` (dans `grouper`), déclencheurs
  `c_verrou_fiche` sur `documents` (dossiers, tiers, groupages), `dossiers_archives` et `etapes` (ordre des lots →
  groupage seul ; chauffeur ou statut d'étape → dossier seul ; grouper/dégrouper, créer, supprimer → les deux).
  Seule exception, décision du 11/12 (cahier §5) : la facturation. `DepotFacturation` appelle `fg.debut_facturation()`
  (variable de transaction `fg.facturation`) avant `emettre_facture` / `emettre_avoir`.
- **Verrou après coupure.** `fg.garder_fiches(types[], ids[])` appelée à chaque signe de vie (60 s) avec les fiches
  ouvertes du poste (`Contexte.SuivreFiche`) : retire les verrous de la session sur les fiches fermées (verrou resté
  coincé), reprend la main sur les fiches libres et renvoie qui tient les autres. Les fiches qui ont perdu la main
  repassent en lecture seule avec une alerte ; si la prise du verrou échoue (réseau), la fiche s'ouvre en lecture seule.
- **Contrôle de version** : `fg.exiger_version(table, id, version)` pour la hausse gasoil (pourcentage, clients) et la
  suppression d'une grille tarifaire ; affectation d'une traction au planning comparée à l'ancienne valeur.
- **Cohérence** : `poser_statut_interne` remet `livre_le` à vide quand un statut manuel antérieur au premier statut
  « livré » est posé (dossier non facturé) ; `generer_etapes` ne crée qu'une étape par nature (la règle propre au sens
  passe avant la règle « tous sens ») et `regle_etape_unique` refuse une règle en double ; totaux de
  `hausses_gasoil` recalculés par déclencheurs d'instruction sur `dossiers_prefacturation` (leur mise à jour ne demande
  plus le droit `gasoil.appliquer`) ; instruction rapide cochée : ni suppression ni changement de code ; suppression d'un
  dossier : ses lignes `documents` partent avec lui ; nature d'un groupage figée dès qu'il contient des étapes et
  `grouper` refuse une étape d'une autre nature (règle de l'écran) ; chauffeur retiré d'un groupage : retiré des
  dossiers où il l'avait inscrit ; `etapes.groupage_id` en `on delete restrict` ; facture sous-traitant en double
  (casse, espaces) refusée ; numérotations : jamais de recul, code fixe, FACTURE non modifiable depuis un poste.
- **Paramétrage** : `cmr.jours_alerte` (3) ; `DescripteurColonne.FigeApresCreation` (codes des statuts,
  numérotations, états des factures sous-traitants, types de documents : saisis à la création puis figés) ; l'écran
  Paramètres garde l'ordre logique de `DescripteursTables.Tous` dans chaque groupe.
- **Prêt pour le serveur** : mode serveur décrit au §« Phase de test » ; `ParametresConnexion.CertificatRacine`
  (`VerifyFull` quand il est fourni, `Prefer` sinon) ; pool ramené à 5 connexions par poste ; `Installer-Serveur.ps1`
  demande l'hôte des postes (vérifié) et les réseaux autorisés (aucune valeur par défaut), règle `pg_hba.conf`, le
  pare-feu et SSL, partage en lecture seule sauf `Documents` ; `documents.dossier` réécrit en chemin réseau du partage ;
  le service de sauvegarde lit le dossier des documents dans la base ; `--exemple` refusé hors essai sur un seul PC.
- **Écrans** : `FermetureParBoutons` (croix grisée via `SC_CLOSE`, Alt+F4 et barre des tâches ignorés) sur les fiches
  dossier, groupage et tiers ; « Fermer » devient « Annuler (Échap) ». `ListeEnDirect<T>` (un seul minuteur pour toutes
  les tables d'un écran, réponses périmées ignorées, sélection/tri/défilement gardés, pas de fenêtre d'erreur en
  rechargement automatique) pour À facturer, En attente de CMR, Suivi des factures, Fournisseurs, Règlements ;
  `AbandonSaisie` (facture sous-traitant, règlement) ; double-clic seulement sur une ligne, Entrée ouvre.

### Version 1.34.0 (migration 0040 — idées de l'outil « Envoi CMR » de Ludovic)
- Ludovic a fourni l'explicatif de son outil de secrétariat (découpe d'un PDF de factures, recherche des CMR par nom de
  fichier, brouillons Outlook par client). FG Transports produit lui-même ses factures et range déjà les CMR dans les
  dossiers (« Ranger les CMR scannées… », « En attente de CMR ») : on ne reprend **que** ce qui manquait, sans fusionner
  les deux logiciels. Réponses de Ludovic (14/12) : les CMR arrivent en un gros PDF scanné (donc pas de recherche dans un
  dossier réseau), découpe des mails à 15 Mo, bilan avant les brouillons sans rien bloquer.
- `RepartitionMails` (domaine) : répartit les pièces d'un client sur plusieurs mails sous `facture.taille_max_mail_mo`
  (15 par défaut, 0 = pas de limite) ; une facture reste avec ses CMR quand c'est possible, sinon pièce par pièce ;
  objet suffixé « (1/2) ».
- `EnvoiFactures.PlanifierAsync` calcule les brouillons et un bilan (factures, clients, CMR jointes, mails prévus,
  problèmes : client sans e-mail de facturation, `DepotFacturation.DossiersSansCmrAsync`) ; `PreparerMailsAsync` le
  montre et ne crée les brouillons (jamais envoyés) qu'après « Oui ».

### Version 1.33.0 (migration 0039 — retours de test n°28 à 43 et 48)
- **Suppression (n°28).** Déclencheur `fg.dossier_suppression_groupe` : un dossier dont une étape est dans un groupage
  ne se supprime pas (« lot insupprimable »). L'écran le vérifie avant (`DepotDossiers.EstGroupeAsync`).
- **Métrage (n°30).** `CalculsDossier.MetrageApresLignes` (calcul quand une quantité ou un emballage change, sinon le
  métrage déjà là est gardé), `MetrageTape` (le métrage tapé reste, `ml_force` si différent du calcul) et
  `EmpreinteLignes` (quantité × emballage de chaque ligne) : la fiche ne recalcule que si l'empreinte change, jamais à
  l'ouverture. Métrage à 0 et poids vide : fond rouge pâle `#FDECEC`.
- **Obligatoires (n°32).** `DossierIncomplet.Obligatoires` (sens, service, donneur d'ordre, expéditeur, destinataire,
  une ligne quantité + emballage, poids, métrage, dates d'enlèvement et de livraison) bloque `FenetreDossier.EnregistrerAsync`
  (sauf dossier verrouillé par une facture) ; `AVerifier` (prix de vente) reste une question.
- **Sens (n°33).** Libellés « Livraison zone Sud / Nord » (seulement s'ils n'avaient pas été changés).
- **Groupage (n°31, 34, 35).** `LignePlanning.InstructionsSurUneLigne` (lignes jointes par « • ») remplace
  `InstructionsPremiereLigne`. `DepotGroupages.EtapesAGrouperAsync(nature)` alimente `FenetreChoixLots` (liste à cocher) ;
  `EtapesAGrouperDesDossiersAsync` sert au clic droit « Insérer dans un groupage » de la liste des dossiers.
  Ctrl/Maj + clic dans le tableau du groupage ne déclenche plus le glisser-déposer.
- **À facturer (n°37).** Sélecteur « Par client » (regroupé) / « Dernières livraisons d'abord »
  (`LigneAFacturer.DateLivraisonClassement` décroissante, anomalies toujours en tête).
- **En attente de CMR (n°38, 39).** Vue `fg.v_attente_cmr` : dossiers non livrés, date de livraison passée (J+1),
  ayant des étapes mais plus aucune dans `v_planning`, non archivés ; `jours_attente`. Écran `EcranAttenteCmr` (onglet à
  côté de « À facturer », droit d'onglet `onglet.attente_cmr` donné aux types qui ont « À facturer ») : rouge à
  `LigneAttenteCmr.JoursAlerte` = 3 jours, « Ranger les CMR scannées… », fichier glissé sur une ligne →
  `DepotScansCmr.JoindreAsync` (catégorie « CMR signée », le statut LIVRÉ suit).
- **Archivage (n°36, 40).** Les dossiers archivés (`fg.dossiers_archives`) sont exclus de `v_etapes` (groupages,
  manifeste), `v_a_facturer`, `v_achats_attendus`, `v_palettes_non_apurees`, `gasoil_dossiers_concernes`,
  `v_attente_cmr` et des totaux des groupages ; déclencheur `fg.etape_groupage_archive` : pas d'ajout dans un groupage.
  Restent dans Dossiers, Statistiques, rapport ADR et soldes palettes par client.
- **Doublons de tiers (n°41).** `fg.tiers.pas_doublon` (case « Vérifié : pas un doublon »).
  `RechercheDoublonsTiers` : paire proposée si même SIREN ou TVA (`Immediat`), sinon au moins 2 critères parmi nom proche
  (`DetectionDoublons.RessemblanceNoms` ≥ 0,6), même lieu (ville ou code postal, un seul critère), code proche
  (4 premiers caractères). Comparaisons limitées aux tiers qui partagent une clé. Écran `FenetreDoublonsTiers` →
  `FenetreFusion` ou « Pas un doublon ».
- **Préfacturation (n°42).** Carte compacte en bas de l'onglet Commande ; l'onglet Préfacturation n'existe plus.
- **Instructions (n°43).** `fg.texte_instructions` et `InstructionsRapides.TexteComplet` : texte tapé d'abord, puis les
  cases ; sur la CMR la ligne ADR reste en tête.
- **Emballage (n°29).** La cellule Emballage est une liste modifiable filtrée pendant la frappe (code qui commence par,
  libellé qui contient) ; Entrée/Tab prend la première proposition.
- **Couleurs (n°48).** `TypeColonne.Couleur` dans l'éditeur des paramètres : pastille + code, un clic ouvre
  `FenetreCouleur` (palette, aperçu lisible, code tapé normalisé par `Couleurs.Normaliser`).

### Version 1.32.3
- Plannings : `NatureCouleur` (ligne de planning, `DepotPlannings`) colore la case Étape de `ListePlanning` (retour n°47).

### Version 1.32.2 (migration 0038)
- CMR (`GabaritCmr`, retours de test n°44-45) : cases 3 (prise en charge, réf. d'enlèvement) et 4 (livraison, réf. de
  livraison) inversées par rapport à Winfret, dessinées par `CaseLieu` ; plus de référence en double ; cases resserrées.
  Palettes Europe : `DepotImpressions.CmrAsync` imprime chargées = livrées = `palettes_nombre` d'un dossier consigné
  tant que la grille n'est pas enregistrée.
- Migration 0038 : libellés des types de planning (Traction vers Bordeaux / Lille), retour de test n°46.

### Version 1.32.1
- Fiche groupage : colonne Instructions = `LignePlanning.InstructionsPremiereLigne` (première ligne non vide, sans retour
  à la ligne), texte complet en info-bulle : lignes de même hauteur (retour de test n°27).

### Version 1.32.0 (migration 0037 — retours de test n°14 à 26)
- Instructions : `fg.dossiers.instructions_cochees text[]` (codes des instructions rapides cochées) ; le texte libre
  (`commentaires`) n'est plus jamais réécrit par les cases. Texte imprimé = `fg.texte_instructions(cochees, date_livraison,
  libre)` côté base (vues `v_etapes`, arrivages, impressions) et `InstructionsRapides.TexteComplet` côté logiciel (même
  résultat, testé) : une ligne par case dans l'ordre des cases, la ligne « {date_livraison} » attend la date, puis le
  texte libre. Les dossiers d'avant 1.32.0 sont séparés à l'ouverture (`InstructionsRapides.Separer`), enregistrés
  seulement si l'utilisateur enregistre.
- Impressions : `InstructionsAsync(d, avecAdr)` : la CMR dessine elle-même la ligne ADR en rouge en tête de la case 13
  (`GabaritCmr.LigneAdr`) ; détail du colisage = natures des lignes (`GabaritCmr.DetailColisage`), ADR complet centré.
  `DepotImpressions.EmailDonneurOrdreAsync` : destinataire proposé pour les mails d'un dossier.
- Plannings : `v_planning` n'affiche plus les étapes groupées (`groupage_id is null`) ; filtre « Seulement les lignes à
  grouper » et actions « Retirer de son groupage » / « Ouvrir le groupage » du planning retirés (le groupage et l'onglet
  Groupages du dossier les gardent).
- Rapport ADR : `fg.rapport_adr(du, au, agence)` (droit `statistiques.adr`, donné aux types qui ont `dossiers.modifier`
  ou `statistiques.consulter`) ; onglet « Rapport ADR » des Statistiques, seul onglet visible sans `statistiques.consulter`.
- Historique du dossier : le journal du dossier est lu sans condition côté logiciel (`fg.journal` est lisible par fg_app).
- Écran : statut = bouton (menu des statuts manuels) ; Facturable dans le bandeau ; « Autres infos » dans Commande ;
  pastille de statut des tableaux calée en haut ; cases de la fenêtre d'impression en colonnes modèle (un clic).

### Version 1.31.1
- Manifeste : `ManifesteDoc` n'a plus de destinataire ; cadre « Destinataire » de l'en-tête retiré (Ludovic, 14/12/2026).

### Version 1.31.0 (migration 0036 — retours de test n°3 à 13)
- Fiche dossier : `AlertesDossier` n'est plus affiché en bandeau pendant la saisie ; les points à vérifier partent dans
  la notification (non bloquante, qui s'efface seule) après un enregistrement réussi.
- `fg.tiers.description_marchandises` ; `DescriptionMarchandises.NouvelleLigne` / `Appliquer` : chaque nouvelle ligne
  reprend la description de l'expéditeur ; au changement d'expéditeur, seules les lignes vides ou portant encore la
  description de l'ancien expéditeur changent.
- Métrage : `CalculsDossier.MetrageSaisi(lignes, mlTape)` : calculé si les emballages en donnent un, sinon métrage tapé
  (`ml_force` = tapé et non nul ; le serveur ne recalcule pas un métrage forcé). La case « saisi à la main », la case
  Hayon de Marchandises (le hayon reste dans les instructions et la fiche tiers) et le champ Immat. sont retirés de
  l'écran ; les colonnes restent en base.
- `DepotGroupages.GroupagesDuDossierAsync` : étapes du dossier + groupage (onglet « Groupages » de la fiche dossier).
- Archivage : table `fg.dossiers_archives` (un dossier au plus, lecture seule pour le logiciel), écrite seulement par
  `fg.archiver_dossiers` / `fg.desarchiver_dossiers` (droit `dossiers.archiver`, journal du dossier). Table à part pour
  ne pas toucher la fiche (version, verrou après facture). `v_planning` exclut les dossiers archivés. Droit donné aux
  types de compte qui ont `dossiers.modifier`.
- Groupages : `fg.types_planning.sens_defaut_id` (réglage « Sens des groupages », rempli d'après `regles_etapes` quand
  toutes les règles du planning ont le même sens) repris à la création depuis un planning. `DatesGroupage` : jours sans
  heure (minuit local, enregistré en UTC) ; départ aujourd'hui, arrivée demain. Une heure déjà enregistrée reste tant
  que le jour ne change pas ; le manifeste imprime le jour seul à minuit, sinon jour et heure. Expéditeur et
  destinataire retirés de la fiche et de la liste (colonnes gardées en base).

### Version 1.30.0 (migration 0035 — onglets par type de compte)
- Droits `onglet.<code>` (écran « Onglets ») pour chaque onglet de la fenêtre principale ; reprise du paramètre
  `affichage.onglets_permanents` pour chaque type de compte non administrateur, puis suppression du paramètre.
  `OngletsPermanents.Affiche(code, droits)` : l'accueil toujours, sinon le droit ; l'administrateur a tous les droits.
  L'accès à un écran reste réglé par ses droits de consultation (inchangé).
- Listes : `EnableColumnVirtualization = False` (en-têtes qui sautent pendant le déplacement / redimensionnement avec
  beaucoup de colonnes) ; `GrilleTableur.ColonneEnManipulation` et `ManipulationColonnesTerminee` : la liste des
  dossiers met de côté les changements reçus en temps réel pendant qu'on tire un en-tête et les applique à la fin.

### Version 1.29.0 (migration 0034 — CMR scannées, envoi facture / CMR, recouvrement)
- **Lecture des scans** : projet `FgTransports.Scans` (PDFtoImage/PDFium pour le rendu à 200 dpi, ZXing.Net pour les
  codes-barres, PdfPig pour le texte du haut de page, PDFsharp pour extraire chaque page). Règle de rapprochement dans
  `Domaine/Dossiers/RapprochementCmr` : code-barres, puis numéro en haut de page, puis reconnaissance de caractères
  Windows (`Windows.Media.Ocr`, d'où la cible `net8.0-windows10.0.19041.0` du client). Seuls les numéros qui existent en
  base sont retenus ; un seul → rangée, plusieurs → ambiguë, aucun → à la main. `DepotScansCmr.JoindreAsync` joint la
  page avec la catégorie du statut `marque_livre` : le dossier passe LIVRÉ par la règle existante.
- **Envoi** : `fg.tiers.cmr_mail_separe`. `PlanEnvoi.Calculer` : facture → e-mail de facturation (à défaut contact) ;
  CMR → même mail, ou mail à part à l'e-mail du contact. Paramètres `facture.objet_mail_cmr`, `facture.texte_mail_cmr`.
  `v_factures_suivi` gagne en fin de vue `etapes` (JSON id → date), `email_facturation`, `email_contact`,
  `cmr_mail_separe`. Fenêtre « Factures à envoyer » (`envoyee_le is null`).
- **Recouvrement** : table `fg.etapes_recouvrement` (code, libellé, ordre, jours nullable, objet et texte de la lettre,
  actif), éditable dans Paramètres ; `fg.factures_recouvrement` (facture, étape, date), écrite seulement par
  `fg.noter_recouvrement` / `fg.retirer_recouvrement` (droit `factures.suivre`, journalisées). 0034 reprend
  `relance1_le…relance4_le` et les paramètres `relance.jours` / `relance.texte1..4` (supprimés ensuite) ; les anciennes
  colonnes restent en base, inutilisées. `Recouvrement.Due` : l'étape active qui suit la plus avancée faite, si elle a un
  délai atteint ; une étape sans délai (huissier) ne se note qu'à la main. Suivi : une colonne par étape active.
- **Alerte du matin** : `fg.types_compte.alerte_recouvrement` (Compta, Secrétariat, Direction cochés), paramètre
  `recouvrement.alerte_heure`. Le client vérifie chaque minute ; montrée une fois par jour et par personne (préférence
  `alerte.recouvrement`).

### Version 1.28.0 (migration 0033 — traction après la ramasse)
- `fg.v_planning` : une étape TRACTION n'est montrée que si la RAMASSE du dossier est groupée (ou s'il n'y a pas de
  ramasse faite par nous : on truck ; enlèvement sous-traité en transbordement, cas déjà filtré). La LIVRAISON attend
  toujours la traction groupée. Les étapes existent toujours en base ; seul l'affichage suit le parcours.

### Version 1.27.0 (migration 0032 — audit de nuit n°3)
- Rapport : `docs/audits/2026-12-audit-nuit-3.md`.
- **Étapes** : 0032 supprime les étapes sans groupage créées par 0028/0030 (repérées par `cree_le` = `appliquee_le` de
  ces migrations) sur les dossiers livrés ou verrouillés ; `fg.dossier_etapes()` ne régénère plus rien en UPDATE sur un
  dossier livré ou verrouillé.
- **Sens DEPART** : paramètres `reprise.sens_depart`, `reprise.sens_depart_liste`, `reprise.sens_depart_autres` (plus de
  code en dur) ; clé de livraison vide → null (le dossier reste à ranger). `reprise_parametre` recrée le sens source
  inactif ; 0032 le désactive s'il ne sert plus.
- **Avoir** : `emettre_avoir` ne pose le statut livré que si `livre_le` est renseigné.
- **Gasoil** : `gasoil_apres_reouverture` retotalise l'ancienne et la nouvelle hausse ; `modifier_clients_hausse_gasoil`
  ne décoche « soumis » que si le client n'est dans aucune autre hausse non annulée.
- **Migrations** : `set local lock_timeout = '2min'` dans chaque transaction (un poste resté ouvert fait échouer la mise
  à jour, qui revient alors en arrière, au lieu de la bloquer sans fin).
- **Domaine** : `InstructionsRapides.Correspond` exige une date jj/mm/aaaa dans la partie variable et un texte fixe ;
  `Reconstruire` garde les lignes vides intérieures ; `CocheesApresSaisie`. `DetectionDoublons` : `NomProcheMemeVille`
  exige le même département (2 premiers caractères du CP) ; codes postaux différents → note 60 (« à vérifier »).
- **Poste** : échange de bases en une transaction avec `allow_connections false` ; base `_ancienne` orpheline remise sous
  son nom ; restauration et réinitialisation prennent le verrou d'opération ; la plus grosse sauvegarde « avant mise à
  jour » n'est jamais purgée ; raccourci du bureau refait à la mise à jour seulement s'il pointe déjà sur cette
  installation, avertissement à l'installation si une autre existe.
- **Client** : `ZoneEcran.De` (écran de la fenêtre, pas l'écran principal) ; style `SaisieNombre` en édition ;
  navigation clavier des onglets (`TabNavigation=Once`) ; consultation seule : statut, pièces jointes, déblocage grisés ;
  pas de recalcul colis/ml/poids taxable sur un dossier verrouillé (comme le serveur) ; relance de mise à jour à la
  fermeture effective ; nombre d'inactifs/fusionnés/dossiers sous la liste des tiers ; dossier d'installation affiché.

### Version 1.26.0 (migration 0031 — onglets permanents)
- Paramètre `affichage.onglets_permanents` (codes ACCUEIL, DOSSIERS, PLANNINGS, TIERS, A_FACTURER par défaut) lu par
  `OngletsPermanents.Lire` (domaine, testé ; l'accueil est toujours gardé). Au chargement de la fenêtre principale, les
  onglets autorisés hors liste sont « rangés » (masqués) ; sélectionnés par un menu, ils réapparaissent pour la session.
  L'essai automatique des écrans parcourt aussi les onglets rangés. Menu « ? » > Journal des modifications.

### Version 1.25.0 (revue de design Impeccable — sans migration)
- Revue complète des écrans (méthode « critique » d'Impeccable, rapport `docs/audits/2026-12-revue-design-impeccable.md`).
- Styles : jeton `BordureChamp` (#8A96A8, 3:1) pour TextBox, PasswordBox, DatePicker ; lecture seule = fond #E6EAF0 sans
  contour ; anneau de focus extérieur PrimaireFonce sur Button ; `FocusClavier` pour CheckBox ; cadre jaune au clavier sur
  les onglets principaux ; WrapPanel au lieu de TabPanel (pas d'échange de rangées) ; DataGrid `RowHeight=NaN`,
  `MinRowHeight=26` ; cellule active encadrée ; style `CelluleNombre` (alignement à droite) sur toutes les colonnes
  numériques ; plus d'`Effect` sur `Carte` (ClearType gardé dans formulaires et grilles).
- `Contraste` (domaine, testé) : luminance WCAG ; le texte des pastilles est noir ou blanc selon le meilleur contraste.
- Toute fenêtre est ramenée dans la zone de travail de l'écran au chargement (`App.TenirDansLEcran`).

### Version 1.24.0 (migration 0030 — sens DEPART ; champs stables)
- Paramètre `reprise.depart_lille` (02,59,60,62,80,BE). `fg.sens_selon_livraison(cp, pays)` ; déclencheur
  `b_sens_depart` (avant insertion / mise à jour du sens ou du destinataire) : un dossier au sens DEPART prend LILLE_LIV ou
  BORD_LIV selon le destinataire. Dossiers existants convertis, sens DEPART supprimé s'il ne sert plus.
- Style TextBox : focus par un trait intérieur superposé (plus de changement d'épaisseur du cadre, donc plus de décalage) ;
  champs multilignes plafonnés à 150 px avec défilement.

### Version 1.23.0 (migration 0029 — instructions rapides)
- Table `fg.instructions_rapides (code, libelle, texte, coche_defaut, ordre, actif)`, paramétrable ; `{date_livraison}`
  remplacé par la date de livraison (jj/mm/aaaa). `InstructionsRapides` (domaine, testé) : lignes des cases cochées en tête,
  dans l'ordre des cases, puis le texte libre ; cases recochées d'après le texte à l'ouverture et après une saisie à la main.

### Version 1.22.0 (migration 0028 — services et sens de la reprise)
- Conversions SERVICE LILLEINTRA → REGIONAL et HAYON → STANDARD. Services créés par la reprise (libellé = code) :
  dossiers et tiers passés sur le service converti, puis service supprimé (désactivé s'il sert encore).
  Sens créés par la reprise (ex. DEPART) : désactivés (supprimés s'ils ne servent plus). Décision en attente pour DEPART.
- `SelecteurTiers` : un clic dans la liste choisit le tiers. Libellés « saisi à la main » (métrage) et « Échange palettes Europe… ».

### Version 1.21.0 (interface)
- Style `OngletPrincipal` / `OngletsPrincipaux` : rangée d'onglets de la fenêtre principale sur fond `Primaire`.
- `EcranPlannings` : flèches gauche/droite (`DecalerAsync`) en plus du glisser-déposer, même mémorisation `plannings.ordre`.
- Onglet et menu « Arrivages » masqués (l'écran `EcranArrivages` reste dans le code, non chargé).

### Version 1.20.0 (migration 0027 — le statut « livré » reste)
- Le statut `A_FACTURER` perd sa case « À facturer (auto) » et est désactivé : `poser_statut_interne` et
  `changer_facturable` ne le posent plus (ils ne le font que s'il existe un statut actif `a_facturer`). L'écran « À facturer »
  s'appuie sur `livre_le`, `facturable` et `facture_le`, pas sur le statut. Rallumable dans le paramétrage des statuts.
- Dossiers déjà « À FACTURER » : remis au premier statut `marque_livre` actif, avec une ligne d'historique AUTOMATIQUE.
- `emettre_avoir` : sans statut « à facturer », le dossier rouvert reprend le statut « livré ».
- `SelecteurTiers` : double-clic sur le code ou le libellé → `FenetreTiers.Ouvrir` ; après enregistrement le libellé suit.

### Version 1.19.0 (doublons de tiers classés)
- `ClassementDoublons` (domaine, testé) : note de 0 à 100 par lien avec la fiche gardée (SIREN/TVA 100 ; nom proche et
  même adresse 95 ; nom proche dans la même ville 60 à 90 selon la ressemblance ; même adresse seule 50 ; lien indirect 30).
  Le groupe prend la note de son lien le plus faible : ≥ 90 très probable, ≥ 70 probable, sinon à vérifier.
  Fiche gardée : SIREN/TVA puis adresse, puis nombre de dossiers, puis dernier dossier, puis code le plus court.
- `DepotReprise.GroupesDoublonsClassesAsync` ajoute l'activité (dossiers comme donneur d'ordre, expéditeur ou
  destinataire). Écran : groupes probables cochés d'office, fusion des groupes cochés en une fois.

### Version 1.18.0 (plannings déplaçables)
- Écran Plannings : glisser-déposer d'un panneau par son titre ; l'ordre est mémorisé par utilisateur dans la préférence
  `plannings.ordre` (codes des types de planning). `OrdreAffichage.Trier` (domaine, testé) remet les plannings dans cet
  ordre ; un planning créé ensuite par l'administrateur se place à la fin, un code disparu est ignoré. Pas de migration.

### Version 1.17.1 (migration 0026 — gasoil après un avoir)
- Déclencheur `y_gasoil_reouverture` (après mise à jour de `verrouille` / `facture_le` sur `fg.dossiers`) : quand un
  dossier repasse de facturé/verrouillé à non facturé (avoir), `fg.gasoil_recalculer_dossier` est rappelée. La ligne
  999 suit donc la hausse en vigueur (supprimée si hausse annulée ou client retiré). Ignoré pendant la reprise Winfret.
- Tests « scénarios utilisateurs » (`ScenariosUtilisateursTests`, 10 scénarios) : voir `docs/audits/2026-12-tests-utilisateurs.md`.

### Version 1.17.0 (migration 0025 — failles S10 et S11 de l'audit n°2)
- **Expiration des sessions.** `fg.session_valide` exige aussi : dernier signe de vie plus récent que
  `securite.inactivite_minutes` (120), ouverture plus récente que `securite.duree_session_heures` (16), et pas de mot de
  passe provisoire en cours. `fg.a_droit` exige une session valable. `fg.signal_presence` ne ranime plus une session
  expirée. FgClaude se signale avant chaque outil et rouvre sa session avec le jeton si elle a expiré.
- **Changement de mot de passe.** `fg.changer_mot_de_passe` (refusé à Claude, refuse l'ancien mot de passe) et
  `fg.definir_mot_de_passe` appellent `fg.fermer_sessions` : autres sessions fermées, leurs fiches libérées (temps réel),
  jetons Claude révoqués.
- **Erreurs de connexion.** Table `fg.echecs_connexion (login saisi, machine)` : compteurs par PC et toutes machines
  (`*`), remis à 1 après une heure sans erreur, blocage 5 minutes toutes les 5 erreurs. Même calcul et même réponse que
  l'identifiant existe ou non (un hachage est calculé dans tous les cas). Un PC où la personne s'est connectée dans les
  30 derniers jours n'est bloqué que par ses propres erreurs. Les colonnes `utilisateurs.echecs_connexion` et
  `bloque_jusqu_a` ne servent plus.
- SEC-008 et SEC-011 : risque accepté par Ludovic jusqu'au passage au serveur.

