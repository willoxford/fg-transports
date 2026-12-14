using FgTransports.Documents;
using FgTransports.Domaine.Dossiers;
using FgTransports.Scans;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using SkiaSharp;

namespace FgTransports.Domaine.Tests;

/// <summary>Un « scan » fabriqué : pages imprimées puis transformées en images (sans texte), comme sort un scanner.</summary>
public class LectureScansTests
{
    private const double Pt = 72 / 25.4;

    private static byte[] Imprime(params (string? Code, string? Texte)[] pages)
    {
        Polices.Installer();   // sinon PDFsharp prend sa police par défaut et refuse ensuite celles des documents
        var doc = new PdfDocument();
        foreach (var (code, texte) in pages)
        {
            var p = doc.AddPage();
            p.Width = XUnit.FromMillimeter(210); p.Height = XUnit.FromMillimeter(297);
            using var g = XGraphics.FromPdfPage(p);
            if (code is not null)
            {
                var l = Code128.Largeurs(code); var m = 45.0 / l.Sum(); var x = 155.0; var noir = true;
                foreach (var w in l) { if (noir) g.DrawRectangle(XBrushes.Black, x * Pt, 7 * Pt, w * m * Pt, 7 * Pt); x += w * m; noir = !noir; }
            }
            if (texte is not null) g.DrawString(texte, new XFont("Arial", 14), XBrushes.Black, 20 * Pt, 20 * Pt);
            g.DrawString("LETTRE DE VOITURE 10699999", new XFont("Arial", 10), XBrushes.Black, 20 * Pt, 250 * Pt); // bas de page : ignoré
        }
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    private static byte[] Scanne(byte[] pdf)
    {
        var scan = new PdfDocument();
        for (var i = 0; i < PDFtoImage.Conversion.GetPageCount(pdf); i++)
        {
            using var bmp = PDFtoImage.Conversion.ToImage(pdf, page: (Index)i, options: new(Dpi: 150));
            using var jpeg = bmp.Encode(SKEncodedImageFormat.Jpeg, 70);
            var p = scan.AddPage(); p.Width = XUnit.FromMillimeter(210); p.Height = XUnit.FromMillimeter(297);
            using var g = XGraphics.FromPdfPage(p);
            using var img = XImage.FromStream(Flux(jpeg.ToArray()));
            g.DrawImage(img, 0, 0, p.Width.Point, p.Height.Point);
        }
        using var ms = new MemoryStream();
        scan.Save(ms);
        return ms.ToArray();
    }

    [Fact]
    public void Le_code_barres_d_une_CMR_scannee_est_lu()
    {
        var scan = Scanne(Imprime(("10612345", null), (null, null)));
        Assert.Equal(2, LectureScans.NombrePages(scan));
        Assert.Equal(["10612345"], LectureScans.Lire(scan, 0).CodesBarres);
        Assert.Empty(LectureScans.Lire(scan, 1).CodesBarres);
    }

    [Fact]
    public void Le_texte_du_haut_de_page_est_lu_et_le_bas_ignore()
    {
        var pdf = Imprime((null, "Dossier 10654321"));
        var t = LectureScans.TexteHaut(pdf, 0);
        Assert.Contains("10654321", t);
        Assert.DoesNotContain("10699999", t);
        var r = RapprochementCmr.Rapprocher(new LecturePage([], t), c => c.Where(x => x is "10654321" or "10699999").ToHashSet());
        Assert.Equal("10654321", r.Numero);
    }

    [Fact]
    public void Une_page_extraite_est_un_PDF_d_une_page()
    {
        var scan = Scanne(Imprime(("10612345", null), ("10654321", null)));
        var page = LectureScans.ExtrairePage(scan, 1);
        using var doc = PdfReader.Open(new MemoryStream(page), PdfDocumentOpenMode.Import);
        Assert.Equal(1, doc.PageCount);
        Assert.Equal(["10654321"], LectureScans.Lire(page, 0).CodesBarres);
        Assert.NotEmpty(LectureScans.ImageHautPng(scan, 0));
    }

    /// <summary>PDFsharp lit les images dans un flux dont le tampon est accessible.</summary>
    private static MemoryStream Flux(byte[] octets) => new(octets, 0, octets.Length, writable: false, publiclyVisible: true);
}
