using System.Security.Cryptography;
using System.Text.Json;

namespace FgTransports.MiseAJour;

/// <summary>
/// Fichier versions/version.json du dossier partagé : la version que les postes doivent utiliser,
/// et la précédente (pour revenir en arrière en cas de problème).
/// </summary>
public sealed class EtatVersions
{
    public string Actuelle { get; set; } = "";
    public string? Precedente { get; set; }
    public DateTime ActiveeLe { get; set; }
}

/// <summary>Liste des fichiers d'une version, avec leur empreinte, pour vérifier une copie.</summary>
public sealed class Manifeste
{
    public string Version { get; set; } = "";
    public string Programme { get; set; } = "FgTransports.Client.exe";
    public Dictionary<string, string> Fichiers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Mise à jour des postes, comme Winfret : les versions sont déposées dans un dossier partagé du serveur,
/// chaque poste copie la version active au démarrage. Les postes gardent la version précédente en local.
/// </summary>
public static class GestionnaireVersions
{
    public const string DossierVersions = "versions";
    public const string FichierEtat = "version.json";
    public const string FichierManifeste = "manifeste.json";
    private const string MarqueComplet = ".complet";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    // ----------------------------------------------------------------- côté serveur (outil d'administration)

    /// <summary>Dépose une nouvelle version dans le dossier partagé. Ne l'active pas (voir <see cref="Activer"/>).</summary>
    public static Manifeste Publier(string dossierSource, string partage, string version, string programme = "FgTransports.Client.exe")
    {
        ExigerNomVersion(version);
        if (!File.Exists(Path.Combine(dossierSource, programme)))
            throw new InvalidOperationException($"{programme} est absent de {dossierSource}.");
        var cible = Path.Combine(partage, DossierVersions, version);
        if (Directory.Exists(cible)) throw new InvalidOperationException($"La version {version} existe déjà sur le serveur. Une version publiée ne se modifie pas : changez de numéro.");
        var temporaire = cible + ".depot";
        if (Directory.Exists(temporaire)) Directory.Delete(temporaire, true);
        var manifeste = new Manifeste { Version = version, Programme = programme };
        foreach (var f in Directory.EnumerateFiles(dossierSource, "*", SearchOption.AllDirectories))
        {
            var relatif = Path.GetRelativePath(dossierSource, f).Replace('\\', '/');
            var dest = Path.Combine(temporaire, relatif);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(f, dest);
            manifeste.Fichiers[relatif] = Empreinte(dest);
        }
        File.WriteAllText(Path.Combine(temporaire, FichierManifeste), JsonSerializer.Serialize(manifeste, Json));
        Directory.Move(temporaire, cible);
        return manifeste;
    }

    /// <summary>Rend une version active pour tous les postes (aussi pour revenir à une version précédente).</summary>
    public static EtatVersions Activer(string partage, string version)
    {
        var dossier = Path.Combine(partage, DossierVersions, version);
        if (!File.Exists(Path.Combine(dossier, FichierManifeste)))
            throw new InvalidOperationException($"La version {version} n'est pas publiée sur le serveur.");
        var etat = LireEtat(partage);
        var nouveau = new EtatVersions
        {
            Actuelle = version,
            Precedente = etat is null || etat.Actuelle == version ? etat?.Precedente : etat.Actuelle,
            ActiveeLe = DateTime.Now,
        };
        var chemin = Path.Combine(partage, DossierVersions, FichierEtat);
        File.WriteAllText(chemin + ".tmp", JsonSerializer.Serialize(nouveau, Json));
        File.Move(chemin + ".tmp", chemin, overwrite: true);
        return nouveau;
    }

    public static EtatVersions? LireEtat(string partage)
    {
        var chemin = Path.Combine(partage, DossierVersions, FichierEtat);
        return File.Exists(chemin) ? JsonSerializer.Deserialize<EtatVersions>(File.ReadAllText(chemin)) : null;
    }

    public static IReadOnlyList<string> VersionsPubliees(string partage)
    {
        var d = Path.Combine(partage, DossierVersions);
        return Directory.Exists(d)
            ? Directory.GetDirectories(d).Where(x => File.Exists(Path.Combine(x, FichierManifeste))).Select(Path.GetFileName).OfType<string>().Order().ToList()
            : [];
    }

    // ----------------------------------------------------------------- côté poste (lanceur)

    /// <summary>
    /// Met le poste à jour : copie la version active si elle n'est pas déjà là, en vérifiant chaque fichier.
    /// Retourne le chemin du programme à lancer. Si le serveur est injoignable, lance la dernière version locale.
    /// </summary>
    public static ResultatPreparation Preparer(string partage, string dossierLocal, Action<string>? progression = null)
    {
        EtatVersions? etat = null;
        string? erreurServeur = null;
        try { etat = LireEtat(partage); }
        catch (Exception ex) { erreurServeur = ex.Message; }

        if (etat is null || string.IsNullOrWhiteSpace(etat.Actuelle))
        {
            var locale = DernieresVersionsLocales(dossierLocal).FirstOrDefault()
                ?? throw new InvalidOperationException($"Le dossier du serveur {partage} est injoignable et aucune version n'est installée sur ce poste. {erreurServeur}");
            return new ResultatPreparation(CheminProgramme(dossierLocal, locale), locale, false,
                $"Serveur injoignable : lancement de la version {locale} déjà présente sur ce poste.");
        }

        ExigerNomVersion(etat.Actuelle);
        if (etat.Precedente is not null && !NomVersionValide(etat.Precedente)) etat.Precedente = null;
        var dest = Path.Combine(dossierLocal, etat.Actuelle);
        var misAJour = false;
        if (!File.Exists(Path.Combine(dest, MarqueComplet)))
        {
            progression?.Invoke($"Mise à jour vers la version {etat.Actuelle}…");
            CopierVersion(Path.Combine(partage, DossierVersions, etat.Actuelle), dest);
            misAJour = true;
        }
        Nettoyer(dossierLocal, garder: [etat.Actuelle, etat.Precedente]);
        return new ResultatPreparation(CheminProgramme(dossierLocal, etat.Actuelle), etat.Actuelle, misAJour, null);
    }

