using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Npgsql;

namespace FgTransports.Donnees.Installation;

public sealed record MigrationAppliquee(int Numero, string Nom);

/// <summary>
/// Crée et met à jour la structure de la base. Chaque fichier Migrations/NNNN_nom.sql est appliqué une seule fois,
/// dans l'ordre, dans une transaction. Le tout est fait par un compte administrateur de PostgreSQL
/// (outil d'installation), jamais par le logiciel des postes.
/// </summary>
public static class Migrateur
{
    public const string RoleProprietaire = "fg_proprietaire";
    public const string RoleApplication = "fg_app";
    public const string RoleSauvegarde = "fg_sauvegarde";

    /// <summary>Crée la base si elle n'existe pas. <paramref name="chaineAdmin"/> pointe sur la base « postgres ».</summary>
    public static async Task CreerBaseSiAbsenteAsync(string chaineAdmin, string nomBase, CancellationToken ct = default)
    {
        await using var cnx = new NpgsqlConnection(chaineAdmin);
        await cnx.OpenAsync(ct);
        await using var existe = new NpgsqlCommand("select 1 from pg_database where datname = @n", cnx);
        existe.Parameters.AddWithValue("n", nomBase);
        if (await existe.ExecuteScalarAsync(ct) is not null) return;
        await using var creer = new NpgsqlCommand($"create database {QuoteIdent(nomBase)} encoding 'UTF8' template template0", cnx);
        await creer.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Crée les rôles, schémas et extensions. Sans effet s'ils existent déjà.</summary>
    // Les rôles sont communs à tout le serveur PostgreSQL : deux bases amorcées en même temps par ce programme
    // (essais automatiques, installation) modifieraient les mêmes rôles au même instant. On les fait l'une après l'autre.
    private static readonly SemaphoreSlim AmorcageEnCours = new(1, 1);

    public static async Task AmorcerAsync(NpgsqlConnection cnx, CancellationToken ct = default)
    {
        var sql = $"""
            do $$ begin
              if not exists (select from pg_roles where rolname = '{RoleProprietaire}') then create role {RoleProprietaire} nologin; end if;
              if not exists (select from pg_roles where rolname = '{RoleApplication}') then create role {RoleApplication} login; end if;
              if not exists (select from pg_roles where rolname = '{RoleSauvegarde}') then create role {RoleSauvegarde} login; end if;
            end $$;
            do $$ begin
              if not (select rolbypassrls from pg_roles where rolname = '{RoleSauvegarde}') then alter role {RoleSauvegarde} bypassrls; end if;
            end $$;
            grant pg_read_all_data to {RoleSauvegarde};
            grant {RoleProprietaire} to current_user;
            create schema if not exists ext authorization {RoleProprietaire};
            create extension if not exists pgcrypto schema ext;
            create extension if not exists pg_trgm schema ext;
            create extension if not exists unaccent schema ext;
            create schema if not exists fg authorization {RoleProprietaire};
            grant usage on schema fg, ext to {RoleApplication}, {RoleSauvegarde};
            alter default privileges for role {RoleProprietaire} in schema fg revoke execute on functions from public;
            revoke all on database {QuoteIdent(cnx.Database)} from public;
            grant connect, temporary on database {QuoteIdent(cnx.Database)} to {RoleApplication}, {RoleSauvegarde}, {RoleProprietaire};
            alter database {QuoteIdent(cnx.Database)} set timezone = 'Europe/Paris';
            create table if not exists fg.migrations (
              numero int primary key,
              nom text not null,
              empreinte text not null,
              appliquee_le timestamptz not null default now());
            alter table fg.migrations owner to {RoleProprietaire};
            grant select on fg.migrations to {RoleApplication}, {RoleSauvegarde};
            """;
        await AmorcageEnCours.WaitAsync(ct);
        try
        {
            // Un autre programme peut créer le même rôle au même instant (« existe déjà ») : tout est idempotent, on recommence.
            for (var essai = 1; ; essai++)
            {
                try
                {
                    await using var cmd = new NpgsqlCommand(sql, cnx);
                    await cmd.ExecuteNonQueryAsync(ct);
                    return;
                }
                catch (PostgresException e) when (essai < 5 && e.SqlState is "23505" or "42710")
                {
                    await Task.Delay(200 * essai, ct);
                }
            }
        }
        finally { AmorcageEnCours.Release(); }
    }

    public static IReadOnlyList<(int Numero, string Nom, string Sql)> MigrationsDisponibles()
    {
        var asm = Assembly.GetExecutingAssembly();
        var liste = new List<(int, string, string)>();
        foreach (var res in asm.GetManifestResourceNames().Where(n => n.EndsWith(".sql", StringComparison.Ordinal)))
        {
            // Nom de ressource : FgTransports.Donnees.Migrations.0001_socle.sql
            var fichier = res.Split('.')[^2];
            var tiret = fichier.IndexOf('_');
            if (tiret <= 0 || !int.TryParse(fichier[..tiret], out var numero)) continue;
            using var flux = asm.GetManifestResourceStream(res)!;
            using var lecteur = new StreamReader(flux, Encoding.UTF8);
            liste.Add((numero, fichier, lecteur.ReadToEnd()));
        }
        return liste.OrderBy(m => m.Item1).ToList();
    }

    /// <summary>Applique les migrations manquantes. Retourne celles qui ont été appliquées.</summary>
    public static async Task<IReadOnlyList<MigrationAppliquee>> MigrerAsync(string chaineAdmin, CancellationToken ct = default, int? jusqua = null)
    {
        await using var cnx = new NpgsqlConnection(chaineAdmin);
        await cnx.OpenAsync(ct);
        await AmorcerAsync(cnx, ct);

        var deja = new Dictionary<int, string>();
        await using (var cmd = new NpgsqlCommand("select numero, empreinte from fg.migrations", cnx))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) deja[r.GetInt32(0)] = r.GetString(1);

        var appliquees = new List<MigrationAppliquee>();
        var disponibles = MigrationsDisponibles().ToList();
        // Base mise à jour par une version plus récente : on ne la fait jamais tourner avec un logiciel plus ancien.
        if (deja.Count > 0 && disponibles.Count > 0 && deja.Keys.Max() > disponibles.Max(m => m.Numero))
            throw new InvalidOperationException(
                $"Cette base a déjà été mise à jour par une version plus récente du logiciel (étape {deja.Keys.Max()}). Installez la dernière version.");

        // Toutes les migrations en attente passent dans UNE seule transaction : si l'une échoue, la base reste
        // exactement comme avant (PostgreSQL annule aussi les changements de structure), jamais à moitié mise à jour.
        NpgsqlTransaction? tx = null;
        try
        {
            // « jusqua » : seulement pour les essais de mise à jour (base laissée au niveau d'une version précédente).
            foreach (var (numero, nom, sql) in disponibles.Where(m => jusqua is null || m.Numero <= jusqua))
            {
                var empreinte = Empreinte(sql);
                if (deja.TryGetValue(numero, out var e))
                {
                    // Même fichier, fins de ligne Windows ou Linux : l'empreinte ne dépend pas de la machine qui a construit le kit.
                    if (e != empreinte && e != Empreinte(AutresFinsDeLigne(sql)))
                        throw new InvalidOperationException($"La migration {nom} a été modifiée après avoir été appliquée. Ce n'est pas permis : créez une nouvelle migration.");
                    continue;
                }
                tx ??= await cnx.BeginTransactionAsync(ct);
                await using (var cmd = new NpgsqlCommand($"set local role {RoleProprietaire}; set local search_path = fg, ext, pg_temp; set local lock_timeout = '2min';", cnx, tx))
                    await cmd.ExecuteNonQueryAsync(ct);
                try
                {
                    await using (var cmd = new NpgsqlCommand(sql, cnx, tx) { CommandTimeout = 0 })
                        await cmd.ExecuteNonQueryAsync(ct);
                }
                catch (PostgresException ex)
                {
                    throw new InvalidOperationException($"Échec de la migration {nom} : {ex.MessageText} (ligne {ex.Line}, {ex.Where}). La base n'a pas été modifiée.", ex);
                }
                await using (var cmd = new NpgsqlCommand("insert into fg.migrations (numero, nom, empreinte) values (@n, @nom, @e)", cnx, tx))
                {
                    cmd.Parameters.AddWithValue("n", numero);
                    cmd.Parameters.AddWithValue("nom", nom);
                    cmd.Parameters.AddWithValue("e", empreinte);
                    await cmd.ExecuteNonQueryAsync(ct);
                }
                appliquees.Add(new MigrationAppliquee(numero, nom));
            }
            if (tx is not null) await tx.CommitAsync(ct);
        }
        catch
        {
            if (tx is not null) { try { await tx.RollbackAsync(CancellationToken.None); } catch { /* connexion perdue : PostgreSQL annule de lui-même */ } }
            throw;
        }
        finally { if (tx is not null) await tx.DisposeAsync(); }
        return appliquees;
    }

