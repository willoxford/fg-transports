using FgTransports.Domaine.Ecrans;

namespace FgTransports.Domaine.Tests;

/// <summary>« Ajuster les colonnes » (retour de test du 16/12/2026).</summary>
public class LargeurColonnesTests
{
    [Fact]
    public void La_place_libre_est_repartie_au_prorata()
        => Assert.Equal([200, 400, 600], LargeurColonnes.Repartir([50, 100, 150], 1200));

    [Fact]
    public void Sans_place_libre_chaque_colonne_garde_son_contenu()
        => Assert.Equal([50, 100, 150], LargeurColonnes.Repartir([50, 100, 150], 200));

    [Theory]
    [InlineData(5, LargeurColonnes.Minimum)]
    [InlineData(double.NaN, LargeurColonnes.Minimum)]
    [InlineData(120, 120)]
    [InlineData(900, LargeurColonnes.Maximum)]
    public void Une_colonne_reste_entre_le_minimum_et_le_maximum(double mesuree, double attendue)
        => Assert.Equal(attendue, LargeurColonnes.Contenu(mesuree));
}
