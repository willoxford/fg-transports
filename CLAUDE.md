# FG Transports — instructions pour Claude Code

## Le projet
TMS (logiciel de gestion de transport) maison de **Transports Mazzariol SAS**, destiné à remplacer **Winfret V.6** d'Abacom.
**Le document de référence est `docs/cahier-des-charges.md` : lis-le en entier avant toute chose et suis-le.**
- `docs/connaissance-metier.md` : notes détaillées sur l'origine de chaque règle.
- `docs/reference/` : captures d'écran de Winfret et PDF des documents à reproduire.

## Avec qui tu travailles
Ludovic Gagnerot, co-gérant et responsable d'exploitation. **Il n'est pas développeur.**
- **C'est toi qui prends toutes les décisions techniques.** Ne lui demande jamais de choisir entre des options techniques.
- Explique-lui ce que tu fais en quelques phrases simples, en français, sans jargon.
- Pose-lui des questions **uniquement sur le métier**, et pose-les plutôt que de deviner. Une règle métier floue se demande, elle ne s'invente pas.
- Les choix marqués **[Proposition]** dans le cahier des charges sont à lui présenter avant de les figer.

## Règles non négociables
1. La base n’est jamais ouverte sur internet (envois possibles vers OVH, Pennylane, Dashdoc, Claude si l’administrateur les allume) : base PostgreSQL sur le serveur interne, logiciel Windows (C# / .NET 8, WPF) installé sur chaque PC, agence Nord reliée par VPN.
2. **Tout est paramétrable** par l'administrateur, sans développeur. Aucune liste métier (statuts, sens, services, plannings, emballages, articles…) n'est écrite en dur dans le code.
3. **Logiciel modulaire** : un socle, plus des modules branchables plus tard.
4. Temps réel entre les deux agences. Aucune sauvegarde ne bloque les utilisateurs. Aucun écrasement silencieux.
5. Montants en décimal exact. Une facture émise ne se modifie jamais.
6. La base Winfret n'est **jamais** modifiée. On la lit en lecture seule, avec un compte en lecture seule, jamais avec le compte administrateur. Aucun identifiant, mot de passe ou adresse de serveur dans le dépôt.
7. **Les imports ne changent pas le système.** La reprise Winfret s'adapte au système, jamais l'inverse : ce qu'on voit dans les données importées ne doit pas modifier les règles, les écrans ni le raisonnement sur FG Transports.
8. **D'abord faire comme Winfret.** Le but actuel est de reproduire Winfret à l'identique ou presque. Aucune amélioration ni changement de fonctionnement avant que Ludovic dise explicitement qu'on est arrivé au niveau de Winfret.

## Phase de test (en cours)
- **Ne rien installer sur le serveur de l'entreprise pour l'instant.** Tout tourne en local sur le PC Windows de Ludovic (voir §3 bis du cahier des charges).
- Il doit avoir des **fichiers à double-cliquer** : Installer, Lancer, Mettre à jour (sans perte de données, avec retour arrière possible), Sauvegarder / Restaurer, Réinitialiser les données de test, Désinstaller. Jamais de commande à taper.
- Le passage au serveur ne doit demander qu'un réglage, et se fait seulement quand Ludovic le demande.

## Façon de travailler
- Avance **lot par lot**, selon le §20 du cahier des charges. À la fin de chaque lot, livre une version installable avec des données d'exemple et une notice de test simple, puis attends le retour de Ludovic.
- Écris des tests automatiques pour tous les calculs et toutes les règles métier.
- Tiens à jour `docs/conception.md` (modèle de données, choix techniques) et la documentation d'exploitation (installer, mettre à jour, sauvegarder, restaurer).
- Messages de commit et documentation en français.

## Design des écrans (conseillers)
- Les skills de design copiées dans `.claude/skills/` (Impeccable, Hallmark, design-taste-frontend) sont des **conseillers** : les règles ci-dessus passent toujours avant elles. Voir `.claude/skills/README.md` (versions figées, sans scripts, jamais modifiées à la main).
- Écrans compacts « clic d'abord », tableaux denses, détail sur un clic.
- Jamais le nom, le logo ou le style d'un autre produit.
- Toute modification d'écran : vérifier l'écran au lancement (`--verifier-ecrans`) et relire contrastes, alignements et densité avant la livraison.
