using System.Security.Cryptography;
using System.Text.Json;
using FgTransports.Donnees;
using FgTransports.Donnees.Installation;
using FgTransports.MiseAJour;
using FgTransports.Outils;
using FgTransports.Sauvegarde;
using Npgsql;

// FgOutils : outil d'administration du serveur (installation, mises à jour, restauration).
// Les mots de passe ne sont jamais passés en clair sur la ligne de commande : ils sont demandés,
// ou lus dans la variable d'environnement FG_PG_ADMIN_MDP (mot de passe de l'administrateur PostgreSQL).

var commandes = new Dictionary<string, (string Aide, Func<Options, Task<int>> Action)>
{
    ["installer"] = ("Crée la base, les comptes, la structure, le premier administrateur et les fichiers de connexion.\n" +
                     "    --hote localhost --port 5432 --base fgtransports --admin postgres --partage <dossier partagé> [--exemple]", Installer),
    ["migrer"] = ("Met à jour la structure de la base (après une nouvelle version).\n    --hote --port --base --admin", Migrer),
    ["exemple"] = ("Charge les données d'exemple (essais uniquement).\n    --hote --port --base --admin", Exemple),
    ["utilisateur"] = ("Crée un utilisateur.\n    --login --nom --type Administrateur|Compta|Secrétariat|Exploitation [--agence SUD]", Utilisateur),
    ["publier"] = ("Dépose une nouvelle version du logiciel sur le serveur.\n    --source <dossier> --partage <dossier partagé> --version 1.0.1 [--activer]", Publier),
    ["activer"] = ("Rend une version active pour tous les postes (ou revient à la précédente).\n    --partage <dossier partagé> --version 1.0.0", Activer),
    ["version-minimale"] = ("Refuse les postes plus anciens que cette version.\n    --version 1.0.1 --hote --port --base --admin", VersionMinimale),
    ["restaurer"] = ("Restaure une sauvegarde dans une NOUVELLE base (jamais par-dessus la base en service).\n    --fichier <x.dump> --cible <nom de base> --hote --port --admin", Restaurer),
};

if (args.Length == 0 || !commandes.ContainsKey(args[0]))
{
    Console.WriteLine("FgOutils — administration de FG Transports\n");
    foreach (var (nom, (aide, _)) in commandes) Console.WriteLine($"  {nom}\n    {aide}\n");
    return args.Length == 0 ? 0 : 1;
}

try
{
    return await commandes[args[0]].Action(Options.Lire(args[1..]));
}
catch (Exception ex)
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.Error.WriteLine("ERREUR : " + (ex is PostgresException pg ? pg.MessageText : ex.Message));
    Console.ResetColor();
    return 2;
}

static string ChaineAdmin(Options o, string? baseNom = null)
{
    var mdp = Environment.GetEnvironmentVariable("FG_PG_ADMIN_MDP") ?? Saisie.MotDePasse($"Mot de passe de l'administrateur PostgreSQL ({o.Val("admin", "postgres")}) : ");
    return new NpgsqlConnectionStringBuilder
    {
        Host = o.Val("hote", "localhost"), Port = int.Parse(o.Val("port", "5432")), Username = o.Val("admin", "postgres"),
        Password = mdp, Database = baseNom ?? o.Val("base", "fgtransports"), Pooling = false, IncludeErrorDetail = true,
    }.ConnectionString;
}

static string MotDePasseAleatoire()
{
    const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";
    return new string(Enumerable.Range(0, 28).Select(_ => alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)]).ToArray());
}

