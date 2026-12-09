using System.IO;

namespace FgTransports.Client.Services;

/// <summary>
/// Retient sur ce poste (pour ce compte Windows) l'identifiant de la dernière connexion réussie, pour le reproposer sur
/// l'écran de connexion. Seulement l'identifiant : jamais le mot de passe.
/// </summary>
public static class DernierUtilisateur
{
    public static string Chemin => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                                "FgTransports", "dernier-utilisateur.txt");

    public static string? Lire()
    {
        try { return File.Exists(Chemin) ? File.ReadAllText(Chemin).Trim() is { Length: > 0 } l ? l : null : null; }
        catch { return null; }
    }

    public static void Retenir(string login)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Chemin)!);
            File.WriteAllText(Chemin, login.Trim().ToUpperInvariant());
        }
        catch { /* simple confort : on ne bloque jamais la connexion pour ça */ }
    }
}
