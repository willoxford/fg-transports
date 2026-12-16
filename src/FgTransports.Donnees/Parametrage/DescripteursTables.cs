namespace FgTransports.Donnees.Parametrage;

/// <summary>Couleur : « #RRVVBB », choisie dans une palette (retour de test n°48) ou tapée.</summary>
public enum TypeColonne { Texte, TexteLong, Entier, Decimal, Booleen, Reference, Couleur }

/// <summary>Une colonne éditable d'une table de paramétrage.</summary>
public sealed record DescripteurColonne(
    string Nom,
    string Libelle,
    TypeColonne Type = TypeColonne.Texte,
    bool Obligatoire = false,
    double Largeur = 140,
    string? TableReference = null,
    string? ColonneReference = null,
    string? Aide = null,
    bool Majuscules = false,
    bool FigeApresCreation = false);

/// <summary>
/// Une table de paramétrage modifiable par l'administrateur dans l'écran Paramètres.
/// Les noms de tables et de colonnes viennent uniquement de cette liste (jamais de la saisie) : pas d'injection possible.
/// </summary>
public sealed record DescripteurTable(
    string Table,
    string Libelle,
    string Groupe,
    string Droit,
    IReadOnlyList<DescripteurColonne> Colonnes,
    string Tri = "id",
    string? Explication = null,
    bool AjoutPermis = true,
    bool SuppressionPermise = true);

/// <summary>Les tables de paramétrage du socle. Les lots suivants ajouteront les leurs (sens, services, statuts…).</summary>
public static class DescripteursTables
{
    private const string Param = "parametres.modifier";
    private const string Util = "utilisateurs.gerer";

    // Retour de debug n°15 : « Utilisé » se coche ou se décoche d'un clic ; décoché, l'élément n'est plus proposé
    // dans les listes mais reste dans l'historique (dossiers et factures déjà faits).
    private static DescripteurColonne Actif => new("actif", "Utilisé", TypeColonne.Booleen, Largeur: 70,
        Aide: "Décoché : n'est plus proposé dans les listes, mais reste dans les dossiers et factures déjà faits");
    private static DescripteurColonne Ordre => new("ordre", "Ordre", TypeColonne.Entier, Largeur: 60, Aide: "Ordre d'affichage dans les listes");

