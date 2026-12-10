using FgTransports.Domaine.Tarifs;

namespace FgTransports.Domaine.Tests;

public class GrillesTarifairesTests
{
    [Theory]
    [InlineData("FR", "33610", "33")]
    [InlineData("FR", "01000", "01")]
    [InlineData("fr", "59 810", "59")]
    [InlineData("FR", "20000", "2A")]   // Ajaccio
    [InlineData("FR", "20167", "2A")]
    [InlineData("FR", "20200", "2B")]   // Bastia
    [InlineData("FR", "20600", "2B")]
    [InlineData("FR", "97100", "971")]  // Guadeloupe
    [InlineData("FR", "98000", "980")]
    [InlineData("FR", "1000", "01")]    // zéro perdu par Excel : remis
    [InlineData("FR", "3361", "03")]
    public void Departement_de_livraison(string pays, string cp, string attendu)
        => Assert.Equal(attendu, GrilleTarifaire.Departement(pays, cp));

    [Theory]
    [InlineData("BE", "7000")]
    [InlineData("MC", "98000")]
    [InlineData("FR", null)]
    [InlineData(null, "33610")]
    public void Pas_de_departement_hors_France_ou_CP_incomplet(string? pays, string? cp)
        => Assert.Null(GrilleTarifaire.Departement(pays, cp));

    [Theory]
    [InlineData("1", "01")]
    [InlineData(" 33 ", "33")]
    [InlineData("2a", "2A")]
    [InlineData("2B", "2B")]
    [InlineData("971", "971")]
    [InlineData("20", null)]
    [InlineData("96", null)]
    [InlineData("0", null)]
    [InlineData("123", null)]
    [InlineData("AB", null)]
    [InlineData("", null)]
    public void Normaliser_un_departement(string texte, string? attendu)
        => Assert.Equal(attendu, GrilleTarifaire.NormaliserDepartement(texte));

    [Fact]
    public void Departements_de_metropole()
    {
        var d = GrilleTarifaire.DepartementsMetropole();
        Assert.Equal(96, d.Count);
        Assert.Equal("01", d[0]);
        Assert.Equal(["19", "2A", "2B", "21"], d.Skip(18).Take(4));
        Assert.Equal("95", d[^1]);
    }

    [Fact]
    public void Nombre_de_palettes_par_equivalent_d_emballage()
    {
        Assert.Equal(3, GrilleTarifaire.NombrePalettes([(3, 1)]));                   // 3 palettes 80x120
        Assert.Equal(5, GrilleTarifaire.NombrePalettes([(2, 1), (3, 1)]));           // 2 palettes + 3 big bags
        Assert.Equal(2, GrilleTarifaire.NombrePalettes([(2, 1), (12, 0)]));          // les colis ne comptent pas
        Assert.Equal(0, GrilleTarifaire.NombrePalettes([(12, 0)]));                  // que des colis : hors grille
        Assert.Equal(2, GrilleTarifaire.NombrePalettes([(3, 0.5m)]));                // 1,5 → arrondi au-dessus
        Assert.Equal(0, GrilleTarifaire.NombrePalettes([]));
        Assert.Equal(1, GrilleTarifaire.NombrePalettes([(1, 1), (-1, 1)]));          // une quantité négative est ignorée
    }

    [Fact]
    public void Lire_les_tranches()
    {
        var (t, p) = GrilleTarifaire.LireTranches("1; 2; 3-4; 5 à 6 , 7-10");
        Assert.Empty(p);
        Assert.Equal([new Tranche(1, 1), new Tranche(2, 2), new Tranche(3, 4), new Tranche(5, 6), new Tranche(7, 10)], t);
        Assert.Equal("1; 2; 3-4; 5-6; 7-10", GrilleTarifaire.EcrireTranches(t));
        Assert.Equal("3 à 4 palettes", t[2].LibelleLong);
        Assert.Equal("1 palette", t[0].LibelleLong);

        Assert.Equal([new Tranche(1, 1), new Tranche(2, 3)], GrilleTarifaire.LireTranches("2-3;1").Tranches); // remises dans l'ordre
    }

