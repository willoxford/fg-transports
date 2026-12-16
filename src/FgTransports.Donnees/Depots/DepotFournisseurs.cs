using Dapper;
using FgTransports.Domaine.Facturation;

namespace FgTransports.Donnees.Depots;

/// <summary>Une ligne du tableau : un dossier × un sous-traitant, attendue ou rattachée à une facture reçue.</summary>
public sealed class LigneAchat
{
    public long DossierId { get; set; }
    public string Numero { get; set; } = "";
    public DateTime? DateEnlevement { get; set; }
    public DateTime? DateLivraison { get; set; }
    public string? StatutDossier { get; set; }
    public string? DonneurCode { get; set; }
    public long? TiersId { get; set; }
    public string? TiersCode { get; set; }
    public string? TiersNom { get; set; }
    public decimal MontantAttendu { get; set; }
    public long? FactureFournisseurId { get; set; }
    public string? FactureNumero { get; set; }
    public DateTime? DateFacture { get; set; }
    public decimal? FactureHt { get; set; }
    public decimal? FactureAttendu { get; set; }
    public decimal? FactureEcart { get; set; }
    public string Etat { get; set; } = "ATTENDUE";
    public string EtatLibelle { get; set; } = "";
    public string EtatCouleur { get; set; } = "#94A3B8";
    public long? DocumentId { get; set; }
    public int? FactureVersion { get; set; }
    public string? ExpVille { get; set; }
    public string? DesVille { get; set; }
    public bool SansSousTraitant => TiersId is null;
    public string EcartTexte => FactureEcart is { } e && e != 0 ? e.ToString("+0.00;-0.00", System.Globalization.CultureInfo.CurrentCulture) : "";
    public string Trajet => $"{ExpVille} → {DesVille}";
    public string Groupe => TiersId is null ? "Sous-traitant non indiqué (à compléter dans le dossier)" : $"{TiersCode} — {TiersNom}";
}

/// <summary>Une facture reçue d'un sous-traitant.</summary>
public sealed class FactureFournisseur
{
    public long Id { get; set; }
    public long TiersId { get; set; }
    public string TiersCode { get; set; } = "";
    public string TiersNom { get; set; } = "";
    public string Numero { get; set; } = "";
    public DateTime DateFacture { get; set; }
    public DateTime? DateEcheance { get; set; }
    public decimal MontantHt { get; set; }
    public decimal MontantTva { get; set; }
    public decimal MontantTtc { get; set; }
    public string EtatEnregistre { get; set; } = "";
    public decimal Attendu { get; set; }
    public decimal Ecart { get; set; }
    public string Etat { get; set; } = "";
    public string EtatLibelle { get; set; } = "";
    public string EtatCouleur { get; set; } = "";
    public int NbDossiers { get; set; }
    public string? Dossiers { get; set; }
    public string? Commentaire { get; set; }
    public DateTime? ValideeLe { get; set; }
    public string? ValideePar { get; set; }
    public DateTime? PayeeLe { get; set; }
    public DateTime? ExporteeLe { get; set; }
    public long? DocumentId { get; set; }
    public int Version { get; set; }
}

public sealed class DepotFournisseurs(Base b)
{
    public const string ObjetType = "factures_fournisseurs";

    /// <summary>Le tableau : lignes attendues et reçues (les payées depuis <paramref name="payeesDepuis"/> seulement).</summary>
    public async Task<IReadOnlyList<LigneAchat>> LignesAsync(DateTime? payeesDepuis = null)
        => (await b.AvecConnexionAsync(c => c.QueryAsync<LigneAchat>(
            """
            select * from fg.v_achats
            where etat <> 'PAYEE' or @payeesDepuis::date is null or date_facture >= @payeesDepuis::date
            order by tiers_code nulls first, date_enlevement, numero
            """, new { payeesDepuis }))).AsList();

    public async Task<IReadOnlyList<FactureFournisseur>> FacturesAsync(DateTime? du = null, DateTime? au = null)
        => (await b.AvecConnexionAsync(c => c.QueryAsync<FactureFournisseur>(
            """
            select * from fg.v_factures_fournisseurs
            where (@du::date is null or date_facture >= @du::date) and (@au::date is null or date_facture <= @au::date)
            order by date_facture desc, tiers_code, numero
            """, new { du, au }))).AsList();

    public Task<FactureFournisseur?> LireAsync(long id)
        => b.AvecConnexionAsync(c => c.QuerySingleOrDefaultAsync<FactureFournisseur>("select * from fg.v_factures_fournisseurs where id = @id", new { id }));

    /// <summary>Lignes qu'on peut rattacher à une facture de ce sous-traitant : ses lignes libres, et celles de la facture elle-même.</summary>
    public async Task<IReadOnlyList<LigneAchat>> LignesRattachablesAsync(long tiersId, long? factureId)
        => (await b.AvecConnexionAsync(c => c.QueryAsync<LigneAchat>(
            """
            select * from fg.v_achats
            where tiers_id = @tiersId and (facture_fournisseur_id is null or facture_fournisseur_id = @factureId)
            order by date_enlevement, numero
            """, new { tiersId, factureId }))).AsList();

    /// <summary>Régime de TVA du sous-traitant (France, UE, hors UE), pour proposer la TVA.</summary>
    public Task<string> RegimeAsync(long tiersId)
        => b.AvecConnexionAsync(async c => await c.ExecuteScalarAsync<string>("select fg.regime_tva_tiers(@tiersId)", new { tiersId }) ?? "FRANCE");

    public async Task<int> DelaiJoursAsync()
        => int.TryParse(await new DepotImpressions(b).ParametreAsync("fournisseurs.delai_jours", "30"), out var j) ? j : 30;

