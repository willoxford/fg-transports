using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace FgTransports.Donnees;

/// <summary>
/// Lien entre ce PC et Claude (lot 10). Le jeton est gardé sur le PC, chiffré pour la session Windows de la personne
/// (personne d'autre sur le PC ne peut le lire). La base n'en garde que l'empreinte.
/// </summary>
public static class LiaisonClaude
{
    /// <summary>Nom du serveur de liaison dans la configuration de Claude.</summary>
    public const string NomServeur = "fg-transports";

    public const string Programme = "FgClaude.exe";

    public static string DossierPoste =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FgTransports", "claude");

    public static string FichierJeton => Path.Combine(DossierPoste, "jeton.dat");

    /// <summary>Configuration de Claude (application de bureau) pour cette session Windows.</summary>
    public static string ConfigurationClaude =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Claude", "claude_desktop_config.json");

    /// <summary>
    /// Toutes les configurations de Claude à tenir à jour : l'emplacement habituel, plus celui de la version « Microsoft Store »
    /// de Claude (dossier redirigé par Windows), s'il existe.
    /// </summary>
    public static IReadOnlyList<string> FichiersConfiguration()
    {
        var liste = new List<string> { ConfigurationClaude };
        try
        {
            var paquets = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
            if (Directory.Exists(paquets))
                liste.AddRange(Directory.EnumerateDirectories(paquets, "Claude_*")
                    .Select(d => Path.Combine(d, "LocalCache", "Roaming", "Claude", "claude_desktop_config.json")));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return liste;
    }

    private static readonly byte[] Entropie = "FgTransports.Claude"u8.ToArray();

    public static void EcrireJeton(string jeton, string? fichier = null)
    {
        fichier ??= FichierJeton;
        Directory.CreateDirectory(Path.GetDirectoryName(fichier)!);
        var octets = Encoding.UTF8.GetBytes(jeton);
        File.WriteAllBytes(fichier, OperatingSystem.IsWindows()
            ? ProtectedData.Protect(octets, Entropie, DataProtectionScope.CurrentUser)
            : octets);   // hors Windows (tests automatiques) : fichier simple
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(fichier, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    public static string? LireJeton(string? fichier = null)
    {
        fichier ??= FichierJeton;
        if (!File.Exists(fichier)) return null;
        var octets = File.ReadAllBytes(fichier);
        try
        {
            return Encoding.UTF8.GetString(OperatingSystem.IsWindows()
                ? ProtectedData.Unprotect(octets, Entropie, DataProtectionScope.CurrentUser)
                : octets);
        }
        catch (CryptographicException) { return null; }   // fichier copié depuis un autre compte Windows : inutilisable
    }

    public static void EffacerJeton(string? fichier = null)
    {
        fichier ??= FichierJeton;
        if (File.Exists(fichier)) File.Delete(fichier);
    }

    /// <summary>
    /// Ajoute (ou met à jour) FG Transports dans la configuration de Claude, sans toucher aux autres réglages.
    /// Retourne vrai si le fichier a changé.
    /// </summary>
    public static bool Declarer(string programme, string cheminConnexion, string? fichierConfig = null)
    {
        if (fichierConfig is null)
        {
            var change = false;
            foreach (var f in FichiersConfiguration()) change |= Declarer(programme, cheminConnexion, f);
            return change;
        }
        JsonObject racine;
        try
        {
            racine = File.Exists(fichierConfig) ? JsonNode.Parse(File.ReadAllText(fichierConfig)) as JsonObject ?? new JsonObject() : new JsonObject();
        }
        catch (JsonException)
        {
            // Fichier illisible : on le garde de côté plutôt que de l'écraser.
            File.Copy(fichierConfig, fichierConfig + ".illisible", overwrite: true);
            racine = new JsonObject();
        }
        if (racine["mcpServers"] is not JsonObject serveurs) racine["mcpServers"] = serveurs = new JsonObject();
        var voulu = new JsonObject
        {
            ["command"] = programme,
            ["args"] = new JsonArray("--connexion", cheminConnexion),
        };
        if (serveurs[NomServeur] is JsonNode actuel && JsonNode.DeepEquals(actuel, voulu)) return false;
        serveurs[NomServeur] = voulu;
        Directory.CreateDirectory(Path.GetDirectoryName(fichierConfig)!);
        File.WriteAllText(fichierConfig, racine.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        return true;
    }

    /// <summary>Retire FG Transports de la configuration de Claude.</summary>
    public static void Retirer(string? fichierConfig = null)
    {
        if (fichierConfig is null)
        {
            foreach (var f in FichiersConfiguration()) Retirer(f);
            return;
        }
        if (!File.Exists(fichierConfig)) return;
        try
        {
            if (JsonNode.Parse(File.ReadAllText(fichierConfig)) is JsonObject racine && racine["mcpServers"] is JsonObject s && s.Remove(NomServeur))
                File.WriteAllText(fichierConfig, racine.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (JsonException) { }
    }
}
