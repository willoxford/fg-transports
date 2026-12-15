using FgTransports.Donnees.Installation;
using Npgsql;

namespace FgTransports.Sauvegarde;

/// <summary>
/// Restaurer un fichier de sauvegarde sans lui donner les pleins pouvoirs sur le serveur (SEC-019).
/// Un fichier .dump peut être fabriqué : relu avec le compte super-administrateur, il pourrait faire exécuter des
/// commandes au serveur (COPY … PROGRAM). On le relit donc avec le rôle propriétaire des données (fg_proprietaire),
/// qui n'a aucun pouvoir hors de la base, puis on vérifie la forme de la base avant que le super-administrateur
/// (mise à niveau, réglages) ne s'en serve.
/// </summary>
public static class RestaurationSure
{
    /// <summary>Arguments à ajouter à pg_restore.</summary>
    public static IReadOnlyList<string> ArgumentsPgRestore { get; } = ["--role=" + Migrateur.RoleProprietaire, "--no-owner"];

    /// <summary>
    /// À lancer, connecté en super-administrateur sur la base neuve (vide), avant pg_restore : rôles présents,
    /// et droit de créer schémas et extensions pour le rôle propriétaire.
    /// </summary>
    public static async Task PreparerAsync(NpgsqlConnection baseNeuve, CancellationToken ct = default)
    {
        await using var cmd = new NpgsqlCommand($"""
            do $$ begin
              if not exists (select from pg_roles where rolname = '{Migrateur.RoleProprietaire}') then create role {Migrateur.RoleProprietaire} nologin; end if;
              if not exists (select from pg_roles where rolname = '{Migrateur.RoleApplication}') then create role {Migrateur.RoleApplication} login; end if;
              if not exists (select from pg_roles where rolname = '{Migrateur.RoleSauvegarde}') then create role {Migrateur.RoleSauvegarde} login bypassrls; end if;
            end $$;
            grant create on database {Migrateur.QuoteIdent(baseNeuve.Database)} to {Migrateur.RoleProprietaire};
            """, baseNeuve);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// Après pg_restore : retire le droit de création donné pour la restauration, et refuse une base dont les tables
    /// lues par le super-administrateur (migrations, système) ne sont pas de simples tables, ou qui contient des
    /// schémas inattendus. La vérification ne lit que le catalogue de PostgreSQL.
    /// </summary>
    public static async Task VerifierAsync(NpgsqlConnection baseRestauree, CancellationToken ct = default)
    {
        await using (var cmd = new NpgsqlCommand(
            $"revoke create on database {Migrateur.QuoteIdent(baseRestauree.Database)} from {Migrateur.RoleProprietaire}", baseRestauree))
            await cmd.ExecuteNonQueryAsync(ct);
        await using var verif = new NpgsqlCommand("""
            select coalesce(string_agg(probleme, ' ; '), '') from (
              select format('%s.%s n''est pas une table', n.nspname, c.relname) as probleme
                from pg_catalog.pg_class c join pg_catalog.pg_namespace n on n.oid = c.relnamespace
               where n.nspname = 'fg' and c.relname in ('migrations', 'systeme') and c.relkind <> 'r'
              union all
              select format('schéma inattendu : %s', n.nspname)
                from pg_catalog.pg_namespace n
               where n.nspname not in ('fg', 'ext', 'public', 'information_schema') and n.nspname not like 'pg\_%'
              union all
              select format('règle inattendue sur %s', r.ev_class::regclass) from pg_catalog.pg_rewrite r
                join pg_catalog.pg_class c on c.oid = r.ev_class join pg_catalog.pg_namespace n on n.oid = c.relnamespace
               where n.nspname = 'fg' and c.relname in ('migrations', 'systeme')
            ) x
            """, baseRestauree);
        var problemes = (string?)await verif.ExecuteScalarAsync(ct);
        if (!string.IsNullOrEmpty(problemes))
            throw new InvalidOperationException("Ce fichier n'est pas une sauvegarde normale de FG Transports : restauration refusée (" + problemes + ").");
    }
}
