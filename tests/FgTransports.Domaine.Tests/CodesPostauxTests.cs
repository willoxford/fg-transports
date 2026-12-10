using FgTransports.Domaine.Tiers;

namespace FgTransports.Domaine.Tests;

public class CodesPostauxTests
{
    [Theory]
    [InlineData("FR", "1000", "01000")]
    [InlineData(null, " 6000 ", "06000")]   // pays non renseigné = France
    [InlineData("fr", "33610", "33610")]
    [InlineData("BE", "1000", "1000")]      // Belgique : 4 chiffres, normal
    [InlineData("FR", "2A004", "2A004")]
    [InlineData("FR", "", "")]
    public void Zero_de_tete_remis_en_France(string? pays, string cp, string attendu)
        => Assert.Equal(attendu, CodesPostaux.Normaliser(pays, cp));
}
