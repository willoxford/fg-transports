using Dapper;
using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

/// <summary>1.16.0 — réponses de Ludovic du 11/12/2026 : remboursement d'avoir, clients d'une hausse gasoil (migration 0024).</summary>
[Collection("base")]
public class ReponsesLudovicTests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    private readonly BaseDeTest _bdd = bdd;

    [Fact]
    public async Task Remboursement_d_un_avoir_est_une_ligne_avec_son_historique()
    {
        await using var e = await _bdd.ConnecterAsync("exploit");
        await using var c = await _bdd.ConnecterAsync("compta");
        var client = await Tiers(e, "RLRB" + Hasard()[..5]);
        var d = await Livre(e, client, 100);
        var f = new DepotFacturation(c);
        var id = await f.EmettreAsync(client, [d.Id], DateTime.Today, false);            // 120 € TTC
        await f.EnregistrerReglementAsync(client, DateTime.Today, null, 120, "VIR1", null, [(id, 120m)]);
        await f.AvoirAsync(id, null, DateTime.Today, "Annulation");                       // -120 € : à rendre au client
        Assert.Equal(-120m, (await f.SuiviAsync(tiersId: client)).Single(x => x.Id == id).Reste);

        // Trop ou rien à rembourser : refusé.
        await Assert.ThrowsAsync<ErreurMetier>(() => f.EnregistrerRemboursementAsync(client, DateTime.Today, null, 150, null, null, [(id, 150m)]));
        await Assert.ThrowsAsync<ErreurMetier>(() => f.EnregistrerRemboursementAsync(client, DateTime.Today, null, 120, null, null, []));

        await f.EnregistrerRemboursementAsync(client, DateTime.Today, null, 120, "VIR SORTANT", "Avoir remboursé", [(id, 120m)]);
        Assert.Equal(0m, (await f.SuiviAsync(tiersId: client)).Single(x => x.Id == id).Reste);
        var lignes = (await f.ReglementsAsync(DateTime.Today)).Where(r => r.TiersId == client).ToList();
        var remb = Assert.Single(lignes, r => r.Sens == "REMBOURSEMENT");
        Assert.Equal(-120m, remb.Montant);
        Assert.Equal(0m, remb.NonAffecte);
        Assert.Equal("Remboursement", remb.Type);
        Assert.Single(lignes, r => r.Sens == "ENCAISSEMENT" && r.Montant == 120m);
        Assert.Equal(1, Valeur<int>("select count(*) from fg.journal where objet_type = 'factures' and objet_id = @id and operation = 'REMBOURSEMENT'", new { id }));

        // Plus rien à rembourser.
        await Assert.ThrowsAsync<ErreurMetier>(() => f.EnregistrerRemboursementAsync(client, DateTime.Today, null, 1, null, null, [(id, 1m)]));
        // Un exploitant ne saisit pas de remboursement.
        await Assert.ThrowsAsync<DroitManquantException>(() => new DepotFacturation(e).EnregistrerRemboursementAsync(client, DateTime.Today, null, 1, null, null, [(id, 1m)]));
    }

    [Fact]
    public async Task Ajouter_puis_retirer_un_client_d_une_hausse_gasoil()
    {
        await using var e = await _bdd.ConnecterAsync("exploit");
        await using var a = await _bdd.ConnecterAsync("admin");
        var x = Hasard()[..5];
        var premier = await Tiers(e, "RLG1" + x);
        var retardataire = await Tiers(e, "RLG2" + x);
        var habituel = await Tiers(e, "RLG3" + x);
        Executer("update fg.tiers set soumis_hausse_gasoil = (id = @habituel) where id in (@premier, @retardataire, @habituel)", new { premier, retardataire, habituel });
        var d1 = await Livre(e, premier, 100);
        var d2 = await Livre(e, retardataire, 200);
        var g = new DepotGasoil(a);
        var b301 = (await g.ArticleAsync("gasoil.article_base", "301"))!.Value;
        var a999 = (await g.ArticleAsync("gasoil.article_hausse", "999"))!.Value;
        // Période propre à ce test (un an en arrière), pour ne pas croiser les autres hausses de la base de test.
        foreach (var dd in new[] { d1, d2 })
            Executer("update fg.dossiers set date_enlevement = date '2025-03-10' where id = @Id", dd);
        DateTime du = new(2025, 3, 1), au = new(2025, 3, 31);

        decimal? Hausse(long dossier) => Valeur<decimal?>("select sum(prix_vente) from fg.dossiers_prefacturation where dossier_id = @dossier and hausse_gasoil_id is not null", new { dossier });

        var h = await g.AppliquerAsync([premier], du, au, 10m, b301, a999);
        Assert.Equal(10.00m, Hausse(d1.Id));
        Assert.Null(Hausse(d2.Id));
        // La liste habituelle n'est pas remplacée : le client habituel reste coché.
        Assert.True(Valeur<bool>("select soumis_hausse_gasoil from fg.tiers where id = @habituel", new { habituel }));

        // Le retardataire est ajouté à la hausse du mois.
        await g.ModifierClientsAsync(h, [premier, retardataire]);
        Assert.Equal(20.00m, Hausse(d2.Id));
        Assert.Equal([premier, retardataire], (await g.ClientsAsync(h)).Order().ToList());

        // Le % change : tous les dossiers non facturés de la liste suivent.
        await g.ModifierPourcentageAsync(h, 15m);
        Assert.Equal(15.00m, Hausse(d1.Id));
        Assert.Equal(30.00m, Hausse(d2.Id));

        // Retirer le premier : il perd sa ligne, et n'est plus coché par défaut.
        await g.ModifierClientsAsync(h, [retardataire]);
        Assert.Null(Hausse(d1.Id));
        Assert.False(Valeur<bool>("select soumis_hausse_gasoil from fg.tiers where id = @premier", new { premier }));
        var op = Assert.Single(await g.OperationsAsync(), o => o.Id == h);
        Assert.Equal(1, op.NbDossiers);
        Assert.Equal(30.00m, op.MontantTotal);
        Assert.Contains("ajoutés", Valeur<string>("select string_agg(resume, ' | ') from fg.journal where objet_type = 'hausses_gasoil' and objet_id = @h", new { h }));

        await Assert.ThrowsAsync<ErreurMetier>(() => g.ModifierClientsAsync(h, []));
        await Assert.ThrowsAsync<DroitManquantException>(() => new DepotGasoil(e).ModifierClientsAsync(h, [premier]));
    }
}
