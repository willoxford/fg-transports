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

    [Theory]
    [InlineData("+33 (0)5 56 12 34 56", "+33556123456")]
    [InlineData("05 56 12 34 56 / 06 11 22 33 44", "0556123456")]
    public void Audit7_indicatif_et_deux_numeros(string saisie, string attendu) => Assert.Equal(attendu, Telephonie.Numero(saisie));

    [Theory]
    [InlineData(@"\\poste\partage\x.exe?{numero}")]
    [InlineData("file:///C:/x.exe?{numero}")]
    [InlineData("ms-msdt:{numero}")]
    [InlineData("search-ms:query={numero}")]
    [InlineData("C:\\x.exe {numero}")]
    [InlineData("ldap:{numero}")]
    [InlineData("vscode:{numero}")]
    [InlineData("http://exemple.invalid/{numero}")]
    public void Audit7_un_modele_qui_lancerait_un_programme_est_ignore(string modele)
        => Assert.Equal("tel:0556123456", Telephonie.Lien(modele, "0556123456"));

    [Theory]
    [InlineData("callto:{numero}")]
    [InlineData("sip:{numero}")]
    [InlineData("https://exemple.invalid/appel?n={numero}")]
    public void Audit7_les_liens_d_appel_restent_acceptes(string modele) => Assert.True(Telephonie.ModeleSur(modele));
}
