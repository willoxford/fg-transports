using System.Runtime.CompilerServices;

namespace FgTransports.Reprise;

/// <summary>
/// Source de reprise tenue en mémoire : sert aux essais automatiques et à la démonstration
/// (essayer la reprise sans accès à Winfret). Les lignes portent déjà les noms de champs de FG Transports.
/// </summary>
public sealed class SourceMemoire(string nom, IReadOnlyDictionary<string, IReadOnlyList<LigneSource>> donnees) : ISourceReprise
{
    public string Nom => nom;
    /// <summary>Entités dont la lecture doit échouer (pour simuler une requête à adapter).</summary>
    public HashSet<string> EnEchec { get; } = [];

    public Task<VerificationSource> VerifierAsync(CancellationToken ct = default)
        => Task.FromResult(new VerificationSource(true, "demonstration", nom, []));

    public async IAsyncEnumerable<LigneSource> LireAsync(Entite entite, string requete, [EnumeratorCancellation] CancellationToken ct = default)
    {
        if (EnEchec.Contains(entite.Code)) throw new InvalidOperationException($"Nom de colonne non valide (simulation) pour {entite.Code}.");
        await Task.Yield();
        if (!donnees.TryGetValue(entite.Code, out var lignes)) yield break;
        foreach (var l in lignes) { ct.ThrowIfCancellationRequested(); yield return l; }
    }

    public Task<IReadOnlyList<string>> ColonnesAsync(Entite entite, string requete, CancellationToken ct = default)
    {
        if (EnEchec.Contains(entite.Code)) throw new InvalidOperationException($"Nom de colonne non valide (simulation) pour {entite.Code}.");
        IReadOnlyList<string> c = donnees.TryGetValue(entite.Code, out var l) && l.Count > 0 ? l[0].Keys.ToList() : entite.Champs;
        return Task.FromResult(c);
    }
}

/// <summary>Petit jeu « comme Winfret » pour essayer la reprise sans accès à la vraie base.</summary>
public static class Demonstration
{
    private static LigneSource L(params (string, object?)[] champs)
    {
        var l = new LigneSource();
        foreach (var (k, v) in champs) l[k] = v;
        return l;
    }

