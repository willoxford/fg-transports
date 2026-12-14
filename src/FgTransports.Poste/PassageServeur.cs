using FgTransports.Donnees;
using FgTransports.MiseAJour;
using Npgsql;

namespace FgTransports.Poste;

/// <summary>
/// Action refusée parce que ce PC utilise la base du serveur : sauvegarder, restaurer, réinitialiser ou revenir
/// à une version précédente se font alors sur le serveur, pas depuis le PC.
/// </summary>
public sealed class ModeServeurException(string message) : InvalidOperationException(message);

/// <summary>Résultat de la vérification du dossier partagé du serveur, avant le passage au serveur.</summary>
public sealed record VerificationPartage(string Chemin, ParametresConnexion? Connexion, string? VersionServeur, IReadOnlyList<string> Problemes)
{
    public bool Valide => Problemes.Count == 0;
}

/// <summary>
/// Passage du PC de test au serveur (§3 bis : « un seul réglage »). Le réglage est le chemin du dossier partagé
/// du serveur, rangé dans installation.json (<see cref="EtatInstallation.PartageServeur"/>). Tout le reste en découle :
/// le logiciel se lance avec connexion.json du partage et la version publiée sur le serveur, « Mettre à jour » publie
/// sur le serveur, et les actions propres à la base de test (sauvegarder, restaurer, réinitialiser, revenir) sont refusées.
/// Rien n'est jamais copié de ce PC vers le serveur (en particulier pas installation.json, qui contient les mots de
/// passe de la base de test).
/// </summary>
public static class PassageServeur
{
    public const string FichierConnexion = "connexion.json";

    /// <summary>Enlève espaces, guillemets (copier-coller depuis l'explorateur) et séparateur final.</summary>
    public static string NormaliserChemin(string? chemin)
    {
        var c = (chemin ?? "").Trim().Trim('"').Trim();
        while (c.Length > 3 && (c.EndsWith('\\') || c.EndsWith('/'))) c = c[..^1];
        return c;
    }

    /// <summary>
    /// Vérifie que le dossier indiqué est bien le partage d'un serveur FG Transports installé : il est accessible,
    /// il contient connexion.json (vers une base qui n'est pas ce PC) et une version active du logiciel.
    /// </summary>
    public static VerificationPartage VerifierPartage(string? chemin, InstallationLocale inst)
    {
        var partage = NormaliserChemin(chemin);
        var problemes = new List<string>();
        if (partage.Length == 0)
            return new VerificationPartage(partage, null, null, ["Indiquez le dossier partagé du serveur (par exemple \\\\serveur\\FgTransports)."]);
        if (!Path.IsPathRooted(partage))
            return new VerificationPartage(partage, null, null, [$"« {partage} » n'est pas un chemin complet. Indiquez par exemple \\\\serveur\\FgTransports."]);

        string complet;
        try { complet = Path.GetFullPath(partage); }
        catch (Exception ex) { return new VerificationPartage(partage, null, null, [$"Chemin invalide : {ex.Message}"]); }
        if (EstDans(complet, inst.Racine))
            return new VerificationPartage(partage, null, null, ["Ce dossier fait partie de l'installation de test de ce PC : indiquez le dossier partagé du serveur."]);

        bool existe;
        try { existe = Directory.Exists(complet); } catch { existe = false; }
        if (!existe)
            return new VerificationPartage(partage, null, null,
                [$"Le dossier {partage} est introuvable ou inaccessible depuis ce PC. Vérifiez le réseau (ou le VPN pour l'agence Nord) " +
                 "et que le serveur est bien installé."]);

        ParametresConnexion? cnx = null;
        var fichier = Path.Combine(complet, FichierConnexion);
        try
        {
            if (!File.Exists(fichier)) problemes.Add($"Le dossier {partage} ne contient pas {FichierConnexion} : le serveur n'est pas installé (ou ce n'est pas le bon dossier).");
            else cnx = ParametresConnexion.Lire(fichier);
        }
        catch (Exception ex) { problemes.Add($"{FichierConnexion} est illisible : {ex.Message}"); }
        if (cnx is not null && ParametresConnexion.EstHoteLocal(cnx.Hote))
            problemes.Add($"{FichierConnexion} désigne une base « {cnx.Hote} » (le PC lui-même) : ce n'est pas la base d'un serveur joignable par les postes.");

        string? version = null;
        try { version = GestionnaireVersions.LireEtat(complet)?.Actuelle; } catch { /* signalé ci-dessous */ }
        if (string.IsNullOrWhiteSpace(version))
            problemes.Add("Aucune version du logiciel n'est active sur le serveur (dossier « versions ») : l'installation du serveur n'est pas terminée.");

        return new VerificationPartage(partage, cnx, version, problemes);
    }

