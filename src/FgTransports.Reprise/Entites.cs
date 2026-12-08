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
          "latitude, longitude, actif, date_creation"),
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

    public static Entite Par(string code) => Toutes.First(e => e.Code == code);

    /// <summary>Champs obligatoires absents des colonnes d'une requête.</summary>
    public static IReadOnlyList<string> Manquants(Entite e, IEnumerable<string> colonnes)
    {
        var c = new HashSet<string>(colonnes, StringComparer.OrdinalIgnoreCase);
        return e.Obligatoires.Where(o => !c.Contains(o) && !(o == "cle" && e.Code is "dossiers_marchandises" or "dossiers_prefacturation" or "groupages_dossiers" or "factures_lignes" or "reglements_affectations")).ToList();
    }
}