static async Task<int> Installer(Options o)
{
    var nomBase = o.Val("base", "fgtransports");
    var admin = ChaineAdmin(o, "postgres");
    var adminBase = new NpgsqlConnectionStringBuilder(admin) { Database = nomBase }.ConnectionString;
    Console.WriteLine($"1/5 Création de la base {nomBase}…");
    await Migrateur.CreerBaseSiAbsenteAsync(admin, nomBase);
    Console.WriteLine("2/5 Création de la structure…");
    foreach (var m in await Migrateur.MigrerAsync(adminBase)) Console.WriteLine($"    {m.Nom}");

    Console.WriteLine("3/5 Comptes de connexion du logiciel et du service de sauvegarde…");
    var mdpApp = MotDePasseAleatoire();
    var mdpSauv = MotDePasseAleatoire();
    await Migrateur.DefinirMotDePasseRoleAsync(adminBase, Migrateur.RoleApplication, mdpApp);
    await Migrateur.DefinirMotDePasseRoleAsync(adminBase, Migrateur.RoleSauvegarde, mdpSauv);

    var partage = o.Val("partage", Directory.GetCurrentDirectory());
    Directory.CreateDirectory(partage);
    var documents = Path.Combine(partage, "Documents");
    var connexion = new ParametresConnexion
    {
        Hote = o.Val("hote-postes", o.Val("hote", "localhost")), Port = int.Parse(o.Val("port", "5432")), Base = nomBase,
        Utilisateur = Migrateur.RoleApplication, MotDePasse = mdpApp, DossierDocuments = documents,
    };
    connexion.Ecrire(Path.Combine(partage, "connexion.json"));
    var service = new ConfigurationService
    {
        Connexion = new ParametresConnexion { Hote = o.Val("hote", "localhost"), Port = int.Parse(o.Val("port", "5432")), Base = nomBase, Utilisateur = Migrateur.RoleSauvegarde, MotDePasse = mdpSauv },
        DossierDocuments = documents,
    };
    var cheminService = Path.Combine(o.Val("dossier-service", partage), "fgsauvegarde.json");
    File.WriteAllText(cheminService, JsonSerializer.Serialize(service, new JsonSerializerOptions { WriteIndented = true }));
    await using (var c = new NpgsqlConnection(adminBase))
    {
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand("update fg.parametres set valeur = @d where cle = 'documents.dossier' and coalesce(valeur, '') = ''", c);
        cmd.Parameters.AddWithValue("d", documents);
        await cmd.ExecuteNonQueryAsync();
        await using var s = new NpgsqlCommand("update fg.sauvegarde_parametres set dossier = @d where dossier is null", c);
        s.Parameters.AddWithValue("d", Path.Combine(partage, "Sauvegardes"));
        await s.ExecuteNonQueryAsync();
    }
    Console.WriteLine($"    {Path.Combine(partage, "connexion.json")} (pour les postes)");
    Console.WriteLine($"    {cheminService} (pour le service de sauvegarde ; à placer à côté de FgSauvegarde.exe)");

    Console.WriteLine("4/5 Premier administrateur du logiciel…");
    if (o.Has("exemple"))
    {
        await DonneesExemple.ChargerAsync(adminBase);
        Console.WriteLine($"    Données d'exemple chargées. Utilisateurs LUDOVIC, COLINE, FREDDY, JORDAN, FLORIAN, mot de passe « {DonneesExemple.MotDePasse} ».");
    }
    else
    {
        var login = o.Val("login", Saisie.Texte("Identifiant de l'administrateur (ex. LUDOVIC) : "));
        var nom = o.Val("nom", Saisie.Texte("Nom : "));
        var mdp = Saisie.MotDePasse("Mot de passe provisoire (8 caractères au moins) : ");
        await Migrateur.CreerUtilisateurAsync(adminBase, login, nom, null, "Administrateur", mdp, true, "SUD");
    }

    Console.WriteLine("5/5 Terminé. Étapes suivantes : voir docs/exploitation.md (service de sauvegarde, publication de la version, installation des postes).");
    return 0;
}

static async Task<int> Migrer(Options o)
{
    var appliquees = await Migrateur.MigrerAsync(ChaineAdmin(o));
    Console.WriteLine(appliquees.Count == 0 ? "La base est déjà à jour." : string.Join(Environment.NewLine, appliquees.Select(m => "Appliquée : " + m.Nom)));
    return 0;
}

