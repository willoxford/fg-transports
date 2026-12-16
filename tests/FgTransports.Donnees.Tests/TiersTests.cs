using Dapper;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees;
using FgTransports.Donnees.Depots;
using FgTransports.Donnees.Installation;
using Npgsql;

namespace FgTransports.Donnees.Tests;

[Collection("base")]
public class TiersTests(BaseDeTest bdd)
{
    private static FicheTiers Nouveau(string code, string nom, string cp = "33000", string ville = "Bordeaux")
        => new() { Code = code, RaisonSociale = nom, CodePostal = cp, Ville = ville, EstDonneurOrdre = true };

    [Fact]
    public async Task Creation_lecture_modification()
    {
        await using var b = await bdd.ConnecterAsync("exploit");
        var depot = new DepotTiers(b);
        var gen = new GenerateurCodeTiers();
        var code = await gen.ProposerAsync("BEADE TRANSPORT", "47450", "Colayrac-Saint-Cirq", depot.CodesCommencantParAsync);
        var t = await depot.CreerAsync(new FicheTiers { Code = code, RaisonSociale = "BEADE TRANSPORT", CodePostal = "47450", Ville = "Colayrac-Saint-Cirq" });
        Assert.StartsWith("BEADE47COL", t.Code);
        Assert.Equal(1, t.Version);

        var lu = (await depot.LireAsync(t.Id))!;
        Assert.Equal(b.Session.UtilisateurId, lu.CreePar);
        lu.Telephone = "05 53 00 00 00";
        await depot.ModifierAsync(lu);
        Assert.Equal(2, lu.Version);

        // Le code suivant proposé pour le même nom prend un chiffre.
        var code2 = await gen.ProposerAsync("BEADE TRANSPORT", "47450", "Colayrac-Saint-Cirq", depot.CodesCommencantParAsync);
        Assert.NotEqual(t.Code, code2);
        Assert.StartsWith("BEADE47COL", code2);
    }

    [Fact]
    public async Task Code_en_double_refuse()
    {
        await using var b = await bdd.ConnecterAsync("exploit");
        var depot = new DepotTiers(b);
        await depot.CreerAsync(Nouveau("DOUBL33BOR", "DOUBLE"));
        var ex = await Assert.ThrowsAsync<ErreurMetier>(() => depot.CreerAsync(Nouveau("doubl33bor", "AUTRE")));
        Assert.Equal("Ce code existe déjà : choisissez-en un autre.", ex.Message);
    }

    [Fact]
    public async Task Champs_obligatoires()
    {
        await using var b = await bdd.ConnecterAsync("exploit");
        var ex = await Assert.ThrowsAsync<ErreurMetier>(() => new DepotTiers(b).CreerAsync(new FicheTiers { Code = "X", RaisonSociale = "X" }));
        Assert.Equal("À compléter : code postal, ville.", ex.Message);
    }

    [Fact]
    public async Task Modification_simultanee_jamais_ecrasee()
    {
        await using var a = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        var t = await new DepotTiers(a).CreerAsync(Nouveau("CONFL33BOR", "CONFLIT"));

        var vueA = (await new DepotTiers(a).LireAsync(t.Id))!;
        var vueC = (await new DepotTiers(c).LireAsync(t.Id))!;
        vueC.Telephone = "01";
        await new DepotTiers(c).ModifierAsync(vueC);

        vueA.Telephone = "02";
        var ex = await Assert.ThrowsAsync<ConflitModificationException>(() => new DepotTiers(a).ModifierAsync(vueA));
        Assert.Equal("Coline Compta", ex.Auteur);
        Assert.Contains("Coline Compta", ex.Message);
        Assert.Equal("01", (await new DepotTiers(a).LireAsync(t.Id))!.Telephone);
    }

    [Fact]
    public async Task Chaque_modification_est_journalisee_avec_le_detail()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var t = await new DepotTiers(e).CreerAsync(Nouveau("JOURN33BOR", "JOURNAL"));
        t.Ville = "Mérignac";
        await new DepotTiers(e).ModifierAsync(t);

