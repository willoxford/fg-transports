using System.Globalization;
using Dapper;
using FgTransports.Domaine.Systeme;
using FgTransports.Donnees;
using Npgsql;

namespace FgTransports.Sauvegarde;

/// <summary>Réglages du service, lus dans fgsauvegarde.json à côté du programme (jamais dans le dépôt de code).</summary>
public sealed class ConfigurationService
{
    public ParametresConnexion Connexion { get; set; } = new() { Utilisateur = "fg_sauvegarde" };
    /// <summary>Dossier des programmes PostgreSQL (pg_dump). Vide = recherche automatique.</summary>
    public string? DossierBinPostgres { get; set; }
    /// <summary>
    /// Dossier des documents joints, recopié avec chaque sauvegarde. Ne sert que de secours : le dossier qui fait foi est
    /// celui réglé dans la base (paramètre « documents.dossier », le même que lit le logiciel).
    /// </summary>
    public string? DossierDocuments { get; set; }
    /// <summary>Au redémarrage du serveur, on ne rattrape pas une sauvegarde manquée plus vieille que ce délai.</summary>
    public int RattrapageHeures { get; set; } = 6;
}

public sealed record ResultatSauvegarde(bool Reussie, string? Fichier, long Taille, string Message);

/// <summary>
/// Fait une sauvegarde complète de la base avec pg_dump. pg_dump lit une photo cohérente de la base
/// sans rien bloquer : les utilisateurs continuent à travailler pendant la sauvegarde.
/// </summary>
public sealed class MoteurSauvegarde(ConfigurationService config)
{
    public const string PrefixeFichier = "fgtransports_";

    private NpgsqlConnection Connexion() => new(config.Connexion.ChaineConnexion("FG Sauvegarde"));

    /// <summary>
    /// Données qui ne partent jamais dans une sauvegarde (audit du 18/12/2026) : les sessions ouvertes, les verrous et
    /// les échecs de connexion (une copie volée ne doit pas permettre de reprendre une session), et les tables qui notent
    /// les transactions en cours (restaurées ailleurs, elles bloquaient l'émission des factures).
    /// </summary>
    public static readonly IReadOnlyList<string> TablesSansDonnees =
    [
        "--exclude-table-data=fg.sessions", "--exclude-table-data=fg.verrous", "--exclude-table-data=fg.echecs_connexion",
        "--exclude-table-data=fg.facturation_transactions", "--exclude-table-data=fg.fusion_transactions",
        "--exclude-table-data=fg.reprise_transactions",
    ];

    /// <summary>Exécute une sauvegarde et note le résultat en base. <paramref name="demandeId"/> = demande manuelle à traiter.</summary>
    public async Task<ResultatSauvegarde> ExecuterAsync(string declenchement, long? demandeId, CancellationToken ct)
    {
        await using var cnx = Connexion();
        await cnx.OpenAsync(ct);
        var p = await cnx.QuerySingleAsync<(string? Dossier, string? DossierCopie, int RetentionJours)>(
            "select dossier, dossier_copie, retention_jours from fg.sauvegarde_parametres where id = 1");

        long id;
        if (demandeId is { } d)
        {
            id = d;
            await cnx.ExecuteAsync("update fg.sauvegardes set statut = 'EN_COURS', debut = now() where id = @id", new { id });
        }
        else
        {
            id = await cnx.ExecuteScalarAsync<long>(
                "insert into fg.sauvegardes (declenchement, statut, debut) values (@declenchement, 'EN_COURS', now()) returning id", new { declenchement });
        }

        var documentsBase = await cnx.ExecuteScalarAsync<string?>("select valeur from fg.parametres where cle = 'documents.dossier'");
        var documents = ChoisirDossierDocuments(documentsBase, config.DossierDocuments, Directory.Exists);

        ResultatSauvegarde r;
        try
        {
            r = await SauvegarderAsync(p.Dossier, p.DossierCopie, p.RetentionJours, ct, documents);
        }
        catch (Exception ex)
        {
            r = new ResultatSauvegarde(false, null, 0, ex.Message);
        }

        await cnx.ExecuteAsync(
            "update fg.sauvegardes set statut = @statut, fin = now(), fichier = @fichier, taille_octets = @taille, message = @message, copie_statut = @copie where id = @id",
            new
            {
                id,
                statut = r.Reussie ? "REUSSIE" : "ECHEC",
                fichier = r.Fichier,
                taille = r.Taille,
                message = r.Message,
                copie = string.IsNullOrWhiteSpace(p.DossierCopie) ? null : r.Reussie ? "OK" : "NON FAITE",
            });
        return r;
    }

