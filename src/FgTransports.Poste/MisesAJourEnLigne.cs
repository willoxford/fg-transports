using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using FgTransports.Domaine.Systeme;

namespace FgTransports.Poste;

public sealed record VersionPubliee(string Version, string Notes, string? UrlMiseAJour, string? UrlComplet, long Taille, string Source);

/// <summary>
/// Cherche la dernière version publiée : d'abord sur la page des versions du projet (GitHub),
/// sinon dans le dossier Téléchargements (si Ludovic a téléchargé le fichier lui-même).
/// </summary>
public sealed partial class MisesAJourEnLigne(HttpClient? http = null)
{
    public const string Depot = "willoxford/fg-transports";
    public const string PrefixeComplet = "FG-Transports-Test-";
    public const string PrefixeMiseAJour = "FG-Transports-MiseAJour-";

    private readonly HttpClient _http = http ?? Creer();

    private static HttpClient Creer()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        h.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("FG-Transports-Poste", "1.0"));
        h.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return h;
    }

    public async Task<VersionPubliee?> DerniereEnLigneAsync(CancellationToken ct = default)
    {
        using var r = await _http.GetAsync($"https://api.github.com/repos/{Depot}/releases/latest", ct);
        if (!r.IsSuccessStatusCode) return null;
        using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync(ct));
        var tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
        var notes = doc.RootElement.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
        string? maj = null, complet = null; long taille = 0;
        foreach (var a in doc.RootElement.GetProperty("assets").EnumerateArray())
        {
            var nom = a.GetProperty("name").GetString() ?? "";
            var url = a.GetProperty("browser_download_url").GetString();
            if (nom.StartsWith(PrefixeMiseAJour, StringComparison.OrdinalIgnoreCase)) { maj = url; taille = a.GetProperty("size").GetInt64(); }
            else if (nom.StartsWith(PrefixeComplet, StringComparison.OrdinalIgnoreCase)) complet = url;
        }
        return new VersionPubliee(tag.TrimStart('v', 'V'), notes, maj, complet, taille, "en ligne");
    }

    /// <summary>Le fichier de version le plus récent dans un dossier (Téléchargements), s'il y en a un.</summary>
    public static (string Fichier, string Version)? DansDossier(string dossier)
    {
        if (!Directory.Exists(dossier)) return null;
        return Directory.EnumerateFiles(dossier, "FG-Transports-*.zip")
            .Select(f => (Fichier: f, Version: VersionDansNom(Path.GetFileName(f))))
            .Where(x => x.Version is not null)
            .OrderByDescending(x => VersionLogiciel.Lire(x.Version!))
            .Select(x => ((string, string)?)(x.Fichier, x.Version!))
            .FirstOrDefault();
    }

    public static string? VersionDansNom(string nom)
    {
        var m = RegexVersion().Match(nom);
        return m.Success ? m.Groups[1].Value : null;
    }

    [GeneratedRegex(@"FG-Transports-(?:Test|MiseAJour)-(\d+\.\d+\.\d+)\.zip$", RegexOptions.IgnoreCase)]
    private static partial Regex RegexVersion();

    public static bool EstPlusRecente(string candidate, string installee)
        => VersionLogiciel.EssayerLire(candidate, out var a) && VersionLogiciel.EssayerLire(installee, out var b) && a > b;

    public async Task TelechargerAsync(string url, string destination, IProgress<double>? progression, CancellationToken ct = default)
    {
        using var r = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        r.EnsureSuccessStatusCode();
        var total = r.Content.Headers.ContentLength ?? 0;
        await using var source = await r.Content.ReadAsStreamAsync(ct);
        await using var cible = File.Create(destination);
        var tampon = new byte[1 << 16];
        long lus = 0; int n;
        while ((n = await source.ReadAsync(tampon, ct)) > 0)
        {
            await cible.WriteAsync(tampon.AsMemory(0, n), ct);
            lus += n;
            if (total > 0) progression?.Report((double)lus / total);
        }
    }

    /// <summary>Décompresse un fichier de version et retourne le dossier (qui contient « contenu » et le programme d'installation).</summary>
    public static string Decompresser(string zip)
    {
        var dossier = Path.Combine(Path.GetTempPath(), "FG-Transports-maj-" + Guid.NewGuid().ToString("N")[..8]);
        ZipFile.ExtractToDirectory(zip, dossier);
        // Le zip peut contenir un dossier racine.
        if (!Directory.Exists(Path.Combine(dossier, "contenu")))
        {
            var sous = Directory.GetDirectories(dossier).FirstOrDefault(d => Directory.Exists(Path.Combine(d, "contenu")));
            if (sous is not null) return sous;
            throw new InvalidDataException("Ce fichier n'est pas une version de FG Transports.");
        }
        return dossier;
    }
}
