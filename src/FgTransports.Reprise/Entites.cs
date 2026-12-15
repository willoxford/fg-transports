using System.Reflection;

namespace FgTransports.Reprise;

/// <summary>Une sorte de données à reprendre, avec les champs que la requête de lecture doit fournir (noms FG Transports).</summary>
public sealed record Entite(string Code, string Libelle, IReadOnlyList<string> Champs, IReadOnlyList<string> Obligatoires)
{
    /// <summary>Requête prévue dans le logiciel (Requetes/{code}.sql).</summary>
    public string RequeteParDefaut
    {
        get
        {
            using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream($"FgTransports.Reprise.Requetes.{Code}.sql");
            if (s is null) return "";
            using var r = new StreamReader(s);
            return r.ReadToEnd();
        }
    }

    public override string ToString() => Libelle;
}

public static class Entites
{
    private static Entite E(string code, string libelle, string obligatoires, string autres)
    {
        var o = obligatoires.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var a = autres.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new(code, libelle, o.Concat(a).ToList(), o);
    }

    /// <summary>Dans l'ordre de lecture.</summary>
    public static readonly IReadOnlyList<Entite> Toutes =
    [
        E("emballages", "Emballages", "cle", "code, libelle"),
        E("articles", "Articles de facturation", "cle", "code, libelle, taux_tva, compte_vente, compte_achat, prix"),
        E("modes_reglement", "Modes de règlement", "cle", "code, libelle"),
        E("tiers", "Tiers", "cle, raison_sociale",
          "code, adresse1, adresse2, adresse3, code_postal, ville, pays, fact_raison_sociale, fact_adresse1, fact_adresse2, fact_code_postal, fact_ville, " +
          "telephone, portable, fax, email, email_facturation, site_web, siren, tva_intra, ape, contact, horaires, memo_interne, info_documents, " +
          "est_donneur_ordre, est_sous_traitant, est_chauffeur, est_correspondant, ref_facture_obligatoire, delai_paiement_jours, fin_de_mois, " +
          "mode_reglement, compte_general_client, compte_auxiliaire_client, compte_general_fournisseur, compte_auxiliaire_fournisseur, " +
          "latitude, longitude, actif, date_creation, " +
          // complétés par l'étape « tiers_complements » (export Excel des tiers)
          "bloque, motif_blocage, hayon_defaut, palettes_europe_defaut, adr_defaut, service_defaut, mode_reglement_fournisseur, delai_paiement_fournisseur_jours"),
        E("dossiers", "Dossiers", "cle, donneur_code",
          "numero, agence, sens, service, terme, expediteur_code, exp_nom, exp_adresse1, exp_adresse2, exp_cp, exp_ville, exp_pays, " +
          "destinataire_code, des_nom, des_adresse1, des_adresse2, des_cp, des_ville, des_pays, quantite, poids_kg, poids_taxable_kg, ml, volume_m3, " +
          "hayon, palettes_consignees, palettes_nombre, adr, adr_onu, adr_classe, date_enlevement, imperatif_enlevement, ref_enlevement, " +
          "date_livraison, imperatif_livraison, ref_livraison, immatriculation, enl_on_truck, liv_on_truck, enlevement_par_code, livraison_par_code, " +
          "transbordement, commentaires, km, nature_marchandise, valeur_marchandise, contre_remboursement, statut, livre, livre_le, date_creation"),
        E("dossiers_marchandises", "Marchandises des dossiers", "dossier_cle", "cle, ordre, quantite, emballage, description"),
        E("dossiers_prefacturation", "Taxations des dossiers (vente et achat)", "dossier_cle, article",
          "cle, ordre, libelle, quantite, prix_vente, taux_tva, prix_achat, sous_traitant_code"),
        E("groupages", "Groupages", "cle", "numero, nature, agence, sens, chauffeur_code, correspondant_code, date_depart, date_arrivee, km, reference, commentaires, cloture"),
        E("groupages_dossiers", "Dossiers des groupages", "groupage_cle, dossier_cle", "cle, nature"),
        E("factures", "Factures et avoirs", "cle, client_code, date_facture, total_ht",
          "numero, nature, avoir, date_echeance, total_tva, total_ttc, facture_origine, motif, mention_tva, client_nom, client_adresse1, client_adresse2, client_cp, client_ville"),
        E("factures_lignes", "Lignes des factures", "facture_cle, montant_ht",
          "cle, ordre, dossier_cle, dossier_numero, detail, article, libelle, quantite, prix_unitaire, taux_tva, compte_vente"),
        E("reglements", "Règlements clients", "cle, client_code, montant", "date_reglement, mode, reference, commentaire"),
        E("reglements_affectations", "Factures réglées par chaque règlement", "reglement_cle, facture_numero, montant", "cle"),
        E("palettes_soldes", "Soldes de palettes Europe", "cle, solde", "client_code, date"),
        E("controles", "Chiffres de contrôle (nombres, CA, soldes)", "indicateur, valeur", "cle"),
    ];

