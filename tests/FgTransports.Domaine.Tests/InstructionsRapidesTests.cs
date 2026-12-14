using FgTransports.Domaine.Dossiers;

namespace FgTransports.Domaine.Tests;

/// <summary>Instructions du dossier (1.32.0, retour de test n°18) : cases à part, texte libre à part.</summary>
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
    public void Les_cases_cochees_viennent_d_abord_dans_l_ordre_des_cases_puis_le_texte_libre()
        => Assert.Equal("LIVRAISON LE 15/12/2026\nTRANSPALETTE\nRDV 24H AVANT",
            InstructionsRapides.TexteComplet(Cases, ["TP", "DATE_LIV"], Le15, " RDV 24H AVANT "));

    [Fact]
    public void La_ligne_de_date_suit_la_date_de_livraison_et_attend_qu_elle_soit_connue()
    {
        Assert.Equal(["LIVRAISON LE 18/12/2026"], InstructionsRapides.LignesAuto(Cases, ["DATE_LIV"], new DateTime(2026, 12, 18)));
        Assert.Empty(InstructionsRapides.LignesAuto(Cases, ["DATE_LIV"], null));
        Assert.Null(InstructionsRapides.TexteComplet(Cases, ["DATE_LIV"], null, "  "));
    }

    [Fact]
    public void Le_texte_libre_n_est_jamais_touche_par_les_cases()
    {
        // Cocher puis décocher ne change pas le texte libre : il est enregistré à part (plus de ligne en double).
        Assert.Equal("CODE PORTAIL 1234", InstructionsRapides.TexteComplet(Cases, [], Le15, "CODE PORTAIL 1234"));
        Assert.Equal("HAYON\nCODE PORTAIL 1234", InstructionsRapides.TexteComplet(Cases, ["hayon", "INCONNUE"], Le15, "CODE PORTAIL 1234"));
    }

    [Fact]
    public void Un_ancien_dossier_est_separe_en_cases_et_texte_libre()
    {
        var (cochees, libre) = InstructionsRapides.Separer("livraison le 02/01/2027\r\nhayon\nRDV 24H AVANT\n\nTRANSPALETTE MANUELLE\n", Cases);
        Assert.Equal(new HashSet<string> { "DATE_LIV", "HAYON" }, cochees);
        Assert.Equal(string.Join(Environment.NewLine, "RDV 24H AVANT", "", "TRANSPALETTE MANUELLE"), libre);
        var (aucune, rien) = InstructionsRapides.Separer(null, Cases);
        Assert.Empty(aucune);
        Assert.Null(rien);
    }

    [Fact]
    public void Livraison_le_matin_tapee_a_la_main_reste_du_texte_libre()
    {
        Assert.False(InstructionsRapides.Correspond(Cases[0], "LIVRAISON LE MATIN"));
        Assert.True(InstructionsRapides.Correspond(Cases[0], "LIVRAISON LE 03/01/2027"));
        var (cochees, libre) = InstructionsRapides.Separer("LIVRAISON LE MATIN", Cases);
        Assert.Empty(cochees);
        Assert.Equal("LIVRAISON LE MATIN", libre);
    }

    [Fact]
    public void Un_modele_fait_seulement_de_la_date_ne_reconnait_rien()
        => Assert.False(InstructionsRapides.Correspond(new InstructionRapide("D", "Date", "{date_livraison}", false), "15/12/2026"));
}
