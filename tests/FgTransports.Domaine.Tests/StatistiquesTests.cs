using FgTransports.Domaine.Statistiques;

namespace FgTransports.Domaine.Tests;

public class StatistiquesTests
{
    [Theory]
    [InlineData(1000, 250, 25.0)]
    [InlineData(300, 100, 33.3)]
    [InlineData(300, 200, 66.7)]
    [InlineData(500, -50, -10.0)]   // marge négative : on vend à perte
    public void Taux_de_marge(decimal ca, decimal marge, decimal attendu)
        => Assert.Equal(attendu, CalculsStatistiques.TauxMarge(ca, marge));

    [Fact]
    public void Taux_de_marge_vide_sans_CA_ou_sans_droit()
    {
        Assert.Null(CalculsStatistiques.TauxMarge(0, 0));      // dossiers FOC seulement
        Assert.Null(CalculsStatistiques.TauxMarge(0, -40));
        Assert.Null(CalculsStatistiques.TauxMarge(1000, null)); // l'utilisateur ne voit pas les marges
    }

    [Theory]
    [InlineData(1100, 1000, 10.0)]
    [InlineData(900, 1000, -10.0)]
    [InlineData(0, 1000, -100.0)]
    [InlineData(1000, 1000, 0.0)]
    [InlineData(200, 300, -33.3)]
    [InlineData(50, -100, 150.0)]  // base négative (avoirs) : le sens de l'évolution reste juste
    public void Evolution(decimal n, decimal n1, decimal attendu)
        => Assert.Equal(attendu, CalculsStatistiques.Evolution(n, n1));

    [Fact]
    public void Evolution_vide_sans_base_N_moins_1()
        => Assert.Null(CalculsStatistiques.Evolution(500, 0));

    [Fact]
    public void Part_dans_le_total()
    {
        Assert.Equal(25.0m, CalculsStatistiques.Part(250, 1000));
        Assert.Null(CalculsStatistiques.Part(10, 0));
    }

    [Fact]
    public void Periodes()
    {
        var j = new DateTime(2026, 5, 14);
        Assert.Equal((new DateTime(2026, 5, 1), j), CalculsStatistiques.PeriodeParDefaut(j));
        Assert.Equal((new DateTime(2026, 5, 1), new DateTime(2026, 5, 31)), CalculsStatistiques.Periode(PeriodeRapide.MoisEnCours, j));
        Assert.Equal((new DateTime(2026, 4, 1), new DateTime(2026, 4, 30)), CalculsStatistiques.Periode(PeriodeRapide.MoisPrecedent, j));
        Assert.Equal((new DateTime(2026, 4, 1), new DateTime(2026, 6, 30)), CalculsStatistiques.Periode(PeriodeRapide.TrimestreEnCours, j));
        Assert.Equal((new DateTime(2026, 1, 1), new DateTime(2026, 12, 31)), CalculsStatistiques.Periode(PeriodeRapide.AnneeEnCours, j));
        Assert.Equal((new DateTime(2025, 1, 1), new DateTime(2025, 12, 31)), CalculsStatistiques.Periode(PeriodeRapide.AnneePrecedente, j));
        // Janvier : le mois précédent est décembre de l'année d'avant.
        Assert.Equal((new DateTime(2025, 12, 1), new DateTime(2025, 12, 31)), CalculsStatistiques.Periode(PeriodeRapide.MoisPrecedent, new DateTime(2026, 1, 10)));
        Assert.Equal((new DateTime(2026, 10, 1), new DateTime(2026, 12, 31)), CalculsStatistiques.Periode(PeriodeRapide.TrimestreEnCours, new DateTime(2026, 12, 8)));
    }

    [Fact]
    public void Noms_des_mois()
    {
        Assert.Equal("Janvier", CalculsStatistiques.NomMois(1));
        Assert.Equal("Août", CalculsStatistiques.NomMois(8));
        Assert.Equal("Décembre", CalculsStatistiques.NomMois(12));
    }

    [Fact]
    public void Comparaison_N_N1_avec_cumuls_a_date()
    {
        var brut = new List<MoisBrut>
        {
            new(1, 10, 1000, 200, 8, 800, 100),
            new(2, 12, 1200, 300, 0, 0, 0),
            new(3, 5, 500, 50, 10, 1000, 250),
            new(4, 0, 0, 0, 20, 2000, 400),   // avril pas commencé : il ne compte pas dans les cumuls
        };
        var r = CalculsStatistiques.Comparer(2026, brut, new DateTime(2026, 3, 15));
        Assert.Equal(12, r.Count);
        Assert.Equal(25.0m, r[0].EvolutionCa);
        Assert.Equal(25.0m, r[0].EvolutionDossiers);
        Assert.Equal(20.0m, r[0].TauxMargeN);
        Assert.Equal(12.5m, r[0].TauxMargeN1);
        Assert.Null(r[1].EvolutionCa);                // pas de CA en février N-1
        Assert.Equal(-50.0m, r[2].EvolutionCa);
        Assert.Equal(2700m, r[2].CumulCaN);
        Assert.Equal(1800m, r[2].CumulCaN1);
        Assert.Equal(50.0m, r[2].EvolutionCumul);
        Assert.Equal(27, r[2].CumulDossiersN);
        Assert.Equal(18, r[2].CumulDossiersN1);
        Assert.True(r[3].AVenir);
        Assert.Null(r[3].CumulCaN);
        Assert.Equal(2000m, r[3].CaN1);               // le mois N-1 reste affiché
        Assert.Equal("Décembre", r[11].Nom);
        Assert.Equal(0, r[11].DossiersN);            // mois absent : complété à zéro
    }

    [Fact]
    public void Comparaison_d_une_annee_passee_cumule_les_douze_mois()
    {
        var brut = Enumerable.Range(1, 12).Select(m => new MoisBrut(m, 1, 100, null, 1, 50, null)).ToList();
        var r = CalculsStatistiques.Comparer(2025, brut, new DateTime(2026, 3, 15));
        Assert.All(r, m => Assert.False(m.AVenir));
        Assert.Equal(1200m, r[11].CumulCaN);
        Assert.Equal(100.0m, r[11].EvolutionCumul);
        Assert.Null(r[11].TauxMargeN);                // l'utilisateur ne voit pas les marges
    }
}
