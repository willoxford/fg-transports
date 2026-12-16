using Dapper;
using FgTransports.Domaine.Dossiers;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

/// <summary>
/// Statistiques (lot 9). Les dossiers sont datés de 2040-2041 pour ne pas se mêler à ceux des autres tests.
/// </summary>
[Collection("base")]
public class StatistiquesTests(BaseDeTest bdd)
{
    private static async Task<long> Tiers(Base e, string code, bool donneur = true)
        => (await new DepotTiers(e).LireParCodeAsync(code))?.Id
           ?? (await new DepotTiers(e).CreerAsync(new FicheTiers
           {
               Code = code,
               RaisonSociale = code + " SAS",
               CodePostal = "33610",
               Ville = "Cestas",
               PaysCode = "FR",
               EstDonneurOrdre = donneur
           })).Id;

    private static async Task<FicheDossier> Dossier(Base e, long donneur, DateTime enlevement, decimal vente, decimal achat,
        bool facturable = true, decimal quantite = 2, decimal poids = 800, decimal ml = 0.8m, string sens = "BORD_LIV")
    {
        var d = await e.Dossiers().NouveauAsync();
        d.DonneurOrdreId = donneur;
        d.Facturable = facturable;
        d.ExpediteurId = await Tiers(e, "STEXP33CES", donneur: false);
        d.DestinataireId = await Tiers(e, "STDES47AGE", donneur: false);
        d.SensId = await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>("select id from fg.sens where code = @sens", new { sens }));
        d.ServiceId = await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>("select id from fg.services where code = 'REGIONAL'"));
        d.DateEnlevement = enlevement;
        d.Marchandises = [new MarchandiseDossier { Quantite = quantite, Description = "Palettes" }];
        d.Quantite = quantite; d.PoidsKg = poids; d.Ml = ml; d.MlForce = true;
        var a301 = await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>("select id from fg.articles where code = '301'"));
        var st = await Tiers(e, "STSOUS33", donneur: false);
        d.Prefacturation = [new PrefacturationDossier { ArticleId = a301, PrixVente = vente, PrixAchat = achat, SousTraitantId = achat == 0 ? null : st }];
        await new DepotDossiers(e).CreerAsync(d);
        return d;
    }

    [Fact]
    public async Task CA_marges_FOC_par_client_par_jour_et_comparaison()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var a = await bdd.ConnecterAsync("admin");
        await using var c = await bdd.ConnecterAsync("compta");
        var client = await Tiers(e, "STATDO33");
        var autre = await Tiers(e, "STATDO47");

        var d1 = await Dossier(e, client, new DateTime(2041, 3, 5), 300, 200);
        var d2 = await Dossier(e, client, new DateTime(2041, 3, 5), 150.55m, 0, quantite: 1, poids: 120.5m, ml: 0.4m);
        var foc = await Dossier(e, client, new DateTime(2041, 3, 12), 99, 40, facturable: false, quantite: 3, poids: 1000, ml: 1.2m);
        await Dossier(e, autre, new DateTime(2041, 3, 12), 1000, 900, sens: "LILLE_LIV");
        await Dossier(e, client, new DateTime(2041, 4, 2), 500, 100);           // hors période (avril)
        await Dossier(e, client, new DateTime(2040, 3, 20), 200, 150);          // année N-1

        var mars = new FiltreStatistiques(new DateTime(2041, 3, 1), new DateTime(2041, 3, 31));

        // --- Administrateur : tout, marges comprises.
        var sa = new DepotStatistiques(a);
        Assert.True(await sa.VoitMargesAsync());
        var lignes = await sa.ParClientAsync(mars);
        var l = Assert.Single(lignes, x => x.TiersId == client);
        Assert.Equal(3, l.Dossiers);
        Assert.Equal(1, l.DossiersFoc);
        Assert.Equal(6m, l.Quantite);                 // le FOC compte dans les volumes…
        Assert.Equal(1920.5m, l.PoidsKg);
        Assert.Equal(2.4m, l.Ml);
        Assert.Equal(450.55m, l.Ca);                  // … mais pas dans le CA
        Assert.Equal(200m, l.Achats);                 // ni dans les achats
        Assert.Equal(250.55m, l.Marge);
        Assert.Equal(55.6m, l.TauxMarge);
        Assert.Equal("STATDO47", lignes[0].Code);     // trié par CA décroissant
        Assert.Equal(31.1m, l.PartCa);                // 450,55 / 1450,55

        var detail = await sa.DossiersClientAsync(client, mars);
        Assert.Equal([d1.Numero, d2.Numero, foc.Numero], detail.Select(x => x.Numero).Where(n => n == d1.Numero || n == d2.Numero || n == foc.Numero).ToList());
        var df = Assert.Single(detail, x => x.Id == foc.Id);
        Assert.Equal(0m, df.Ca);
        Assert.Equal("Non facturable (FOC)", df.Situation);
        Assert.Equal(100m, Assert.Single(detail, x => x.Id == d1.Id).Marge);

        var jours = await sa.ParJourAsync(mars);
        var j5 = Assert.Single(jours, x => x.Jour == new DateTime(2041, 3, 5));
        Assert.Equal(2, j5.Dossiers);
        Assert.Equal(450.55m, j5.Ca);
        var j12 = Assert.Single(jours, x => x.Jour == new DateTime(2041, 3, 12));
        Assert.Equal(2, j12.Dossiers);
        Assert.Equal(1, j12.DossiersFoc);
        Assert.Equal(1000m, j12.Ca);
        Assert.Equal(100m, j12.Marge);

        // Filtre par sens : seul le dossier LILLE_LIV reste.
        var lille = await a.AvecConnexionAsync(x => x.ExecuteScalarAsync<long>("select id from fg.sens where code = 'LILLE_LIV'"));
        var jl = await sa.ParJourAsync(mars with { SensId = lille });
        Assert.Equal(1000m, Assert.Single(jl).Ca);

        var comp = await sa.ComparaisonAsync(2041, null, new DateTime(2041, 12, 31));
        Assert.Equal(12, comp.Count);
        Assert.Equal(4, comp[2].DossiersN);
        Assert.Equal(1450.55m, comp[2].CaN);
        Assert.Equal(1, comp[2].DossiersN1);
        Assert.Equal(200m, comp[2].CaN1);
        Assert.Equal(625.3m, comp[2].EvolutionCa);
        Assert.Equal(500m, comp[3].CaN);
        Assert.Equal(1950.55m, comp[11].CumulCaN);

        // --- Compta : voit aussi les marges.
        Assert.Equal(250.55m, (await new DepotStatistiques(c).ParClientAsync(mars)).Single(x => x.TiersId == client).Marge);

        // --- Exploitation : volumes et CA, mais ni achats ni marges (masqués par la base elle-même).
        var se = new DepotStatistiques(e);
        Assert.False(await se.VoitMargesAsync());
        var le = (await se.ParClientAsync(mars)).Single(x => x.TiersId == client);
        Assert.Equal(450.55m, le.Ca);
        Assert.Null(le.Achats);
        Assert.Null(le.Marge);
        Assert.Null(le.TauxMarge);
        Assert.All(await se.DossiersClientAsync(client, mars), x => Assert.Null(x.Marge));
        Assert.All(await se.ParJourAsync(mars), x => Assert.Null(x.Achats));
        Assert.All(await se.ComparaisonAsync(2041, null, DateTime.Today), x => Assert.Null(x.MargeN));

        // Période à l'envers : refusée avec un message clair.
        await Assert.ThrowsAsync<ErreurMetier>(() => sa.ParJourAsync(new FiltreStatistiques(new DateTime(2041, 3, 31), new DateTime(2041, 3, 1))));
    }

    [Fact]
    public async Task Droits_statistiques_et_type_Direction()
    {
        await using var cnx = new Npgsql.NpgsqlConnection(bdd.ChaineAdmin);
        var droits = (await cnx.QueryAsync<(string, string)>(
            """
            select t.nom, d.droit_code from fg.types_compte_droits d join fg.types_compte t on t.id = d.type_compte_id
            where d.droit_code like 'statistiques.%'
            """)).ToHashSet();
        Assert.Contains(("Direction", "statistiques.marges"), droits);
        Assert.Contains(("Compta", "statistiques.marges"), droits);
        Assert.Contains(("Exploitation", "statistiques.consulter"), droits);
        Assert.DoesNotContain(("Exploitation", "statistiques.marges"), droits);
        Assert.DoesNotContain(("Secrétariat", "statistiques.marges"), droits);

        // Sans le droit de consulter, la base refuse.
        await using var e = await bdd.ConnecterAsync("exploit");
        await cnx.ExecuteAsync("delete from fg.types_compte_droits where droit_code = 'statistiques.consulter' and type_compte_id = (select id from fg.types_compte where nom = 'Exploitation')");
        try
        {
            await Assert.ThrowsAsync<DroitManquantException>(() => new DepotStatistiques(e).ParClientAsync(new FiltreStatistiques(new DateTime(2041, 1, 1), new DateTime(2041, 1, 31))));
        }
        finally
        {
            await cnx.ExecuteAsync("insert into fg.types_compte_droits (type_compte_id, droit_code) select id, 'statistiques.consulter' from fg.types_compte where nom = 'Exploitation'");
        }
    }
}
