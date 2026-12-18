namespace FgTransports.Domaine.Securite;

/// <summary>
/// Tailles maximales des fichiers lus en entier par le logiciel (SEC-030) : un fichier énorme ou abîmé ne doit pas
/// bloquer le poste qui l'ouvre. Les limites sont larges : bien au-delà des fichiers réels (un export Winfret de
/// 65 000 lignes fait environ 25 Mo, un PDF de 100 CMR scannées environ 40 Mo).
/// </summary>
public static class LimitesFichiers
{
    public const long Mo = 1024 * 1024;

    /// <summary>PDF de CMR scannées.</summary>
    public const long ScanPdfOctets = 300 * Mo;
    public const int ScanPdfPages = 1000;

    /// <summary>Fichiers importés (exports Winfret, listes Excel ou CSV).</summary>
    public const long ImportOctets = 300 * Mo;

    /// <summary>Message à afficher si le fichier dépasse la taille permise, sinon null.</summary>
    public static string? ControlerTaille(string nomFichier, long tailleOctets, long maximumOctets)
        => tailleOctets <= maximumOctets ? null
            : $"Le fichier « {nomFichier} » est trop gros ({Math.Ceiling(tailleOctets / (decimal)Mo):0} Mo, au plus {maximumOctets / Mo} Mo). " +
              "Coupez-le en plusieurs fichiers plus petits.";

    /// <summary>Message à afficher si le PDF a trop de pages, sinon null.</summary>
    public static string? ControlerPages(string nomFichier, int pages)
        => pages <= ScanPdfPages ? null
            : $"Le fichier « {nomFichier} » a {pages} pages (au plus {ScanPdfPages}). Scannez les CMR en plusieurs fichiers.";
}