    private static string Empreinte(string sql) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sql)));

    /// <summary>Le même texte avec les autres fins de ligne (Windows ↔ Linux).</summary>
    private static string AutresFinsDeLigne(string sql)
        => sql.Contains("\r\n") ? sql.Replace("\r\n", "\n") : sql.Replace("\n", "\r\n");

    /// <summary>Donne (ou change) le mot de passe d'un rôle de connexion (fg_app, fg_sauvegarde).</summary>
    public static async Task DefinirMotDePasseRoleAsync(string chaineAdmin, string role, string motDePasse, CancellationToken ct = default)
    {
        if (role is not (RoleApplication or RoleSauvegarde)) throw new ArgumentException("Rôle inconnu.", nameof(role));
        await using var cnx = new NpgsqlConnection(chaineAdmin);
        await cnx.OpenAsync(ct);
        // ALTER ROLE ... PASSWORD n'accepte pas de paramètre : on échappe la chaîne.
        await using var cmd = new NpgsqlCommand($"alter role {role} password {QuoteLiteral(motDePasse)}", cnx);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Crée un utilisateur du logiciel (premier administrateur, données d'exemple).</summary>
    public static async Task<long> CreerUtilisateurAsync(string chaineAdmin, string login, string nom, string? prenom,
        string typeCompte, string motDePasse, bool provisoire, string? agenceCode = null, CancellationToken ct = default)
    {
        await using var cnx = new NpgsqlConnection(chaineAdmin);
        await cnx.OpenAsync(ct);
        await using var tx = await cnx.BeginTransactionAsync(ct);
        await using (var r = new NpgsqlCommand($"set local role {RoleProprietaire}", cnx, tx)) await r.ExecuteNonQueryAsync(ct);
        await using var cmd = new NpgsqlCommand("""
            insert into fg.utilisateurs (login, nom, prenom, type_compte_id, agence_id, doit_changer_mot_de_passe)
            values (upper(@login), @nom, @prenom,
                    (select id from fg.types_compte where nom = @type),
                    (select id from fg.agences where code = @agence), @prov)
            returning id
            """, cnx, tx);
        cmd.Parameters.AddWithValue("login", login);
        cmd.Parameters.AddWithValue("nom", nom);
        cmd.Parameters.AddWithValue("prenom", (object?)prenom ?? DBNull.Value);
        cmd.Parameters.AddWithValue("type", typeCompte);
        cmd.Parameters.AddWithValue("agence", (object?)agenceCode ?? DBNull.Value);
        cmd.Parameters.AddWithValue("prov", provisoire);
        var id = (long)(await cmd.ExecuteScalarAsync(ct))!;
        await using (var mdp = new NpgsqlCommand("select fg.definir_mot_de_passe(@id, @mdp, @prov)", cnx, tx))
        {
            mdp.Parameters.AddWithValue("id", id);
            mdp.Parameters.AddWithValue("mdp", motDePasse);
            mdp.Parameters.AddWithValue("prov", provisoire);
            await mdp.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
        return id;
    }

    public static string QuoteIdent(string s) => "\"" + s.Replace("\"", "\"\"") + "\"";
    public static string QuoteLiteral(string s) => "'" + s.Replace("'", "''") + "'";
}
