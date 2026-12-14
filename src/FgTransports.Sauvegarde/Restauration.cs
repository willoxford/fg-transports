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
        // Les rôles (fg_proprietaire, fg_app, fg_sauvegarde) doivent exister avant la restauration.
        await using (var cnx = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(admin.ConnectionString) { Database = nomBaseCible }.ConnectionString))
        {
            await cnx.OpenAsync(ct);
            await using var cmd = new NpgsqlCommand($"""
                do $$ begin
                  if not exists (select from pg_roles where rolname = '{Migrateur.RoleProprietaire}') then create role {Migrateur.RoleProprietaire} nologin; end if;
                  if not exists (select from pg_roles where rolname = '{Migrateur.RoleApplication}') then create role {Migrateur.RoleApplication} login; end if;
                  if not exists (select from pg_roles where rolname = '{Migrateur.RoleSauvegarde}') then create role {Migrateur.RoleSauvegarde} login bypassrls; end if;
                end $$;
                """, cnx);
            await cmd.ExecuteNonQueryAsync(ct);
        }

        var pgRestore = OutilsPostgres.Trouver("pg_restore", dossierBinPostgres);
        var (code, _, erreurs) = await OutilsPostgres.ExecuterAsync(pgRestore,
            ["--exit-on-error", "--host", admin.Host ?? "localhost", "--port", admin.Port.ToString(CultureInfo.InvariantCulture),
             "--username", admin.Username ?? "postgres", "--dbname", nomBaseCible, "--no-password", fichier],
            admin.Password, ct);
        if (code != 0) throw new InvalidOperationException($"La restauration a échoué : {erreurs.Trim()}");
        // Le réglage « heure de Paris » de la base n'est pas dans la sauvegarde : on le remet.
        await using (var cnx = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(admin.ConnectionString) { Database = nomBaseCible }.ConnectionString))
        {
            await cnx.OpenAsync(ct);
            await using var tz = new NpgsqlCommand($"alter database \"{nomBaseCible.Replace("\"", "\"\"")}\" set timezone = 'Europe/Paris'", cnx);
            await tz.ExecuteNonQueryAsync(ct);
        }
        return $"Sauvegarde restaurée dans la base {nomBaseCible}.";
    }
}
