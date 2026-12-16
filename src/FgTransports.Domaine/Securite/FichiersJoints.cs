namespace FgTransports.Domaine.Securite;

/// <summary>
/// Règles de sécurité des documents joints : on ne joint ni n'ouvre de programme, et un document est toujours
/// lu à l'intérieur du dossier des documents.
/// </summary>
public static class FichiersJoints
{
    /// <summary>Types de fichiers qui lancent un programme quand on les ouvre sous Windows.</summary>
    private static readonly HashSet<string> Executables = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".com", ".scr", ".pif", ".bat", ".cmd", ".ps1", ".psm1", ".psd1", ".ps1xml", ".vbs", ".vbe", ".js", ".jse",
        ".wsf", ".wsh", ".wsc", ".hta", ".msi", ".msp", ".mst", ".msc", ".cpl", ".dll", ".ocx", ".sys", ".drv", ".lnk", ".url",
        ".scf", ".reg", ".inf", ".jar", ".appref-ms", ".application", ".gadget", ".msh", ".msh1", ".msh2", ".mshxml",
        ".settingcontent-ms", ".library-ms", ".search-ms", ".searchconnector-ms", ".xll", ".xlam", ".ppam", ".iso", ".img",
        ".vhd", ".vhdx", ".chm", ".diagcab", ".appx", ".appxbundle", ".msix", ".msixbundle", ".sct", ".shb", ".shs", ".ws",
        // Documents à macros, OneNote, pages web et images SVG (scripts possibles) : SEC-024.
        ".docm", ".dotm", ".xlsm", ".xltm", ".xlsb", ".xla", ".pptm", ".potm", ".ppsm", ".sldm", ".ppa", ".one", ".onepkg",
        ".htm", ".html", ".mht", ".mhtml", ".xht", ".xhtml", ".svg", ".svgz", ".xsl", ".website", ".slk", ".iqy",
    };

    /// <summary>Documents bureautiques (macros possibles dans les anciens formats) : ouverts en mode protégé.</summary>
    private static readonly HashSet<string> Bureautique = new(StringComparer.OrdinalIgnoreCase)
    {
        ".doc", ".docx", ".dot", ".dotx", ".rtf", ".xls", ".xlsx", ".xlt", ".xltx", ".csv", ".ppt", ".pptx", ".pps", ".ppsx",
        ".odt", ".ods", ".odp",
    };

    /// <summary>Vrai si le document doit s'ouvrir en mode protégé (Word, Excel, PowerPoint…).</summary>
    public static bool OuvrirEnModeProtege(string? nomFichier)
        => Bureautique.Contains(Path.GetExtension((nomFichier ?? "").Trim().TrimEnd('.', ' ')));

    /// <summary>Vrai si le fichier est un programme (ou un raccourci vers un programme) : il ne doit être ni joint ni ouvert.</summary>
    public static bool EstExecutable(string? nomFichier)
    {
        var nom = (nomFichier ?? "").Trim().TrimEnd('.', ' ');
        var ext = Path.GetExtension(nom);
        return ext.Length == 0 ? false : Executables.Contains(ext);
    }

    /// <summary>Le nom du fichier, sans aucun dossier ni caractère interdit (pour en faire une copie locale).</summary>
    public static string NomSur(string? nomFichier)
    {
        var nom = (nomFichier ?? "").Replace('\\', '/');
        nom = nom[(nom.LastIndexOf('/') + 1)..];
        nom = string.Concat(nom.Select(c => Array.IndexOf(InterditsWindows, c) >= 0 || char.IsControl(c) ? '_' : c)).Trim().TrimEnd('.', ' ');
        if (nom.Length == 0 || nom is "." or "..") return "document";
        // Audit n°7 : noms réservés par Windows (CON, NUL, COM1…) et noms trop longs pour un chemin Windows.
        var radical = nom.Split('.')[0].Trim().ToUpperInvariant();
        if (radical is "CON" or "PRN" or "AUX" or "NUL" || (radical.Length == 4 && (radical.StartsWith("COM") || radical.StartsWith("LPT")) && char.IsAsciiDigit(radical[3])))
            nom = "_" + nom;
        if (nom.Length > LongueurMax)
        {
            var extension = Path.GetExtension(nom);
            if (extension.Length > 10) extension = "";
            nom = nom[..(LongueurMax - extension.Length)].TrimEnd('.', ' ') + extension;
        }
        return nom;
    }

    /// <summary>Longueur maximale d'un nom de fichier (Windows limite le chemin complet).</summary>
    public const int LongueurMax = 120;

    private static readonly char[] InterditsWindows = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

    /// <summary>
    /// Le chemin complet d'un document rangé dans <paramref name="racine"/>.
    /// Null si le chemin enregistré sortirait du dossier des documents (chemin absolu, « .. »…).
    /// </summary>
    public static string? CheminDansRacine(string racine, string? cheminRelatif)
    {
        if (string.IsNullOrWhiteSpace(racine) || string.IsNullOrWhiteSpace(cheminRelatif)) return null;
        var relatif = cheminRelatif.Replace('\\', '/');
        if (relatif.StartsWith('/') || relatif.Contains(':') || relatif.Split('/').Any(p => p is ".." or "." or "")) return null;
        var baseComplete = Path.GetFullPath(racine);
        if (!baseComplete.EndsWith(Path.DirectorySeparatorChar)) baseComplete += Path.DirectorySeparatorChar;
        var complet = Path.GetFullPath(Path.Combine(baseComplete, relatif.Replace('/', Path.DirectorySeparatorChar)));
        return complet.StartsWith(baseComplete, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
            ? complet : null;
    }
}
