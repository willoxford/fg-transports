using PdfSharp.Drawing;
using PdfSharp.Drawing.Layout;
using PdfSharp.Pdf;

namespace FgTransports.Documents;

/// <summary>Produit un PDF à partir d'un gabarit.</summary>
public sealed class PdfTraceur : ITraceur, IDisposable
{
    private const double Pt = 72.0 / 25.4;
    private readonly PdfDocument _doc = new();
    private XGraphics? _g;

    public PdfTraceur(string titre)
    {
        ResolveurPolices.Installer();
        _doc.Info.Title = titre;
        _doc.Info.Creator = "FG Transports";
    }

    public static byte[] Produire(IGabarit gabarit) => Produire(gabarit, null);

    /// <summary>Produit le PDF ; <paramref name="finaliser"/> peut compléter le document avant l'enregistrement (Factur-X).</summary>
    public static byte[] Produire(IGabarit gabarit, Action<PdfDocument>? finaliser)
    {
        using var t = new PdfTraceur(gabarit.Titre);
        gabarit.Dessiner(t);
        return t.Terminer(finaliser);
    }

    public void NouvellePage(double largeurMm, double hauteurMm)
    {
        _g?.Dispose();
        var page = _doc.AddPage();
        page.Width = XUnit.FromMillimeter(largeurMm);
        page.Height = XUnit.FromMillimeter(hauteurMm);
        _g = XGraphics.FromPdfPage(page);
    }

    private XGraphics G => _g ?? throw new InvalidOperationException("Aucune page.");

    private static XFont Police(Police p)
        => new(p.Famille == "Mono" ? "Liberation Mono" : "Liberation Sans", p.Taille,
            (p.Gras ? XFontStyleEx.Bold : XFontStyleEx.Regular) | (p.Italique ? XFontStyleEx.Italic : XFontStyleEx.Regular));

    private static XColor Couleur(string? hex) => hex is null ? XColors.Black : XColor.FromArgb(
        255, Convert.ToInt32(hex.Substring(1, 2), 16), Convert.ToInt32(hex.Substring(3, 2), 16), Convert.ToInt32(hex.Substring(5, 2), 16));

    public void Texte(double x, double y, double l, double h, string? texte, Police police, Alignement alignement = Alignement.Gauche, string? couleur = null)
    {
        if (string.IsNullOrEmpty(texte)) return;
        var rect = new XRect(x * Pt, y * Pt, l * Pt, h * Pt);
        var f = new XTextFormatter(G)
        {
            Alignment = alignement switch { Alignement.Centre => XParagraphAlignment.Center, Alignement.Droite => XParagraphAlignment.Right, _ => XParagraphAlignment.Left },
        };
        G.Save();
        G.IntersectClip(rect);
        f.DrawString(texte, Ajuster(texte, police, l * Pt, h * Pt), new XSolidBrush(Couleur(couleur)), rect, XStringFormats.TopLeft);
        G.Restore();
    }

    /// <summary>
    /// Audit n°7 : un texte qui ne tient pas dans sa case (ville longue, instructions détaillées) est écrit plus petit,
    /// jusqu'à 60 % de sa taille, au lieu d'être coupé sans rien dire.
    /// </summary>
    private XFont Ajuster(string texte, Police police, double largeur, double hauteur)
    {
        var police0 = Police(police);
        for (var taille = police.Taille; taille >= police.Taille * 0.6; taille -= 0.5)
        {
            var f = taille == police.Taille ? police0 : Police(police with { Taille = taille });
            if (Hauteur(texte, f, largeur) <= hauteur + 0.5) return f;
        }
        return Police(police with { Taille = Math.Max(1, police.Taille * 0.6) });
    }

    /// <summary>Hauteur du texte coupé en lignes comme le fait XTextFormatter (aux espaces) ; infinie si un mot dépasse la largeur.</summary>
    private double Hauteur(string texte, XFont f, double largeur)
    {
        var lignes = 0;
        foreach (var paragraphe in texte.Replace("\r", "").Split('\n'))
        {
            lignes++;
            var courante = 0.0;
            var espace = G.MeasureString(" ", f).Width;
            foreach (var mot in paragraphe.Split(' '))
            {
                var w = G.MeasureString(mot, f).Width;
                if (w > largeur) return double.MaxValue;
                if (courante > 0 && courante + espace + w > largeur) { lignes++; courante = w; }
                else courante += (courante > 0 ? espace : 0) + w;
            }
        }
        return lignes * f.GetHeight();
    }

    public void Cadre(double x, double y, double l, double h, double epaisseur = 0.25, string? remplissage = null, string? trait = "#000000")
    {
        var r = new XRect(x * Pt, y * Pt, l * Pt, h * Pt);
        if (remplissage is not null) G.DrawRectangle(new XSolidBrush(Couleur(remplissage)), r);
        if (trait is not null) G.DrawRectangle(new XPen(Couleur(trait), epaisseur * Pt), r);
    }

    public void Ligne(double x1, double y1, double x2, double y2, double epaisseur = 0.25)
        => G.DrawLine(new XPen(XColors.Black, epaisseur * Pt), x1 * Pt, y1 * Pt, x2 * Pt, y2 * Pt);

    public void Image(double x, double y, double l, double h, byte[] image)
    {
        using var m = new MemoryStream(image);
        using var img = XImage.FromStream(m);
        // On garde les proportions dans le cadre donné.
        var ratio = Math.Min(l / (img.PointWidth / Pt), h / (img.PointHeight / Pt));
        var lw = img.PointWidth / Pt * ratio;
        var hh = img.PointHeight / Pt * ratio;
        G.DrawImage(img, x * Pt, y * Pt, lw * Pt, hh * Pt);
    }

    public void CodeBarres(double x, double y, double l, double h, string valeur)
    {
        var largeurs = Code128.Largeurs(valeur);
        var module = l / largeurs.Sum();
        var cx = x;
        var noir = true;
        foreach (var w in largeurs)
        {
            if (noir) G.DrawRectangle(XBrushes.Black, cx * Pt, y * Pt, w * module * Pt, h * Pt);
            cx += w * module;
            noir = !noir;
        }
    }

    public byte[] Terminer(Action<PdfDocument>? finaliser = null)
    {
        _g?.Dispose();
        _g = null;
        finaliser?.Invoke(_doc);
        using var m = new MemoryStream();
        _doc.Save(m, false);
        return m.ToArray();
    }

    public void Dispose()
    {
        _g?.Dispose();
        _doc.Dispose();
    }
}
