using Dapper;
using FgTransports.Reprise;
using Npgsql;

namespace FgTransports.Donnees.Tests;

public class GardeLectureTests
{
    [Theory]
    [InlineData("SELECT Code AS cle FROM Tiers")]
    [InlineData("-- commentaire avec DELETE\nSELECT * FROM Dossiers WHERE Sens = 'UPDATE'")]
    [InlineData("WITH x AS (SELECT 1 AS a) SELECT a FROM x;")]
    [InlineData("SELECT [Update], [Insert] FROM [Param_Postes]")]
    public void Lectures_acceptees(string requete) => Assert.Null(GardeLecture.Verifier(requete));

    [Theory]
    [InlineData("DELETE FROM Tiers")]
    [InlineData("UPDATE Tiers SET Nom = 'x'")]
    [InlineData("SELECT * INTO Copie FROM Tiers")]
    [InlineData("SELECT 1; DROP TABLE Tiers")]
    [InlineData("EXEC sp_who")]
    [InlineData("SELECT * FROM OPENROWSET('SQLNCLI', 'x', 'y')")]
    [InlineData("SELECT 1 /* */ ; INSERT INTO T VALUES (1)")]
    [InlineData("   ")]
    public void Ecritures_refusees(string requete) => Assert.NotNull(GardeLecture.Verifier(requete));

    [Fact]
    public void Requetes_par_defaut_toutes_en_lecture()
    {
        foreach (var e in Entites.Toutes)
        {
            Assert.False(string.IsNullOrWhiteSpace(e.RequeteParDefaut), e.Code);
            Assert.Null(GardeLecture.Verifier(e.RequeteParDefaut));
        }
    }

    [Fact]
    public void Compte_en_ecriture_ou_sa_refuse()
    {
        Assert.Empty(VerificationCompte.Refus(new DroitsCompte("fg_lecture", false, false, false, false, 0, 0, 0)));
        Assert.NotEmpty(VerificationCompte.Refus(new DroitsCompte("sa", false, false, false, false, 0, 0, 0)));
        Assert.NotEmpty(VerificationCompte.Refus(new DroitsCompte("x", true, false, false, false, 0, 0, 0)));
        Assert.NotEmpty(VerificationCompte.Refus(new DroitsCompte("x", false, true, false, false, 0, 0, 0)));
        Assert.NotEmpty(VerificationCompte.Refus(new DroitsCompte("x", false, false, true, false, 0, 0, 0)));
        Assert.NotEmpty(VerificationCompte.Refus(new DroitsCompte("x", false, false, false, false, 0, 0, 3)));
        Assert.NotEmpty(VerificationCompte.Refus(new DroitsCompte("x", false, false, false, false, 1, 0, 0)));
    }

    [Fact]
    public void Valeurs_converties_en_texte_neutre()
    {
        var l = new LigneSource { ["Cle"] = " 42 ", ["d"] = new DateTime(2025, 3, 12), ["m"] = 12.5m, ["b"] = true, ["n"] = null };
        var (cle, json) = DepotReprise.VersJson(l, 7);
        Assert.Equal("42", cle);
        Assert.Contains("\"d\":\"2025-03-12\"", json);
        Assert.Contains("\"m\":\"12.5\"", json);
        Assert.Contains("\"b\":\"1\"", json);
        Assert.Equal("7", DepotReprise.VersJson(new LigneSource { ["x"] = 1 }, 7).Cle);
    }
}

[Collection("base")]
public class RepriseTests(BaseDeTest bdd)
{
    private T Valeur<T>(string sql, object? p = null)
    {
        using var c = new NpgsqlConnection(bdd.ChaineAdmin);
        return c.ExecuteScalar<T>(sql, p)!;
    }