    private static bool EstDans(string chemin, string dossier)
    {
        var a = chemin.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        var b = Path.GetFullPath(dossier).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        return a.StartsWith(b, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    /// <summary>
    /// Connexion d'administration à la base du serveur (mise à jour de la structure lors d'une publication) :
    /// même serveur, même base, même chiffrement que les postes, avec le compte administrateur de PostgreSQL.
    /// Le mot de passe est demandé à chaque publication et n'est jamais enregistré.
    /// </summary>
    public static string ChaineAdminServeur(ParametresConnexion postes, string utilisateur, string motDePasse)
    {
        if (string.IsNullOrWhiteSpace(motDePasse)) throw new ArgumentException("Le mot de passe de l'administrateur de la base est obligatoire.", nameof(motDePasse));
        var b = postes.Constructeur("FG Transports - publication");
        b.Username = string.IsNullOrWhiteSpace(utilisateur) ? "postgres" : utilisateur.Trim();
        b.Password = motDePasse;
        b.Pooling = false;
        b.CommandTimeout = 0;   // une mise à jour de structure peut être longue
        return b.ConnectionString;
    }

    /// <summary>Message affiché quand une action de la base de test est demandée en mode serveur.</summary>
    public static string MessageRefus(string action, string partage)
        => $"« {action} » ne se fait pas depuis ce PC : FG Transports utilise maintenant la base du serveur ({partage}).\n\n" +
           "Les sauvegardes sont faites sur le serveur par le service « FG Transports - Sauvegarde » (réglages dans le logiciel : " +
           "Paramètres > Sauvegardes). Une restauration, ou un retour à une version précédente, se fait sur le serveur " +
           "(voir la documentation d'exploitation).\n\n" +
           "Pour revenir à la base de test de ce PC : double-cliquez sur « Passer au serveur », puis « Revenir à la base de test ».";

    /// <summary>
    /// Sauvegarde de la base du serveur avant une publication : elle est demandée au service de sauvegarde du serveur
    /// (comme le bouton « Sauvegarder maintenant » du logiciel), qui l'écrit sur le disque du serveur. On attend son résultat.
    /// </summary>
    public static async Task<string> DemanderSauvegardeServeurAsync(string chaineAdmin, TimeSpan delai, TimeSpan? intervalle = null,
        CancellationToken ct = default)
    {
        await using var c = new NpgsqlConnection(chaineAdmin);
        await c.OpenAsync(ct);
        long id;
        await using (var cmd = new NpgsqlCommand("insert into fg.sauvegardes (declenchement, statut) values ('MANUELLE', 'EN_ATTENTE') returning id", c))
            id = (long)(await cmd.ExecuteScalarAsync(ct))!;
        var fin = DateTime.UtcNow + delai;
        while (true)
        {
            await using (var cmd = new NpgsqlCommand("select statut, fichier, message from fg.sauvegardes where id = @id", c))
            {
                cmd.Parameters.AddWithValue("id", id);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                if (await r.ReadAsync(ct))
                {
                    var statut = r.GetString(0);
                    if (statut == "REUSSIE") return r.IsDBNull(1) ? "(sauvegarde du serveur)" : r.GetString(1);
                    if (statut == "ECHEC")
                        throw new InvalidOperationException("La sauvegarde de la base du serveur a échoué : rien n'a été changé.\n\nDétail : " +
                                                            (r.IsDBNull(2) ? "" : r.GetString(2)));
                }
            }
            if (DateTime.UtcNow >= fin)
                throw new InvalidOperationException(
                    "Le service de sauvegarde du serveur n'a pas fait la sauvegarde demandée : rien n'a été changé.\n" +
                    "Vérifiez sur le serveur que le service « FG Transports - Sauvegarde » est démarré, puis recommencez.");
            await Task.Delay(intervalle ?? TimeSpan.FromSeconds(3), ct);
        }
    }
}

/// <summary>Ce qu'il faut pour ouvrir le logiciel : le programme, la connexion à utiliser, et le programme à relancer pour une mise à jour.</summary>
public sealed record Lancement(string Programme, string FichierConnexion, string? Avertissement, bool ModeServeur);
