using Dapper;
using FgTransports.Documents;
using FgTransports.Domaine.Dossiers;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

[Collection("base")]
public class ImpressionsTests(BaseDeTest bdd)
{
    [Fact]
    public async Task Documents_d_un_dossier_et_d_un_groupage()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        async Task<long> T(string code, bool st = false) => (await new DepotTiers(e).LireParCodeAsync(code))?.Id
            ?? (await new DepotTiers(e).CreerAsync(new FicheTiers { Code = code, RaisonSociale = code + " SARL", CodePostal = "33610", Ville = "Cestas", EstSousTraitant = st, Email = "st@exemple.fr" })).Id;
        var st = await T("IMPST33CES", true);
        var d = await e.Dossiers().NouveauAsync();
        d.DonneurOrdreId = await T("IMPDO33CES");
        d.ExpediteurId = await T("IMPEX33CES");
        d.DestinatairePonctuel = new AdressePonctuelle("M. DURAND", "1 rue Y", null, null, "47000", "Agen");
        d.SensId = await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>("select id from fg.sens where code = 'BORD_LIV'"));
        d.ServiceId = await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>("select id from fg.services where code = 'REGIONAL'"));
        d.Marchandises = [new MarchandiseDossier { Quantite = 3, EmballageId = await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>("select id from fg.emballages where code = 'PAL80120'")) }];
        d.PoidsKg = 900; d.RefEnlevement = "CMD1"; d.RefLivraison = "BL7"; d.PalettesConsignees = true; d.PalettesNombre = 3;
        d.LivraisonParId = st;
        d.Prefacturation = [new PrefacturationDossier { ArticleId = await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>("select id from fg.articles where code = '301'")), PrixVente = 300, PrixAchat = 210, SousTraitantId = st }];
        await new DepotDossiers(e).CreerAsync(d);

        var imp = new DepotImpressions(e);
        var cmr = await imp.CmrAsync(d.Id);
        Assert.Equal("M. DURAND", cmr.Destinataire.Nom);
        Assert.Equal("BL7", cmr.RefBl);
        Assert.True(PdfTraceur.Produire(new GabaritCmr(cmr)).Length > 1000);

        var etiquettes = await imp.EtiquettesAsync([d.Id]);
        Assert.Equal(3, etiquettes.Count);                       // une par palette
        Assert.Equal("47", etiquettes[0].Departement);
        Assert.Equal("3", $"{etiquettes[2].Rang}");

        var (conf, mail) = await imp.ConfirmationAsync(d.Id);
        Assert.Equal(ModeConfirmation.Livraison, conf.Mode);
        Assert.Equal(210m, conf.PrixAchat);
        Assert.Equal(3, conf.PalettesEurope);
        Assert.Equal("st@exemple.fr", mail);
        Assert.Contains("92-1445", conf.Conditions);

        var etapes = (await new DepotPlannings(e).LignesAsync(new FiltrePlanning((await new DepotPlannings(e).TypesAsync()).Select(t => t.Id).ToList())))
            .Where(l => l.DossierId == d.Id).Select(l => l.EtapeId).ToList();
        var g = await new DepotGroupages(e).CreerAsync(new FicheGroupage { Nature = "DISTRIBUTION", ChauffeurId = await T("IMPCH33CES") }, etapes);
        var manifeste = await imp.ManifesteAsync(g.Id);
        Assert.Single(manifeste.Lignes);
        Assert.Equal(900m, manifeste.Poids);
        Assert.True(PdfTraceur.Produire(new GabaritManifeste(manifeste)).Length > 1000);

        await imp.NoterAsync("groupages", g.Id, "MANIFESTE", "IMPRESSION", "Imprimante quai", 2);
        Assert.Equal("Imprimante quai", Assert.Single(await imp.HistoriqueAsync("groupages", g.Id)).Imprimante);
    }
}

internal static class Raccourcis
{
    public static DepotDossiers Dossiers(this Base b) => new(b);
}
