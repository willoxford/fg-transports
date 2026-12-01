using FgTransports.Domaine.Tiers;

namespace FgTransports.Domaine.Tests;

public class IdentifiantsTests
{
    [Theory]
    [InlineData("347 574 857", true)]       // SIREN cohérent avec le n° de TVA FR 94 347 574 857
    [InlineData("347 574 857 00046", true)]
    [InlineData("347 674 857", false)]      // SIRET imprimé sur les documents Winfret : clé fausse
    [InlineData("732 829 320", true)]
    [InlineData("12345", false)]
    [InlineData("", false)]
    public void Controle_le_siren(string siren, bool valide) => Assert.Equal(valide, Identifiants.SirenValide(siren));

    [Theory]
    [InlineData("FR 94 347 574 857", true)]
    [InlineData("fr94347574857", true)]
    [InlineData("FR 73 347 674 857", true)]
    [InlineData("FR 95 347 574 857", false)]
    [InlineData("BE0123456789", true)]
    [InlineData("1234", false)]
    [InlineData("", false)]
    public void Controle_le_numero_de_tva(string tva, bool valide) => Assert.Equal(valide, Identifiants.TvaValide(tva));

    [Fact]
    public void Siren_depuis_la_tva() => Assert.Equal("347574857", Identifiants.SirenDepuisTva("FR 94 347 574 857"));

    [Fact]
    public void Siren_depuis_un_siret() => Assert.Equal("347574857", Identifiants.NormaliserSiren("347 574 857 00046"));

    [Theory]
    [InlineData("FR76 3000 6000 0112 3456 7890 189", true)]
    [InlineData("fr7630006000011234567890189", true)]
    [InlineData("FR76 3000 6000 0112 3456 7890 188", false)]
    [InlineData("BE68 5390 0754 7034", true)]
    [InlineData("FR76", false)]
    public void Controle_l_iban(string iban, bool valide) => Assert.Equal(valide, Identifiants.IbanValide(iban));

    [Fact]
    public void Formate_l_iban_par_blocs()
        => Assert.Equal("FR76 3000 6000 0112 3456 7890 189", Identifiants.FormaterIban("fr7630006000011234567890189"));
}
