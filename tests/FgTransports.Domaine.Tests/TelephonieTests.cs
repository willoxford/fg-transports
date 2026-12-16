using FgTransports.Domaine.Systeme;
using Xunit;

namespace FgTransports.Domaine.Tests;

public class TelephonieTests
{
    [Theory]
    [InlineData("05 56 12.34-56", "0556123456")]
    [InlineData("+33 5 56 12 34 56", "+33556123456")]
    [InlineData("0033 5 56 12 34 56", "+33556123456")]
    [InlineData("  ", "")]
    [InlineData(null, "")]
    [InlineData("néant", "")]
    public void Numero_reduit_aux_chiffres(string? saisie, string attendu) => Assert.Equal(attendu, Telephonie.Numero(saisie));

    [Fact]
    public void Lien_par_defaut_tel() => Assert.Equal("tel:0556123456", Telephonie.Lien(null, "05 56 12 34 56"));

    [Fact]
    public void Lien_selon_le_modele_regle() => Assert.Equal("webextel:+33556123456", Telephonie.Lien("webextel:{numero}", "+33 5 56 12 34 56"));

    [Fact]
    public void Modele_sans_numero_reprend_le_defaut() => Assert.Equal("tel:0556123456", Telephonie.Lien("callto:", "0556123456"));

    [Fact]
    public void Pas_de_lien_sans_numero() => Assert.Null(Telephonie.Lien("tel:{numero}", ""));
}