    [Fact]
    public async Task Reprise_de_demonstration_conversions_controle_et_rejeu()
    {
        await using var a = await bdd.ConnecterAsync("admin");
        var numeroAvant = Valeur<long>("select prochain from fg.numerotations where code = 'FACTURE'");
        var r = await new ImportWinfret(a).ExecuterAsync(Demonstration.Source());
        Assert.True(r.Reussie);
        Assert.Empty(r.RequetesEnEchec);
        Assert.Equal(7, r.Lues["tiers"]);

        // NON_AFFECTE n'est pas un tiers : il devient une adresse ponctuelle.
        Assert.Equal(0, Valeur<int>("select count(*) from fg.tiers where code = 'NON_AFFECTE'"));
        Assert.Equal("M. DUPONT Jean", Valeur<string>("select destinataire_ponctuel->>'Nom' from fg.dossiers where numero = '10500005'"));
        Assert.Equal("PARTICULIER SANS FICHE", Valeur<string>("select destinataire_ponctuel->>'Nom' from fg.dossiers where numero = '10500003'"));
        // LILLEINTRA → LILLE_LIV en REGIONAL ; STOCK → PRESTA ; FOC → non facturable.
        Assert.Equal("LILLE_LIV REGIONAL", Valeur<string>(
            "select s.code || ' ' || v.code from fg.dossiers d join fg.sens s on s.id = d.sens_id join fg.services v on v.id = d.service_id where d.numero = '10500002'"));
        Assert.Equal("PRESTA", Valeur<string>("select v.code from fg.dossiers d join fg.services v on v.id = d.service_id where d.numero = '10500003'"));
        Assert.False(Valeur<bool>("select facturable from fg.dossiers where numero = '10500004'"));
        // Code Winfret avec espace : mis au format FG.
        Assert.Equal(1, Valeur<int>("select count(*) from fg.tiers where code = 'WCASTEL_33'"));
        // Seuls les dossiers en cours vont dans les plannings ; un vieux dossier groupé garde son étape de groupage.
        Assert.True(Valeur<int>("select count(*) from fg.etapes e join fg.dossiers d on d.id = e.dossier_id where d.numero = '10500005'") > 0);
        Assert.Equal(0, Valeur<int>("select count(*) from fg.etapes e join fg.dossiers d on d.id = e.dossier_id where d.numero = '10500002'"));
        Assert.Equal(1, Valeur<int>("select count(*) from fg.etapes e join fg.dossiers d on d.id = e.dossier_id join fg.groupages g on g.id = e.groupage_id where d.numero = '10500001' and g.numero = '11400001'"));
        // Totaux de taxation, factures déjà envoyées et exportées, dossiers facturés verrouillés.
        Assert.Equal(350m, Valeur<decimal>("select total_vente from fg.dossiers where numero = '10500001'"));
        Assert.Equal(210m, Valeur<decimal>("select total_achat from fg.dossiers where numero = '10500001'"));
        Assert.Equal(3, Valeur<int>("select count(*) from fg.factures where numero like '250001%' and exportee_le is not null and envoyee_le is not null"));
        Assert.True(Valeur<bool>("select verrouille and facture_id is not null from fg.dossiers where numero = '10500001'"));
        Assert.Equal(420m, Valeur<decimal>("select sum(montant) from fg.reglements_affectations a join fg.factures f on f.id = a.facture_id where f.numero = '25000101'"));
        Assert.Equal(12, Valeur<int>("select sum(chargees - rendues) from fg.palettes_mouvements m join fg.tiers t on t.id = m.tiers_id where t.code = 'WCASTEL33'"));
        // Tiers sans activité depuis 3 ans : désactivé.
        Assert.False(Valeur<bool>("select actif from fg.tiers where code = 'WANCIEN75'"));
        Assert.True(Valeur<bool>("select actif from fg.tiers where code = 'WCASTEL33'"));
        // Pas de journal ligne à ligne pendant la reprise, mais un résumé par étape.
        Assert.Equal(0, Valeur<int>("select count(*) from fg.journal where objet_type = 'dossiers' and objet_id = (select id from fg.dossiers where numero = '10500001')"));
        Assert.True(Valeur<int>("select count(*) from fg.journal where objet_type = 'reprise_executions' and operation = 'INTEGRATION'") >= 12);

        // Rapport de contrôle : mêmes chiffres que Winfret.
        var depot = new DepotReprise(a);
        var ctl = await depot.ControleAsync(r.ExecutionId);
        Assert.Contains(ctl, c => c.Rubrique == "Chiffre d'affaires HT" && c.Winfret == 575m && c.Fg == 575m);
        Assert.Contains(ctl, c => c.Libelle == "Dossiers" && c.Ecart == 0);
        Assert.Contains(ctl, c => c.Libelle == "Tiers" && c.Ecart == 0);
        Assert.True(ctl.All(c => !c.EnEcart), string.Join("\n", ctl.Where(c => c.EnEcart).Select(c => $"{c.Rubrique} | {c.Libelle} | {c.Winfret} | {c.Fg}")));
        Assert.DoesNotContain(ctl, c => c.Rubrique == "Soldes clients (TTC)" && c.EnEcart);
        Assert.DoesNotContain(await depot.AnomaliesAsync(r.ExecutionId), x => x.Gravite == "ERREUR");

        // Doublons : les deux fiches Castel sont proposées ensemble.
        var groupes = await depot.GroupesDoublonsAsync();
        Assert.Contains(groupes, g => g.Any(t => t.Code == "WCASTEL33") && g.Any(t => t.Code == "WCASTEL_33"));
        // Classés du plus sûr au moins sûr, la fiche proposée en premier, avec l'activité de chaque fiche.
        var classes = await depot.GroupesDoublonsClassesAsync();
        Assert.Equal(classes.OrderByDescending(g => g.Score).Select(g => g.Score), classes.Select(g => g.Score));
        var castel = classes.Single(g => g.Tiers.Any(t => t.Code == "WCASTEL33") && g.Tiers.Any(t => t.Code == "WCASTEL_33"));
        Assert.Equal(castel.Garde, castel.Tiers[0]);
        Assert.True(castel.Tiers.Sum(t => castel.Activites[t.Id].Dossiers) > 0);

        // Rejouable : une deuxième reprise ne double rien et ne touche pas aux factures.
        var avant = Valeur<int>("select count(*) from fg.dossiers");
        var r2 = await new ImportWinfret(a).ExecuterAsync(Demonstration.Source());
        Assert.Equal(avant, Valeur<int>("select count(*) from fg.dossiers"));
        Assert.Equal(3, r2.Integrees["factures"].Ignores);
        Assert.Equal(0, r2.Integrees["tiers"].Crees);
        Assert.Equal(1, Valeur<int>("select count(*) from fg.dossiers_prefacturation p join fg.dossiers d on d.id = p.dossier_id where d.numero = '10500001'"));
        // Démonstration : la numérotation n'est pas touchée.
        Assert.Equal(numeroAvant, Valeur<long>("select prochain from fg.numerotations where code = 'FACTURE'"));

        // Après fusion des doublons, une nouvelle reprise rattache tout au tiers conservé.
        var garde = Valeur<long>("select id from fg.tiers where code = 'WCASTEL33'");
        var absorbe = Valeur<long>("select id from fg.tiers where code = 'WCASTEL_33'");
        await new FgTransports.Donnees.Depots.DepotTiers(a).FusionnerAsync(garde, absorbe);
        var r3 = await new ImportWinfret(a).ExecuterAsync(Demonstration.Source());
        Assert.Equal(garde, Valeur<long>("select donneur_ordre_id from fg.dossiers where numero = '10500003'"));
        Assert.True(Valeur<bool>("select fusionne_dans_id is not null from fg.tiers where code = 'WCASTEL_33'"));
        Assert.DoesNotContain(await depot.ControleAsync(r3.ExecutionId), c => c.Rubrique == "Soldes clients (TTC)" && c.EnEcart);
        Assert.DoesNotContain(await depot.GroupesDoublonsAsync(), g => g.Any(t => t.Code == "WCASTEL33") && g.Any(t => t.Code == "WCASTEL_33"));
    }

