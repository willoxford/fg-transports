using FgTransports.Documents;
using FgTransports.Domaine.Dossiers;
using FgTransports.Scans;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using SkiaSharp;

namespace FgTransports.Domaine.Tests;

/// <summary>
/// Retour de debug n°33 : lecture des palettes Europe sur les CMR scannées. On imprime une vraie CMR de FG (avec ou sans
/// palettes imprimées), on écrit dans les cases au stylo (traits tracés à la main, pas une police), puis on la « scanne ».
/// </summary>
public class PalettesCmrTests
{
    private const double Pt = 72 / 25.4;

    private static byte[] Cmr(PalettesEuropeDoc? palettes = null)
    {
        Polices.Installer();
        var cmr = new CmrDoc("10676340", "BEADE TRANSPORT", DocumentsTests.Adr("BEADE TRANSPORT", "47450", "Colayrac-Saint-Cirq"),
            DocumentsTests.Adr("PB DEVELOPPEMENT", "62730", "Marck"), new DateTime(2026, 12, 1), new DateTime(2026, 12, 3), "261103849", "NR105107",
            [new LigneColisDoc(1, "PAL.", "Vins en cartons")], 1, 520, null, 1.2m, "03/12 - HAY", true, palettes, null, DocumentsTests.Societe);
        return PdfTraceur.Produire(new GabaritCmr(cmr));
    }

    /// <summary>Tracé de chaque chiffre au stylo, dans une boîte de 0,6 × 1 (origine en haut à gauche).</summary>
    private static void Chiffre(XGraphics g, XPen stylo, char c, double x, double y, double h)
    {
        XPoint P(double a, double b) => new((x + a * h) * Pt, (y + b * h) * Pt);
        void L(params (double, double)[] pts) { for (var i = 1; i < pts.Length; i++) g.DrawLine(stylo, P(pts[i - 1].Item1, pts[i - 1].Item2), P(pts[i].Item1, pts[i].Item2)); }
        void B((double, double) a, (double, double) b, (double, double) c2, (double, double) d) => g.DrawBezier(stylo, P(a.Item1, a.Item2), P(b.Item1, b.Item2), P(c2.Item1, c2.Item2), P(d.Item1, d.Item2));
        void O(double a, double b, double l, double ht) => g.DrawEllipse(stylo, (x + a * h) * Pt, (y + b * h) * Pt, l * h * Pt, ht * h * Pt);
        switch (c)
        {
            case '0': O(0.05, 0, 0.5, 1); break;
            case '1': L((0.15, 0.2), (0.35, 0), (0.35, 1)); break;
            case '2': B((0.05, 0.25), (0.1, -0.1), (0.65, -0.05), (0.5, 0.35)); L((0.5, 0.35), (0.05, 1), (0.6, 1)); break;
            case '3': B((0.05, 0.1), (0.6, -0.1), (0.6, 0.45), (0.2, 0.48)); B((0.2, 0.48), (0.7, 0.5), (0.65, 1.1), (0.05, 0.92)); break;
            case '4': L((0.45, 0), (0.0, 0.7), (0.6, 0.7)); L((0.45, 0.3), (0.45, 1)); break;
            case '5': L((0.55, 0), (0.12, 0), (0.08, 0.45)); B((0.08, 0.45), (0.6, 0.3), (0.7, 1.05), (0.05, 0.95)); break;
            case '6': B((0.5, 0), (0.0, 0.2), (-0.05, 1.0), (0.3, 1.0)); O(0.05, 0.5, 0.5, 0.5); break;
            case '7': L((0, 0), (0.6, 0), (0.2, 1)); break;
            case '8': O(0.1, 0, 0.4, 0.48); O(0.05, 0.48, 0.5, 0.52); break;
            case '9': O(0.05, 0, 0.5, 0.5); L((0.55, 0.25), (0.5, 1)); break;
        }
    }

    /// <summary>Écrit au stylo bleu dans la case <paramref name="caseIndex"/> (0–3), à <paramref name="xMm"/> du bord gauche.</summary>
    private static byte[] Ecrire(byte[] pdf, params (int Case, string Texte, double X)[] ecritures)
        => Dessiner(pdf, (g, stylo) =>
        {
            foreach (var (k, texte, xMm) in ecritures)
            {
                var x = 10 + k * 47.5 + xMm;
                foreach (var c in texte) { Chiffre(g, stylo, c, x, 151.2, 5.6); x += 4.6; }
            }
        });

