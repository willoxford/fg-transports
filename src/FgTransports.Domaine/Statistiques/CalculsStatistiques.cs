namespace FgTransports.Domaine.Statistiques;

/// <summary>
/// Calculs des statistiques (lot 9). Les sommes viennent de la base (CA rattaché à la date d'enlèvement,
/// dossiers FOC comptés en volumes mais pas en CA) ; ici, les pourcentages, les cumuls et les périodes.
/// </summary>
public static class CalculsStatistiques
{
    /// <summary>Taux de marge en % du CA, arrondi à 0,1. Vide si le CA est nul (pas de pourcentage possible).</summary>
    public static decimal? TauxMarge(decimal ca, decimal? marge)
        => marge is null || ca == 0 ? null : Math.Round(marge.Value / ca * 100, 1, MidpointRounding.AwayFromZero);

    /// <summary>Évolution en % de l'année N par rapport à N-1, arrondie à 0,1. Vide si N-1 est nul (pas de base de comparaison).</summary>
    public static decimal? Evolution(decimal n, decimal n1)
        => n1 == 0 ? null : Math.Round((n - n1) / Math.Abs(n1) * 100, 1, MidpointRounding.AwayFromZero);

    /// <summary>Part d'une valeur dans un total, en %, arrondie à 0,1. Vide si le total est nul.</summary>
    public static decimal? Part(decimal valeur, decimal total)
        => total == 0 ? null : Math.Round(valeur / total * 100, 1, MidpointRounding.AwayFromZero);

    /// <summary>Période proposée à l'ouverture : du 1er du mois en cours à aujourd'hui.</summary>
    public static (DateTime Du, DateTime Au) PeriodeParDefaut(DateTime aujourdhui)
        => (new DateTime(aujourdhui.Year, aujourdhui.Month, 1), aujourdhui.Date);

    /// <summary>Périodes rapides proposées dans les écrans.</summary>
    public static (DateTime Du, DateTime Au) Periode(PeriodeRapide p, DateTime aujourdhui)
    {
        var j = aujourdhui.Date;
        var debutMois = new DateTime(j.Year, j.Month, 1);
        return p switch
        {
            PeriodeRapide.MoisEnCours => (debutMois, debutMois.AddMonths(1).AddDays(-1)),
            PeriodeRapide.MoisPrecedent => (debutMois.AddMonths(-1), debutMois.AddDays(-1)),
            PeriodeRapide.TrimestreEnCours => (new DateTime(j.Year, (j.Month - 1) / 3 * 3 + 1, 1), new DateTime(j.Year, (j.Month - 1) / 3 * 3 + 1, 1).AddMonths(3).AddDays(-1)),
            PeriodeRapide.AnneeEnCours => (new DateTime(j.Year, 1, 1), new DateTime(j.Year, 12, 31)),
            PeriodeRapide.AnneePrecedente => (new DateTime(j.Year - 1, 1, 1), new DateTime(j.Year - 1, 12, 31)),
            _ => PeriodeParDefaut(j),
        };
    }

    /// <summary>Nom du mois en français, avec majuscule (« Janvier »…).</summary>
    public static string NomMois(int mois)
    {
        var n = System.Globalization.CultureInfo.GetCultureInfo("fr-FR").DateTimeFormat.GetMonthName(mois);
        return char.ToUpperInvariant(n[0]) + n[1..];
    }

    /// <summary>
    /// Comparaison N / N-1 : complète les douze mois avec les évolutions et les cumuls depuis janvier.
    /// Les mois de l'année N qui ne sont pas encore commencés (après « aujourd'hui ») sont marqués « à venir » :
    /// ils ne comptent pas dans le cumul de N-1 « à date », pour comparer des périodes égales.
    /// </summary>
    public static IReadOnlyList<MoisCompare> Comparer(int annee, IReadOnlyList<MoisBrut> mois, DateTime aujourdhui)
    {
        var parMois = mois.ToDictionary(m => m.Mois);
        var resultat = new List<MoisCompare>(12);
        decimal cumulN = 0, cumulN1 = 0;
        int cumulDossiersN = 0, cumulDossiersN1 = 0;
        for (var m = 1; m <= 12; m++)
        {
            var b = parMois.TryGetValue(m, out var x) ? x : new MoisBrut(m, 0, 0, null, 0, 0, null);
            var aVenir = annee > aujourdhui.Year || (annee == aujourdhui.Year && m > aujourdhui.Month);
            if (!aVenir)
            {
                cumulN += b.CaN; cumulN1 += b.CaN1;
                cumulDossiersN += b.DossiersN; cumulDossiersN1 += b.DossiersN1;
            }
            resultat.Add(new MoisCompare(m, NomMois(m), aVenir,
                b.DossiersN, b.DossiersN1, Evolution(b.DossiersN, b.DossiersN1),
                b.CaN, b.CaN1, Evolution(b.CaN, b.CaN1),
                b.MargeN, b.MargeN1, TauxMarge(b.CaN, b.MargeN), TauxMarge(b.CaN1, b.MargeN1),
                aVenir ? null : cumulN, aVenir ? null : cumulN1, aVenir ? null : Evolution(cumulN, cumulN1),
                aVenir ? null : cumulDossiersN, aVenir ? null : cumulDossiersN1));
        }
        return resultat;
    }
}

public enum PeriodeRapide { MoisEnCours, MoisPrecedent, TrimestreEnCours, AnneeEnCours, AnneePrecedente }

/// <summary>Un mois tel que la base le renvoie (années N et N-1).</summary>
public sealed record MoisBrut(int Mois, int DossiersN, decimal CaN, decimal? MargeN, int DossiersN1, decimal CaN1, decimal? MargeN1);

/// <summary>Un mois de la comparaison, prêt à afficher.</summary>
public sealed record MoisCompare(
    int Mois, string Nom, bool AVenir,
    int DossiersN, int DossiersN1, decimal? EvolutionDossiers,
    decimal CaN, decimal CaN1, decimal? EvolutionCa,
    decimal? MargeN, decimal? MargeN1, decimal? TauxMargeN, decimal? TauxMargeN1,
    decimal? CumulCaN, decimal? CumulCaN1, decimal? EvolutionCumul,
    int? CumulDossiersN, int? CumulDossiersN1);
