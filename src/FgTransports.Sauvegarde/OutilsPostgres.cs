using System.Diagnostics;
using System.Text;

namespace FgTransports.Sauvegarde;

/// <summary>Lance pg_dump / pg_restore et récupère leur sortie d'erreur.</summary>
public static class OutilsPostgres
{
    /// <summary>Trouve un programme PostgreSQL : chemin indiqué, sinon dossier d'installation Windows habituel, sinon le PATH.</summary>
    public static string Trouver(string programme, string? dossierBin)
    {
        var exe = OperatingSystem.IsWindows() ? programme + ".exe" : programme;
        if (!string.IsNullOrWhiteSpace(dossierBin)) return Path.Combine(dossierBin, exe);
        if (OperatingSystem.IsWindows())
        {
            var racine = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PostgreSQL");
            if (Directory.Exists(racine))
            {
                var candidat = Directory.GetDirectories(racine)
                    .Select(d => Path.Combine(d, "bin", exe))
                    .Where(File.Exists)
                    .OrderByDescending(p => p, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault();
                if (candidat is not null) return candidat;
            }
        }
        return exe;
    }

    public static async Task<(int Code, string Sortie, string Erreurs)> ExecuterAsync(string programme, IEnumerable<string> arguments,
        string? motDePasse, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(programme)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardErrorEncoding = Encoding.UTF8,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var a in arguments) psi.ArgumentList.Add(a);
        // Le mot de passe passe par l'environnement du processus, jamais par la ligne de commande.
        if (motDePasse is not null) psi.Environment["PGPASSWORD"] = motDePasse;
        psi.Environment["PGCLIENTENCODING"] = "UTF8";
        using var p = Process.Start(psi) ?? throw new InvalidOperationException($"Impossible de lancer {programme}");
        var sortie = p.StandardOutput.ReadToEndAsync(ct);
        var erreurs = p.StandardError.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        return (p.ExitCode, await sortie, await erreurs);
    }
}
