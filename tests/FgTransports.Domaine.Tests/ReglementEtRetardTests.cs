using FgTransports.Domaine.Facturation;

namespace FgTransports.Domaine.Tests;

/// <summary>Mode de règlement imprimé sur la facture et couleurs du retard dans le suivi (version 1.45.0).</summary>
public class ReglementEtRetardTests
{
    private static readonly ModeReglementFacture Virement = new("VIR", "Virement", "Règlement par virement — IBAN : {IBAN}   BIC : {BIC}", "58");
    private static readonly ModeReglementFacture Cheque = new("CHQ", "Chèque", "Règlement par chèque à l'ordre de {SOCIETE}", "20");

    [Fact]
    public void Mention_du_mode_du_client_avec_nos_coordonnees()
    {
        Assert.Equal("Règlement par virement — IBAN : FR76 1234   BIC : AGRIFRPP",
            ReglementFacture.Mention(Virement, "FR76 1234", "AGRIFRPP", "MAZZARIOL"));
        Assert.Equal("Règlement par chèque à l'ordre de TRANSPORTS MAZZARIOL",
            ReglementFacture.Mention(Cheque, "FR76 1234", null, "TRANSPORTS MAZZARIOL"));
    }

    [Fact]
    public void Coordonnees_inconnues_jamais_imprimees_vides()
    {
        Assert.Equal("Règlement par virement — IBAN : FR76 1234", ReglementFacture.Mention(Virement, "FR76 1234", null, null));
        Assert.Equal("Règlement par virement", ReglementFacture.Mention(Virement, null, null, null));
    }

    [Fact]
    public void Sans_phrase_le_libelle_du_mode_et_sans_mode_le_virement_comme_avant()
    {
        Assert.Equal("Règlement par LCR", ReglementFacture.Mention(new("LCR", "LCR", null, null), "FR76", null, null));
        Assert.Equal("Règlement par prélèvement", ReglementFacture.Mention(new("PRLV", "Prélèvement", null, null), "FR76", null, null));
        Assert.Equal("Règlement par virement — IBAN : FR76 1234", ReglementFacture.Mention(null, "FR76 1234", "", null));
        Assert.Null(ReglementFacture.Mention(null, null, null, null));
    }

    [Fact]
    public void Code_factur_x_du_mode_sinon_virement_si_iban()
    {
        Assert.Equal("20", ReglementFacture.CodeFacturX(Cheque, "FR76"));
        Assert.Equal("58", ReglementFacture.CodeFacturX(null, "FR76"));
        Assert.Null(ReglementFacture.CodeFacturX(null, null));
        Assert.Null(ReglementFacture.CodeFacturX(new("X", "Autre", null, null), "FR76"));   // mode sans code : rien d'inventé
        Assert.True(ReglementFacture.AvecCompte("58"));
        Assert.False(ReglementFacture.AvecCompte("20"));
    }

    [Fact]
    public void Tranches_lues_triees_et_les_erreurs_ignorees()
    {
        var t = RetardFactures.Lire("30:#dc2626; 1:#F59E0B;bad;0:#000000;15:rouge;45:#7F1D1D");
        Assert.Equal([new TrancheRetard(1, "#F59E0B"), new TrancheRetard(30, "#DC2626"), new TrancheRetard(45, "#7F1D1D")], t);
        Assert.Equal(4, RetardFactures.Lire(null).Count);
        Assert.Equal(4, RetardFactures.Lire("  ").Count);       // vide : réglages de départ
        Assert.Empty(RetardFactures.Lire("aucune"));             // pas de couleur
    }

    [Theory]
    [InlineData(false, 100, -1, 0)]    // pas encore échue
    [InlineData(false, 100, 0, 0)]     // échéance aujourd'hui
    [InlineData(false, 100, 1, 1)]
    [InlineData(false, 100, 40, 40)]
    [InlineData(false, 0, 40, 0)]      // réglée
    [InlineData(true, 100, 40, 0)]     // avoir
    public void Jours_de_retard(bool avoir, int reste, int joursDepuisEcheance, int attendu)
    {
        var aujourdhui = new DateTime(2026, 12, 16);
        Assert.Equal(attendu, RetardFactures.Jours(avoir, reste, aujourdhui.AddDays(-joursDepuisEcheance), aujourdhui));
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(1, "#F59E0B")]
    [InlineData(14, "#F59E0B")]
    [InlineData(15, "#EA580C")]
    [InlineData(30, "#DC2626")]
    [InlineData(200, "#7F1D1D")]
    public void Couleur_de_la_plus_haute_tranche_atteinte(int jours, string? attendu)
        => Assert.Equal(attendu, RetardFactures.Couleur(jours, RetardFactures.Lire(RetardFactures.Defaut)));

    [Fact]
    public void Teinte_claire_pour_le_fond_de_ligne()
    {
        Assert.Equal("#FFFFFF", RetardFactures.Teinte("#FFFFFF"));
        Assert.Equal("#C7C7C7", RetardFactures.Teinte("#000000"));   // 22 % de la couleur, le reste en blanc
        Assert.Equal("#FFFFFF", RetardFactures.Teinte("pas une couleur"));
        // Le texte noir reste lisible sur toutes les teintes de départ.
        foreach (var t in RetardFactures.Lire(null))
            Assert.True(Systeme.Contraste.TexteNoir(RetardFactures.Teinte(t.Couleur)));
    }
}
