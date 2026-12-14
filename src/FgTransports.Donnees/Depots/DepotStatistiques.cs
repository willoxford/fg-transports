using Dapper;
using FgTransports.Domaine.Statistiques;

namespace FgTransports.Donnees.Depots;

/// <summary>Une ligne de « CA et marge par client ». Achats et marge vides sans le droit « statistiques.marges ».</summary>
public sealed class StatClient
{
    public long? TiersId { get; set; }
    public string Code { get; set; } = "";
    public string RaisonSociale { get; set; } = "";
    public int Dossiers { get; set; }
    public int DossiersFoc { get; set; }
    public decimal Quantite { get; set; }
    public decimal PoidsKg { get; set; }
    public decimal Ml { get; set; }
    public decimal Ca { get; set; }
    public decimal? Achats { get; set; }
    public decimal? Marge { get; set; }
    public decimal? TauxMarge => CalculsStatistiques.TauxMarge(Ca, Marge);
    /// <summary>Part du CA total de la période (remplie par le dépôt).</summary>
    public decimal? PartCa { get; set; }
}

/// <summary>Un dossier dans le détail d'un client.</summary>
/// <summary>Une ligne du rapport ADR.</summary>
public sealed class LigneRapportAdr
{
    public long Id { get; set; }
    public string Numero { get; set; } = "";
    public DateTime DateEnlevement { get; set; }
    public DateTime? DateLivraison { get; set; }
    public string DonneurOrdre { get; set; } = "";
    public string Expediteur { get; set; } = "";
    public string ExpediteurVille { get; set; } = "";
    public string Destinataire { get; set; } = "";
    public string DestinataireVille { get; set; } = "";
    public string Onu { get; set; } = "";
    public string Classe { get; set; } = "";
    public string Groupe { get; set; } = "";
    public string Quantite { get; set; } = "";
    public string Designation { get; set; } = "";
}

public sealed class StatDossier
{
    public long Id { get; set; }
    public string Numero { get; set; } = "";
    public DateTime DateEnlevement { get; set; }
    public bool Facturable { get; set; }
    public decimal Quantite { get; set; }
    public decimal PoidsKg { get; set; }
    public decimal Ml { get; set; }
    public decimal Ca { get; set; }
    public decimal? Achats { get; set; }
    public decimal? Marge { get; set; }
    public bool Facture { get; set; }
    public decimal? TauxMarge => CalculsStatistiques.TauxMarge(Ca, Marge);
    public string Situation => !Facturable ? "Non facturable (FOC)" : Facture ? "Facturé" : "Non facturé";
}

/// <summary>Une ligne de « Activité par jour ».</summary>
public sealed class StatJour
{
    public DateTime Jour { get; set; }
    public int Dossiers { get; set; }
    public int DossiersFoc { get; set; }
    public decimal Quantite { get; set; }
    public decimal PoidsKg { get; set; }
    public decimal Ml { get; set; }
    public decimal Ca { get; set; }
    public decimal? Achats { get; set; }
    public decimal? Marge { get; set; }
    public decimal? TauxMarge => CalculsStatistiques.TauxMarge(Ca, Marge);
    public string JourSemaine => System.Globalization.CultureInfo.GetCultureInfo("fr-FR").DateTimeFormat.GetAbbreviatedDayName(Jour.DayOfWeek);
}

/// <summary>Filtres communs des statistiques. Agence, sens et service vides = tous.</summary>
public sealed record FiltreStatistiques(DateTime Du, DateTime Au, long? AgenceId = null, long? SensId = null, long? ServiceId = null);

/// <summary>
/// Statistiques (lot 9). Tous les calculs passent par la base (fonctions fg.stats_*), qui applique les règles
/// (CA à la date d'enlèvement, FOC hors CA) et masque achats et marges à qui n'a pas le droit.
/// </summary>
public sealed class DepotStatistiques(Base b)
{
    /// <summary>L'utilisateur connecté voit-il les achats et les marges ?</summary>
    public Task<bool> VoitMargesAsync()
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<bool>("select fg.stats_voit_marges()"));

    /// <summary>Rapport ADR : tous les dossiers ADR enlevés sur la période (pour le conseiller sécurité).</summary>
    public Task<IReadOnlyList<LigneRapportAdr>> RapportAdrAsync(DateTime du, DateTime au, long? agenceId)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<LigneRapportAdr>)(await c.QueryAsync<LigneRapportAdr>(
            "select * from fg.rapport_adr(@du::date, @au::date, @agence)", new { du = du.Date, au = au.Date, agence = agenceId })).AsList());

    public async Task<IReadOnlyList<StatClient>> ParClientAsync(FiltreStatistiques f)
    {
        var lignes = (await b.AvecConnexionAsync(c => c.QueryAsync<StatClient>(
            "select * from fg.stats_clients(@du::date, @au::date, @agence)",
            new { du = f.Du.Date, au = f.Au.Date, agence = f.AgenceId }))).ToList();
        var total = lignes.Sum(l => l.Ca);
        foreach (var l in lignes) l.PartCa = CalculsStatistiques.Part(l.Ca, total);
        return lignes;
    }

    public async Task<IReadOnlyList<StatDossier>> DossiersClientAsync(long? tiersId, FiltreStatistiques f)
        => (await b.AvecConnexionAsync(c => c.QueryAsync<StatDossier>(
            "select * from fg.stats_dossiers_client(@tiersId, @du::date, @au::date, @agence)",
            new { tiersId, du = f.Du.Date, au = f.Au.Date, agence = f.AgenceId }))).ToList();

    public async Task<IReadOnlyList<StatJour>> ParJourAsync(FiltreStatistiques f)
        => (await b.AvecConnexionAsync(c => c.QueryAsync<StatJour>(
            "select * from fg.stats_jours(@du::date, @au::date, @agence, @sens, @service)",
            new { du = f.Du.Date, au = f.Au.Date, agence = f.AgenceId, sens = f.SensId, service = f.ServiceId }))).ToList();

    public async Task<IReadOnlyList<MoisCompare>> ComparaisonAsync(int annee, long? agenceId, DateTime aujourdhui)
    {
        var brut = (await b.AvecConnexionAsync(c => c.QueryAsync<(int, int, decimal, decimal?, int, decimal, decimal?)>(
            "select mois, dossiers_n, ca_n, marge_n, dossiers_n1, ca_n1, marge_n1 from fg.stats_mois(@annee, @agenceId)",
            new { annee, agenceId })))
            .Select(x => new MoisBrut(x.Item1, x.Item2, x.Item3, x.Item4, x.Item5, x.Item6, x.Item7)).ToList();
        return CalculsStatistiques.Comparer(annee, brut, aujourdhui);
    }
}
