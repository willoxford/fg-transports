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

    [Fact]
    public void Saisie_a_la_main_avant_la_date_garde_la_case_date_cochee()
    {
        // Nouveau dossier : « Date de livraison » cochée mais pas encore de date, l'exploitant tape une ligne à lui.
        var cochees = InstructionsRapides.CocheesApresSaisie("PORTEUR\nCONTACT M. X", Cases, new HashSet<string> { "DATE_LIV", "PORTEUR" }, null);
        Assert.Equal(new[] { "DATE_LIV", "PORTEUR" }, cochees.Order());
        // La date arrive ensuite : la ligne apparaît en tête.
        var texte = InstructionsRapides.Reconstruire("PORTEUR\nCONTACT M. X", Cases, cochees, Le15);
        Assert.StartsWith("LIVRAISON LE 15/12/2026", texte);
    }

    [Fact]
    public void Saisie_a_la_main_apres_la_date_suit_le_texte()
    {
        // Date connue : si l'exploitant efface la ligne « LIVRAISON LE », la case se décoche.
        var cochees = InstructionsRapides.CocheesApresSaisie("PORTEUR", Cases, new HashSet<string> { "DATE_LIV", "PORTEUR" }, Le15);
        Assert.Equal(new[] { "PORTEUR" }, cochees);
    }

    [Fact]
    public void Livraison_le_matin_tapee_a_la_main_reste_du_texte_libre()
    {
        Assert.False(InstructionsRapides.Correspond(Cases[0], "LIVRAISON LE MATIN"));
        Assert.True(InstructionsRapides.Correspond(Cases[0], "LIVRAISON LE 03/01/2027"));
        var t = InstructionsRapides.Reconstruire("LIVRAISON LE MATIN", Cases, new HashSet<string>(), null);
        Assert.Equal("LIVRAISON LE MATIN", t);
    }

    [Fact]
    public void Un_modele_fait_seulement_de_la_date_ne_reconnait_rien()
        => Assert.False(InstructionsRapides.Correspond(new InstructionRapide("D", "Date", "{date_livraison}", false), "15/12/2026"));

    [Fact]
    public void Les_lignes_vides_du_texte_libre_sont_gardees()
    {
        var t = InstructionsRapides.Reconstruire("RDV 24H AVANT\n\nCODE PORTAIL 1234", Cases, new HashSet<string> { "HAYON" }, Le15);
        Assert.Equal(string.Join(Environment.NewLine, "HAYON", "RDV 24H AVANT", "", "CODE PORTAIL 1234"), t);
    }
}