    /// <summary>Taux de TVA (%) proposé pour un sous-traitant français : paramètre « fournisseurs.taux_tva », 20 % s'il est illisible.</summary>
    public async Task<decimal> TauxTvaAsync()
        => RegleFournisseurs.LireTauxTva(await new DepotImpressions(b).ParametreAsync("fournisseurs.taux_tva")) ?? RegleFournisseurs.TauxTvaParDefaut;

    /// <summary>
    /// Enregistre la facture (nouvelle si <paramref name="id"/> est vide) et ses lignes, puis joint le PDF s'il est fourni.
    /// </summary>
    public async Task<long> EnregistrerAsync(long? id, int? version, long tiersId, string numero, DateTime date, DateTime? echeance,
                                             decimal ht, decimal tva, string? commentaire, IReadOnlyCollection<long> dossiers, string? cheminPdf)
    {
        var fid = await b.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>(
            "select fg.enregistrer_facture_fournisseur(@id, @version, @tiersId, @numero, @date::date, @echeance::date, @ht, @tva, @commentaire, @dossiers)",
            new { id, version, tiersId, numero, date, echeance, ht, tva, commentaire, dossiers = dossiers.ToArray() }));
        if (!string.IsNullOrWhiteSpace(cheminPdf)) await JoindrePdfAsync(fid, cheminPdf);
        return fid;
    }

    public async Task JoindrePdfAsync(long factureId, string chemin)
    {
        var cat = await b.AvecConnexionAsync(c => c.ExecuteScalarAsync<long?>("select id from fg.categories_documents where code = 'FACTURE_FOURNISSEUR'"));
        await new DepotDocuments(b).JoindreAsync(ObjetType, factureId, chemin, cat);
    }

    /// <summary>Le PDF le plus récent de la facture (ou null).</summary>
    public async Task<DocumentJoint?> DocumentAsync(long factureId)
        => (await new DepotDocuments(b).ListerAsync(ObjetType, factureId)).OrderByDescending(d => d.Id).FirstOrDefault();

    public Task ChangerEtatAsync(long id, int version, string etat, string? commentaire, DateTime? date = null)
        => b.AvecConnexionAsync(c => c.ExecuteAsync("select fg.changer_etat_facture_fournisseur(@id, @version, @etat, @commentaire, coalesce(@date::date, current_date))",
            new { id, version, etat, commentaire, date }));

    public Task SupprimerAsync(long id, int version)
        => b.AvecConnexionAsync(c => c.ExecuteAsync("select fg.supprimer_facture_fournisseur(@id, @version)", new { id, version }));

    // ------------------------------------------------------------------ export comptable

    private sealed class ExportSql
    {
        public long Id { get; set; }
        public string Numero { get; set; } = "";
        public DateTime DateFacture { get; set; }
        public DateTime? DateEcheance { get; set; }
        public string Nom { get; set; } = "";
        public string Compte { get; set; } = "";
        public decimal MontantHt { get; set; }
        public decimal MontantTva { get; set; }
        public string Regime { get; set; } = "";
    }

    /// <summary>Fichier EBP du journal des achats : factures validées ou payées de la période, non encore exportées sauf demande.</summary>
    public async Task<(string Contenu, IReadOnlyList<long> Factures, int NbEcritures)> ExportEbpAsync(DateTime du, DateTime au, bool dejaExportees)
    {
        var imp = new DepotImpressions(b);
        var taux = decimal.TryParse((await imp.ParametreAsync("ebp.taux_autoliquidation", "20")).Replace(',', '.'),
            System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var t) ? t : 20m;
        var compteCharge = await imp.ParametreAsync("ebp.compte_achat", "611000");
        var factures = (await b.AvecConnexionAsync(c => c.QueryAsync<ExportSql>(
            """
            select f.id, f.numero, f.date_facture, f.date_echeance, t.raison_sociale as nom,
                   coalesce(t.compte_auxiliaire_fournisseur, '401' || t.code) as compte, f.montant_ht, f.montant_tva,
                   fg.regime_tva_tiers(f.tiers_id) as regime
            from fg.factures_fournisseurs f join fg.tiers t on t.id = f.tiers_id
            where f.etat in ('VALIDEE', 'PAYEE') and f.date_facture between @du::date and @au::date and (@dejaExportees or f.exportee_le is null)
            order by f.date_facture, f.id
            """, new { du, au, dejaExportees }))).AsList();
        var aExporter = factures.Select(f => new FactureAchatAExporter($"A{f.Id:D6}", f.Numero, f.DateFacture, f.DateEcheance, f.Nom, f.Compte,
            compteCharge, f.MontantHt, f.MontantTva, f.Regime == "UE")).ToList();
        var ecritures = ExportEbpAchats.Ecritures(aExporter, await imp.ParametreAsync("ebp.journal_achats", "HA"),
            await imp.ParametreAsync("ebp.compte_fournisseur", "401000"), await imp.ParametreAsync("ebp.compte_tva_deductible", "445660"),
            await imp.ParametreAsync("ebp.compte_autoliq_deductible", "445662"), await imp.ParametreAsync("ebp.compte_autoliq_due", "445200"), taux);
        if (!ExportEbp.Equilibre(ecritures)) throw new ErreurMetier("Export impossible : une facture n'est pas équilibrée. Prévenez l'administrateur.");
        return (ExportEbp.Fichier(ecritures), factures.Select(f => f.Id).ToList(), ecritures.Count);
    }

    public Task NoterExportAsync(IReadOnlyCollection<long> factures)
        => b.AvecConnexionAsync(c => c.ExecuteAsync("select fg.noter_export_factures_fournisseurs(@ids)", new { ids = factures.ToArray() }));
}