    public static readonly IReadOnlyList<DescripteurTable> Tous =
    [
        new("societes", "Société", "Société", Param,
        [
            new("raison_sociale", "Raison sociale", Obligatoire: true, Largeur: 220, Majuscules: true),
            new("forme_juridique", "Forme", Largeur: 60),
            new("adresse1", "Adresse", Largeur: 200),
            new("adresse2", "Adresse (suite)", Largeur: 140),
            new("code_postal", "CP", Largeur: 60),
            new("ville", "Ville", Largeur: 120),
            new("telephone", "Téléphone", Largeur: 110),
            new("email", "E-mail", Largeur: 220),
            new("capital", "Capital", Largeur: 90),
            new("ape", "APE", Largeur: 60),
            new("siren", "SIREN", Largeur: 90),
            new("siret", "SIRET", Largeur: 120),
            new("tva_intra", "N° TVA", Largeur: 120),
            new("rcs", "RCS", Largeur: 120),
            new("iban", "IBAN (factures)", Largeur: 230),
            new("bic", "BIC", Largeur: 100),
            new("par_defaut", "Société émettrice", TypeColonne.Booleen, Largeur: 110),
        ], "id", "Informations imprimées en en-tête et en pied de page des documents (CMR, factures…). Une seule société émet les factures aujourd'hui.",
        SuppressionPermise: false),

        new("agences", "Agences", "Société", Param,
        [
            new("code", "Code", Obligatoire: true, Largeur: 80, Majuscules: true),
            new("nom", "Nom", Obligatoire: true, Largeur: 220),
            new("tiers_id", "Tiers de l'agence", TypeColonne.Reference, TableReference: "tiers", ColonneReference: "code", Largeur: 140),
            new("societe_id", "Société", TypeColonne.Reference, TableReference: "societes", ColonneReference: "raison_sociale", Largeur: 160),
            new("telephone", "Téléphone", Largeur: 120),
            new("email", "E-mail", Largeur: 200),
            new("adresse_facturation_electronique", "Adresse électronique de facturation", Largeur: 220),
            Ordre, Actif,
        ], "ordre, code", "Nos agences (Mazères, Lesquin). Chacune est liée à sa fiche tiers."),

        new("pays", "Pays", "Société", Param,
        [
            new("code", "Code", Obligatoire: true, Largeur: 60, Majuscules: true, Aide: "Code ISO à 2 lettres (FR, BE…)"),
            new("nom", "Nom", Obligatoire: true, Largeur: 180),
            new("union_europeenne", "Union européenne", TypeColonne.Booleen, Largeur: 120),
            Actif,
        ], "nom"),

        new("types_compte", "Types de compte", "Utilisateurs", Util,
        [
            new("nom", "Nom", Obligatoire: true, Largeur: 200),
            new("est_admin", "Administrateur (tous les droits)", TypeColonne.Booleen, Largeur: 200),
            new("alerte_recouvrement", "Alerte recouvrement du matin", TypeColonne.Booleen, Largeur: 190,
                Aide: "Chaque matin, à l'heure du paramètre « recouvrement.alerte_heure », ces comptes voient les relances à faire"),
            Ordre, Actif,
        ], "ordre, nom", "Les droits de chaque type de compte se règlent dans « Droits par type de compte »."),

        new("utilisateurs", "Utilisateurs", "Utilisateurs", Util,
        [
            new("login", "Identifiant", Obligatoire: true, Largeur: 120, Majuscules: true),
            new("nom", "Nom", Obligatoire: true, Largeur: 150),
            new("prenom", "Prénom", Largeur: 130),
            new("type_compte_id", "Type de compte", TypeColonne.Reference, Obligatoire: true, TableReference: "types_compte", ColonneReference: "nom", Largeur: 150),
            new("agence_id", "Agence", TypeColonne.Reference, TableReference: "agences", ColonneReference: "nom", Largeur: 170),
            new("telephone", "Téléphone", Largeur: 120),
            new("email", "E-mail", Largeur: 200),
            new("actif", "Actif", TypeColonne.Booleen, Largeur: 60),
        ], "login", "Après avoir créé un utilisateur, donnez-lui un mot de passe provisoire avec le bouton « Mot de passe… ».",
        SuppressionPermise: false),

        new("sens", "Sens (zone de livraison)", "Exploitation", Param,
        [
            new("code", "Code", Obligatoire: true, Largeur: 110, Majuscules: true),
            new("libelle", "Libellé", Obligatoire: true, Largeur: 260),
            new("agence_livraison_id", "Agence de livraison", TypeColonne.Reference, TableReference: "agences", ColonneReference: "nom", Largeur: 180),
            Ordre, Actif,
        ], "ordre, code", "Le sens est la zone de livraison : LILLE_LIV (livré dans la zone Nord), BORD_LIV (zone Sud)."),

        new("services", "Services", "Exploitation", Param,
        [
            new("code", "Code", Obligatoire: true, Largeur: 120, Majuscules: true),
            new("libelle", "Libellé", Obligatoire: true, Largeur: 320),
            Ordre, Actif,
        ], "ordre, code", "Le service donne les étapes suivies par le dossier (voir « Étapes par sens et service »)."),

        new("statuts", "Statuts des dossiers", "Exploitation", Param,
        [
            new("code", "Code", Obligatoire: true, Largeur: 110, Majuscules: true, FigeApresCreation: true),
            new("libelle", "Libellé", Obligatoire: true, Largeur: 140),
            new("couleur", "Couleur", TypeColonne.Couleur, Obligatoire: true, Largeur: 120, Aide: "Cliquez pour choisir dans la palette (ou taper un code #RRVVBB)"),
            new("categorie_document_id", "Posé quand on joint", TypeColonne.Reference, TableReference: "categories_documents", ColonneReference: "libelle", Largeur: 190),
            new("manuel", "Choix à la main", TypeColonne.Booleen, Largeur: 110),
            new("marque_livre", "Dossier livré", TypeColonne.Booleen, Largeur: 100, Aide: "Un dossier n'est facturé que s'il est passé par un statut « livré »"),
            new("a_facturer", "À facturer (auto)", TypeColonne.Booleen, Largeur: 110, Aide: "Posé tout seul quand le dossier est livré, facturable et pas encore facturé"),
            Ordre, Actif,
        ], "ordre", "Couleur, libellé et déclencheur de chaque statut. Un document joint peut poser un statut (commande du client → OTCLIENT, CMR signée → LIVRÉ)."),

        new("types_planning", "Plannings", "Exploitation", Param,
        [
            new("code", "N°", Obligatoire: true, Largeur: 50),
            new("libelle", "Planning", Obligatoire: true, Largeur: 260),
            new("agence_id", "Agence", TypeColonne.Reference, TableReference: "agences", ColonneReference: "nom", Largeur: 180),
            new("affretement", "Planning de l'affréteur", TypeColonne.Booleen, Largeur: 150, Aide: "Les lots en sortent dès que le chargeur et le livreur sont attribués"),
            new("sens_defaut_id", "Sens des groupages", TypeColonne.Reference, TableReference: "sens", ColonneReference: "code", Largeur: 130,
                Aide: "Sens mis par défaut sur un groupage créé depuis ce planning (modifiable sur le groupage)"),
            new("affiche_par_defaut", "Affiché par défaut", TypeColonne.Booleen, Largeur: 130,
                Aide: "Coché d'office dans l'écran Plannings pour les comptes de l'agence du planning qui n'ont pas encore fait leur choix"),
            Ordre, Actif,
        ], "ordre, code", "Les plannings sont des vues sur les étapes des dossiers. Les étapes de chaque sens et service se règlent dans « Étapes par sens et service »."),

        new("regles_etapes", "Étapes par sens et service", "Exploitation", Param,
        [
            new("sens_id", "Sens (vide = tous)", TypeColonne.Reference, TableReference: "sens", ColonneReference: "code", Largeur: 140),
            new("service_id", "Service", TypeColonne.Reference, Obligatoire: true, TableReference: "services", ColonneReference: "code", Largeur: 140),
            new("ordre", "Ordre", TypeColonne.Entier, Obligatoire: true, Largeur: 60),
            new("nature", "Étape (RAMASSE, TRACTION, LIVRAISON, AFFRETEMENT)", Obligatoire: true, Largeur: 300, Majuscules: true),
            new("type_planning_id", "Planning", TypeColonne.Reference, Obligatoire: true, TableReference: "types_planning", ColonneReference: "libelle", Largeur: 240),
        ], "service_id, sens_id, ordre", "Pour chaque sens et service : les étapes suivies par le dossier et le planning de chacune. On ajoute une traction quand on change de région. Les nouveaux dossiers suivent ces règles ; un dossier existant est mis à jour quand on change son sens ou son service."),

        new("trajets", "Trajets mémorisés (km)", "Exploitation", Param,
        [
            new("pays_depart", "Pays dép.", Obligatoire: true, Largeur: 70, Majuscules: true),
            new("cp_depart", "CP départ", Obligatoire: true, Largeur: 80, Majuscules: true),
            new("ville_depart", "Ville départ", Obligatoire: true, Largeur: 150, Majuscules: true),
            new("pays_arrivee", "Pays arr.", Obligatoire: true, Largeur: 70, Majuscules: true),
            new("cp_arrivee", "CP arrivée", Obligatoire: true, Largeur: 80, Majuscules: true),
            new("ville_arrivee", "Ville arrivée", Obligatoire: true, Largeur: 150, Majuscules: true),
            new("km", "Km", TypeColonne.Decimal, Obligatoire: true, Largeur: 70),
            new("source", "Origine", Largeur: 80, Majuscules: true),
        ], "cp_depart, cp_arrivee", "Chaque trajet n'est saisi (ou demandé à Google) qu'une seule fois. Bouton « Importer des trajets » pour charger une base existante (fichier CSV).",
        SuppressionPermise: true),

        new("instructions_rapides", "Instructions rapides (cases du dossier)", "Exploitation", Param,
        [
            new("code", "Code", Obligatoire: true, Largeur: 110, Majuscules: true),
            new("libelle", "Libellé de la case", Obligatoire: true, Largeur: 200),
            new("texte", "Texte ajouté aux instructions", Obligatoire: true, Largeur: 280,
                Aide: "« {date_livraison} » est remplacé par la date de livraison du dossier. Exemple : LIVRAISON LE {date_livraison}"),
            new("coche_defaut", "Cochée d'office", TypeColonne.Booleen, Largeur: 120, Aide: "Cochée sur un nouveau dossier"),
            Ordre, Actif,
        ], "ordre, code", "Cases à gauche des instructions d'un dossier : cocher une case ajoute son texte aux instructions, la décocher l'enlève."),

        new("emballages", "Emballages", "Exploitation", Param,
        [
            new("code", "Code", Obligatoire: true, Largeur: 110, Majuscules: true),
            new("libelle", "Libellé", Obligatoire: true, Largeur: 240),
            new("ml_unitaire", "Mètres linéaires par unité", TypeColonne.Decimal, Obligatoire: true, Largeur: 170,
                Aide: "Exemple : palette 80x120 = 0,40 ml, donc 3 palettes = 1,20 ml"),
            new("poids_unitaire_kg", "Poids unitaire (kg)", TypeColonne.Decimal, Largeur: 130),
            new("volume_unitaire_m3", "Volume unitaire (m³)", TypeColonne.Decimal, Largeur: 140),
            new("consigne", "Palette consignée (Europe)", TypeColonne.Booleen, Largeur: 170),
            new("equivalent_palettes", "Compte pour (palettes)", TypeColonne.Decimal, Largeur: 150,
                Aide: "Pour les grilles tarifaires : une palette ou un big bag = 1, un colis = 0, une demi-palette = 0,5 (vide = 1)"),
            Ordre, Actif,
        ], "ordre, code"),

        new("articles", "Articles", "Facturation", Param,
        [
            new("code", "Code", Obligatoire: true, Largeur: 80, Majuscules: true),
            new("libelle", "Libellé", Obligatoire: true, Largeur: 260),
            new("taux_tva_id", "TVA", TypeColonne.Reference, TableReference: "taux_tva", ColonneReference: "libelle", Largeur: 200),
            new("compte_vente", "Compte de vente", Largeur: 120),
            new("compte_achat", "Compte d'achat", Largeur: 120),
            new("prix_vente_defaut", "Prix de vente par défaut", TypeColonne.Decimal, Largeur: 160),
            Ordre, Actif,
        ], "ordre, code", "Articles de préfacturation : 301 Transport, 328 Hayon, 319 Frais administratifs, 999 Hausse gasoil…"),

        new("taux_tva", "Taux de TVA", "Facturation", Param,
        [
            new("code", "Code", Obligatoire: true, Largeur: 100, Majuscules: true),
            new("libelle", "Libellé", Obligatoire: true, Largeur: 260),
            new("taux", "Taux (%)", TypeColonne.Decimal, Obligatoire: true, Largeur: 80),
            new("mention", "Mention sur la facture", TypeColonne.TexteLong, Largeur: 360),
            Ordre, Actif,
        ], "ordre, code"),

        new("modes_reglement", "Modes de règlement", "Facturation", Param,
        [
            new("code", "Code", Obligatoire: true, Largeur: 80, Majuscules: true),
            new("libelle", "Libellé", Obligatoire: true, Largeur: 220),
            new("mention_facture", "Phrase sur la facture", TypeColonne.TexteLong, Largeur: 380,
                Aide: "Imprimée sur la facture et la relance. {IBAN}, {BIC} et {SOCIETE} sont remplacés par nos coordonnées. Vide : « Règlement par » + le libellé"),
            new("code_facturx", "Code Factur-X", Largeur: 90,
                Aide: "Moyen de paiement dans la facture électronique (UNTDID 4461) : 58 virement SEPA, 20 chèque, 59 prélèvement SEPA, 1 non précisé"),
            Ordre, Actif,
        ], "ordre, code"),

        new("etapes_recouvrement", "Étapes de recouvrement", "Facturation", Param,
        [
            new("code", "Code", Obligatoire: true, Largeur: 140, Majuscules: true),
            new("libelle", "Étape", Obligatoire: true, Largeur: 150, Aide: "Nom de la colonne dans le suivi des factures"),
            new("jours", "Jours après l'échéance", TypeColonne.Entier, Largeur: 150, Aide: "Vide : étape notée à la main, jamais proposée toute seule (huissier…)"),
            new("objet_lettre", "Objet de la lettre", Largeur: 220),
            new("texte", "Texte de la lettre", TypeColonne.TexteLong, Largeur: 360, Aide: "Vide : pas de lettre pour cette étape"),
            Ordre, Actif,
        ], "ordre, id", "Procédure de recouvrement des factures impayées, dans l'ordre : chaque étape devient une colonne du suivi des factures. "
                        + "Une étape est proposée quand la précédente est faite et que son délai après l'échéance est atteint."),

        new("etats_factures_fournisseurs", "États des factures sous-traitants", "Facturation", Param,
        [
            new("code", "Code", Obligatoire: true, Largeur: 100, Aide: "Fixe : ne pas modifier", FigeApresCreation: true),
            new("libelle", "Libellé", Obligatoire: true, Largeur: 220),
            new("couleur", "Couleur", TypeColonne.Couleur, Obligatoire: true, Largeur: 120, Aide: "Cliquez pour choisir dans la palette (ou taper un code #RRVVBB)"),
            Ordre,
        ], "ordre", "Libellé et couleur de chaque état dans le tableau « Facturation fournisseur ». Les états eux-mêmes sont fixes (ils portent les règles).",
        AjoutPermis: false, SuppressionPermise: false),

        new("numerotations", "Numérotations", "Facturation", Param,
        [
            new("code", "Code", Obligatoire: true, Largeur: 110, Majuscules: true, FigeApresCreation: true),
            new("libelle", "Libellé", Obligatoire: true, Largeur: 220),
            new("prefixe", "Préfixe", Largeur: 80),
            new("prochain", "Prochain numéro", TypeColonne.Entier, Obligatoire: true, Largeur: 140,
                Aide: "Réglez-le pour continuer après le dernier numéro de Winfret"),
        ], "code", "Le prochain numéro attribué. Ne le faites jamais reculer : deux fiches auraient le même numéro.",
        AjoutPermis: false, SuppressionPermise: false),

        new("reprise_conversions", "Conversions des codes Winfret", "Reprise Winfret", Param,
        [
            new("domaine", "Domaine", Obligatoire: true, Largeur: 140, Majuscules: true,
                Aide: "SENS, SERVICE, TERME, STATUT, AGENCE, EMBALLAGE, ARTICLE, MODE_REGLEMENT, PAYS, NATURE_GROUPAGE ou NATURE_FACTURE"),
            new("valeur_winfret", "Code dans Winfret", Obligatoire: true, Largeur: 150, Majuscules: true),
            new("valeur_fg", "Devient", Obligatoire: true, Largeur: 150, Majuscules: true,
                Aide: "Code dans FG Transports. Pour TERME : OUI (facturable) ou NON"),
            new("service_fg", "Service imposé", Largeur: 130, Majuscules: true, Aide: "Pour un sens seulement (ex. LILLEINTRA → LILLE_LIV en REGIONAL)"),
            new("commentaire", "Commentaire", Largeur: 260),
        ], "domaine, valeur_winfret",
        "Comment les codes de Winfret sont convertis à la reprise. Un code sans conversion est repris tel quel (créé s'il n'existe pas, et signalé)."),

        new("types_vehicule", "Types de véhicule", "Véhicules", Param,
        [
            new("code", "Code", Obligatoire: true, Largeur: 110, Majuscules: true),
            new("libelle", "Libellé", Obligatoire: true, Largeur: 200),
            new("est_remorque", "Remorque / semi", TypeColonne.Booleen, Largeur: 120),
            Ordre, Actif,
        ], "ordre, code"),

        new("vehicules", "Véhicules", "Véhicules", Param,
        [
            new("immatriculation", "Immatriculation", Obligatoire: true, Largeur: 130, Majuscules: true),
            new("type_vehicule_id", "Type", TypeColonne.Reference, Obligatoire: true, TableReference: "types_vehicule", ColonneReference: "libelle", Largeur: 140),
            new("libelle", "Libellé", Largeur: 200),
            new("agence_id", "Agence", TypeColonne.Reference, TableReference: "agences", ColonneReference: "nom", Largeur: 170),
            new("profil_co2_id", "Profil CO2", TypeColonne.Reference, TableReference: "profils_co2", ColonneReference: "libelle", Largeur: 260),
            new("notes", "Notes", Largeur: 200),
            Actif,
        ], "immatriculation", "Tracteurs et semi-remorques, choisis dans les groupages."),

        new("profils_co2", "Indices CO2", "Véhicules", Param,
        [
            new("libelle", "Véhicule", Obligatoire: true, Largeur: 420),
            new("indice", "Indice", TypeColonne.Decimal, Obligatoire: true, Largeur: 80),
            new("par_defaut", "Par défaut", TypeColonne.Booleen, Largeur: 80),
            Actif,
        ], "libelle"),

        new("categories_documents", "Types de documents joints", "Documents", Param,
        [
            new("code", "Code", Obligatoire: true, Largeur: 160, Majuscules: true, FigeApresCreation: true),
            new("libelle", "Libellé", Obligatoire: true, Largeur: 240),
            Ordre, Actif,
        ], "ordre, code", "Le type d'un document joint peut poser un statut (voir « Statuts des dossiers », colonne « Posé quand on joint ») : commande du client → OTCLIENT, CMR signée → LIVRÉ."),

        new("modules", "Modules", "Système", Param,
        [
            new("code", "Code", Obligatoire: true, Largeur: 140),
            new("libelle", "Module", Obligatoire: true, Largeur: 220),
            new("description", "Description", Largeur: 320),
            new("actif", "Activé", TypeColonne.Booleen, Largeur: 70),
        ], "libelle", "Les modules s'activent ici quand ils sont disponibles (par exemple la connexion à Claude).",
        AjoutPermis: false, SuppressionPermise: false),

        new("parametres", "Paramètres divers", "Système", Param,
        [
            new("groupe", "Groupe", Largeur: 110),
            new("libelle", "Paramètre", Obligatoire: true, Largeur: 420),
            new("valeur", "Valeur", TypeColonne.TexteLong, Largeur: 420),
        ], "groupe, libelle", null, AjoutPermis: false, SuppressionPermise: false),
    ];

    public static DescripteurTable Trouver(string table)
        => Tous.FirstOrDefault(t => t.Table == table) ?? throw new ArgumentException($"Table de paramétrage inconnue : {table}");
}
