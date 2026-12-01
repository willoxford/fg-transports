using FgTransports.Domaine.Modules;
using FgTransports.Domaine.Securite;
using FgTransports.Domaine.Systeme;
using FgTransports.Domaine.Tiers;

namespace FgTransports.Domaine.Tests;

public class SystemeTests
{
    [Theory]
    [InlineData("1.0.0", "1.0.1", -1)]
    [InlineData("1.10.0", "1.9.9", 1)]
    [InlineData("2.0", "2.0.0", 0)]
    public void Compare_les_versions(string a, string b, int signe)
        => Assert.Equal(signe, Math.Sign(VersionLogiciel.Lire(a).CompareTo(VersionLogiciel.Lire(b))));

    [Fact]
    public void Refuse_une_version_illisible() => Assert.False(VersionLogiciel.EssayerLire("abc", out _));

    [Fact]
    public void Lit_les_horaires_de_sauvegarde()
    {
        var p = PlanningSauvegarde.Lire("18h00 ; 12:30, 2h", out var erreurs);
        Assert.Empty(erreurs);
        Assert.Equal("02:00 ; 12:30 ; 18:00", p.ToString());
    }

    [Fact]
    public void Signale_un_horaire_incompris()
    {
        PlanningSauvegarde.Lire("12:30 ; midi", out var erreurs);
        Assert.Single(erreurs);
    }

    [Fact]
    public void Prochaine_sauvegarde()
    {
        var p = PlanningSauvegarde.Lire("12:30;18:00;02:00", out _);
        Assert.Equal(new DateTime(2026, 12, 1, 12, 30, 0), p.Prochaine(new DateTime(2026, 12, 1, 9, 0, 0)));
        Assert.Equal(new DateTime(2026, 12, 2, 2, 0, 0), p.Prochaine(new DateTime(2026, 12, 1, 18, 0, 0)));
    }

    [Fact]
    public void Sauvegarde_due_apres_l_horaire()
    {
        var p = PlanningSauvegarde.Lire("12:30", out _);
        var derniere = new DateTime(2026, 12, 1, 2, 0, 0);
        Assert.False(p.EstDue(new DateTime(2026, 12, 1, 12, 29, 0), derniere, TimeSpan.FromHours(6)));
        Assert.True(p.EstDue(new DateTime(2026, 12, 1, 12, 30, 0), derniere, TimeSpan.FromHours(6)));
        Assert.False(p.EstDue(new DateTime(2026, 12, 1, 12, 45, 0), new DateTime(2026, 12, 1, 12, 30, 5), TimeSpan.FromHours(6)));
    }

    [Fact]
    public void Pas_de_rattrapage_trop_ancien()
    {
        var p = PlanningSauvegarde.Lire("12:30", out _);
        // Serveur éteint 3 jours : au redémarrage à 9 h, on ne relance pas la sauvegarde de 12 h 30 de la veille.
        Assert.False(p.EstDue(new DateTime(2026, 12, 4, 9, 0, 0), new DateTime(2026, 12, 1, 12, 30, 0), TimeSpan.FromHours(6)));
    }

    [Fact]
    public void L_administrateur_a_tous_les_droits()
    {
        Assert.True(new Autorisations(true, []).A(Droits.TiersRib));
        Assert.False(new Autorisations(false, [Droits.TiersConsulter]).A(Droits.TiersRib));
        Assert.True(new Autorisations(false, [Droits.TiersRib]).A(Droits.TiersRib));
    }

    [Fact]
    public void Adresse_ponctuelle()
    {
        Assert.True(AdressePonctuelle.EstDeclencheur(" * "));
        Assert.False(AdressePonctuelle.EstDeclencheur("BEADE"));
        var a = new AdressePonctuelle("M. Martin", "1 rue Y", null, null, "", "Agen");
        Assert.Equal(["code postal"], a.ChampsManquants());
        var b = a with { CodePostal = "47000" };
        Assert.Equal(["M. Martin", "1 rue Y", "47000 Agen"], b.LignesImpression());
    }

    private sealed class ModuleEssai : IModule
    {
        public string Code => "essai";
        public string Libelle => "Module d'essai";
        public int Appels;
        public void Brancher(PointsEntree points, IReadOnlyDictionary<string, string> parametres)
        {
            points.SAbonner(PointsEntree.DossierCree, _ => { Appels++; return Task.CompletedTask; });
            points.SAbonner(PointsEntree.DossierCree, _ => throw new InvalidOperationException("panne"));
            points.AjouterTarificateur(d => Task.FromResult<PropositionPrix?>(new PropositionPrix(Code, 100m, null)));
        }
    }

    [Fact]
    public async Task Un_module_active_recoit_les_evenements_et_ses_pannes_ne_bloquent_pas()
    {
        var catalogue = new CatalogueModules();
        var m = new ModuleEssai();
        catalogue.Declarer(m);
        var points = new PointsEntree();
        catalogue.Brancher(points, new Dictionary<string, IReadOnlyDictionary<string, string>> { ["essai"] = new Dictionary<string, string>() });
        var erreurs = await points.PublierAsync(new EvenementMetier(PointsEntree.DossierCree, 1, new Dictionary<string, object?>()));
        Assert.Equal(1, m.Appels);
        Assert.Single(erreurs);
        Assert.Equal(100m, (await points.ProposerPrixAsync(new DemandePrix(1, null, new Dictionary<string, object?>()))).Single().PrixVente);
    }

    [Fact]
    public async Task Un_module_non_active_ne_fait_rien()
    {
        var catalogue = new CatalogueModules();
        var m = new ModuleEssai();
        catalogue.Declarer(m);
        var points = new PointsEntree();
        catalogue.Brancher(points, new Dictionary<string, IReadOnlyDictionary<string, string>>());
        await points.PublierAsync(new EvenementMetier(PointsEntree.DossierCree, 1, new Dictionary<string, object?>()));
        Assert.Equal(0, m.Appels);
    }
}

public class TransformationAdresseTests
{
    [Fact]
    public void Transformer_une_adresse_ponctuelle_en_tiers()
    {
        var a = new AdressePonctuelle(" Martin Paul ", "1 rue Y", null, null, "47000", "Agen", "FR", "06 00 00 00 00", null);
        var f = TransformationAdressePonctuelle.VersFiche(a);
        Assert.Equal("Martin Paul", f.RaisonSociale);
        Assert.Equal("47000", f.CodePostal);
        Assert.Empty(f.ChampsObligatoiresManquants());
        Assert.Equal("MARTI47AGE", new GenerateurCodeTiers().Proposer(f.RaisonSociale, f.CodePostal, f.Ville, _ => false));
    }
}
