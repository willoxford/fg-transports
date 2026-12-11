using FgTransports.Domaine.Dossiers;

namespace FgTransports.Domaine.Tests;

public class InstructionsRapidesTests
{
    private static readonly InstructionRapide[] Cases =
    [
        new("DATE_LIV", "Date de livraison", "LIVRAISON LE {date_livraison}", true),
        new("PORTEUR", "Porteur", "PORTEUR", false),
        new("HAYON", "Hayon", "HAYON", false),
        new("TP", "TP (transpalette)", "TRANSPALETTE", false),
    ];

    private static readonly DateTime Le15 = new(2026, 12, 15);

    [Fact]
    public void Les_cases_cochees_viennent_d_abord_dans_l_ordre_puis_le_texte_libre()
    {
        var t = InstructionsRapides.Reconstruire("RDV 24H AVANT", Cases, new HashSet<string> { "TP", "DATE_LIV" }, Le15);
        Assert.Equal(string.Join(Environment.NewLine, "LIVRAISON LE 15/12/2026", "TRANSPALETTE", "RDV 24H AVANT"), t);
    }

    [Fact]
    public void Decocher_enleve_la_ligne_et_garde_le_reste()
    {
        var t = InstructionsRapides.Reconstruire("LIVRAISON LE 15/12/2026\nHAYON\nAppeler M. Martin", Cases, new HashSet<string> { "DATE_LIV" }, Le15);
        Assert.Equal(string.Join(Environment.NewLine, "LIVRAISON LE 15/12/2026", "Appeler M. Martin"), t);
    }

    [Fact]
    public void La_date_suit_la_date_de_livraison()
    {
        var t = InstructionsRapides.Reconstruire("LIVRAISON LE 15/12/2026", Cases, new HashSet<string> { "DATE_LIV" }, new DateTime(2026, 12, 18));
        Assert.Equal("LIVRAISON LE 18/12/2026", t);
    }

    [Fact]
    public void Sans_date_de_livraison_la_ligne_attend()
        => Assert.Equal("", InstructionsRapides.Reconstruire(null, Cases, new HashSet<string> { "DATE_LIV" }, null));

    [Fact]
    public void Les_cases_se_recochent_d_apres_le_texte()
    {
        var c = InstructionsRapides.Cochees("livraison le 02/01/2027\r\nhayon\nTRANSPALETTE MANUELLE", Cases);
        Assert.Equal(new HashSet<string> { "DATE_LIV", "HAYON" }, c);
    }
}