    /// <summary>
    /// Le dossier des documents à recopier : celui réglé dans la base (comme le logiciel), sinon celui de fgsauvegarde.json
    /// (base vide, ou chemin réseau que le service ne voit pas, par exemple le partage vu depuis le serveur lui-même).
    /// </summary>
    public static string? ChoisirDossierDocuments(string? dossierBase, string? dossierConfiguration, Func<string, bool> existe)
    {
        if (!string.IsNullOrWhiteSpace(dossierBase))
        {
            try { if (existe(dossierBase)) return dossierBase; }
            catch { /* chemin réseau injoignable : on prend le dossier de secours */ }
        }
        return string.IsNullOrWhiteSpace(dossierConfiguration) ? null : dossierConfiguration;
    }

    /// <param name="dossierDocuments">Dossier des documents à recopier ; par défaut celui de la configuration du service.</param>
    public async Task<ResultatSauvegarde> SauvegarderAsync(string? dossier, string? dossierCopie, int retentionJours, CancellationToken ct,
        string? dossierDocuments = null)
    {
        var documents = dossierDocuments ?? config.DossierDocuments;
        if (string.IsNullOrWhiteSpace(dossier))
            return new ResultatSauvegarde(false, null, 0, "Le dossier de sauvegarde n'est pas réglé (Paramètres > Sauvegardes).");
        Directory.CreateDirectory(dossier);
        var nom = PrefixeFichier + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".dump";
        var chemin = Path.Combine(dossier, nom);
        // Deux sauvegardes dans la même seconde (manuelle puis planifiée) : la seconde prend un numéro, rien n'échoue.
        for (var n = 2; File.Exists(chemin) || File.Exists(chemin + ".encours"); n++)
            chemin = Path.Combine(dossier, Path.GetFileNameWithoutExtension(nom) + $"-{n}.dump");
        var temporaire = chemin + ".encours";

        var c = config.Connexion;
        var pgDump = OutilsPostgres.Trouver("pg_dump", config.DossierBinPostgres);
        var (code, _, erreurs) = await OutilsPostgres.ExecuterAsync(pgDump,
            ["--format=custom", "--compress=6", "--host", c.Hote, "--port", c.Port.ToString(CultureInfo.InvariantCulture),
             "--username", c.Utilisateur, "--dbname", c.Base, "--file", temporaire, "--no-password", .. MoteurSauvegarde.TablesSansDonnees],
            c.MotDePasse, ct);
        if (code != 0)
        {
            TryDelete(temporaire);
            return new ResultatSauvegarde(false, null, 0, $"pg_dump a échoué (code {code}) : {erreurs.Trim()}");
        }

        // Contrôle : le fichier doit pouvoir être relu par pg_restore.
        var pgRestore = OutilsPostgres.Trouver("pg_restore", config.DossierBinPostgres);
        var (codeListe, liste, erreursListe) = await OutilsPostgres.ExecuterAsync(pgRestore, ["--list", temporaire], null, ct);
        if (codeListe != 0 || !liste.Contains("TABLE DATA fg tiers", StringComparison.Ordinal))
        {
            TryDelete(temporaire);
            return new ResultatSauvegarde(false, null, 0, $"Le fichier de sauvegarde est illisible : {erreursListe.Trim()}");
        }
        File.Move(temporaire, chemin);
        var taille = new FileInfo(chemin).Length;

        var messages = new List<string> { "Sauvegarde de la base terminée." };
        if (!string.IsNullOrWhiteSpace(documents) && Directory.Exists(documents))
        {
            var n = CopierNouveauxFichiers(documents, Path.Combine(dossier, "documents"));
            messages.Add($"{n} nouveau(x) document(s) recopié(s).");
        }

        var reussie = true;
        if (!string.IsNullOrWhiteSpace(dossierCopie))
        {
            try
            {
                Directory.CreateDirectory(dossierCopie);
                File.Copy(chemin, Path.Combine(dossierCopie, Path.GetFileName(chemin)), overwrite: true);
                if (!string.IsNullOrWhiteSpace(documents) && Directory.Exists(documents))
                    CopierNouveauxFichiers(documents, Path.Combine(dossierCopie, "documents"));
                Purger(dossierCopie, retentionJours);
                messages.Add("Copie de sécurité faite.");
            }
            catch (Exception ex)
            {
                reussie = false;
                messages.Add($"ÉCHEC de la copie vers {dossierCopie} : {ex.Message}");
            }
        }
        var purges = Purger(dossier, retentionJours);
        if (purges > 0) messages.Add($"{purges} ancienne(s) sauvegarde(s) supprimée(s) (plus de {retentionJours} jours).");
        return new ResultatSauvegarde(reussie, chemin, taille, string.Join(" ", messages));
    }