    [Theory]
    [InlineData("")]
    [InlineData("0-2")]
    [InlineData("4-2")]
    [InlineData("1; 2-4; 3")]
    [InlineData("1; deux")]
    [InlineData("1-2-3")]
    public void Tranches_refusees(string texte)
        => Assert.NotEmpty(GrilleTarifaire.LireTranches(texte).Problemes);

    [Theory]
    // prixGrille, ligne existe, prix ligne, dernier proposé, modifiable → action
    [InlineData(null, true, null, null, true, ActionPrix.Rien)]          // hors grille : on ne touche à rien
    [InlineData(78.0, false, null, null, true, ActionPrix.AjouterLigne)] // pas de ligne Transport : on l'ajoute
    [InlineData(78.0, false, null, null, false, ActionPrix.Rien)]        // dossier verrouillé
    [InlineData(78.0, true, null, null, true, ActionPrix.Remplir)]       // ligne vide : on remplit
    [InlineData(78.0, true, 78.0, null, true, ActionPrix.Rien)]          // déjà le bon prix
    [InlineData(95.0, true, 78.0, 78.0, true, ActionPrix.Remplir)]       // prix mis par la grille, l'envoi a changé
    [InlineData(78.0, true, 80.0, null, true, ActionPrix.Signaler)]      // prix de la commande : jamais écrasé
    [InlineData(95.0, true, 80.0, 78.0, true, ActionPrix.Signaler)]      // tapé à la main après la proposition
    [InlineData(78.0, true, null, null, false, ActionPrix.Signaler)]     // verrouillé : on signale seulement
    public void Decider_du_prix(double? grille, bool existe, double? ligne, double? dernier, bool modifiable, ActionPrix attendu)
        => Assert.Equal(attendu, GrilleTarifaire.Decider((decimal?)grille, existe, (decimal?)ligne, (decimal?)dernier, modifiable));

    [Theory]
    [InlineData("78,50", 78.50)]
    [InlineData("78.5", 78.50)]
    [InlineData("1 250,00 €", 1250.00)]
    [InlineData("1.250,00", 1250.00)]
    [InlineData("45", 45.00)]
    [InlineData("12,345", 12.35)]
    public void Lire_un_prix(string texte, decimal attendu) => Assert.Equal(attendu, GrilleTarifaire.LirePrix(texte));

    [Theory]
    [InlineData("abc")]
    [InlineData("-5")]
    [InlineData("")]
    public void Prix_refuses(string texte) => Assert.Null(GrilleTarifaire.LirePrix(texte));

    [Fact]
    public void Lire_une_grille_en_tableau()
    {
        var m = GrilleTarifaire.LireMatrice(
        [
            ["Département", "3-4", "1", "2", ""],
            ["33", "120", "45,00", "78,50"],
            ["1", "", "60", "95"],
            ["2a", "200", "", ""],
            ["", "", "", ""],
        ]);
        Assert.Empty(m.Problemes);
        Assert.Equal([new Tranche(1, 1), new Tranche(2, 2), new Tranche(3, 4)], m.Tranches);
        Assert.Equal(45m, m.Prix[("33", 0)]);
        Assert.Equal(78.5m, m.Prix[("33", 1)]);
        Assert.Equal(120m, m.Prix[("33", 2)]);       // la colonne « 3-4 » était la première du fichier
        Assert.Equal(60m, m.Prix[("01", 0)]);
        Assert.False(m.Prix.ContainsKey(("01", 2)));  // case vide : pas de prix
        Assert.Equal(200m, m.Prix[("2A", 2)]);
        Assert.Equal(6, m.Prix.Count);
    }

    [Fact]
    public void Grille_en_tableau_avec_erreurs()
    {
        var m = GrilleTarifaire.LireMatrice(
        [
            ["Département", "1", "2"],
            ["33", "45", "abc"],
            ["Gironde", "45", "50"],
            ["33", "1", "2"],
        ]);
        Assert.Equal(3, m.Problemes.Count);
        Assert.Contains(m.Problemes, p => p.Contains("abc"));
        Assert.Contains(m.Problemes, p => p.Contains("Gironde"));
        Assert.Contains(m.Problemes, p => p.Contains("déjà"));
        Assert.NotEmpty(GrilleTarifaire.LireMatrice([["Département", "1", "1"]]).Problemes); // tranches en double
        Assert.NotEmpty(GrilleTarifaire.LireMatrice([]).Problemes);
    }
}