        await using var admin = await bdd.ConnecterAsync("admin");
        var lignes = await new DepotSysteme(admin).JournalAsync(new FiltreJournal(null, null, null, "tiers", t.Id, null));
        Assert.Equal(["MODIFICATION", "CREATION"], lignes.Select(l => l.Operation));
        Assert.All(lignes, l => Assert.Equal("EXPLOIT", l.UtilisateurLogin));
        Assert.Contains("Mérignac", lignes[0].Details);
        Assert.Contains("\"avant\": \"Bordeaux\"", lignes[0].Details);
        Assert.DoesNotContain("version", lignes[0].Details);
    }

    [Fact]
    public async Task Rib_reserve_a_compta_et_secretariat()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        var t = await new DepotTiers(e).CreerAsync(Nouveau("RIBTE33BOR", "RIB TEST"));
        var rib = new RibTiers { TiersId = t.Id, Iban = "fr76 3000 6000 0112 3456 7890 189", Titulaire = "RIB TEST" };

        await Assert.ThrowsAsync<DroitManquantException>(() => new DepotTiers(e).EnregistrerRibAsync(rib));
        await new DepotTiers(c).EnregistrerRibAsync(rib);
        Assert.Equal("FR7630006000011234567890189", Assert.Single(await new DepotTiers(c).ListerRibAsync(t.Id)).Iban);

        // Un second RIB par défaut remplace le premier comme RIB par défaut.
        await new DepotTiers(c).EnregistrerRibAsync(new RibTiers { TiersId = t.Id, Iban = "BE68539007547034" });
        var ribs = await new DepotTiers(c).ListerRibAsync(t.Id);
        Assert.Equal(2, ribs.Count);
        Assert.Single(ribs, r => r.ParDefaut);
    }

    [Fact]
    public async Task Suppression_reservee_et_impossible_si_le_tiers_sert()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var admin = await bdd.ConnecterAsync("admin");
        var t = await new DepotTiers(e).CreerAsync(Nouveau("SUPPR33BOR", "SUPPRESSION"));
        await Assert.ThrowsAsync<DroitManquantException>(() => new DepotTiers(e).SupprimerAsync(t.Id, t.Version));

        var article = await admin.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>("select id from fg.articles where code = '301'"));
        await new DepotTiers(e).EnregistrerPrefacturationAsync(t.Id, [new LignePrefacturationDefaut { ArticleId = article, PrixVente = 100m }]);
        // Les lignes par défaut partent avec le tiers ; un tiers utilisé ailleurs (agence) ne peut pas être supprimé.
        await new DepotTiers(admin).SupprimerAsync(t.Id, t.Version);
        var agence = (await new DepotTiers(admin).LireParCodeAsync("MAZZA33CAZ"))!;
        var ex = await Assert.ThrowsAsync<ErreurMetier>(() => new DepotTiers(admin).SupprimerAsync(agence.Id, agence.Version));
        Assert.Contains("utilisée ailleurs", ex.Message);
    }

    [Fact]
    public async Task Alerte_doublons()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var depot = new DepotTiers(e);
        var existant = await depot.CreerAsync(new FicheTiers
        {
            Code = "DUPON31TOU",
            RaisonSociale = "SARL Dupont Logistique",
            Adresse1 = "12 avenue des Lilas",
            CodePostal = "31000",
            Ville = "Toulouse",
            Siren = "732 829 320",
        });
        await depot.CreerAsync(Nouveau("AUTRE31TOU", "Martin Fret", "31000", "Toulouse"));

        var parNom = await depot.RechercherDoublonsAsync(new FicheTiers { RaisonSociale = "DUPONT LOGISTIQUE", CodePostal = "31100", Ville = "TOULOUSE" });
        Assert.Equal(existant.Id, Assert.Single(parNom).Tiers.Id);

        var parSiren = await depot.RechercherDoublonsAsync(new FicheTiers { RaisonSociale = "Autre nom", CodePostal = "75001", Ville = "Paris", TvaIntra = "FR 44 732829320" });
        Assert.Contains(RaisonDoublon.MemeSiren, Assert.Single(parSiren).Raisons);

        var parAdresse = await depot.RechercherDoublonsAsync(new FicheTiers { RaisonSociale = "ZZZ", Adresse1 = "12, Avenue des Lilas", CodePostal = "31000", Ville = "Toulouse" });
        Assert.Contains(RaisonDoublon.MemeAdresse, Assert.Single(parAdresse).Raisons);

        Assert.Empty(await depot.RechercherDoublonsAsync(new FicheTiers { RaisonSociale = "Société Inconnue", CodePostal = "64000", Ville = "Pau" }));
    }

    [Fact]
    public async Task Recherche_pour_le_choix_d_un_tiers()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var depot = new DepotTiers(e);
        await depot.CreerAsync(Nouveau("CHOIX33BOR", "CHOIX ALPHA"));
        await depot.CreerAsync(Nouveau("CHOIX33BOR1", "CHOIX BETA"));
        var chauffeur = Nouveau("CHOIX33MER", "CHOIX CHAUFFEUR"); chauffeur.EstDonneurOrdre = false; chauffeur.EstChauffeur = true;
        await depot.CreerAsync(chauffeur);
        var bloque = Nouveau("CHOIX33PES", "CHOIX INACTIF"); bloque.Actif = false;
        await depot.CreerAsync(bloque);

        var r = await depot.RechercherAsync("choix33bor");
        Assert.Equal(["CHOIX33BOR", "CHOIX33BOR1"], r.Select(x => x.Code));
        Assert.Equal(["CHOIX33MER"], (await depot.RechercherAsync("choix", RoleTiers.Chauffeur)).Select(x => x.Code));
        Assert.Contains(await depot.RechercherAsync("beta"), x => x.Code == "CHOIX33BOR1");
    }

    [Fact]
    public async Task Fusion_de_deux_tiers()
    {
        await using var admin = await bdd.ConnecterAsync("admin");
        await using var e = await bdd.ConnecterAsync("exploit");
        var depot = new DepotTiers(admin);
        var garde = await depot.CreerAsync(Nouveau("FUSIO33BOR", "FUSION GARDE"));
        var absorbe = Nouveau("FUSIO33BOR1", "FUSION DOUBLON"); absorbe.EstDonneurOrdre = false; absorbe.EstSousTraitant = true;
        absorbe = await depot.CreerAsync(absorbe);
        var ancien = await depot.CreerAsync(Nouveau("FUSIO33BOR2", "FUSION ANCIEN"));
        await depot.FusionnerAsync(absorbe.Id, ancien.Id); // une fusion antérieure dans le tiers absorbé

        await depot.EnregistrerRibAsync(new RibTiers { TiersId = garde.Id, Iban = "FR7630006000011234567890189" });
        await depot.EnregistrerRibAsync(new RibTiers { TiersId = absorbe.Id, Iban = "BE68539007547034" });
        var article = await admin.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>("select id from fg.articles where code = '328'"));
        await depot.EnregistrerPrefacturationAsync(absorbe.Id, [new LignePrefacturationDefaut { ArticleId = article, PrixVente = 25m }]);

        // L'exploitation n'a pas le droit de fusionner.
        await Assert.ThrowsAsync<DroitManquantException>(() => new DepotTiers(e).FusionnerAsync(garde.Id, absorbe.Id));

        var bilan = await depot.FusionnerAsync(garde.Id, absorbe.Id);
        Assert.Contains(bilan, x => x.Table == "tiers_rib.tiers_id" && x.Lignes == 1);
        Assert.Contains(bilan, x => x.Table == "tiers_prefacturation_defaut.tiers_id" && x.Lignes == 1);

        var ribs = await depot.ListerRibAsync(garde.Id);
        Assert.Equal(2, ribs.Count);
        Assert.Equal("FR7630006000011234567890189", Assert.Single(ribs, r => r.ParDefaut).Iban);
        Assert.Single(await depot.ListerPrefacturationAsync(garde.Id));

        var g = (await depot.LireAsync(garde.Id))!;
        Assert.True(g.EstDonneurOrdre && g.EstSousTraitant); // les rôles s'additionnent
        var a = (await depot.LireAsync(absorbe.Id))!;
        Assert.False(a.Actif);
        Assert.Equal(garde.Id, a.FusionneDansId);
        Assert.Equal(garde.Id, (await depot.LireAsync(ancien.Id))!.FusionneDansId);
        Assert.DoesNotContain(await depot.ListerAsync(), x => x.Id == absorbe.Id);

        var journal = await new DepotSysteme(admin).JournalAsync(new FiltreJournal(null, null, null, "tiers", garde.Id, "absorbé"));
        Assert.Equal("FUSION", journal[0].Operation);

        var ex = await Assert.ThrowsAsync<ErreurMetier>(() => depot.FusionnerAsync(garde.Id, garde.Id));
        Assert.Equal("FG010", ex.Code);
    }

    [Fact]
    public async Task Documents_lies()
    {
        var dossier = Path.Combine(Path.GetTempPath(), "fgdocs_" + Guid.NewGuid().ToString("N"));
        await using (var sa = new NpgsqlConnection(bdd.ChaineAdmin))
            await sa.ExecuteAsync("update fg.parametres set valeur = @dossier where cle = 'documents.dossier'", new { dossier });
        var source = Path.Combine(Path.GetTempPath(), "kbis_" + Guid.NewGuid().ToString("N") + ".pdf");
        await File.WriteAllTextAsync(source, "%PDF-1.4 essai");
        try
        {
            await using var e = await bdd.ConnecterAsync("exploit");
            var t = await new DepotTiers(e).CreerAsync(Nouveau("DOCUM33BOR", "DOCUMENTS"));
            var depot = new DepotDocuments(e);
            var doc = await depot.JoindreAsync("tiers", t.Id, source, null, "Kbis");
            Assert.Equal("application/pdf", doc.TypeMime);
            var liste = await depot.ListerAsync("tiers", t.Id);
            Assert.Equal("EXPLOIT", Assert.Single(liste).CreeParLogin);
            var chemin = await depot.CheminAsync(liste[0]);
            Assert.Equal("%PDF-1.4 essai", await File.ReadAllTextAsync(chemin));

            await File.AppendAllTextAsync(chemin, "falsification");
            var ex = await Assert.ThrowsAsync<ErreurMetier>(() => depot.CheminAsync(liste[0]));
            Assert.Contains("altéré", ex.Message);
        }
        finally
        {
            File.Delete(source);
            if (Directory.Exists(dossier)) Directory.Delete(dossier, true);
        }
    }
}
