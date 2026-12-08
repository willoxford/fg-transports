using System.IO;
using System.Text;
using System.Windows;

namespace FgTransports.Client.Controles;

/// <summary>
/// Fichiers glissés sur une fenêtre : fichiers de l'explorateur, ou mail glissé depuis Outlook
/// (Outlook ne donne pas un fichier mais son contenu : on l'enregistre en .msg dans un dossier temporaire).
/// </summary>
public static class GlisserDeposer
{
    public static bool ContientDesFichiers(IDataObject d)
        => d.GetDataPresent(DataFormats.FileDrop) || d.GetDataPresent("FileGroupDescriptorW");

    public static IReadOnlyList<string> Fichiers(IDataObject d)
    {
        if (d.GetData(DataFormats.FileDrop) is string[] chemins) return chemins.Where(File.Exists).ToList();
        if (d.GetData("FileGroupDescriptorW") is MemoryStream descripteur && d.GetData("FileContents") is MemoryStream contenu)
        {
            var nom = NomPremierFichier(descripteur) ?? "mail.msg";
            foreach (var c in Path.GetInvalidFileNameChars()) nom = nom.Replace(c, '_');
            var dossier = Path.Combine(Path.GetTempPath(), "FgTransports", "glisser", Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(dossier);
            var chemin = Path.Combine(dossier, nom);
            File.WriteAllBytes(chemin, contenu.ToArray());
            return [chemin];
        }
        return [];
    }

    /// <summary>Lit le nom du premier fichier dans la structure FILEGROUPDESCRIPTORW (nom à l'octet 72 de chaque descripteur).</summary>
    private static string? NomPremierFichier(MemoryStream s)
    {
        var o = s.ToArray();
        if (o.Length < 4 + 72 + 2) return null;
        var nombre = BitConverter.ToInt32(o, 0);
        if (nombre < 1) return null;
        var debut = 4 + 72;
        var fin = Math.Min(o.Length, debut + 520);
        var nom = Encoding.Unicode.GetString(o, debut, fin - debut);
        var zero = nom.IndexOf('\0');
        return zero >= 0 ? nom[..zero] : nom;
    }
}
