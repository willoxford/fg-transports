using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;

namespace FgTransports.Donnees;

/// <summary>
/// Où trouver la base. Ce fichier (connexion.json) est créé par l'outil d'installation et rangé sur le serveur,
/// jamais dans le dépôt de code.
/// </summary>
public sealed class ParametresConnexion
{
    public string Hote { get; set; } = "localhost";
    public int Port { get; set; } = 5432;
    public string Base { get; set; } = "fgtransports";
    public string Utilisateur { get; set; } = "fg_app";
    public string MotDePasse { get; set; } = "";
    /// <summary>
    /// Chiffrement de la liaison : Prefer (par défaut : chiffré si le serveur le propose, sans vérifier son certificat),
    /// Require, VerifyFull (chiffré ET certificat du serveur vérifié), Disable (base locale de test).
    /// </summary>
    public string Ssl { get; set; } = "Prefer";
    /// <summary>
    /// Certificat racine qui a signé le certificat du serveur PostgreSQL (facultatif). Quand il est indiqué, la liaison
    /// est vérifiée (VerifyFull) : le nom du serveur doit être celui du certificat. Un chemin relatif se lit à partir
    /// du dossier de connexion.json (par exemple « certificat-racine.crt » posé à côté, sur le partage).
    /// </summary>
    public string? CertificatRacine { get; set; }
    /// <summary>Dossier partagé où sont rangés les documents joints.</summary>
    public string? DossierDocuments { get; set; }

    /// <summary>Dossier du fichier connexion.json lu (pour les chemins relatifs) ; non enregistré.</summary>
    [JsonIgnore] public string? DossierFichier { get; set; }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static ParametresConnexion Lire(string chemin)
    {
        var p = JsonSerializer.Deserialize<ParametresConnexion>(File.ReadAllText(chemin), Json)
                ?? throw new InvalidDataException($"Fichier de connexion illisible : {chemin}");
        p.DossierFichier = Path.GetDirectoryName(Path.GetFullPath(chemin));
        return p;
    }

    public void Ecrire(string chemin)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(chemin))!);
        File.WriteAllText(chemin, JsonSerializer.Serialize(this, Json));
    }

    /// <summary>Chemin complet du certificat racine, ou null s'il n'y en a pas.</summary>
    public string? CheminCertificatRacine
        => string.IsNullOrWhiteSpace(CertificatRacine) ? null
           : Path.IsPathRooted(CertificatRacine) || DossierFichier is null ? CertificatRacine
           : Path.Combine(DossierFichier, CertificatRacine);

    /// <summary>
    /// Mode de chiffrement réellement utilisé : avec un certificat racine, toujours une vérification complète
    /// (sauf si « Disable » a été demandé explicitement) ; sinon le réglage Ssl (Prefer par défaut).
    /// </summary>
    public SslMode ModeSsl()
    {
        var demande = Enum.TryParse<SslMode>(Ssl, true, out var m) ? m : SslMode.Prefer;
        if (CheminCertificatRacine is null || demande == SslMode.Disable) return demande;
        return demande == SslMode.VerifyCA ? SslMode.VerifyCA : SslMode.VerifyFull;
    }

    public NpgsqlConnectionStringBuilder Constructeur(string? nomApplication = "FG Transports")
    {
        var b = new NpgsqlConnectionStringBuilder
        {
            Host = Hote,
            Port = Port,
            Database = Base,
            Username = Utilisateur,
            Password = MotDePasse,
            SslMode = ModeSsl(),
            ApplicationName = nomApplication,
            Timeout = 10,
            CommandTimeout = 60,
            KeepAlive = 30,
            IncludeErrorDetail = true,
            // Heure de Paris sur chaque connexion, quel que soit le réglage du serveur ou de la base (restauration,
            // serveur réglé en UTC…) : « aujourd'hui » de la base est le même que celui des postes.
            Timezone = "Europe/Paris",
            // Le serveur n'utilise pas Kerberos : depuis Npgsql 9, sans ce réglage, chaque nouvelle connexion d'un PC du
            // domaine Windows tenterait d'abord une négociation Kerberos inutile.
            GssEncryptionMode = GssEncryptionMode.Disable,
        };
        if (CheminCertificatRacine is { } racine && b.SslMode is SslMode.VerifyCA or SslMode.VerifyFull) b.RootCertificate = racine;
        return b;
    }

    public string ChaineConnexion(string? nomApplication = "FG Transports") => Constructeur(nomApplication).ConnectionString;

    /// <summary>Vrai si ce nom désigne le PC lui-même (base joignable seulement depuis ce PC).</summary>
    public static bool EstHoteLocal(string? hote)
    {
        if (string.IsNullOrWhiteSpace(hote)) return true;
        var h = hote.Trim().TrimStart('[').TrimEnd(']');
        if (h.Equals("localhost", StringComparison.OrdinalIgnoreCase) || h.Equals("localhost.", StringComparison.OrdinalIgnoreCase)) return true;
        return IPAddress.TryParse(h, out var ip) && IPAddress.IsLoopback(ip);
    }

    /// <summary>
    /// Chemin réseau d'un dossier du partage, tel que les postes le voient : \\hote\partage\sous-dossier.
    /// </summary>
    public static string CheminReseau(string hotePostes, string nomPartage, string? sousDossier = null)
    {
        var hote = (hotePostes ?? "").Trim().Trim('\\', '/');
        var nom = (nomPartage ?? "").Trim().Trim('\\', '/');
        if (hote.Length == 0 || hote.IndexOfAny(['\\', '/', ' ']) >= 0) throw new ArgumentException("Nom du serveur invalide.", nameof(hotePostes));
        if (nom.Length == 0 || nom.IndexOfAny(['\\', '/']) >= 0) throw new ArgumentException("Nom du partage invalide.", nameof(nomPartage));
        var chemin = $@"\\{hote}\{nom}";
        return string.IsNullOrWhiteSpace(sousDossier) ? chemin : chemin + @"\" + sousDossier.Trim().Trim('\\', '/');
    }
}
