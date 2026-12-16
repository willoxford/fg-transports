using FgTransports.Documents;
using FgTransports.Domaine.Dossiers;
using FgTransports.Scans;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using SkiaSharp;

namespace FgTransports.Domaine.Tests;

/// <summary>
/// Retour de debug n°32 : au rangement des CMR scannées, les cases 22 (expéditeur) et 24 (destinataire) doivent être
/// signées. On imprime une vraie CMR de FG, on « signe » à la main (traits), puis on la scanne (image JPEG, sans texte).
/// </summary>
public class SignaturesCmrTests
{
    private const double Pt = 72 / 25.4;

    private static byte[] Cmr()
    {
        Polices.Installer();
        var cmr = new CmrDoc("10676340", "BEADE TRANSPORT", DocumentsTests.Adr("BEADE TRANSPORT", "47450", "Colayrac-Saint-Cirq"),
            DocumentsTests.Adr("PB DEVELOPPEMENT", "62730", "Marck"), new DateTime(2026, 12, 1), new DateTime(2026, 12, 3), "261103849", "NR105107",
            [new LigneColisDoc(1, "PAL.", "Vins en cartons")], 1, 520, null, 1.2m, "03/12 - HAY", false, null, null, DocumentsTests.Societe);
        return PdfTraceur.Produire(new GabaritCmr(cmr));
    }

    /// <summary>Une signature griffonnée au stylo bleu dans une case (coordonnées en mm).</summary>
    private static byte[] Signer(byte[] pdf, params (double X, double Y)[] cases)
    {
        using var doc = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Modify);
        using (var g = XGraphics.FromPdfPage(doc.Pages[0], XGraphicsPdfPageOptions.Append))
        {
            var stylo = new XPen(XColor.FromArgb(30, 50, 160), 0.35 * Pt);
            foreach (var (x, y) in cases)
                for (var i = 0; i < 6; i++)
                    g.DrawBezier(stylo, (x + i * 6) * Pt, (y + 8) * Pt, (x + i * 6 + 2) * Pt, y * Pt, (x + i * 6 + 4) * Pt, (y + 14) * Pt, (x + i * 6 + 7) * Pt, (y + 6) * Pt);
        }
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    /// <summary>Le « scanner » : page en image JPEG 150 dpi, éventuellement décalée ou retournée tête en bas.</summary>
    private static byte[] Scanne(byte[] pdf, double decalageMm = 0, bool retournee = false, double echelle = 1)
    {
        using var bmp = PDFtoImage.Conversion.ToImage(pdf, page: (Index)0, options: new(Dpi: 150));
        using var surface = SKSurface.Create(new SKImageInfo(bmp.Width, bmp.Height));
        var c = surface.Canvas;
        c.Clear(SKColors.White);
        if (retournee) c.RotateDegrees(180, bmp.Width / 2f, bmp.Height / 2f);
        var d = (float)(decalageMm * 150 / 25.4);
        if (echelle != 1)
        {
            c.Translate((float)(bmp.Width * (1 - echelle) / 2), 0);
            c.Scale((float)echelle);
        }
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

    private static readonly (double, double) Case22 = (18, 235);
    private static readonly (double, double) Case24 = (145, 246);

    [Fact]
    public void CMR_signee_dans_les_deux_cases()
    {
        var lue = LectureScans.Lire(Scanne(Signer(Cmr(), Case22, Case24)), 0);
        Assert.Contains("10676340", lue.CodesBarres);
        Assert.NotNull(lue.Signatures);
        Assert.True(lue.Signatures!.Complet, $"encre 22 : {lue.Signatures.Encre22} ‰, 24 : {lue.Signatures.Encre24} ‰");
        Assert.Equal("", lue.Signatures.Anomalie);
    }

    [Fact]
    public void CMR_vierge_les_deux_signatures_manquent()
    {
        var s = LectureScans.Lire(Scanne(Cmr()), 0).Signatures;
        Assert.NotNull(s);
        Assert.False(s!.Case22, $"encre 22 : {s.Encre22} ‰");
        Assert.False(s.Case24, $"encre 24 : {s.Encre24} ‰");
        Assert.Contains("22", s.Anomalie);
        Assert.Contains("24", s.Anomalie);
    }

    [Fact]
    public void Une_seule_signature_est_une_anomalie()
    {
        var s = LectureScans.Lire(Scanne(Signer(Cmr(), Case22)), 0).Signatures!;
        Assert.True(s.Case22);
        Assert.False(s.Case24);
        Assert.Equal("signature absente en case 24 (destinataire)", s.Anomalie);
        s = LectureScans.Lire(Scanne(Signer(Cmr(), Case24)), 0).Signatures!;
        Assert.False(s.Case22);
        Assert.True(s.Case24);
    }

    [Fact]
    public void Scan_decale_ou_tete_en_bas_reste_controle()
    {
        var signee = Signer(Cmr(), Case22, Case24);
        Assert.True(LectureScans.Lire(Scanne(signee, decalageMm: 4), 0).Signatures?.Complet);
        Assert.True(LectureScans.Lire(Scanne(signee, retournee: true), 0).Signatures?.Complet);
        var s = LectureScans.Lire(Scanne(Signer(Cmr(), Case22), retournee: true), 0).Signatures!;
        Assert.True(s.Case22, $"encre 22 : {s.Encre22} ‰, 24 : {s.Encre24} ‰");
        Assert.False(s.Case24, $"encre 22 : {s.Encre22} ‰, 24 : {s.Encre24} ‰");
    }

    [Fact]
    public void Seuil_reglable_lu_dans_les_parametres()
    {
        Assert.Equal(SignaturesCmr.SeuilDefaut, SignaturesCmr.LireSeuil(null));
        Assert.Equal(SignaturesCmr.SeuilDefaut, SignaturesCmr.LireSeuil("abc"));
        Assert.Equal(4.5, SignaturesCmr.LireSeuil("4,5"));
        // Seuil énorme : plus rien n'est jugé signé.
        Assert.False(LectureScans.Lire(Scanne(Signer(Cmr(), Case22, Case24)), 0, 900).Signatures!.Case22);
    }

    [Fact]
    public void Page_sans_code_barres_de_FG_non_controlee()
    {
        var gris = Enumerable.Repeat((byte)255, 100 * 140).ToArray();
        Assert.Null(SignaturesCmr.Controler(gris, 100, 140, (50, 70), 3));   // code-barres au milieu : pas une CMR de FG
    }

    /// <summary>Audit n°7 : une page réduite par l'imprimante (« ajuster à la page ») ne passe pas pour signée.</summary>
    [Theory]
    [InlineData(0.97)]
    [InlineData(0.95)]
    public void Page_reduite_vierge_reste_sans_signature_et_signee_reste_signee(double echelle)
    {
        var vierge = LectureScans.Lire(Scanne(Cmr(), echelle: echelle), 0).Signatures!;
        Assert.False(vierge.Case22, $"case 22 : {vierge.Encre22} ‰");
        Assert.False(vierge.Case24, $"case 24 : {vierge.Encre24} ‰");
        Assert.True(LectureScans.Lire(Scanne(Signer(Cmr(), Case22, Case24), echelle: echelle), 0).Signatures?.Complet);
    }
}
