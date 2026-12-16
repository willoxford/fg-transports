using System.Data;
using Dapper;
using FgTransports.Domaine.Securite;
using Npgsql;

namespace FgTransports.Donnees;

/// <summary>Colonnes jsonb lues et écrites comme des objets.</summary>
internal sealed class JsonTypeHandler<T> : SqlMapper.TypeHandler<T?> where T : class
{
    public override T? Parse(object value) => value is string s ? System.Text.Json.JsonSerializer.Deserialize<T>(s) : null;

    public override void SetValue(IDbDataParameter parameter, T? value)
    {
        parameter.Value = value is null ? DBNull.Value : System.Text.Json.JsonSerializer.Serialize(value);
        if (parameter is Npgsql.NpgsqlParameter p) p.NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Jsonb;
    }
}

/// <summary>
/// Depuis Npgsql 10, une colonne PostgreSQL <c>date</c> est lue comme <see cref="DateOnly"/>. Tout le logiciel
/// travaille en <see cref="DateTime"/> : ce convertisseur garde le comportement d'avant pour Dapper.
/// </summary>
internal sealed class DateTimeTypeHandler : SqlMapper.TypeHandler<DateTime>
{
    public override DateTime Parse(object value) => value switch
    {
        DateOnly d => d.ToDateTime(TimeOnly.MinValue),
        DateTime dt => dt,
        DateTimeOffset o => o.UtcDateTime,
        _ => Convert.ToDateTime(value, System.Globalization.CultureInfo.InvariantCulture),
    };

    public override void SetValue(IDbDataParameter parameter, DateTime value)
    {
        parameter.DbType = DbType.DateTime;
        parameter.Value = value;
    }
}

/// <summary>
/// Même chose pour <c>time</c> (lu comme <see cref="TimeOnly"/> depuis Npgsql 10) : le logiciel travaille en
/// <see cref="TimeSpan"/>. Aucune colonne <c>time</c> aujourd'hui ; le convertisseur évite le piège le jour où il y en aura.
/// </summary>
internal sealed class TimeSpanTypeHandler : SqlMapper.TypeHandler<TimeSpan>
{
    public override TimeSpan Parse(object value) => value switch
    {
        TimeOnly t => t.ToTimeSpan(),
        TimeSpan ts => ts,
        _ => TimeSpan.Parse(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)!, System.Globalization.CultureInfo.InvariantCulture),
    };

    public override void SetValue(IDbDataParameter parameter, TimeSpan value) => parameter.Value = value;
}

/// <summary>Réglages de Dapper, faits une seule fois au chargement de la bibliothèque.</summary>
internal static class ReglagesDapper
{
    // Voulu : les réglages doivent être en place avant toute lecture faite par cette bibliothèque, quel que soit le
    // programme qui l'utilise (logiciel, outils, sauvegarde, FgClaude).
#pragma warning disable CA2255
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Appliquer()
    {
        DefaultTypeMap.MatchNamesWithUnderscores = true;
        SqlMapper.AddTypeHandler(new JsonTypeHandler<Domaine.Tiers.AdressePonctuelle>());
        SqlMapper.AddTypeHandler(new DateTimeTypeHandler());
        SqlMapper.AddTypeHandler(new TimeSpanTypeHandler());
    }
#pragma warning restore CA2255
}

/// <summary>L'utilisateur connecté et ses droits.</summary>
public sealed record SessionUtilisateur(
    Guid SessionId,
    long UtilisateurId,
    string Login,
    string NomComplet,
    string TypeCompte,
    long? AgenceId,
    bool DoitChangerMotDePasse,
    Autorisations Droits);

/// <summary>
/// Accès à la base pour un utilisateur connecté. Chaque connexion porte l'identifiant de session :
/// la base refuse toute lecture ou écriture sans session valide, et note l'auteur de chaque modification.
/// </summary>
public sealed class Base : IAsyncDisposable
{
    private readonly NpgsqlDataSource _source;

    public ParametresConnexion Parametres { get; }
    public SessionUtilisateur Session { get; private set; }

    private readonly string _chaineSession;

    private Base(ParametresConnexion parametres, NpgsqlDataSource source, string chaineSession, SessionUtilisateur session)
    {
        Parametres = parametres;
        _source = source;
        _chaineSession = chaineSession;
        Session = session;
    }

    /// <summary>Vérifie l'identifiant et le mot de passe, contrôle la version du poste et ouvre une session.</summary>
    public static Task<Base> ConnecterAsync(ParametresConnexion parametres, string login, string motDePasse,
        string versionClient, string machine, CancellationToken ct = default)
        => OuvrirSessionAsync(parametres, "select * from fg.ouvrir_session(@login, @mdp, @version, @machine)",
            new { login, mdp = motDePasse, version = versionClient, machine }, ct);

    /// <summary>
    /// Session ouverte par le programme de liaison avec Claude, avec le jeton créé par « Brancher Claude ».
    /// Les droits sont limités par la base aux actions permises à Claude (jamais la facturation).
    /// </summary>
    public static Task<Base> ConnecterClaudeAsync(ParametresConnexion parametres, string jeton,
        string versionClient, string machine, CancellationToken ct = default)
        => OuvrirSessionAsync(parametres, "select * from fg.ouvrir_session_claude(@jeton, @version, @machine)",
            new { jeton, version = versionClient, machine }, ct);

