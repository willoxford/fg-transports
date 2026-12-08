using FgTransports.Documents;
using FgTransports.Domaine.Gasoil;

namespace FgTransports.Domaine.Tests;

public class GasoilTests
{
    [Theory]
    [InlineData(300, 3.5, 10.50)]
    [InlineData(123.45, 2.75, 3.39)]      // 3,394875 → 3,39
    [InlineData(0.30, 5, 0.02)]           // 0,015 → 0,02 (arrondi au centime, demi vers le haut)
    [InlineData(0, 4, 0)]
    public void Montant_de_la_hausse(decimal base_, decimal pct, decimal attendu)
        => Assert.Equal(attendu, HausseGasoil.Montant(base_, pct));

    [Fact]
    public void Periode_par_defaut_mois_precedent()
    {
        var (d, f) = HausseGasoil.PeriodeParDefaut(new DateTime(2026, 3, 8));
        Assert.Equal(new DateTime(2026, 2, 1), d);
        Assert.Equal(new DateTime(2026, 2, 28), f);
    }

    [Fact]
    public void Controles_de_l_assistant()
    {
        Assert.Empty(HausseGasoil.Controler(2, new(2026, 1, 1), new(2026, 1, 31), 3.2m, 1, 2));
        Assert.Equal(4, HausseGasoil.Controler(0, new(2026, 2, 1), new(2026, 1, 31), 0m, 1, 1).Count); // 0 tiers, fin < début, %, base = hausse
        Assert.Contains("L'article de hausse gasoil est introuvable (Paramètres > Articles).", HausseGasoil.Controler(1, new(2026, 1, 1), new(2026, 1, 2), 2m, 1, null));
    }

    [Fact]
    public void Recap_palettes_solde()
    {
        var soc = new SocieteDoc("TRANSPORTS MAZZARIOL", "SAS", "ZA", "33610", "Cestas", "FR", null, null, null, null, null, null, null);
        var r = new RecapPalettesDoc(AdresseDoc.Vide, "ATLAN33MER", new(2026, 11, 1), new(2026, 11, 30), 5,
            [new(new(2026, 11, 3), "10676340", null, null, 3, 1, 3, 3), new(new(2026, 11, 5), "Régul.", "Retour", null, 0, 6, 0, 0)], soc);
        Assert.Equal(1, r.SoldeFinal);                       // 5 + (3−1) + (0−6)
        Assert.Equal("1 palette(s) Europe à vous rendre", RecapPalettesDoc.Sens(1));
        Assert.Equal("2 palette(s) Europe à nous rendre", RecapPalettesDoc.Sens(-2));
        Assert.True(PdfTraceur.Produire(new GabaritRecapPalettes(r)).Length > 1000);
    }
}