    /// <summary>Ordre d'intégration dans FG Transports (les lignes de factures et de règlements vont avec leur pièce).</summary>
    public static readonly IReadOnlyList<string> Integration =
    [
        "emballages", "articles", "modes_reglement", "tiers", "dossiers", "dossiers_marchandises", "dossiers_prefacturation",
        "groupages", "groupages_dossiers", "factures", "reglements", "palettes_soldes", "fin",
    ];

    /// <summary>Tiers connus seulement par leur nom et leur ville (exports Excel de Winfret) : jamais écrasés s'ils existent.</summary>
    public static readonly Entite TiersPartiels =
        E("tiers_partiels", "Tiers (nom et ville)", "cle, raison_sociale", "code_postal, ville, pays, est_donneur_ordre");

    /// <summary>Lecture et intégration quand l'historique vient des exports Excel de Winfret (liste des dossiers).</summary>
    public static readonly IReadOnlyList<Entite> Exports =
    [
        TiersPartiels, Par("dossiers"), Par("dossiers_marchandises"), Par("dossiers_prefacturation"), Par("controles"),
    ];

    public static readonly IReadOnlyList<string> IntegrationExports =
    [
        "tiers_partiels", "preparer_exports", "dossiers", "dossiers_marchandises", "dossiers_prefacturation", "finir_exports", "fin",
    ];

    /// <summary>
    /// Export Excel des tiers de Winfret (fiches complètes) : il passe avant les tiers des exports de dossiers, qui ne font
    /// alors que se relier aux fiches complètes. Seul, il ne fait pas l'étape « fin » : sans dossiers repris, tous les
    /// tiers paraîtraient inactifs.
    /// </summary>
    public static readonly IReadOnlyList<string> IntegrationTiersExport = ["tiers", "tiers_complements"];

    /// <summary>
    /// Ce dont chaque étape d'intégration a besoin : les données lues (une lecture ratée l'empêche) et les étapes précédentes
    /// (une étape sautée l'empêche aussi). Sans cela, une lecture ratée des lignes de factures donnerait des factures vides,
    /// figées pour toujours.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> Prealables = new Dictionary<string, string[]>
    {
        ["dossiers"] = ["dossiers", "tiers", "preparer_exports"],
        ["dossiers_marchandises"] = ["dossiers_marchandises", "dossiers"],
        ["dossiers_prefacturation"] = ["dossiers_prefacturation", "dossiers"],
        ["groupages_dossiers"] = ["groupages_dossiers", "groupages", "dossiers"],
        ["factures"] = ["factures", "factures_lignes", "tiers", "dossiers"],
        ["reglements"] = ["reglements", "reglements_affectations", "factures"],
        ["palettes_soldes"] = ["palettes_soldes", "tiers"],
        ["preparer_exports"] = ["tiers_partiels", "dossiers"],
        ["tiers_complements"] = ["tiers"],
        ["finir_exports"] = ["preparer_exports", "dossiers"],
        ["fin"] = ["tiers", "dossiers", "factures"],
    };

    /// <summary>
    /// Étapes à sauter : celles dont une lecture a échoué ou dont une étape préalable est sautée (dans l'ordre d'intégration).
    /// </summary>
    public static IReadOnlyList<string> EtapesASauter(IEnumerable<string> etapes, IEnumerable<string> lecturesRatees)
    {
        var ratees = new HashSet<string>(lecturesRatees);
        var liste = etapes.ToList();
        var sautees = new List<string>();
        foreach (var e in liste)
        {
            var besoins = Prealables.TryGetValue(e, out var p) ? p : [e];
            if (ratees.Contains(e) || besoins.Any(x => ratees.Contains(x) || sautees.Contains(x)))
                sautees.Add(e);
        }
        return sautees;
    }

    /// <summary>Étapes propres aux exports, intégrées par fg.reprise_integrer_exports.</summary>
    public static bool EtapeExports(string code) => code is "tiers_partiels" or "preparer_exports" or "finir_exports";

    public static Entite Par(string code) => code == "tiers_partiels" ? TiersPartiels : Toutes.First(e => e.Code == code);

    /// <summary>Libellé d'une étape d'intégration, pour la progression.</summary>
    public static string LibelleEtape(string code) => code switch
    {
        "fin" => "Finitions (tiers inactifs, numérotation)",
        "preparer_exports" => "Vérification des numéros de dossiers",
        "finir_exports" => "Historique déjà facturé dans Winfret, numérotation",
        "tiers_complements" => "Tiers : blocage, valeurs par défaut, règlement fournisseur",
        _ => "Intégration : " + Par(code).Libelle,
    };

    /// <summary>Champs obligatoires absents des colonnes d'une requête.</summary>
    public static IReadOnlyList<string> Manquants(Entite e, IEnumerable<string> colonnes)
    {
        var c = new HashSet<string>(colonnes, StringComparer.OrdinalIgnoreCase);
        return e.Obligatoires.Where(o => !c.Contains(o) && !(o == "cle" && e.Code is "dossiers_marchandises" or "dossiers_prefacturation" or "groupages_dossiers" or "factures_lignes" or "reglements_affectations")).ToList();
    }
}
