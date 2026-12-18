using System.IO.Compression;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using FgTransports.Domaine.Systeme;

namespace FgTransports.Poste;

public sealed record VersionPubliee(string Version, string Notes, string? UrlMiseAJour, string? UrlComplet, long Taille, string Source)
{
    /// <summary>Empreinte SHA-256 publiée par GitHub pour chaque fichier de la version (nom du fichier → empreinte en hexadécimal).</summary>
    public IReadOnlyDictionary<string, string> Empreintes { get; init; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>L'empreinte attendue pour ce fichier, s'il fait partie de la version.</summary>
    public string? EmpreintePour(string nomFichier) => Empreintes.TryGetValue(Path.GetFileName(nomFichier), out var e) ? e : null;

    /// <summary>
    /// La page des versions a répondu par une erreur (limite d'appels, panne) : ce n'est pas « pas d'internet ».
    /// Rien ne peut alors être vérifié, donc aucun fichier de Téléchargements n'est accepté (audit du 18/12/2026).
    /// </summary>
    public string? Erreur { get; init; }

    public static VersionPubliee SansReponse(string erreur) => new("", "", null, null, 0, "erreur") { Erreur = erreur };
}

/// <summary>Résultat du contrôle d'un fichier de mise à jour avant installation.</summary>
public enum ControleFichier { Intact, Different, Inconnu, AConfirmer }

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
        // Audit complet : la simple recherche de version ne doit pas tourner 30 minutes si le réseau est bloqué
        // (le délai de 30 minutes reste pour le téléchargement lui-même).
        using var delai = CancellationTokenSource.CreateLinkedTokenSource(ct);
        delai.CancelAfter(TimeSpan.FromSeconds(20));
        using var r = await _http.GetAsync($"https://api.github.com/repos/{Depot}/releases/latest", delai.Token);
        if (!r.IsSuccessStatusCode) return VersionPubliee.SansReponse($"la page des versions a répondu par une erreur ({(int)r.StatusCode})");
        using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync(delai.Token));
        var tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
        var notes = doc.RootElement.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
        string? maj = null, complet = null; long taille = 0;
        var empreintes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in doc.RootElement.GetProperty("assets").EnumerateArray())
        {
            var nom = a.GetProperty("name").GetString() ?? "";
            var url = a.GetProperty("browser_download_url").GetString();
            if (!UrlDeConfiance(url)) continue;
            if (a.TryGetProperty("digest", out var dg) && LireEmpreinte(dg.GetString()) is { } e) empreintes[nom] = e;
            if (nom.StartsWith(PrefixeMiseAJour, StringComparison.OrdinalIgnoreCase)) { maj = url; taille = a.GetProperty("size").GetInt64(); }
            else if (nom.StartsWith(PrefixeComplet, StringComparison.OrdinalIgnoreCase)) complet = url;
        }
        return new VersionPubliee(tag.TrimStart('v', 'V'), notes, maj, complet, taille, "en ligne") { Empreintes = empreintes };
    }

    /// <summary>On ne télécharge que depuis la page des versions du projet, en HTTPS.</summary>
    public static bool UrlDeConfiance(string? url)
        => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps
           && u.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
           && u.AbsolutePath.StartsWith($"/{Depot}/releases/download/", StringComparison.OrdinalIgnoreCase);

    /// <summary>« sha256:abcd… » (format de GitHub) → « abcd… » ; null si ce n'est pas une empreinte SHA-256.</summary>
    public static string? LireEmpreinte(string? digest)
    {
        if (digest is null || !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) return null;
        var h = digest[7..].Trim().ToLowerInvariant();
        return h.Length == 64 && h.All(Uri.IsHexDigit) ? h : null;
    }

    /// <summary>Empreinte SHA-256 d'un fichier, en hexadécimal minuscule.</summary>
    public static string Empreinte(string fichier)
    {
        using var f = File.OpenRead(fichier);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(f)).ToLowerInvariant();
    }

    /// <summary>Vrai si le fichier est exactement celui publié (même empreinte).</summary>
    public static bool EstIntact(string fichier, string? empreinteAttendue)
        => empreinteAttendue is not null && string.Equals(Empreinte(fichier), empreinteAttendue, StringComparison.OrdinalIgnoreCase);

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

    /// <summary>
    /// Un fichier pris dans Téléchargements n'est proposé que s'il est plus récent que la version installée ET, quand la
    /// page des versions a répondu, s'il porte exactement le numéro de la dernière version publiée (jamais un numéro
    /// « plus récent » que ce qui est publié : SEC-014).
    /// </summary>
    public static bool FichierLocalAcceptable(string versionLocale, string installee, VersionPubliee? enLigne)
        => EstPlusRecente(versionLocale, installee) && (enLigne is null || versionLocale == enLigne.Version);

    /// <summary>
    /// Contrôle d'un fichier de mise à jour avant de l'installer (SEC-014) :
    ///  * la page des versions donne son empreinte → il doit être identique, sinon refus ;
    ///  * la page a répondu mais ne connaît pas ce fichier, ou il vient d'être téléchargé sans empreinte → refus ;
    ///  * la page est injoignable (pas d'internet) et le fichier vient de Téléchargements → à confirmer par la personne.
    /// </summary>
    public static ControleFichier Controler(string zip, VersionPubliee? enLigne, bool telecharge)
    {
        var attendue = enLigne?.EmpreintePour(zip);
        if (attendue is not null) return EstIntact(zip, attendue) ? ControleFichier.Intact : ControleFichier.Different;
        if (telecharge || enLigne is not null) return ControleFichier.Inconnu;
        return ControleFichier.AConfirmer;
    }

    public static bool EstPlusRecente(string candidate, string installee)
        => VersionLogiciel.EssayerLire(candidate, out var a) && VersionLogiciel.EssayerLire(installee, out var b) && a > b;

    public async Task TelechargerAsync(string url, string destination, IProgress<double>? progression, CancellationToken ct = default)
    {
        if (!UrlDeConfiance(url)) throw new InvalidDataException("Adresse de téléchargement inattendue : la mise à jour est refusée.");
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
            throw new InvalidDataException("Ce fichier n'est pas une version d'Escale TMS.");
        }
        return dossier;
    }
}
