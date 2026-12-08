using Microsoft.Data.SqlClient;

namespace FgTransports.Reprise;

/// <summary>
/// Où lire Winfret. Saisi sur le poste de l'administrateur et rangé chiffré sur ce poste seulement :
/// jamais dans le dépôt de code, jamais dans la base FG Transports.
/// </summary>
public sealed class ConnexionWinfret
{
    public string Serveur { get; set; } = "";
    public string Base { get; set; } = "MAZZA_V6";
    public string Utilisateur { get; set; } = "";
    public string MotDePasse { get; set; } = "";
    /// <summary>Connexion Windows (compte de la session) au lieu d'un identifiant SQL.</summary>
    public bool AuthentificationWindows { get; set; }
    /// <summary>Accepter le certificat du serveur sans vérification (serveur interne sans certificat officiel).</summary>
    public bool FaireConfianceAuCertificat { get; set; } = true;

    public bool EstComplete => !string.IsNullOrWhiteSpace(Serveur) && !string.IsNullOrWhiteSpace(Base)
                               && (AuthentificationWindows || !string.IsNullOrWhiteSpace(Utilisateur));

    public string ChaineConnexion() => new SqlConnectionStringBuilder
    {
        DataSource = Serveur.Trim(),
        InitialCatalog = Base.Trim(),
        IntegratedSecurity = AuthentificationWindows,
        UserID = AuthentificationWindows ? "" : Utilisateur.Trim(),
        Password = AuthentificationWindows ? "" : MotDePasse,
        ApplicationIntent = ApplicationIntent.ReadOnly,
        ApplicationName = "FG Transports - reprise (lecture seule)",
        Encrypt = SqlConnectionEncryptOption.Optional,
        TrustServerCertificate = FaireConfianceAuCertificat,
        ConnectTimeout = 15,
        Pooling = false,
    }.ConnectionString;
}
