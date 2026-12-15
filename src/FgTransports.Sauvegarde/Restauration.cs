using System.Globalization;
using FgTransports.Donnees.Installation;
using Npgsql;

namespace FgTransports.Sauvegarde;

/// <summary>
/// Restaure une sauvegarde dans une base neuve. On ne restaure jamais par-dessus la base en service :
/// on restaure à côté, on vérifie, puis on bascule (voir docs/exploitation.md).
/// </summary>
public static class Restauration
{
    public static async Task<string> RestaurerAsync(string fichier, string chaineAdminServeur, string nomBaseCible,
        string? dossierBinPostgres, CancellationToken ct = default)
    {
        if (!File.Exists(fichier)) throw new FileNotFoundException("Sauvegarde introuvable.", fichier);
        var admin = new NpgsqlConnectionStringBuilder(chaineAdminServeur);
        await using (var cnx = new NpgsqlConnection(admin.ConnectionString))
        {
            await cnx.OpenAsync(ct);
            await using var existe = new NpgsqlCommand("select 1 from pg_database where datname = @n", cnx);
            existe.Parameters.AddWithValue("n", nomBaseCible);
            if (await existe.ExecuteScalarAsync(ct) is not null)
                throw new InvalidOperationException($"La base {nomBaseCible} existe déjà : choisissez un autre nom pour restaurer à côté.");
        }
        await Migrateur.CreerBaseSiAbsenteAsync(admin.ConnectionString, nomBaseCible, ct);
        // Les rôles (fg_proprietaire, fg_app, fg_sauvegarde) doivent exister avant la restauration, qui se fait avec le
        // rôle propriétaire et non le super-administrateur (SEC-019).
        await using (var cnx = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(admin.ConnectionString) { Database = nomBaseCible }.ConnectionString))
        {
            await cnx.OpenAsync(ct);
            await RestaurationSure.PreparerAsync(cnx, ct);
        }

        var cibleCnx = new NpgsqlConnectionStringBuilder(admin.ConnectionString) { Database = nomBaseCible }.ConnectionString;
        try
        {
            var pgRestore = OutilsPostgres.Trouver("pg_restore", dossierBinPostgres);
            var (code, _, erreurs) = await OutilsPostgres.ExecuterAsync(pgRestore,
                ["--exit-on-error", "--host", admin.Host ?? "localhost", "--port", admin.Port.ToString(CultureInfo.InvariantCulture),
                 "--username", admin.Username ?? "postgres", "--dbname", nomBaseCible, "--no-password", .. RestaurationSure.ArgumentsPgRestore, fichier],
                admin.Password, ct);
            if (code != 0) throw new InvalidOperationException($"La restauration a échoué : {erreurs.Trim()}");
            // Ce qui n'est pas dans la sauvegarde (droits du rôle de sauvegarde, connexion à la base, heure de Paris) : on le remet.
            await using var cnx = new NpgsqlConnection(cibleCnx);
            await cnx.OpenAsync(ct);
            await RestaurationSure.VerifierAsync(cnx, ct);
            await Migrateur.AmorcerAsync(cnx, ct);
        }
        catch
        {
            // Restauration ratée ou refusée : la base à moitié remise ne reste pas sur le serveur (ni son droit CREATE).
            // (Elle n'existait pas avant : vérifié plus haut.)
            try
            {
                NpgsqlConnection.ClearAllPools();
                await using var cnx = new NpgsqlConnection(admin.ConnectionString);
                await cnx.OpenAsync(CancellationToken.None);
                await using var sup = new NpgsqlCommand($"drop database if exists \"{nomBaseCible.Replace("\"", "\"\"")}\" with (force)", cnx);
                await sup.ExecuteNonQueryAsync(CancellationToken.None);
            }
            catch (NpgsqlException) { /* l'erreur d'origine est plus utile */ }
            throw;
        }
        return $"Sauvegarde restaurée dans la base {nomBaseCible}.";
    }
}
