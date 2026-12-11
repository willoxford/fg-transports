using FgTransports.Donnees.Installation;
using FgTransports.MiseAJour;
using Npgsql;

namespace FgTransports.Poste;

/// <summary>Une personne encore connectée au logiciel (son poste s'est signalé il y a moins de 3 minutes).</summary>
public sealed record PersonneConnectee(string Nom, string? Machine, DateTime Depuis)
{
    public override string ToString() => $"{Nom}{(string.IsNullOrWhiteSpace(Machine) ? "" : $" ({Machine})")}, connecté depuis {Depuis.ToLocalTime():HH:mm}";
}

/// <summary>Publication refusée : des collègues travaillent encore. La liste dit qui.</summary>
public sealed class PersonnesConnecteesException(IReadOnlyList<PersonneConnectee> personnes)
    : InvalidOperationException("Des personnes sont encore connectées au logiciel :\n" + string.Join("\n", personnes.Select(p => "  • " + p)) +
                                "\n\nUne mise à jour coupe tout le monde : publiez-la le soir, quand plus personne ne travaille.")
{
    public IReadOnlyList<PersonneConnectee> Personnes { get; } = personnes;
}

/// <summary>
/// Publication d'une mise à jour sur le serveur, depuis le PC de l'administrateur (décision du 11/12/2026) :
/// les mises à jour se publient le soir ; le matin, chaque poste est obligé de se mettre à jour avant de se connecter.
/// Ordre des étapes, pour que rien ne soit à moitié fait :
/// 1. on vérifie que personne n'est connecté ;
/// 2. on dépose les fichiers de la nouvelle version sur le serveur (pas encore active) ;
/// 3. on sauvegarde la base ;
/// 4. on met la base à jour ;
/// 5. on active la version et on relève la version minimale : les postes restés ouverts sont déconnectés,
///    et chacun doit se mettre à jour pour se connecter.
/// </summary>
public sealed class PublicationServeur(string chaineAdmin, string partage)
{
    public async Task<IReadOnlyList<PersonneConnectee>> PersonnesConnecteesAsync(CancellationToken ct = default)
    {
        await using var c = new NpgsqlConnection(chaineAdmin);
        await c.OpenAsync(ct);
        await using var cmd = new NpgsqlCommand(
            """
            select btrim(coalesce(u.prenom, '') || ' ' || u.nom), s.machine, s.ouverte_le
              from fg.sessions s join fg.utilisateurs u on u.id = s.utilisateur_id
             where s.fermee_le is null and s.derniere_activite > now() - interval '3 minutes'
             order by s.ouverte_le
            """, c);
        var liste = new List<PersonneConnectee>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
            liste.Add(new PersonneConnectee(r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1), r.GetDateTime(2)));
        return liste;
    }

    /// <param name="dossierLogiciel">Dossier des fichiers du logiciel (FgTransports.Client.exe…).</param>
    /// <param name="malgreConnectes">Vrai seulement si l'administrateur a confirmé qu'il publie malgré les personnes connectées.</param>
    /// <param name="sauvegarder">Copie de sécurité de la base du serveur ; retourne le fichier créé.</param>
    public async Task<string> PublierAsync(string dossierLogiciel, string version, bool malgreConnectes,
        Func<CancellationToken, Task<string>> sauvegarder, IProgress<string>? p = null, CancellationToken ct = default)
    {
        p?.Report("Recherche des personnes connectées…");
        var connectes = await PersonnesConnecteesAsync(ct);
        if (connectes.Count > 0 && !malgreConnectes) throw new PersonnesConnecteesException(connectes);
        if (GestionnaireVersions.LireEtat(partage)?.Actuelle == version)
            throw new InvalidOperationException($"La version {version} est déjà celle du serveur.");

        if (!GestionnaireVersions.VersionsPubliees(partage).Contains(version))
        {
            p?.Report($"Dépôt de la version {version} sur le serveur…");
            GestionnaireVersions.Publier(dossierLogiciel, partage, version);
        }

        p?.Report("Sauvegarde de la base du serveur avant la mise à jour…");
        var sauvegarde = await sauvegarder(ct);

        p?.Report("Mise à jour de la base (les données sont conservées)…");
        try { await Migrateur.MigrerAsync(chaineAdmin, ct); }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                $"La mise à jour de la base a échoué. Les postes restent sur l'ancienne version.\n" +
                $"La sauvegarde faite juste avant est : {sauvegarde}\n\nDétail : {ex.Message}", ex);
        }

        p?.Report("Activation de la nouvelle version pour tous les postes…");
        GestionnaireVersions.Activer(partage, version);
        await using (var c = new NpgsqlConnection(chaineAdmin))
        {
            await c.OpenAsync(ct);
            await using var cmd = new NpgsqlCommand("set role fg_proprietaire; select fg.definir_version_minimale(@v); reset role", c);
            cmd.Parameters.AddWithValue("v", version);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        p?.Report($"Version {version} publiée.");
        return $"La version {version} est publiée sur le serveur. Demain matin, chaque poste proposera « Mettre à jour » à la connexion.\n" +
               $"Sauvegarde faite avant la mise à jour : {sauvegarde}";
    }
}
