using System.Security.Cryptography;
using System.Text.Json;

namespace FgTransports.Poste;

/// <summary>
/// Où se trouve chaque chose dans le dossier de test (par exemple C:\FG-Transports-Test).
/// Tout est dans ce seul dossier : supprimer le dossier supprime tout.
/// </summary>
public sealed class InstallationLocale(string racine)
{
    public const string NomBase = "fgtransports";
    public const string DossierParDefautWindows = @"C:\FG-Transports-Test";

    public string Racine { get; } = Path.GetFullPath(racine);
    public string DossierPostgres => Path.Combine(Racine, "systeme", "pgsql");
    public string DossierBinPostgres => Path.Combine(DossierPostgres, "bin");
    public string DossierDonnees => Path.Combine(Racine, "systeme", "base");
    public string DossierJournaux => Path.Combine(Racine, "systeme", "journaux");
    public string DossierVersions => Path.Combine(Racine, "systeme", "versions");
    public string DossierOutils => Path.Combine(Racine, "systeme", "outils");
    public string DossierOutilsPrecedents => Path.Combine(Racine, "systeme", "outils-precedents");
    public string DossierConfig => Path.Combine(Racine, "systeme", "config");
    public string DossierSauvegardes => Path.Combine(Racine, "Sauvegardes");
    public string DossierSauvegardesMisesAJour => Path.Combine(DossierSauvegardes, "Avant mises a jour");
    public string DossierDocuments => Path.Combine(Racine, "systeme", "documents");
    /// <summary>En mode serveur : copie locale de la version du logiciel publiée sur le serveur (comme sur les autres postes).</summary>
    public string DossierVersionsServeur => Path.Combine(Racine, "systeme", "versions-serveur");
    public string FichierEtat => Path.Combine(DossierConfig, "installation.json");
    public string FichierConnexion => Path.Combine(DossierConfig, "connexion.json");
    public string FichierConfigSauvegarde => Path.Combine(DossierConfig, "fgsauvegarde.json");
    public string JournalPostgres => Path.Combine(DossierJournaux, "postgres.log");
    public string JournalOutils => Path.Combine(DossierJournaux, "outils.log");

    public string DossierVersion(string version) => Path.Combine(DossierVersions, version);
    public string ProgrammeClient(string version) => Path.Combine(DossierVersion(version), "FgTransports.Client.exe");

    public bool EstInstallee => File.Exists(FichierEtat);

    public EtatInstallation LireEtat()
        => JsonSerializer.Deserialize<EtatInstallation>(File.ReadAllText(FichierEtat))
           ?? throw new InvalidDataException("Fichier d'installation illisible.");

    public void EcrireEtat(EtatInstallation etat)
    {
        Directory.CreateDirectory(DossierConfig);
        var tmp = FichierEtat + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(etat, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, FichierEtat, overwrite: true);
    }

    public void Noter(string message)
    {
        try
        {
            Directory.CreateDirectory(DossierJournaux);
            File.AppendAllText(JournalOutils, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
        }
        catch { /* le journal n'est jamais bloquant */ }
    }

    public static string MotDePasseAleatoire()
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";
        return new string(Enumerable.Range(0, 28).Select(_ => alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)]).ToArray());
    }

    /// <summary>Le dossier de l'installation qui contient ce programme, s'il y en a une (outils installés).</summary>
    public static InstallationLocale? DepuisProgramme(string cheminProgramme)
    {
        // systeme\outils\FgPoste.exe → racine = deux niveaux au-dessus de « outils »
        var dossier = Path.GetDirectoryName(cheminProgramme);
        if (dossier is null) return null;
        var parent = Directory.GetParent(dossier)?.Parent?.FullName;
        if (parent is null) return null;
        var i = new InstallationLocale(parent);
        return i.EstInstallee ? i : null;
    }
}

/// <summary>Ce qui est installé (fichier systeme\config\installation.json).</summary>
public sealed class EtatInstallation
{
    public int Port { get; set; }
    public string MotDePasseAdmin { get; set; } = "";
    public string MotDePasseApp { get; set; } = "";
    public string MotDePasseSauvegarde { get; set; } = "";
    public string VersionActuelle { get; set; } = "";
    public string? VersionPrecedente { get; set; }
    /// <summary>Sauvegarde faite juste avant la dernière mise à jour : sert à revenir en arrière.</summary>
    public string? SauvegardeAvantMiseAJour { get; set; }
    public DateTime? DateMiseAJour { get; set; }
    public DateTime InstalleeLe { get; set; }
    /// <summary>Mise à jour commencée et pas encore terminée (version visée) : à réparer au prochain lancement.</summary>
    public string? MiseAJourEnCours { get; set; }
    public string? SauvegardeMiseAJourEnCours { get; set; }
    /// <summary>Les outils (FgPoste) ont été remplacés pendant la mise à jour en cours : à remettre si elle est défaite.</summary>
    public bool OutilsRemplacesMiseAJour { get; set; }

    /// <summary>
    /// LE réglage du passage au serveur : le dossier partagé du serveur (par exemple \\serveur\FgTransports).
    /// Vide = mode local (base de test de ce PC). Il n'est rempli que par « Passer au serveur », après vérification
    /// du partage et confirmation : jamais tout seul. Le vider ramène au mode local.
    /// </summary>
    public string? PartageServeur { get; set; }
    /// <summary>Date du passage au serveur (pour l'affichage).</summary>
    public DateTime? ServeurDepuis { get; set; }

    /// <summary>Vrai quand ce PC utilise la base du serveur au lieu de sa base de test.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool ModeServeur => !string.IsNullOrWhiteSpace(PartageServeur);
}