    private static void CopierVersion(string source, string dest)
    {
        var manifeste = JsonSerializer.Deserialize<Manifeste>(File.ReadAllText(Path.Combine(source, FichierManifeste)))
                        ?? throw new InvalidDataException("Manifeste illisible.");
        var temporaire = dest + ".copie";
        if (Directory.Exists(temporaire)) Directory.Delete(temporaire, true);
        foreach (var (relatif, empreinte) in manifeste.Fichiers)
        {
            var cible = CheminSous(temporaire, relatif);
            Directory.CreateDirectory(Path.GetDirectoryName(cible)!);
            File.Copy(CheminSous(source, relatif), cible);
            if (Empreinte(cible) != empreinte)
                throw new InvalidDataException($"Fichier abîmé pendant la copie : {relatif}. Relancez le logiciel.");
        }
        CheminSous(temporaire, manifeste.Programme);
        File.Copy(Path.Combine(source, FichierManifeste), Path.Combine(temporaire, FichierManifeste));
        File.WriteAllText(Path.Combine(temporaire, MarqueComplet), DateTime.Now.ToString("O"));
        if (Directory.Exists(dest)) Directory.Delete(dest, true);
        Directory.Move(temporaire, dest);
    }

    private static string CheminProgramme(string dossierLocal, string version)
    {
        var dossier = Path.Combine(dossierLocal, version);
        var m = JsonSerializer.Deserialize<Manifeste>(File.ReadAllText(Path.Combine(dossier, FichierManifeste)))!;
        return CheminSous(dossier, m.Programme);
    }

    // ----------------------------------------------------------------- noms venus du serveur (SEC-026)

    /// <summary>Un nom de version est uniquement « chiffres.chiffres.chiffres ».</summary>
    public static bool NomVersionValide(string? nom)
        => nom is not null && System.Text.RegularExpressions.Regex.IsMatch(nom, @"^\d{1,5}\.\d{1,5}\.\d{1,6}$");

    private static void ExigerNomVersion(string nom)
    {
        if (!NomVersionValide(nom))
            throw new InvalidDataException($"Nom de version refusé sur le serveur : « {nom} ». Prévenez l'administrateur.");
    }

    /// <summary>Chemin d'un fichier du manifeste : il doit rester dans le dossier de la version (ni « .. », ni chemin absolu).</summary>
    public static string CheminSous(string racine, string relatif)
    {
        var baseComplete = Path.GetFullPath(racine).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (string.IsNullOrWhiteSpace(relatif) || Path.IsPathRooted(relatif))
            throw new InvalidDataException($"Fichier refusé dans le manifeste : « {relatif} ».");
        var complet = Path.GetFullPath(Path.Combine(baseComplete, relatif));
        if (!complet.StartsWith(baseComplete, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"Fichier refusé dans le manifeste : « {relatif} ».");
        return complet;
    }

    public static IReadOnlyList<string> DernieresVersionsLocales(string dossierLocal)
        => Directory.Exists(dossierLocal)
            ? Directory.GetDirectories(dossierLocal)
                .Where(d => File.Exists(Path.Combine(d, MarqueComplet)))
                .Select(Path.GetFileName).OfType<string>()
                .OrderByDescending(v => Version.TryParse(v, out var x) ? x : new Version(0, 0))
                .ToList()
            : [];

    /// <summary>Supprime les anciennes versions locales (on garde l'active et la précédente).</summary>
    public static void Nettoyer(string dossierLocal, IEnumerable<string?> garder)
    {
        var g = garder.Where(x => x is not null).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var d in Directory.GetDirectories(dossierLocal))
        {
            var nom = Path.GetFileName(d);
            if (g.Contains(nom)) continue;
            try { Directory.Delete(d, true); } catch { /* version encore ouverte : on réessaiera au prochain lancement */ }
        }
    }

    public static string Empreinte(string fichier)
    {
        using var f = File.OpenRead(fichier);
        return Convert.ToHexString(SHA256.HashData(f));
    }
}

public sealed record ResultatPreparation(string Programme, string Version, bool MisAJour, string? Avertissement);

/// <summary>Réglage du lanceur installé sur chaque poste (lanceur.json, à côté de FgTransports.exe).</summary>
public sealed class ConfigurationLanceur
{
    /// <summary>Dossier partagé du serveur, par exemple \\SERVEUR\FgTransports.</summary>
    public string Partage { get; set; } = "";

    public static string DossierLocalParDefaut =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FgTransports", "versions");
}