    [Fact]
    public async Task Requete_a_adapter_signalee_sans_bloquer_le_reste()
    {
        await using var a = await bdd.ConnecterAsync("admin");
        var src = Demonstration.Source(nom: "Winfret");
        src.EnEchec.Add("groupages");
        using (var c = new NpgsqlConnection(bdd.ChaineAdmin))
            c.Execute("update fg.numerotations set prochain = least(prochain, 10400000) where code in ('DOSSIER', 'FACTURE')");
        var r = await new ImportWinfret(a).ExecuterAsync(src);
        Assert.True(r.Reussie);
        Assert.Contains("groupages", r.RequetesEnEchec);
        Assert.Contains(await new DepotReprise(a).AnomaliesAsync(r.ExecutionId), x => x.Entite == "groupages" && x.Gravite == "ERREUR");
        Assert.Equal(5, r.Lues["dossiers"]);
        // Reprise réelle : la numérotation continue après les derniers numéros de Winfret.
        Assert.True(Valeur<long>("select prochain from fg.numerotations where code = 'DOSSIER'") >= 10500006);
        Assert.True(Valeur<long>("select prochain from fg.numerotations where code = 'FACTURE'") >= 25000104);
    }

    [Fact]
    public async Task Reprise_reservee_a_l_administrateur()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await Assert.ThrowsAsync<DroitManquantException>(() => new ImportWinfret(e).ExecuterAsync(Demonstration.Source()));
    }
}

