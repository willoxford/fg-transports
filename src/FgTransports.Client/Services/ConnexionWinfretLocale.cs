using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FgTransports.Reprise;

namespace FgTransports.Client.Services;

/// <summary>
/// La connexion à Winfret est rangée sur ce poste seulement, chiffrée par Windows pour le compte Windows de l'utilisateur
/// (un autre compte ou un autre PC ne peut pas la relire). Jamais dans la base FG Transports, jamais dans le dépôt de code.
/// </summary>
public static class ConnexionWinfretLocale
{
    private static readonly byte[] Sel = Encoding.UTF8.GetBytes("FG Transports - reprise Winfret");

    public static string Chemin => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                                "FgTransports", "reprise-winfret.dat");

    public static ConnexionWinfret Lire()
    {
        try
        {
            if (!File.Exists(Chemin)) return new ConnexionWinfret();
            var clair = ProtectedData.Unprotect(File.ReadAllBytes(Chemin), Sel, DataProtectionScope.CurrentUser);
            return JsonSerializer.Deserialize<ConnexionWinfret>(clair) ?? new ConnexionWinfret();
        }
        catch { return new ConnexionWinfret(); }
    }

    public static void Enregistrer(ConnexionWinfret c)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Chemin)!);
        File.WriteAllBytes(Chemin, ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(c), Sel, DataProtectionScope.CurrentUser));
    }

    public static void Effacer()
    {
        if (File.Exists(Chemin)) File.Delete(Chemin);
    }
}
