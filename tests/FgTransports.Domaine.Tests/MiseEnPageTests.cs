using FgTransports.Documents;

namespace FgTransports.Domaine.Tests;

/// <summary>Mise en page des documents longs (audit de nuit n°2) : rien ne sort de la page, rien n'est coupé.</summary>
public class MiseEnPageTests
{
    /// <summary>Note ce qui est dessiné, page par page.</summary>
    private sealed class TraceurEnregistreur : ITraceur
    {
        public List<List<(double Y, double H, string? Texte)>> Pages { get; } = [];
        public void NouvellePage(double largeurMm, double hauteurMm) => Pages.Add([]);
        public void Texte(double x, double y, double l, double h, string? texte, Police police, Alignement alignement = Alignement.Gauche, string? couleur = null)
            => Pages[^1].Add((y, h, texte));
        public void Cadre(double x, double y, double l, double h, double epaisseur = 0.25, string? remplissage = null, string? trait = "#000000")
            => Pages[^1].Add((y, h, null));
        public void Ligne(double x1, double y1, double x2, double y2, double epaisseur = 0.25) => Pages[^1].Add((Math.Max(y1, y2), 0, null));
        public void Image(double x, double y, double l, double h, byte[] image) { }
        public void CodeBarres(double x, double y, double l, double h, string valeur) { }
    }

    private static readonly SocieteDoc Societe = new("TRANSPORTS MAZZARIOL", "SAS", "ZA", "33610", "Cestas", "FR", null, null, null, null, null, null, null);

    [Theory]
    [InlineData(5)]
    [InlineData(17)]
    [InlineData(40)]
    public void Une_relance_liste_toutes_les_factures_et_reste_dans_la_page(int nombre)
    {
        var c = new ClientFactureDoc("ATLAN33MER", new AdresseDoc("ATLANTIQUE FRET", ["12 avenue de l'Europe"], "33700", "Mérignac", "FR"), null, null, null);
        var factures = Enumerable.Range(1, nombre).Select(i => new LigneRelanceDoc($"2600{i:0000}", new(2026, 10, 1), new(2026, 10, 31), 100, 100)).ToList();
        var t = new TraceurEnregistreur();
        new GabaritRelance(new RelanceDoc("Relance 2", "Relance n° 2", c, new(2026, 12, 10), "Texte", factures, "Conditions", Societe, "FR76 0000", null)).Dessiner(t);

        var textes = t.Pages.SelectMany(p => p).Select(x => x.Texte).ToList();
        foreach (var f in factures) Assert.Contains(f.Numero, textes);
        Assert.Contains(textes, x => x is not null && x.StartsWith((nombre * 100m).ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")) + " €", StringComparison.Ordinal));
        Assert.All(t.Pages.SelectMany(p => p), x => Assert.True(x.Y + x.H <= 291, $"« {x.Texte} » sort de la page ({x.Y} mm)"));
        if (nombre >= 40) Assert.True(t.Pages.Count > 1);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(23)]
    [InlineData(24)]
    [InlineData(32)]
    [InlineData(60)]
    public void Le_solde_final_des_palettes_reste_dans_la_page(int lignes)
    {
        var l = Enumerable.Range(1, lignes).Select(i => new LigneRecapPalettesDoc(new(2026, 11, 1), $"106{i:00000}", "A → B", null, 1, 0, 1, 0)).ToList();
        var t = new TraceurEnregistreur();
        new GabaritRecapPalettes(new RecapPalettesDoc(AdresseDoc.Vide, "ATLAN33MER", new(2026, 11, 1), new(2026, 11, 30), 0, l, Societe)).Dessiner(t);

        var tout = t.Pages.SelectMany(p => p).ToList();
        Assert.Contains(tout, x => x.Texte?.StartsWith("SOLDE AU", StringComparison.Ordinal) == true);
        Assert.All(t.Pages.SelectMany(p => p).Where(x => x.Texte?.StartsWith("SOLDE AU", StringComparison.Ordinal) == true || x.Texte == "Totaux de la période"),
            x => Assert.True(x.Y + x.H <= 278, $"« {x.Texte} » déborde sur le pied de page ({x.Y} mm)"));
        foreach (var d in l) Assert.Contains(tout, x => x.Texte == d.Dossier);
    }
}
