using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace FgTransports.Client.Services;

/// <summary>
/// Mise à jour obligatoire des postes (décision du 11/12/2026) : les mises à jour sont publiées le soir sur le serveur ;
/// le matin, à la connexion, le logiciel propose « Mettre à jour » et on ne peut pas se connecter avec l'ancienne version.
/// La mise à jour elle-même est faite par le lanceur (FgTransports.exe), qui recopie la version active du serveur.
/// </summary>
public static class MiseAJourPoste
{
    /// <summary>Fichier de connexion (dans le dossier partagé du serveur).</summary>
    public static string? CheminConnexion { get; set; }

    /// <summary>Lanceur qui a démarré le logiciel (absent en phase de test sur un seul PC).</summary>
    public static string? Lanceur { get; set; }

    /// <summary>Version publiée sur le serveur, si elle est plus récente que celle-ci ; sinon null.</summary>
    public static string? VersionDisponible()
    {
        try
        {
            if (CheminConnexion is null) return null;
            var etat = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(CheminConnexion))!, "versions", "version.json");
            if (!File.Exists(etat)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(etat));
            var actuelle = doc.RootElement.TryGetProperty("Actuelle", out var a) ? a.GetString() : null;
            return EstPlusRecente(actuelle, Contexte.VersionLogiciel) ? actuelle : null;
        }
        catch { return null; }   // serveur injoignable : la base refusera de toute façon une version trop ancienne
    }

    public static bool EstPlusRecente(string? candidate, string actuelle)
        => System.Version.TryParse(candidate, out var c) && System.Version.TryParse(actuelle, out var a) && c > a;

    /// <summary>Relance le lanceur, qui installe la nouvelle version puis rouvre le logiciel. Faux s'il n'y a pas de lanceur.</summary>
    public static bool Relancer()
    {
        if (Lanceur is null || !File.Exists(Lanceur)) return false;
        Process.Start(new ProcessStartInfo(Lanceur) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(Lanceur)! });
        return true;
    }

    public const string ConseilSansLanceur =
        "Fermez le logiciel, puis double-cliquez sur « Mettre à jour » (ou relancez-le avec le raccourci « FG Transports » du bureau).";
}
