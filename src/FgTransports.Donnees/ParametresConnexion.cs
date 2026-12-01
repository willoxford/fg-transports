using System.Text.Json;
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
    /// <summary>Chiffrement de la liaison : Prefer (par défaut), Require, Disable.</summary>
    public string Ssl { get; set; } = "Prefer";
    /// <summary>Dossier partagé où sont rangés les documents joints.</summary>
    public string? DossierDocuments { get; set; }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static ParametresConnexion Lire(string chemin)
        => JsonSerializer.Deserialize<ParametresConnexion>(File.ReadAllText(chemin), Json)
           ?? throw new InvalidDataException($"Fichier de connexion illisible : {chemin}");

    public void Ecrire(string chemin)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(chemin))!);
        File.WriteAllText(chemin, JsonSerializer.Serialize(this, Json));
    }

    public NpgsqlConnectionStringBuilder Constructeur(string? nomApplication = "FG Transports")
        => new()
        {
            Host = Hote,
            Port = Port,
            Database = Base,
            Username = Utilisateur,
            Password = MotDePasse,
            SslMode = Enum.TryParse<SslMode>(Ssl, true, out var m) ? m : SslMode.Prefer,
            ApplicationName = nomApplication,
            Timeout = 10,
            CommandTimeout = 60,
            KeepAlive = 30,
            IncludeErrorDetail = true,
        };

    public string ChaineConnexion(string? nomApplication = "FG Transports") => Constructeur(nomApplication).ConnectionString;
}
