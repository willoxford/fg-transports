using System.Text.RegularExpressions;
using Xunit;

namespace FgTransports.Domaine.Tests;

/// <summary>
/// Règles du projet vérifiées automatiquement sur les fichiers du dépôt (audit complet du 16/12/2026).
/// Elles remplacent des phrases d'instructions : une règle qui se vérifie par un programme ne se répète pas en prose.
/// </summary>
public class GardeFousDepotTests
{
    private static readonly string Racine = TrouverRacine();

    private static string TrouverRacine()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "FgTransports.sln"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("Racine du dépôt introuvable.");
    }

    private static IEnumerable<string> Fichiers(string dossier, params string[] extensions) =>
        Directory.EnumerateFiles(Path.Combine(Racine, dossier), "*", SearchOption.AllDirectories)
            .Where(f => extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"));

    private static string Relatif(string f) => Path.GetRelativePath(Racine, f);

    [Fact]
    public void Montants_en_decimal_exact_aucun_type_flottant_dans_la_base()
    {
        // Règle 5 : « Montants en décimal exact. » Aucun type à virgule flottante dans les migrations.
        var flottant = new Regex(@"\b(real|double\s+precision|float[48]?|money)\b", RegexOptions.IgnoreCase);
        var fautes = Fichiers("src/FgTransports.Donnees/Migrations", ".sql")
            .SelectMany(f => File.ReadLines(f).Select((l, i) => (f, l, i)))
            .Where(x => !x.l.TrimStart().StartsWith("--") && flottant.IsMatch(x.l))
            .Select(x => $"{Relatif(x.f)}:{x.i + 1}").ToList();
        Assert.True(fautes.Count == 0, "Type flottant dans la base : " + string.Join(", ", fautes));
    }

    [Fact]
    public void Montants_en_decimal_exact_aucun_double_pour_un_montant_dans_le_code()
    {
        var montant = new Regex(@"\b(double|float)\??\s+(\w*(Prix|Montant|Total|Tva|Ht|Ttc|Solde|Remise)\w*)\b");
        var fautes = Fichiers("src", ".cs")
            .SelectMany(f => File.ReadLines(f).Select((l, i) => (f, l, i)))
            .Where(x => montant.IsMatch(x.l))
            .Select(x => $"{Relatif(x.f)}:{x.i + 1}").ToList();
        Assert.True(fautes.Count == 0, "Montant en double/float : " + string.Join(", ", fautes));
    }

    [Fact]
    public void Aucune_adresse_de_serveur_ni_mot_de_passe_dans_le_depot()
    {
        // Règle 6 : « Aucun identifiant, mot de passe ou adresse de serveur dans le dépôt. »
        var adressePrivee = new Regex(@"(?<![\d.])(10\.\d{1,3}|192\.168|172\.(1[6-9]|2\d|3[01]))\.\d{1,3}\.\d{1,3}(?![\d.])");
        // Forme « chaîne de connexion » (Password=valeur). Seule exception : la base jetable de l'intégration continue.
        var motDePasse = new Regex(@"\b(Password|Pwd)=(?!postgres\b)[^;""'\s{$]{3,}", RegexOptions.IgnoreCase);
        var cles = new Regex(@"(sk-ant-[A-Za-z0-9_-]{8}|AKIA[0-9A-Z]{16}|ghp_[A-Za-z0-9]{20}|AIza[0-9A-Za-z_-]{30}|-----BEGIN [A-Z ]*PRIVATE KEY)");
        var fichiers = new[] { "src", "deploiement", "docs", ".github" }
            .SelectMany(d => Fichiers(d, ".cs", ".xaml", ".json", ".md", ".ps1", ".cmd", ".bat", ".yml", ".sql", ".txt"));
        var fautes = fichiers
            .SelectMany(f => File.ReadLines(f).Select((l, i) => (f, l, i)))
            .Where(x => adressePrivee.IsMatch(x.l) || motDePasse.IsMatch(x.l) || cles.IsMatch(x.l))
            .Select(x => $"{Relatif(x.f)}:{x.i + 1}").ToList();
        Assert.True(fautes.Count == 0, "Adresse, mot de passe ou clé dans le dépôt : " + string.Join(", ", fautes));
    }

    [Fact]
    public void Base_Winfret_toute_requete_passe_par_la_garde_de_lecture()
    {
        // Règle 6 : la base Winfret n'est jamais modifiée. Toute commande SQL Server naît dans SourceSqlServer,
        // qui passe par GardeLecture et exige un compte en lecture seule.
        var fautes = Fichiers("src", ".cs")
            .Where(f => File.ReadAllText(f).Contains("new SqlCommand("))
            .Select(Relatif)
            .Where(f => !f.EndsWith("SourceSqlServer.cs"))
            .ToList();
        Assert.True(fautes.Count == 0, "Commande SQL Server hors de SourceSqlServer : " + string.Join(", ", fautes));
        var source = File.ReadAllText(Path.Combine(Racine, "src/FgTransports.Reprise/SourceSqlServer.cs"));
        Assert.Contains("GardeLecture.Verifier", source);
        Assert.Contains("ApplicationIntent.ReadOnly", File.ReadAllText(Path.Combine(Racine, "src/FgTransports.Reprise/ConnexionWinfret.cs")));
    }

    [Fact]
    public void Migrations_numerotees_sans_trou_ni_doublon()
    {
        var numeros = Fichiers("src/FgTransports.Donnees/Migrations", ".sql")
            .Select(f => Path.GetFileName(f)[..4]).Select(int.Parse).OrderBy(n => n).ToList();
        // La 0004 n'a jamais existé (trou historique, voir 0003b_placeholder.txt) : seul trou admis.
        var attendus = Enumerable.Range(1, numeros.Count + 1).Where(n => n != 4).ToList();
        Assert.Equal(attendus, numeros);
    }

    [Fact]
    public void Chaque_version_a_ses_notes_sa_notice_et_sa_conception()
    {
        // Oubli fréquent : une version livrée sans notes de mise à jour, notice de test ou section de conception.
        var props = File.ReadAllText(Path.Combine(Racine, "Directory.Build.props"));
        var version = Regex.Match(props, @"<Version>([\d.]+)</Version>").Groups[1].Value;
        Assert.True(File.Exists(Path.Combine(Racine, "deploiement/notes", version + ".md")), $"deploiement/notes/{version}.md manque");
        Assert.Contains($"### Version {version}", File.ReadAllText(Path.Combine(Racine, "docs/conception.md")));
        Assert.Contains($"(version {version})", File.ReadAllText(Path.Combine(Racine, "docs/notice-test.md")));
    }

    [Fact]
    public void Les_skills_de_design_restent_en_lecture_seule()
    {
        // Les copies figées des skills de design ne se modifient jamais à la main : le blocage est dans .claude/settings.json.
        var reglages = File.ReadAllText(Path.Combine(Racine, ".claude/settings.json"));
        foreach (var skill in Directory.EnumerateDirectories(Path.Combine(Racine, ".claude/skills")).Select(Path.GetFileName))
        {
            Assert.Contains($"Edit(.claude/skills/{skill}/**)", reglages);
            Assert.Contains($"Write(.claude/skills/{skill}/**)", reglages);
        }
    }

    [Fact]
    public void Actions_GitHub_figees_par_empreinte()
    {
        // SEC-020 : une action désignée par une étiquette (@v4) peut changer sans prévenir et finir dans la version
        // installée par « Mettre à jour ». Chaque action est figée par l'empreinte complète de son commit.
        var uses = new Regex(@"^\s*-?\s*uses:\s*(?<action>\S+)");
        var fautes = Fichiers(".github/workflows", ".yml", ".yaml")
            .SelectMany(f => File.ReadLines(f).Select((l, i) => (f, m: uses.Match(l), i)))
            .Where(x => x.m.Success && !Regex.IsMatch(x.m.Groups["action"].Value, "@[0-9a-f]{40}$"))
            .Select(x => $"{Relatif(x.f)}:{x.i + 1} {x.m.Groups["action"].Value}").ToList();
        Assert.True(fautes.Count == 0, "Action GitHub non figée : " + string.Join(", ", fautes));
    }
}