/// <summary>Comme sur le PC de test : base remplie avec les données d'exemple, puis reprise de démonstration.</summary>
[Collection("base")]
public class RepriseAvecDonneesExempleTests : IAsyncLifetime
{
    private readonly BaseDeTest _bdd = new();
    public Task InitializeAsync() => _bdd.InitializeAsync();
    public Task DisposeAsync() => _bdd.DisposeAsync();

    [Fact]
    public async Task Demonstration_sans_ecart_sur_une_base_d_exemple()
    {
        await FgTransports.Donnees.Installation.DonneesExemple.ChargerAsync(_bdd.ChaineAdmin);
        await using var a = await _bdd.ConnecterAsync("admin");
        // Grilles tarifaires d'exemple (lot 10) : contrat ATLANTIQUE FRET vers le Nord, grille générale ailleurs.
        var tarifs = new FgTransports.Donnees.Depots.DepotTarifs(a);
        var atlan = (await new FgTransports.Donnees.Depots.DepotTiers(a).LireParCodeAsync("ATLAN33MER"))!.Id;
        var girof = (await new FgTransports.Donnees.Depots.DepotTiers(a).LireParCodeAsync("GIROF33BRU"))!.Id;
        Assert.Equal(150m, (await tarifs.ProposerAsync(girof, "59", 1, DateTime.Today))!.Prix);
        Assert.Equal(135m, (await tarifs.ProposerAsync(atlan, "59", 1, DateTime.Today))!.Prix);
        Assert.Equal(94m, (await tarifs.ProposerAsync(atlan, "33", 2, DateTime.Today))!.Prix);   // pas dans son contrat : grille générale
        Assert.Null(await tarifs.ProposerAsync(girof, "59", 9, DateTime.Today));
        var r = await new ImportWinfret(a).ExecuterAsync(Demonstration.Source());
        var ctl = await new DepotReprise(a).ControleAsync(r.ExecutionId);
        Assert.True(ctl.All(c => !c.EnEcart), string.Join("\n", ctl.Where(c => c.EnEcart).Select(c => $"{c.Rubrique} | {c.Libelle} | {c.Winfret} | {c.Fg}")));
        Assert.Empty(r.RequetesEnEchec);
        var r2 = await new ImportWinfret(a).ExecuterAsync(Demonstration.Source());
        Assert.Equal(0, r2.Integrees.Where(k => k.Key is "tiers" or "dossiers" or "factures" or "groupages").Sum(k => k.Value.Crees));
    }
}
