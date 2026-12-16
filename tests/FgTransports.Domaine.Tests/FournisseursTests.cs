using FgTransports.Domaine.Facturation;

namespace FgTransports.Domaine.Tests;

public class FournisseursTests
{
    [Theory]
    [InlineData(null, 0, 100, "ATTENDUE")]
    [InlineData("RECUE", 100, 100, "RECUE")]
    [InlineData("RECUE", 100.01, 100, "ECART")]      // au centime près
    [InlineData("RECUE", 99.99, 100, "ECART")]
    [InlineData("VALIDEE", 120, 100, "VALIDEE")]     // validée malgré l'écart
    [InlineData("LITIGE", 120, 100, "LITIGE")]
    [InlineData("PAYEE", 100, 100, "PAYEE")]
    public void Etat_affiche(string? etat, decimal ht, decimal attendu, string attenduEtat)
        => Assert.Equal(attenduEtat, RegleFournisseurs.EtatAffiche(etat, ht, attendu));

    [Fact]
    public void Etats_suivants()
    {
        Assert.Equal(["VALIDEE", "LITIGE"], RegleFournisseurs.Suivants("RECUE"));
        Assert.Contains("PAYEE", RegleFournisseurs.Suivants("VALIDEE"));
        Assert.DoesNotContain("PAYEE", RegleFournisseurs.Suivants("RECUE"));   // pas payée sans bon pour paiement
        Assert.Equal(["RECUE"], RegleFournisseurs.Suivants("LITIGE"));
    }

    [Fact]
    public void TVA_proposee()
    {
        Assert.Equal(70m, RegleFournisseurs.TvaProposee("FRANCE", 350m, 20m));
        Assert.Equal(0.13m, RegleFournisseurs.TvaProposee("FRANCE", 0.625m, 20m));
        Assert.Equal(19.25m, RegleFournisseurs.TvaProposee("FRANCE", 350m, 5.5m));
        Assert.Equal(0m, RegleFournisseurs.TvaProposee("FRANCE", 350m, 0m));
        Assert.Equal(0m, RegleFournisseurs.TvaProposee("UE", 350m, 20m));
        Assert.Equal(0m, RegleFournisseurs.TvaProposee("HORS_UE", 350m, 20m));
        // Sans taux paramétré : rien n'est proposé pour un français, toujours 0 pour UE / hors UE.
        Assert.Null(RegleFournisseurs.TvaProposee("FRANCE", 350m, null));
        Assert.Equal(0m, RegleFournisseurs.TvaProposee("UE", 350m, null));
    }

    [Theory]
    [InlineData("20", 20)]
    [InlineData("5,5", 5.5)]
    [InlineData("5.5", 5.5)]
    [InlineData(" 20 % ", 20)]
    [InlineData("20\u00A0%", 20)]
    [InlineData("0", 0)]
    [InlineData("100", 100)]
    public void Taux_de_TVA_parametre_lu(string valeur, double attendu)
        => Assert.Equal((decimal)attendu, RegleFournisseurs.LireTaux(valeur));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("vingt")]
    [InlineData("-20")]
    [InlineData("120")]
    [InlineData("1.000,5")]
    public void Taux_de_TVA_parametre_illisible(string? valeur)
        => Assert.Null(RegleFournisseurs.LireTaux(valeur));

    [Fact]
    public void Export_EBP_des_achats_equilibre()
    {
        var d = new DateTime(2026, 12, 8);
        var fr = new FactureAchatAExporter("A000001", "F2026-118", d, d.AddDays(30), "ARTOIS TRACTION", "401ARTOI", "611000", 350m, 70m, false);
        var be = new FactureAchatAExporter("A000002", "B-77", d, null, "BRUXELLES ROUTE", "401BRUXE", "611000", 500m, 0m, true);
        var avoir = new FactureAchatAExporter("A000003", "AV-3", d, null, "ARTOIS TRACTION", "401ARTOI", "611000", -50m, -10m, false);
        var e = ExportEbpAchats.Ecritures([fr, be, avoir], "HA", "401000", "445660", "445662", "445200", 20m);
        Assert.True(ExportEbp.Equilibre(e));
        Assert.Equal(350m, e.Single(x => x.Piece == "A000001" && x.Compte == "611000").Debit);
        Assert.Equal(70m, e.Single(x => x.Piece == "A000001" && x.Compte == "445660").Debit);
        var fournisseur = e.Single(x => x.Piece == "A000001" && x.Compte == "401000");
        Assert.Equal(420m, fournisseur.Credit);
        Assert.Equal("401ARTOI", fournisseur.CompteAuxiliaire);
        // Autoliquidation : TVA déductible et TVA due de 100 €, le fournisseur au HT.
        Assert.Equal(100m, e.Single(x => x.Piece == "A000002" && x.Compte == "445662").Debit);
        Assert.Equal(100m, e.Single(x => x.Piece == "A000002" && x.Compte == "445200").Credit);
        Assert.Equal(500m, e.Single(x => x.Piece == "A000002" && x.Compte == "401000").Credit);
        // Avoir du sous-traitant : le sens s'inverse.
        Assert.Equal(60m, e.Single(x => x.Piece == "A000003" && x.Compte == "401000").Debit);
        Assert.Equal(50m, e.Single(x => x.Piece == "A000003" && x.Compte == "611000").Credit);
    }
}