static async Task<int> Exemple(Options o)
{
    await DonneesExemple.ChargerAsync(ChaineAdmin(o));
    Console.WriteLine($"Données d'exemple chargées (mot de passe des utilisateurs : {DonneesExemple.MotDePasse}).");
    return 0;
}

static async Task<int> Utilisateur(Options o)
{
    var chaine = ChaineAdmin(o);
    var mdp = Saisie.MotDePasse("Mot de passe provisoire (8 caractères au moins) : ");
    await Migrateur.CreerUtilisateurAsync(chaine, o.Req("login"), o.Req("nom"), o.Val("prenom", ""), o.Req("type"), mdp, true, o.Val("agence", "SUD"));
    Console.WriteLine("Utilisateur créé. Il devra changer son mot de passe à la première connexion.");
    return 0;
}

static Task<int> Publier(Options o)
{
    var m = GestionnaireVersions.Publier(o.Req("source"), o.Req("partage"), o.Req("version"));
    Console.WriteLine($"Version {m.Version} déposée ({m.Fichiers.Count} fichiers).");
    if (o.Has("activer")) return Activer(o);
    Console.WriteLine("Elle n'est pas encore active : lancez « FgOutils activer » quand vous êtes prêt.");
    return Task.FromResult(0);
}

static Task<int> Activer(Options o)
{
    var e = GestionnaireVersions.Activer(o.Req("partage"), o.Req("version"));
    Console.WriteLine($"Version active : {e.Actuelle} (précédente : {e.Precedente ?? "aucune"}). Les postes la prendront à leur prochain démarrage.");
    return Task.FromResult(0);
}

static async Task<int> VersionMinimale(Options o)
{
    await using var c = new NpgsqlConnection(ChaineAdmin(o));
    await c.OpenAsync();
    await using var cmd = new NpgsqlCommand("set role fg_proprietaire; select fg.definir_version_minimale(@v)", c);
    cmd.Parameters.AddWithValue("v", o.Req("version"));
    await cmd.ExecuteNonQueryAsync();
    Console.WriteLine($"Les postes en version inférieure à {o.Req("version")} sont désormais refusés.");
    return 0;
}

static async Task<int> Restaurer(Options o)
{
    var msg = await Restauration.RestaurerAsync(o.Req("fichier"), ChaineAdmin(o, "postgres"), o.Req("cible"), o.Val("bin-postgres", null!));
    Console.WriteLine(msg);
    Console.WriteLine("Vérifiez la base restaurée (connectez un poste dessus) avant de la mettre en service. Voir docs/exploitation.md.");
    return 0;
}

sealed class Options
{
    private readonly Dictionary<string, string> _v = new(StringComparer.OrdinalIgnoreCase);

    public static Options Lire(string[] args)
    {
        var o = new Options();
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal)) throw new ArgumentException($"Option inattendue : {args[i]}");
            var cle = args[i][2..];
            o._v[cle] = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[++i] : "oui";
        }
        return o;
    }

    public bool Has(string cle) => _v.ContainsKey(cle);
    public string Val(string cle, string defaut) => _v.TryGetValue(cle, out var v) ? v : defaut;
    public string Req(string cle) => _v.TryGetValue(cle, out var v) ? v : throw new ArgumentException($"Option --{cle} obligatoire.");
}

static class Saisie
{
    public static string Texte(string invite)
    {
        Console.Write(invite);
        return Console.ReadLine()?.Trim() ?? "";
    }

    public static string MotDePasse(string invite)
    {
        Console.Write(invite);
        if (Console.IsInputRedirected) return Console.ReadLine() ?? "";
        var s = new System.Text.StringBuilder();
        while (true)
        {
            var k = Console.ReadKey(intercept: true);
            if (k.Key == ConsoleKey.Enter) break;
            if (k.Key == ConsoleKey.Backspace) { if (s.Length > 0) s.Length--; continue; }
            s.Append(k.KeyChar);
        }
        Console.WriteLine();
        return s.ToString();
    }
}