    private static byte[] Dessiner(byte[] pdf, Action<XGraphics, XPen> dessin)
    {
        using var doc = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Modify);
        using (var g = XGraphics.FromPdfPage(doc.Pages[0], XGraphicsPdfPageOptions.Append))
            dessin(g, new XPen(XColor.FromArgb(30, 50, 160), 0.45 * Pt) { LineCap = XLineCap.Round, LineJoin = XLineJoin.Round });
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    /// <summary>Le « scanner » : page en image JPEG 150 dpi, éventuellement décalée ou retournée tête en bas.</summary>
    private static byte[] Scanne(byte[] pdf, double decalageMm = 0, bool retournee = false)
    {
        using var bmp = PDFtoImage.Conversion.ToImage(pdf, page: (Index)0, options: new(Dpi: 150));
        using var surface = SKSurface.Create(new SKImageInfo(bmp.Width, bmp.Height));
        var c = surface.Canvas;
        c.Clear(SKColors.White);
        if (retournee) c.RotateDegrees(180, bmp.Width / 2f, bmp.Height / 2f);
        var d = (float)(decalageMm * 150 / 25.4);
        c.DrawBitmap(bmp, d, d);
        using var image = surface.Snapshot();
        using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, 70);
        var scan = new PdfDocument();
        var p = scan.AddPage(); p.Width = XUnit.FromMillimeter(210); p.Height = XUnit.FromMillimeter(297);
        using (var g = XGraphics.FromPdfPage(p))
        using (var img = XImage.FromStream(new MemoryStream(jpeg.ToArray(), 0, (int)jpeg.Size, false, true)))
            g.DrawImage(img, 0, 0, p.Width.Point, p.Height.Point);
        using var ms = new MemoryStream();
        scan.Save(ms);
        return ms.ToArray();
    }

    private static LecturePalettes Lire(byte[] scan, int?[] imprimees)
    {
        var page = LectureScans.Lire(scan, 0);
        Assert.NotNull(page.Palettes);
        Assert.NotNull(page.ImagePalettes);
        return PalettesCmr.Decider(page.Palettes!, imprimees);
    }

    private static string Detail(LecturePalettes l) => string.Join(" | ", l.Cases.Select(c => $"{c.Valeur}/{c.Sure}/{c.Doute}"));

    [Fact]
    public void CMR_sans_palettes_ni_ecriture_vaut_zero_partout()
    {
        var l = Lire(Scanne(Cmr()), [null, null, null, null]);
        Assert.True(l.Sure, Detail(l));
        Assert.All(l.Cases, c => Assert.Equal(0, c.Valeur));
        Assert.False(l.APalettes);
    }

    [Fact]
    public void Nombres_imprimes_par_FG_seulement_sont_surs()
    {
        var l = Lire(Scanne(Cmr(new PalettesEuropeDoc(26, null, 26, null))), [26, null, 26, null]);
        Assert.True(l.Sure, Detail(l));
        Assert.Equal([26, 0, 26, 0], l.Cases.Select(c => c.Valeur));
        Assert.True(l.APalettes);
    }

    [Fact]
    public void Nombre_imprime_absent_du_scan_est_un_doute()
    {
        // Le dossier dit 26 mais la CMR scannée n'en porte pas (autre impression) : on ne devine pas.
        var l = Lire(Scanne(Cmr()), [26, null, null, null]);
        Assert.False(l.Chargees.Sure);
        Assert.Contains("imprimé", l.Chargees.Doute);
    }

    [Theory]
    [InlineData("4")]
    [InlineData("7")]
    [InlineData("12")]
    [InlineData("26")]
    public void Nombre_ecrit_par_le_chauffeur_dans_une_case_vide(string ecrit)
    {
        var page = LectureScans.Lire(Scanne(Ecrire(Cmr(), (2, ecrit, 30))), 0);
        var l = PalettesCmr.Decider(page.Palettes!, [null, null, null, null]);
        Assert.Equal(int.Parse(ecrit), l.Livrees.Valeur);
        Assert.True(l.Livrees.Sure, Detail(l) + " ; " + string.Join(", ", page.Palettes![2].Caracteres));
        Assert.True(l.Chargees.Sure && l.Rendues.Sure && l.Recues.Sure, Detail(l));
    }

    [Fact]
    public void Les_quatre_cases_remplies_par_le_chauffeur()
    {
        var l = Lire(Scanne(Ecrire(Cmr(), (0, "26", 30), (1, "4", 33), (2, "26", 30), (3, "7", 34))), [null, null, null, null]);
        Assert.Equal([26, 4, 26, 7], l.Cases.Select(c => c.Valeur));
        Assert.True(l.Sure, Detail(l));
    }

    [Fact]
    public void Nombre_ecrit_different_du_nombre_imprime_est_un_doute()
    {
        var l = Lire(Scanne(Ecrire(Cmr(new PalettesEuropeDoc(26, null, null, null)), (0, "4", 20))), [26, null, null, null]);
        Assert.False(l.Chargees.Sure, Detail(l));
        Assert.Equal(4, l.Chargees.Valeur);
        Assert.Contains("imprimé 26", l.Chargees.Doute);
    }

    [Fact]
    public void Nombre_ecrit_identique_au_nombre_imprime_est_sur()
    {
        var l = Lire(Scanne(Ecrire(Cmr(new PalettesEuropeDoc(26, null, null, null)), (0, "26", 18))), [26, null, null, null]);
        Assert.True(l.Chargees.Sure, Detail(l));
        Assert.Equal(26, l.Chargees.Valeur);
    }

    [Fact]
    public void Rature_dans_une_case_est_un_doute()
    {
        var scan = Scanne(Dessiner(Ecrire(Cmr(), (2, "12", 30)), (g, stylo) =>
        {
            // Chiffre barré puis gribouillé.
            double x = 10 + 2 * 47.5 + 29, y = 151;
            for (var i = 0; i < 5; i++) g.DrawLine(stylo, x * Pt, (y + 1 + i) * Pt, (x + 10) * Pt, (y + i) * Pt);
        }));
        var l = Lire(scan, [null, null, null, null]);
        Assert.False(l.Livrees.Sure, Detail(l));
        Assert.NotNull(l.Livrees.Doute);
    }

    [Fact]
    public void Ecriture_sur_le_libelle_est_un_doute()
    {
        var l = Lire(Scanne(Ecrire(Cmr(), (1, "4", 8))), [null, null, null, null]);
        Assert.False(l.Rendues.Sure, Detail(l));
        Assert.Contains("libellé", l.Rendues.Doute);
    }

    [Fact]
    public void Deux_nombres_dans_une_case_est_un_doute()
    {
        var l = Lire(Scanne(Ecrire(Cmr(), (0, "4", 18), (0, "7", 34))), [null, null, null, null]);
        Assert.False(l.Chargees.Sure, Detail(l));
        Assert.Contains("plusieurs", l.Chargees.Doute);
    }

    [Fact]
    public void Scan_decale_ou_tete_en_bas_reste_lu()
    {
        var cmr = Ecrire(Cmr(new PalettesEuropeDoc(26, null, 26, null)), (1, "4", 33));
        foreach (var scan in new[] { Scanne(cmr, decalageMm: 3), Scanne(cmr, retournee: true) })
        {
            var l = Lire(scan, [26, null, 26, null]);
            Assert.Equal([26, 4, 26, 0], l.Cases.Select(c => c.Valeur));
            Assert.True(l.Sure, Detail(l));
        }
    }

    // ------------------------------------------------------------------ décision, sans image

    private static CaracterePalette C(double x, int classe, float p = 0.99f, double haut = 152.5, double hauteur = 5)
        => new(x, x + 3, haut, hauteur, classe, p);

    [Fact]
    public void Decision_case_vide()
    {
        Assert.Equal(new ValeurPalette(0, true, null), PalettesCmr.DeciderCase(new([], null), null));
        Assert.False(PalettesCmr.DeciderCase(new([], null), 5).Sure);
    }

    [Fact]
    public void Decision_regles_de_doute()
    {
        Assert.Equal(new ValeurPalette(12, true, null), PalettesCmr.DeciderCase(new([C(30, 1), C(33.5, 2)], null), null));
        Assert.Equal("chiffre mal formé", PalettesCmr.DeciderCase(new([C(30, 1, 0.95f)], null), null).Doute);
        Assert.Equal("rature ou signe illisible", PalettesCmr.DeciderCase(new([C(30, LecteurChiffres.PasUnChiffre)], null), null).Doute);
        Assert.Equal("nombre trop long", PalettesCmr.DeciderCase(new([C(26, 1), C(29.5, 2), C(33, 3)], null), null).Doute);
        Assert.Equal("nombre peu plausible", PalettesCmr.DeciderCase(new([C(30, 8), C(33.5, 8)], null), null).Doute);
        Assert.Equal("plusieurs nombres écrits", PalettesCmr.DeciderCase(new([C(15, 1), C(30, 2)], null), null).Doute);
        Assert.Equal("écriture sur le libellé de la case", PalettesCmr.DeciderCase(new([], "écriture sur le libellé de la case"), null).Doute);
    }

    [Fact]
    public void Decision_nombre_imprime_reconnu_et_retire()
    {
        // « 26 » imprimé calé à droite (bord droit vers 46 mm), en 11 pt gras (2,7 mm de haut).
        CaracterePalette I(double x, int classe) => new(x, x + 2.2, 151.9, 2.7, classe, 0.95f);
        Assert.Equal(new ValeurPalette(26, true, null), PalettesCmr.DeciderCase(new([I(41.4, 2), I(43.7, 6)], null), 26));
        Assert.Equal("écrit 4, imprimé 26", PalettesCmr.DeciderCase(new([C(20, 4), I(41.4, 2), I(43.7, 6)], null), 26).Doute);
        Assert.Equal(new ValeurPalette(26, true, null), PalettesCmr.DeciderCase(new([C(20, 2), C(23.5, 6), I(41.4, 2), I(43.7, 6)], null), 26));
    }
}