    /// <summary>
    /// Supprime les sauvegardes programmées plus anciennes que la durée de conservation. Garde toujours les 3 plus récentes.
    /// Les copies de sécurité nommées (« avant restauration », « avant retour… », manuelles) ne sont jamais supprimées.
    /// </summary>
    public static int Purger(string dossier, int retentionJours)
    {
        var limite = DateTime.Now.AddDays(-retentionJours);
        var fichiers = new DirectoryInfo(dossier).GetFiles(PrefixeFichier + "*.dump")
            .Where(f => System.Text.RegularExpressions.Regex.IsMatch(f.Name, "^" + PrefixeFichier + @"\d{8}_\d{6}(-\d+)?\.dump$"))
            .OrderByDescending(f => f.Name).ToList();
        var n = 0;
        foreach (var f in fichiers.Skip(3).Where(f => f.LastWriteTime < limite))
        {
            f.Delete();
            n++;
        }
        return n;
    }

    /// <summary>Recopie les documents qui n'existent pas encore dans la destination (les documents ne changent jamais).</summary>
    public static int CopierNouveauxFichiers(string source, string destination)
    {
        var n = 0;
        foreach (var f in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var cible = Path.Combine(destination, Path.GetRelativePath(source, f));
            if (File.Exists(cible)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(cible)!);
            File.Copy(f, cible);
            n++;
        }
        return n;
    }

    private static void TryDelete(string f) { try { File.Delete(f); } catch { } }

    /// <summary>Faut-il lancer une sauvegarde planifiée maintenant ?</summary>
    public async Task<bool> SauvegardePlanifieeDueAsync(DateTime maintenant, CancellationToken ct)
    {
        await using var cnx = Connexion();
        await cnx.OpenAsync(ct);
        var p = await cnx.QuerySingleAsync<(string Horaires, bool Actif)>("select horaires, actif from fg.sauvegarde_parametres where id = 1");
        if (!p.Actif) return false;
        var derniere = await cnx.ExecuteScalarAsync<DateTime?>(
            // Audit du 18/12/2026 : une sauvegarde planifiée en échec sans fichier ne compte pas comme faite ; elle est
            // retentée après 30 minutes (pas en boucle), jusqu'à la fin du délai de rattrapage. Seule la copie a échoué
            // (fichier écrit) : elle compte comme faite.
            "select max(coalesce(debut, cree_le)) from fg.sauvegardes where declenchement = 'PLANIFIEE' " +
            "and (statut <> 'ECHEC' or fichier is not null or coalesce(debut, cree_le) > now() - interval '30 minutes')");
        var planning = PlanningSauvegarde.Lire(p.Horaires, out _);
        return planning.EstDue(maintenant, derniere?.ToLocalTime(), TimeSpan.FromHours(config.RattrapageHeures));
    }

    /// <summary>Demandes de sauvegarde immédiate faites depuis le logiciel.</summary>
    public async Task<IReadOnlyList<long>> DemandesEnAttenteAsync(CancellationToken ct)
    {
        await using var cnx = Connexion();
        await cnx.OpenAsync(ct);
        return (await cnx.QueryAsync<long>("select id from fg.sauvegardes where statut = 'EN_ATTENTE' order by id")).AsList();
    }
}
