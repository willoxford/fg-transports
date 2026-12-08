using System.Data;
using System.Runtime.CompilerServices;
using Microsoft.Data.SqlClient;

namespace FgTransports.Reprise;

/// <summary>
/// Lecture de la base Winfret (SQL Server). Trois sécurités : un compte en lecture seule vérifié avant toute lecture,
/// des requêtes contrôlées (SELECT seulement), et une connexion déclarée « lecture seule ».
/// </summary>
public sealed class SourceSqlServer(ConnexionWinfret connexion) : ISourceReprise
{
    public string Nom => "Winfret";
    private bool _verifiee;

    internal const string SqlDroits =
        """
        SELECT SUSER_SNAME() AS login, DB_NAME() AS base,
               CAST(ISNULL(IS_SRVROLEMEMBER('sysadmin'), 0) AS int) AS sysadmin,
               CAST(ISNULL(IS_MEMBER('db_owner'), 0) AS int) AS db_owner,
               CAST(ISNULL(IS_MEMBER('db_datawriter'), 0) AS int) AS datawriter,
               CAST(ISNULL(IS_MEMBER('db_ddladmin'), 0) AS int) AS ddladmin,
               (SELECT COUNT(*) FROM fn_my_permissions(NULL, 'DATABASE')
                 WHERE permission_name IN ('INSERT', 'UPDATE', 'DELETE', 'ALTER', 'CONTROL', 'CREATE TABLE', 'EXECUTE', 'TAKE OWNERSHIP',
                                           'ALTER ANY SCHEMA', 'CREATE PROCEDURE', 'CREATE VIEW')) AS droits_base,
               (SELECT COUNT(*) FROM fn_my_permissions(NULL, 'SERVER')
                 WHERE permission_name IN ('CONTROL SERVER', 'ALTER ANY DATABASE', 'ALTER ANY LOGIN', 'CREATE ANY DATABASE')) AS droits_serveur,
               (SELECT COUNT(*) FROM sys.objects o
                 CROSS APPLY fn_my_permissions(QUOTENAME(SCHEMA_NAME(o.schema_id)) + '.' + QUOTENAME(o.name), 'OBJECT') p
                 WHERE o.type = 'U' AND p.permission_name IN ('INSERT', 'UPDATE', 'DELETE', 'ALTER', 'CONTROL', 'TAKE OWNERSHIP')) AS droits_tables
        """;

    private async Task<SqlConnection> OuvrirAsync(CancellationToken ct)
    {
        var c = new SqlConnection(connexion.ChaineConnexion());
        try { await c.OpenAsync(ct); }
        catch (SqlException ex)
        {
            await c.DisposeAsync();
            throw new InvalidOperationException($"Connexion à Winfret impossible : {ex.Message}", ex);
        }
        return c;
    }

    public async Task<VerificationSource> VerifierAsync(CancellationToken ct = default)
    {
        await using var c = await OuvrirAsync(ct);
        await using var cmd = new SqlCommand(SqlDroits, c) { CommandTimeout = 120 };
        await using var r = await cmd.ExecuteReaderAsync(ct);
        await r.ReadAsync(ct);
        var d = new DroitsCompte(r.GetString(0), r.GetInt32(2) == 1, r.GetInt32(3) == 1, r.GetInt32(4) == 1, r.GetInt32(5) == 1,
                                 r.GetInt32(6), r.GetInt32(7), r.GetInt32(8));
        var refus = VerificationCompte.Refus(d);
        _verifiee = refus.Count == 0;
        return new VerificationSource(_verifiee, d.Login, r.GetString(1), refus);
    }

    private async Task ExigerLectureSeuleAsync(CancellationToken ct)
    {
        if (_verifiee) return;
        var v = await VerifierAsync(ct);
        if (!v.LectureSeule)
            throw new InvalidOperationException("Lecture refusée : le compte de connexion à Winfret n'est pas en lecture seule. " + string.Join(" ", v.Refus));
    }

    private static SqlCommand Commande(SqlConnection c, string requete)
    {
        if (GardeLecture.Verifier(requete) is { } refus) throw new InvalidOperationException($"Requête refusée : {refus}");
        return new SqlCommand(requete, c) { CommandTimeout = 600 };
    }

    public async IAsyncEnumerable<LigneSource> LireAsync(Entite entite, string requete, [EnumeratorCancellation] CancellationToken ct = default)
    {
        await ExigerLectureSeuleAsync(ct);
        await using var c = await OuvrirAsync(ct);
        await using var cmd = Commande(c, requete);
        await using var r = await cmd.ExecuteReaderAsync(CommandBehavior.SequentialAccess, ct);
        var noms = Enumerable.Range(0, r.FieldCount).Select(r.GetName).ToArray();
        while (await r.ReadAsync(ct))
        {
            var l = new LigneSource();
            for (var i = 0; i < noms.Length; i++)
                l[noms[i]] = await r.IsDBNullAsync(i, ct) ? null : r.GetValue(i);
            yield return l;
        }
    }

    public async Task<IReadOnlyList<string>> ColonnesAsync(Entite entite, string requete, CancellationToken ct = default)
    {
        await ExigerLectureSeuleAsync(ct);
        await using var c = await OuvrirAsync(ct);
        await using var cmd = Commande(c, requete);
        await using var r = await cmd.ExecuteReaderAsync(CommandBehavior.SchemaOnly, ct);
        return Enumerable.Range(0, r.FieldCount).Select(r.GetName).ToList();
    }

    /// <summary>Lecture interne de l'analyse (requêtes écrites dans le logiciel, toujours contrôlées).</summary>
    internal async Task<List<LigneSource>> RequeteAsync(string sql, CancellationToken ct, int timeout = 120)
    {
        await ExigerLectureSeuleAsync(ct);
        await using var c = await OuvrirAsync(ct);
        await using var cmd = Commande(c, sql);
        cmd.CommandTimeout = timeout;
        await using var r = await cmd.ExecuteReaderAsync(ct);
        var res = new List<LigneSource>();
        while (await r.ReadAsync(ct))
        {
            var l = new LigneSource();
            for (var i = 0; i < r.FieldCount; i++) l[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
            res.Add(l);
        }
        return res;
    }
}
