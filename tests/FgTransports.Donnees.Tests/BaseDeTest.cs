using FgTransports.Donnees;
using FgTransports.Donnees.Installation;
using Npgsql;

namespace FgTransports.Donnees.Tests;

/// <summary>
/// Crée une base PostgreSQL neuve pour les tests, avec la vraie structure (migrations) et trois utilisateurs.
/// Chaîne de connexion administrateur : variable FG_TEST_PG_ADMIN (par défaut : localhost, postgres/postgres).
/// </summary>
public sealed class BaseDeTest : IAsyncLifetime
{
    public const string MotDePasseApp = "mdp_app_test_123";
    public const string MotDePasseUtilisateurs = "MotDePasse1";
    public const string Version = "1.0.0";

    public static string ChaineAdminServeur =>
        Environment.GetEnvironmentVariable("FG_TEST_PG_ADMIN") ?? "Host=localhost;Username=postgres;Password=postgres";

    public string NomBase { get; } = "fgtest_" + Guid.NewGuid().ToString("N")[..12];
    public string ChaineAdmin => new NpgsqlConnectionStringBuilder(ChaineAdminServeur) { Database = NomBase, Pooling = false }.ConnectionString;

    public ParametresConnexion Parametres => new()
    {
        Hote = new NpgsqlConnectionStringBuilder(ChaineAdminServeur).Host ?? "localhost",
        Port = new NpgsqlConnectionStringBuilder(ChaineAdminServeur).Port,
        Base = NomBase,
        Utilisateur = Migrateur.RoleApplication,
        MotDePasse = MotDePasseApp,
        Ssl = "Disable",
    };

    public async Task InitializeAsync()
    {
        await Migrateur.CreerBaseSiAbsenteAsync(ChaineAdminServeur, NomBase);
        await Migrateur.MigrerAsync(ChaineAdmin);
        await Migrateur.DefinirMotDePasseRoleAsync(ChaineAdmin, Migrateur.RoleApplication, MotDePasseApp);
        await Migrateur.CreerUtilisateurAsync(ChaineAdmin, "admin", "Admin", null, "Administrateur", MotDePasseUtilisateurs, false, "SUD");
        await Migrateur.CreerUtilisateurAsync(ChaineAdmin, "compta", "Compta", "Coline", "Compta", MotDePasseUtilisateurs, false, "SUD");
        await Migrateur.CreerUtilisateurAsync(ChaineAdmin, "exploit", "Exploit", "Jordan", "Exploitation", MotDePasseUtilisateurs, false, "NORD");
    }

    public Task<Base> ConnecterAsync(string login, string version = Version)
        => Base.ConnecterAsync(Parametres, login, MotDePasseUtilisateurs, version, "PC-TEST");

    public async Task DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await using var cnx = new NpgsqlConnection(ChaineAdminServeur);
        await cnx.OpenAsync();
        await using var cmd = new NpgsqlCommand($"drop database if exists {NomBase} with (force)", cnx);
        await cmd.ExecuteNonQueryAsync();
    }
}

[CollectionDefinition("base")]
public sealed class CollectionBase : ICollectionFixture<BaseDeTest>;

/// <summary>Une seconde base, pour les tests qui faussent les chiffres de contrôle des autres (reprise).</summary>
[CollectionDefinition("base reprise", DisableParallelization = true)]
public sealed class CollectionBaseReprise : ICollectionFixture<BaseDeTest>;
