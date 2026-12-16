using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using SkiaSharp;
using ZXing;
using ZXing.Common;
using FgTransports.Domaine.Dossiers;

namespace FgTransports.Scans;

/// <summary>
/// Ce qu'on lit sur une page : codes-barres (n'importe où), texte du haut de la page (si le PDF en contient) et, pour une
/// CMR imprimée par FG Transports, le contrôle des signatures des cases 22 et 24 et la lecture des 4 cases Palettes Europe
/// avec l'image du bandeau pour la vérification à la main (null : page d'un autre modèle).
/// </summary>
public sealed record PageLue(int Index, IReadOnlyList<string> CodesBarres, string TexteHaut, ControleSignatures? Signatures = null,
    CasePaletteLue[]? Palettes = null, byte[]? ImagePalettes = null);

/// <summary>
/// Lecture d'un PDF de CMR scannées, entièrement sur le PC (aucun envoi sur internet) : nombre de pages, codes-barres et
/// texte de chaque page, extraction d'une page en PDF à part, image du haut de page pour la lecture de caractères.
/// </summary>
#pragma warning disable CA1416 // PDFium et SkiaSharp sont fournis pour Windows (et Linux pour les tests)
public static class LectureScans
{
    /// <summary>Part du haut de la page où l'on cherche le numéro écrit (le code-barres, lui, est cherché partout).</summary>
    public const double PartHaute = 0.35;

    private static readonly BarcodeReaderGeneric Lecteur = new()
    {
        AutoRotate = true,
        Options = new DecodingOptions
        {
            TryHarder = true,
            TryInverted = true,
            PossibleFormats = [BarcodeFormat.CODE_128, BarcodeFormat.CODE_39, BarcodeFormat.ITF, BarcodeFormat.EAN_13, BarcodeFormat.QR_CODE, BarcodeFormat.DATA_MATRIX],
        },
    };

    public static int NombrePages(byte[] pdf) => PDFtoImage.Conversion.GetPageCount(pdf);

    public static PageLue Lire(byte[] pdf, int index, double seuilSignature = SignaturesCmr.SeuilDefaut)
    {
        var codes = new List<string>();
        ControleSignatures? signatures = null;
        CasePaletteLue[]? palettes = null;
        byte[]? imagePalettes = null;
        using (var image = Image(pdf, index, 200))
        {
            var octets = image.Bytes;
            var source = new RGBLuminanceSource(octets, image.Width, image.Height, RGBLuminanceSource.BitmapFormat.BGRA32);
            Result[]? lus;
            lock (Lecteur) lus = Lecteur.DecodeMultiple(source);
            if (lus is not null)
            {
                codes.AddRange(lus.Select(x => x.Text));
                // Retour de debug n°32 : le code-barres de la CMR sert de repère pour trouver les cases 22 et 24.
                var gris = Gris(octets, image.Width, image.Height, image.RowBytes);
                foreach (var r in lus.Where(x => x.ResultPoints is { Length: > 0 }))
                {
                    var centre = (r.ResultPoints.Average(p => (double)p.X), r.ResultPoints.Average(p => (double)p.Y));
                    if (RepereCmr.Trouver(gris, image.Width, image.Height, centre) is not { } repere) continue;
                    signatures = SignaturesCmr.Controler(repere, seuilSignature);
                    // Retour de debug n°33 : les palettes Europe écrites ou imprimées dans les 4 cases.
                    palettes = PalettesCmr.LireCases(repere);
                    imagePalettes = Png(repere.Extraire(PalettesCmr.GaucheCases - 2, PalettesCmr.HautBandeau - 2, 194, PalettesCmr.BasCases - PalettesCmr.HautBandeau + 6));
                    break;
                }
            }
        }
        return new PageLue(index, codes.Distinct().ToList(), TexteHaut(pdf, index), signatures, palettes, imagePalettes);
    }

    /// <summary>Image en niveaux de gris (lignes × colonnes) en PNG.</summary>
    private static byte[] Png(byte[,] g)
    {
        int h = g.GetLength(0), w = g.GetLength(1);
        using var bmp = new SKBitmap(new SKImageInfo(Math.Max(1, w), Math.Max(1, h), SKColorType.Gray8));
        var ligne = new byte[w];
        var debut = bmp.GetPixels();
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++) ligne[x] = g[y, x];
            System.Runtime.InteropServices.Marshal.Copy(ligne, 0, debut + y * bmp.RowBytes, w);
        }
        using var data = bmp.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>Image BGRA en niveaux de gris, un octet par pixel.</summary>
    private static byte[] Gris(byte[] bgra, int largeur, int hauteur, int octetsParLigne)
    {
        var g = new byte[largeur * hauteur];
        for (var y = 0; y < hauteur; y++)
        {
            var o = y * octetsParLigne;
            for (var x = 0; x < largeur; x++, o += 4)
                g[y * largeur + x] = (byte)((bgra[o] * 29 + bgra[o + 1] * 150 + bgra[o + 2] * 77) >> 8);
        }
        return g;
    }

    /// <summary>Texte du haut de la page, quand le scanner a ajouté une couche de texte (PDF « cherchable »).</summary>
    public static string TexteHaut(byte[] pdf, int index)
    {
        try
        {
            using var doc = UglyToad.PdfPig.PdfDocument.Open(pdf);
            var page = doc.GetPage(index + 1);
            var limite = page.Height * (1 - PartHaute);
            return string.Join(' ', page.GetWords().Where(w => w.BoundingBox.Bottom >= limite).Select(w => w.Text));
        }
        catch { return ""; }
    }

    /// <summary>Image PNG du haut de la page, pour la lecture de caractères (OCR) faite par Windows.</summary>
    public static byte[] ImageHautPng(byte[] pdf, int index, int dpi = 300)
    {
        using var image = Image(pdf, index, dpi);
        using var haut = new SKBitmap(image.Width, (int)(image.Height * PartHaute));
        image.ExtractSubset(haut, new SKRectI(0, 0, image.Width, haut.Height));
        using var copie = SKImage.FromBitmap(haut);
        using var data = copie.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>Une page du PDF, seule, en PDF (pour la joindre au dossier). Si le PDF ne se laisse pas découper, la page est recopiée en image.</summary>
    public static byte[] ExtrairePage(byte[] pdf, int index)
    {
        try
        {
            using var source = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Import);
            var doc = new PdfDocument();
            doc.AddPage(source.Pages[index]);
            using var ms = new MemoryStream();
            doc.Save(ms);
            return ms.ToArray();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return EnImage(pdf, index);
        }
    }

    private static byte[] EnImage(byte[] pdf, int index)
    {
        using var image = Image(pdf, index, 200);
        using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, 85);
        var doc = new PdfDocument();
        var page = doc.AddPage();
        page.Width = XUnit.FromPoint(image.Width * 72.0 / 200);
        page.Height = XUnit.FromPoint(image.Height * 72.0 / 200);
        using (var g = XGraphics.FromPdfPage(page))
        using (var x = XImage.FromStream(Flux(jpeg.ToArray())))
            g.DrawImage(x, 0, 0, page.Width.Point, page.Height.Point);
        using var ms = new MemoryStream();
        doc.Save(ms);
        return ms.ToArray();
    }

    private static SKBitmap Image(byte[] pdf, int index, int dpi)
        => PDFtoImage.Conversion.ToImage(pdf, page: (Index)index, options: new(Dpi: dpi, WithAnnotations: true));

    /// <summary>PDFsharp lit les images dans un flux dont le tampon est accessible.</summary>
    private static MemoryStream Flux(byte[] octets) => new(octets, 0, octets.Length, writable: false, publiclyVisible: true);
}
