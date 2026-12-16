using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FgTransports.Documents;

namespace FgTransports.Client.Services;

/// <summary>Dessine un gabarit à l'écran / sur l'imprimante (même dessin que le PDF).</summary>
public sealed class TraceurWpf : ITraceur
{
    private const double Px = 96.0 / 25.4;
    private readonly List<(DrawingVisual Visuel, Size Taille)> _pages = [];
    private DrawingContext? _dc;

    public IReadOnlyList<(DrawingVisual Visuel, Size Taille)> Pages { get { Fermer(); return _pages; } }

    public void NouvellePage(double largeurMm, double hauteurMm)
    {
        Fermer();
        var v = new DrawingVisual();
        _pages.Add((v, new Size(largeurMm * Px, hauteurMm * Px)));
        _dc = v.RenderOpen();
    }

    private void Fermer() { _dc?.Close(); _dc = null; }

    private DrawingContext Dc => _dc ?? throw new InvalidOperationException("Aucune page.");

    private static Brush Pinceau(string? hex) => hex is null ? Brushes.Black : (Brush)new BrushConverter().ConvertFromString(hex)!;

    public void Texte(double x, double y, double l, double h, string? texte, Police police, Alignement alignement = Alignement.Gauche, string? couleur = null)
    {
        if (string.IsNullOrEmpty(texte)) return;
        var famille = new FontFamily(police.Famille == "Mono" ? "Courier New" : "Arial");
        FormattedText Mesure(double taille) => new(texte, CultureInfo.GetCultureInfo("fr-FR"), FlowDirection.LeftToRight,
            new Typeface(famille, police.Italique ? FontStyles.Italic : FontStyles.Normal, police.Gras ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal),
            taille * 96.0 / 72.0, Pinceau(couleur), 1.0)
        {
            MaxTextWidth = Math.Max(1, l * Px),
            TextAlignment = alignement switch { Alignement.Centre => TextAlignment.Center, Alignement.Droite => TextAlignment.Right, _ => TextAlignment.Left },
            Trimming = TextTrimming.None,
        };
        // Audit n°7 : comme pour le PDF, un texte qui ne tient pas est écrit plus petit (jusqu'à 60 %) au lieu d'être coupé.
        var ft = Mesure(police.Taille);
        for (var taille = police.Taille - 0.5; ft.Height > h * Px + 1 && taille >= police.Taille * 0.6; taille -= 0.5) ft = Mesure(taille);
        ft.MaxTextHeight = Math.Max(1, h * Px);
        Dc.DrawText(ft, new Point(x * Px, y * Px));
    }

    public void Cadre(double x, double y, double l, double h, double epaisseur = 0.25, string? remplissage = null, string? trait = "#000000")
        => Dc.DrawRectangle(remplissage is null ? null : Pinceau(remplissage), trait is null ? null : new Pen(Pinceau(trait), epaisseur * Px),
            new Rect(x * Px, y * Px, l * Px, h * Px));

    public void Ligne(double x1, double y1, double x2, double y2, double epaisseur = 0.25)
        => Dc.DrawLine(new Pen(Brushes.Black, epaisseur * Px), new Point(x1 * Px, y1 * Px), new Point(x2 * Px, y2 * Px));

    public void Image(double x, double y, double l, double h, byte[] image)
    {
        var bmp = new BitmapImage();
        using var m = new MemoryStream(image);
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.StreamSource = m;
        bmp.EndInit();
        var ratio = Math.Min(l * Px / bmp.Width, h * Px / bmp.Height);
        Dc.DrawImage(bmp, new Rect(x * Px, y * Px, bmp.Width * ratio, bmp.Height * ratio));
    }

    public void CodeBarres(double x, double y, double l, double h, string valeur)
    {
        var largeurs = Code128.Largeurs(valeur);
        var module = l / largeurs.Sum();
        var cx = x;
        var noir = true;
        foreach (var w in largeurs)
        {
            if (noir) Dc.DrawRectangle(Brushes.Black, null, new Rect(cx * Px, y * Px, w * module * Px, h * Px));
            cx += w * module;
            noir = !noir;
        }
    }
}

/// <summary>Pagination pour l'impression Windows.</summary>
internal sealed class PaginationGabarit(IReadOnlyList<(DrawingVisual Visuel, Size Taille)> pages) : DocumentPaginator
{
    public override DocumentPage GetPage(int pageNumber)
    {
        var (v, t) = pages[pageNumber];
        return new DocumentPage(v, t, new Rect(t), new Rect(t));
    }

    public override bool IsPageCountValid => true;
    public override int PageCount => pages.Count;
    public override Size PageSize { get => pages.Count > 0 ? pages[0].Taille : new Size(793, 1122); set { } }
    public override IDocumentPaginatorSource? Source => null;
}