    private static async Task<Base> OuvrirSessionAsync(ParametresConnexion parametres, string sql, object args, CancellationToken ct)
    {
        SessionUtilisateur session;
        try
        {
            await using var cnx = new NpgsqlConnection(parametres.ChaineConnexion());
            await cnx.OpenAsync(ct);
            var r = await cnx.QuerySingleAsync<LigneSession>(new CommandDefinition(sql, args, cancellationToken: ct));
            if (r.ErreurCode is not null) throw new ErreurMetier(r.ErreurMessage ?? "Connexion refusée.", r.ErreurCode);
            session = new SessionUtilisateur(r.SessionId!.Value, r.UtilisateurId!.Value, r.Login!, r.NomComplet!, r.TypeCompte!, r.AgenceId,
                r.DoitChangerMotDePasse == true, new Autorisations(r.EstAdmin == true, r.Droits ?? []));
        }
        catch (Exception ex) when (ex is PostgresException) { throw TraductionErreurs.Traduire(ex); }
        catch (NpgsqlException ex)
        {
            JournalTechnique.Noter($"Connexion impossible au serveur {parametres.Hote}", ex);
            throw new ErreurMetier($"Impossible de joindre le serveur {parametres.Hote}. Vérifiez le réseau (ou le VPN pour l'agence Nord). Les détails techniques sont notés dans le journal du poste.", "RESEAU", ex);
        }

        var builder = parametres.Constructeur();
        builder.Options = $"-c fg.session={session.SessionId}";
        builder.MaxPoolSize = 5;   // par poste ; voir docs/exploitation.md (max_connections du serveur)
        var source = new NpgsqlDataSourceBuilder(builder.ConnectionString).Build();
        return new Base(parametres, source, builder.ConnectionString, session);
    }

    private sealed class LigneSession
    {
        public Guid? SessionId { get; set; }
        public long? UtilisateurId { get; set; }
        public string? Login { get; set; }
        public string? NomComplet { get; set; }
        public bool? EstAdmin { get; set; }
        public string? TypeCompte { get; set; }
        public long? AgenceId { get; set; }
        public bool? DoitChangerMotDePasse { get; set; }
        public string[]? Droits { get; set; }
        public string? ErreurCode { get; set; }
        public string? ErreurMessage { get; set; }
    }

    public async Task<NpgsqlConnection> OuvrirAsync(CancellationToken ct = default)
    {
        try { return await _source.OpenConnectionAsync(ct); }
        catch (NpgsqlException ex) when (ex is not PostgresException)
        {
            JournalTechnique.Noter("Connexion au serveur perdue", ex);
            throw new ErreurMetier("Connexion au serveur perdue. Vérifiez le réseau (ou le VPN pour l'agence Nord).", "RESEAU", ex);
        }
    }

    /// <summary>Exécute un travail sur une connexion et traduit les erreurs en messages clairs.</summary>
    public async Task<T> AvecConnexionAsync<T>(Func<NpgsqlConnection, Task<T>> travail, CancellationToken ct = default)
    {
        await using var cnx = await OuvrirAsync(ct);
        try { return await travail(cnx); }
        catch (Exception ex) when (ex is NpgsqlException) { throw TraductionErreurs.Traduire(ex); }
    }

    public Task AvecConnexionAsync(Func<NpgsqlConnection, Task> travail, CancellationToken ct = default)
        => AvecConnexionAsync(async c => { await travail(c); return 0; }, ct);

    /// <summary>Exécute un travail dans une transaction : tout est enregistré, ou rien.</summary>
    public async Task<T> EnTransactionAsync<T>(Func<NpgsqlConnection, NpgsqlTransaction, Task<T>> travail, CancellationToken ct = default)
    {
        await using var cnx = await OuvrirAsync(ct);
        await using var tx = await cnx.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            var r = await travail(cnx, tx);
            await tx.CommitAsync(ct);
            return r;
        }
        catch (Exception ex) when (ex is NpgsqlException)
        {
            await SafeRollback(tx);
            throw TraductionErreurs.Traduire(ex);
        }
        catch
        {
            await SafeRollback(tx);
            throw;
        }
    }

    public Task EnTransactionAsync(Func<NpgsqlConnection, NpgsqlTransaction, Task> travail, CancellationToken ct = default)
        => EnTransactionAsync(async (c, t) => { await travail(c, t); return 0; }, ct);

    private static async Task SafeRollback(NpgsqlTransaction tx)
    {
        try { await tx.RollbackAsync(); } catch { /* connexion déjà perdue */ }
    }

    /// <summary>Signale que le poste est toujours là. Faux si la session n'est plus valable (version, compte désactivé…).</summary>
    public Task<bool> SignalerPresenceAsync(CancellationToken ct = default)
        => AvecConnexionAsync(c => c.ExecuteScalarAsync<bool>(new CommandDefinition("select fg.signal_presence()", cancellationToken: ct)), ct);

    public Task ChangerMotDePasseAsync(string ancien, string nouveau)
        => AvecConnexionAsync(async c =>
        {
            await c.ExecuteAsync("select fg.changer_mot_de_passe(@ancien, @nouveau)", new { ancien, nouveau });
            Session = Session with { DoitChangerMotDePasse = false };
        });

    /// <summary>Note une action dans le journal d'audit (export, impression…).</summary>
    public Task JournaliserAsync(string objetType, long? objetId, string operation, string resume, string? detailsJson = null)
        => AvecConnexionAsync(c => c.ExecuteAsync(
            "select fg.journaliser_action(@objetType, @objetId, @operation, @resume, @details::jsonb)",
            new { objetType, objetId, operation, resume, details = detailsJson }));

    /// <summary>Chaîne de connexion de la session, pour l'écoute des changements en temps réel.</summary>
    internal string ChaineConnexionSession => _chaineSession;

    public async Task FermerAsync()
    {
        try { await AvecConnexionAsync(c => c.ExecuteAsync("select fg.fermer_session()")); }
        catch { /* le poste ferme de toute façon */ }
    }

    public async ValueTask DisposeAsync()
    {
        await FermerAsync();
        await _source.DisposeAsync();
    }
}