    public static SourceMemoire Source(DateTime? aujourdhui = null, string nom = "Démonstration")
    {
        var j = (aujourdhui ?? DateTime.Today).Date;
        var an = j.AddYears(-1).Year;
        var d1 = new DateTime(an, 3, 12);
        var donnees = new Dictionary<string, IReadOnlyList<LigneSource>>
        {
            ["emballages"] = [L(("cle", "CARTON"), ("code", "CARTON"), ("libelle", "Carton"))],
            ["articles"] = [L(("cle", "320"), ("code", "320"), ("libelle", "PASSAGE A QUAI"), ("taux_tva", 20m), ("compte_vente", "706200"))],
            ["modes_reglement"] = [L(("cle", "VIR"), ("code", "VIR"), ("libelle", "Virement"))],
            ["tiers"] =
            [
                L(("cle", "WCASTEL33"), ("raison_sociale", "CASTEL DISTRIBUTION"), ("adresse1", "4 rue du Port"), ("code_postal", "33000"), ("ville", "Bordeaux"),
                  ("pays", "F"), ("siren", "552100554"), ("est_donneur_ordre", true), ("compte_auxiliaire_client", "411CASTEL"), ("date_creation", new DateTime(2012, 5, 2))),
                L(("cle", "WCASTEL 33"), ("raison_sociale", "Ets Castel Distribution"), ("adresse1", "4, rue du Port"), ("code_postal", "33000"), ("ville", "BORDEAUX"),
                  ("pays", "F"), ("siren", "552 100 554"), ("est_donneur_ordre", true), ("date_creation", new DateTime(2019, 1, 9))),
                L(("cle", "WNORDFRET"), ("raison_sociale", "NORD FRET LOGISTIQUE"), ("adresse1", "ZI de la Pilaterie"), ("code_postal", "59290"), ("ville", "Wasquehal"),
                  ("pays", "F"), ("est_donneur_ordre", true), ("ref_facture_obligatoire", 1), ("date_creation", new DateTime(2016, 3, 1))),
                L(("cle", "WDORDOGNE"), ("raison_sociale", "TRANSPORTS DORDOGNE EXPRESS"), ("code_postal", "24100"), ("ville", "Bergerac"),
                  ("pays", "F"), ("est_sous_traitant", true), ("compte_auxiliaire_fournisseur", "401DORDO"), ("date_creation", new DateTime(2014, 6, 1))),
                L(("cle", "WMAGASIN59"), ("raison_sociale", "MAGASIN DU NORD"), ("code_postal", "59000"), ("ville", "Lille"), ("pays", "F"), ("date_creation", new DateTime(2018, 2, 1))),
                L(("cle", "WANCIEN75"), ("raison_sociale", "ANCIEN CLIENT PARIS"), ("code_postal", "75011"), ("ville", "Paris"), ("pays", "F"),
                  ("est_donneur_ordre", true), ("date_creation", new DateTime(2010, 1, 4))),
                L(("cle", "NON_AFFECTE"), ("raison_sociale", "NON AFFECTE"), ("code_postal", ""), ("ville", "")),
            ],
            ["dossiers"] =
            [
                Dossier("10500001", d1, "BORD_LIV", "STANDARD", "PAY", "WCASTEL33", "WCASTEL33", "WMAGASIN59", livre: true),
                Dossier("10500002", d1.AddDays(2), "LILLEINTRA", "REGIONAL", "PAY", "WNORDFRET", "WNORDFRET", "WMAGASIN59", livre: true),
                Dossier("10500003", d1.AddDays(3), "BORD_LIV", "STOCK", "PAY", "WCASTEL 33", "WCASTEL 33", null, livre: true),
                Dossier("10500004", d1.AddDays(4), "LILLE_LIV", "STANDARD", "FOC", "WNORDFRET", "WNORDFRET", "WMAGASIN59", livre: true),
                Dossier("10500005", j.AddDays(-2), "LILLE_LIV", "STANDARD", "PAY", "WCASTEL33", "WCASTEL33", "NON_AFFECTE", livre: false),
            ],
            ["dossiers_marchandises"] =
            [
                L(("dossier_cle", "10500001"), ("quantite", 2), ("emballage", "PAL80120"), ("description", "Vins")),
                L(("dossier_cle", "10500005"), ("quantite", 6), ("emballage", "CARTON"), ("description", "Colis")),
            ],
            ["dossiers_prefacturation"] =
            [
                L(("dossier_cle", "10500001"), ("article", "301"), ("quantite", 1), ("prix_vente", 350m), ("taux_tva", 20m), ("prix_achat", 210m), ("sous_traitant_code", "WDORDOGNE")),
                L(("dossier_cle", "10500002"), ("article", "301"), ("quantite", 1), ("prix_vente", 180m), ("taux_tva", 20m)),
                L(("dossier_cle", "10500003"), ("article", "320"), ("quantite", 3), ("prix_vente", 15m), ("taux_tva", 20m)),
                L(("dossier_cle", "10500005"), ("article", "301"), ("quantite", 1), ("prix_vente", 240m), ("taux_tva", 20m)),
            ],
            ["groupages"] = [L(("cle", "11400001"), ("nature", "TRACTION"), ("chauffeur_code", "WDORDOGNE"), ("date_depart", d1), ("cloture", true))],
            ["groupages_dossiers"] = [L(("groupage_cle", "11400001"), ("dossier_cle", "10500001"))],
            ["factures"] =
            [
                L(("cle", "25000101"), ("client_code", "WCASTEL33"), ("date_facture", d1.AddDays(10)), ("date_echeance", d1.AddDays(40)),
                  ("total_ht", 350m), ("total_tva", 70m), ("total_ttc", 420m)),
                L(("cle", "25000102"), ("client_code", "WNORDFRET"), ("date_facture", d1.AddDays(10)), ("date_echeance", d1.AddDays(10)),
                  ("total_ht", 180m), ("total_tva", 36m), ("total_ttc", 216m)),
                L(("cle", "25000103"), ("client_code", "WCASTEL 33"), ("date_facture", d1.AddDays(11)), ("date_echeance", d1.AddDays(41)),
                  ("total_ht", 45m), ("total_tva", 9m), ("total_ttc", 54m)),
            ],
            ["factures_lignes"] =
            [
                L(("facture_cle", "25000101"), ("dossier_cle", "10500001"), ("dossier_numero", "10500001"), ("article", "301"), ("libelle", "TRANSPORT"),
                  ("quantite", 1), ("prix_unitaire", 350m), ("montant_ht", 350m), ("taux_tva", 20m)),
                L(("facture_cle", "25000102"), ("dossier_cle", "10500002"), ("dossier_numero", "10500002"), ("article", "301"), ("libelle", "TRANSPORT"),
                  ("quantite", 1), ("prix_unitaire", 180m), ("montant_ht", 180m), ("taux_tva", 20m)),
                L(("facture_cle", "25000103"), ("dossier_cle", "10500003"), ("dossier_numero", "10500003"), ("article", "320"), ("libelle", "PASSAGE A QUAI"),
                  ("quantite", 3), ("prix_unitaire", 15m), ("montant_ht", 45m), ("taux_tva", 20m)),
            ],
            ["reglements"] = [L(("cle", "R1"), ("client_code", "WCASTEL33"), ("date_reglement", d1.AddDays(30)), ("mode", "VIR"), ("montant", 420m))],
            ["reglements_affectations"] = [L(("reglement_cle", "R1"), ("facture_numero", "25000101"), ("montant", 420m))],
            ["palettes_soldes"] = [L(("cle", "WCASTEL33"), ("client_code", "WCASTEL33"), ("solde", 12))],
            ["controles"] =
            [
                L(("indicateur", "NB_TIERS"), ("valeur", 6)),
                L(("indicateur", "NB_DOSSIERS"), ("valeur", 5)),
                L(("indicateur", "NB_FACTURES"), ("valeur", 3)),
                L(("indicateur", "CA_HT"), ("cle", an.ToString()), ("valeur", 575m)),
                L(("indicateur", "SOLDE_CLIENT"), ("cle", "WCASTEL33"), ("valeur", 0m)),
                L(("indicateur", "SOLDE_CLIENT"), ("cle", "WCASTEL 33"), ("valeur", 54m)),
                L(("indicateur", "SOLDE_CLIENT"), ("cle", "WNORDFRET"), ("valeur", 216m)),
            ],
        };
        return new SourceMemoire(nom, donnees);
    }

    private static LigneSource Dossier(string numero, DateTime enl, string sens, string service, string terme, string donneur, string exp, string? des, bool livre)
    {
        var l = L(("cle", numero), ("numero", numero), ("sens", sens), ("service", service), ("terme", terme), ("donneur_code", donneur),
                  ("expediteur_code", exp), ("destinataire_code", des), ("quantite", 2), ("poids_kg", 800m), ("ml", 0.8m),
                  ("date_enlevement", enl), ("date_livraison", enl.AddDays(1)), ("livre", livre), ("date_creation", enl.AddDays(-1)));
        if (des == "NON_AFFECTE")
        {
            l["des_nom"] = "M. DUPONT Jean"; l["des_adresse1"] = "12 rue des Lilas"; l["des_cp"] = "59800"; l["des_ville"] = "Lille"; l["des_pays"] = "FR";
        }
        if (des is null)
        {
            l["des_nom"] = "PARTICULIER SANS FICHE"; l["des_cp"] = "33700"; l["des_ville"] = "Mérignac";
        }
        return l;
    }
}