/// <summary>Aperçu (PDF), impression directe, et brouillon Outlook.</summary>
public static class Impression
{
    public static string DossierPdf => Path.Combine(Path.GetTempPath(), "FgTransports", "documents");

    /// <summary>Enregistre le PDF dans un dossier temporaire et retourne son chemin.</summary>
    public static string EnregistrerPdf(IGabarit g)
    {
        Directory.CreateDirectory(DossierPdf);
        var nom = string.Concat(g.Titre.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        var chemin = Path.Combine(DossierPdf, $"{nom}.pdf");
        try { File.WriteAllBytes(chemin, PdfTraceur.Produire(g)); }
        catch (IOException)
        {
            chemin = Path.Combine(DossierPdf, $"{nom} {DateTime.Now:HHmmss}.pdf"); // fichier déjà ouvert dans le lecteur PDF
            File.WriteAllBytes(chemin, PdfTraceur.Produire(g));
        }
        return chemin;
    }

    /// <summary>Enregistre un PDF déjà produit (facture émise…) dans le dossier temporaire et retourne son chemin.</summary>
    public static string EnregistrerOctets(string nom, byte[] contenu)
    {
        Directory.CreateDirectory(DossierPdf);
        nom = string.Concat(nom.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        var chemin = Path.Combine(DossierPdf, $"{nom}.pdf");
        try { File.WriteAllBytes(chemin, contenu); }
        catch (IOException)
        {
            chemin = Path.Combine(DossierPdf, $"{nom} {DateTime.Now:HHmmss}.pdf");
            File.WriteAllBytes(chemin, contenu);
        }
        return chemin;
    }

    /// <summary>Ouvre un fichier avec le programme du PC.</summary>
    public static void Ouvrir(string chemin) => Process.Start(new ProcessStartInfo(chemin) { UseShellExecute = true });

    /// <summary>Visualiser : ouvre le PDF avec le lecteur du PC.</summary>
    public static void Apercu(IGabarit g) => Process.Start(new ProcessStartInfo(EnregistrerPdf(g)) { UseShellExecute = true });

    public static IReadOnlyList<string> Imprimantes()
    {
        try
        {
            using var serveur = new LocalPrintServer();
            return serveur.GetPrintQueues([EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections]).Select(q => q.FullName).Order().ToList();
        }
        catch { return []; }
    }

    public static string? ImprimanteParDefaut()
    {
        try { return LocalPrintServer.GetDefaultPrintQueue().FullName; } catch { return null; }
    }

    /// <summary>Imprime directement sur l'imprimante choisie (ou demande l'imprimante si <paramref name="imprimante"/> est vide).</summary>
    public static string? Imprimer(IGabarit g, string? imprimante, int exemplaires = 1)
    {
        var t = new TraceurWpf();
        g.Dessiner(t);
        var dlg = new PrintDialog();
        if (string.IsNullOrWhiteSpace(imprimante))
        {
            if (dlg.ShowDialog() != true) return null;
        }
        else
        {
            using var serveur = new LocalPrintServer();
            dlg.PrintQueue = serveur.GetPrintQueues([EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections])
                .FirstOrDefault(q => q.FullName == imprimante) ?? throw new Donnees.ErreurMetier($"Imprimante introuvable : {imprimante}");
        }
        var premiere = t.Pages.FirstOrDefault().Taille;
        if (premiere.Width > 0)
        {
            dlg.PrintTicket.PageOrientation = premiere.Width > premiere.Height ? PageOrientation.Landscape : PageOrientation.Portrait;
            dlg.PrintTicket.PageMediaSize = new PageMediaSize(Math.Min(premiere.Width, premiere.Height), Math.Max(premiere.Width, premiere.Height));
        }
        for (var i = 0; i < Math.Max(1, exemplaires); i++)
            dlg.PrintDocument(new PaginationGabarit(t.Pages), g.Titre);
        return dlg.PrintQueue.FullName;
    }

    /// <summary>
    /// Crée un brouillon dans Outlook avec les pièces jointes et l'affiche : l'utilisateur n'a plus qu'à cliquer sur Envoyer.
    /// </summary>
    public static void BrouillonOutlook(string? destinataire, string objet, string texte, IEnumerable<string> piecesJointes)
    {
        var type = Type.GetTypeFromProgID("Outlook.Application")
                   ?? throw new Donnees.ErreurMetier("Outlook n'est pas installé sur ce PC : le PDF est enregistré, vous pouvez l'envoyer à la main.");
        dynamic outlook = Activator.CreateInstance(type)!;
        dynamic mail = outlook.CreateItem(0);
        mail.To = destinataire ?? "";
        mail.Subject = objet;
        mail.Body = texte;
        foreach (var f in piecesJointes) mail.Attachments.Add(f);
        mail.Save();     // brouillon
        mail.Display(false);
    }
}
