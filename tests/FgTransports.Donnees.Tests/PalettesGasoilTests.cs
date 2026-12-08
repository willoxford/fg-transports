using Dapper;
using FgTransports.Documents;
using FgTransports.Domaine.Dossiers;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

[Collection("base")]
public class PalettesGasoilTests(BaseDeTest bdd)
{
    private static async Task<long> Tiers(Base e, string code, bool donneur = true)
        => (await new DepotTiers(e).LireParCodeAsync(code))?.Id
           ?? (await new DepotTiers(e).CreerAsync(new FicheTiers { Code = code, RaisonSociale = code + " SAS", CodePostal = "33610", Ville = "Cestas", EstDonneurOrdre = donneur, Email = "c@exemple.fr" })).Id;

    private static async Task<FicheDossier> Dossier(Base e, long donneur, DateTime enlevement, decimal prix301, bool europe = false, bool facturable = true)
    {
        var d = await e.Dossiers().NouveauAsync();
        d.DonneurOrdreId = donneur;
        d.ExpediteurId = await Tiers(e, "PGEXP33CES", false);
        d.DestinataireId = await Tiers(e, "PGDES47AGE", false);
        d.SensId = await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>("select id from fg.sens where code = 'BORD_LIV'"));
        d.ServiceId = await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>("select id from fg.services where code = 'REGIONAL'"));
        d.DateEnlevement = enlevement;
        d.Facturable = facturable;
        d.PalettesConsignees = europe; d.PalettesNombre = europe ? 3 : null;
        d.Prefacturation = [
            new PrefacturationDossier { ArticleId = await Article(e, "301"), PrixVente = prix301, PrixAchat = 100 },
            new PrefacturationDossier { ArticleId = await Article(e, "328"), PrixVente = 30 }];
        await new DepotDossiers(e).CreerAsync(d);
        return d;
    }

    private static Task<long> Article(Base e, string code)
        => e.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>("select id from fg.articles where code = @code", new { code }));

    private static Task<List<PrefacturationDossier>> Lignes(Base e, long dossier)
        => e.AvecConnexionAsync(async c => (await c.QueryAsync<PrefacturationDossier>("select * from fg.dossiers_prefacturation where dossier_id = @dossier order by ordre, id", new { dossier })).AsList());

    [Fact]
    public async Task Palettes_soldes_historique_non_apurees_et_recap()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var s = await bdd.ConnecterAsync("compta");
        var donneur = await Tiers(e, "PALDO33CES");
        var d1 = await Dossier(e, donneur, new DateTime(2026, 11, 3), 200, europe: true);
        var d2 = await Dossier(e, donneur, new DateTime(2026, 11, 10), 200, europe: true);
        var p = new DepotPalettes(s);

        // L'exploitation consulte mais ne saisit pas.
        await Assert.ThrowsAsync<DroitManquantException>(() => new DepotPalettes(e).EnregistrerAsync(new MouvementPalettes { DossierId = d1.Id, Chargees = 3 }));

        var m1 = new MouvementPalettes { DossierId = d1.Id, DateMouvement = new DateTime(2026, 11, 4), Chargees = 3, Rendues = 1, Livrees = 3, Recues = 3 };
        await p.EnregistrerAsync(m1);
        Assert.Equal(donneur, m1.TiersId);                                  // repris du dossier
        await p.EnregistrerAsync(new MouvementPalettes { DossierId = d2.Id, DateMouvement = new DateTime(2026, 11, 11), Chargees = 2, Rendues = 2, Livrees = 2 });
        await p.EnregistrerAsync(new MouvementPalettes { TiersId = donneur, DateMouvement = new DateTime(2026, 11, 20), Rendues = 1, Commentaire = "Retour au quai" });

        Assert.Equal(2, await p.SoldeAsync(donneur, new DateTime(2026, 11, 20)));  // avant la régularisation : 3−1 + 2−2
        var solde = Assert.Single((await p.SoldesAsync()).Where(x => x.TiersId == donneur));
        Assert.Equal(1, solde.Solde);                                       // 3−1 + 2−2 + 0−1
        var hist = await p.HistoriqueAsync(donneur);
        Assert.Equal([2, 2, 1], hist.Select(h => h.SoldeCumule));

        // Non apurées : d1 (solde ≠ 0) ; d2 est soldé.
        var na = await p.NonApureesAsync();
        Assert.Contains(na, x => x.DossierId == d1.Id && x.Motif == "Solde non nul");
        Assert.DoesNotContain(na, x => x.DossierId == d2.Id);

        // Conflit de version : pas d'écrasement silencieux.
        var copie = await p.DuDossierAsync(d1.Id);
        m1.Rendues = 3; await p.EnregistrerAsync(m1);
        copie!.Rendues = 2;
        await Assert.ThrowsAsync<ConflitModificationException>(() => p.EnregistrerAsync(copie));

        // Récapitulatif sur novembre (m1 corrigé : 3−3) : 0 + 0 − 1.
        var (recap, mail) = await p.RecapAsync(donneur, new DateTime(2026, 11, 1), new DateTime(2026, 11, 30));
        Assert.Equal(0, recap.SoldeInitial);
        Assert.Equal(3, recap.Lignes.Count);
        Assert.Equal(-1, recap.SoldeFinal);
        Assert.Equal("c@exemple.fr", mail);
        Assert.True(PdfTraceur.Produire(new GabaritRecapPalettes(recap)).Length > 1000);

        // La CMR reprend les palettes saisies.
        var cmr = await new DepotImpressions(e).CmrAsync(d1.Id);
        Assert.Equal(3, cmr.Palettes!.Rendues);
    }

    [Fact]
    public async Task Hausse_gasoil_periode_recalcul_sans_doublon_annulation()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var a = await bdd.ConnecterAsync("admin");
        var client = await Tiers(e, "GASDO33CES");
        var autre = await Tiers(e, "GASAU33CES");
        var dans = await Dossier(e, client, new DateTime(2026, 10, 15), 300);
        var horsPeriode = await Dossier(e, client, new DateTime(2026, 9, 30), 300);
        var autreClient = await Dossier(e, autre, new DateTime(2026, 10, 15), 300);
        var nonFacturable = await Dossier(e, client, new DateTime(2026, 10, 16), 300, facturable: false);
        var g = new DepotGasoil(a);
        var b301 = (await g.ArticleAsync("gasoil.article_base", "301"))!.Value;
        var a999 = (await g.ArticleAsync("gasoil.article_hausse", "999"))!.Value;
        DateTime du = new(2026, 10, 1), au = new(2026, 10, 31);

        // Seul l'administrateur (chef d'exploitation) applique la hausse.
        await Assert.ThrowsAsync<DroitManquantException>(() => new DepotGasoil(e).AppliquerAsync([client], du, au, 3.5m, b301, a999));

        var apercu = await g.ApercuAsync([client], du, au, 3.5m, b301);
        var ligne = Assert.Single(apercu);
        Assert.Equal(dans.Id, ligne.DossierId);
        Assert.Equal(10.50m, ligne.Montant);                               // 3,5 % × 300

        var h = await g.AppliquerAsync([client], du, au, 3.5m, b301, a999);
        var l = await Lignes(e, dans.Id);
        var hausse = Assert.Single(l, x => x.HausseGasoilId == h);
        Assert.Equal(10.50m, hausse.PrixVente);
        Assert.Null(hausse.PrixAchat);                                     // vente uniquement
        Assert.DoesNotContain(await Lignes(e, horsPeriode.Id), x => x.EstHausseGasoil);
        Assert.DoesNotContain(await Lignes(e, autreClient.Id), x => x.EstHausseGasoil);
        Assert.DoesNotContain(await Lignes(e, nonFacturable.Id), x => x.EstHausseGasoil);
        Assert.Equal(340.50m, await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<decimal>("select total_vente from fg.dossiers where id = @Id", dans)));

        // Pas de doublon : relancer sur la même période est refusé.
        var ex = await Assert.ThrowsAsync<ErreurMetier>(() => g.AppliquerAsync([client], du, au, 4m, b301, a999));
        Assert.Contains("déjà appliquée", ex.Message);

        // Un dossier créé plus tard dans la période la reçoit automatiquement.
        var nouveau = await Dossier(e, client, new DateTime(2026, 10, 20), 200);
        Assert.Equal(7.00m, Assert.Single(await Lignes(e, nouveau.Id), x => x.EstHausseGasoil).PrixVente);

        // Le montant de l'article de base change : la ligne se recalcule.
        var fiche = (await new DepotDossiers(e).LireAsync(dans.Id))!;
        fiche.Prefacturation.First(x => x.ArticleId == b301).PrixVente = 400;
        await new DepotDossiers(e).ModifierAsync(fiche);
        Assert.Equal(14.00m, Assert.Single(await Lignes(e, dans.Id), x => x.EstHausseGasoil).PrixVente);
        // Enregistrer la fiche (qui contient la ligne de hausse) ne crée pas de doublon.
        fiche = (await new DepotDossiers(e).LireAsync(dans.Id))!;
        await new DepotDossiers(e).ModifierAsync(fiche);
        Assert.Single(await Lignes(e, dans.Id), x => x.EstHausseGasoil);

        // Date d'enlèvement sortie de la période : la ligne disparaît.
        fiche = (await new DepotDossiers(e).LireAsync(nouveau.Id))!;
        fiche.DateEnlevement = new DateTime(2026, 11, 2);
        await new DepotDossiers(e).ModifierAsync(fiche);
        Assert.DoesNotContain(await Lignes(e, nouveau.Id), x => x.EstHausseGasoil);

        // Dossier facturé entre-temps : on n'y touche plus.
        await a.AvecConnexionAsync(c => c.ExecuteAsync("update fg.dossiers set facture_le = now(), verrouille = true where id = @Id", dans));

        // Nouveau % : recalcul de la période, sans toucher au facturé.
        var dossier2 = await Dossier(e, client, new DateTime(2026, 10, 5), 100);
        await g.ModifierPourcentageAsync(h, 5m);
        Assert.Equal(5.00m, Assert.Single(await Lignes(e, dossier2.Id), x => x.EstHausseGasoil).PrixVente);
        Assert.Equal(14.00m, Assert.Single(await Lignes(e, dans.Id), x => x.EstHausseGasoil).PrixVente);

        var op = Assert.Single(await g.OperationsAsync(), o => o.Id == h);
        Assert.Equal(2, op.NbDossiers);
        Assert.Equal(19.00m, op.MontantTotal);

        // Annulation en une fois : retirée partout sauf sur le dossier facturé.
        Assert.Equal(1, await g.AnnulerAsync(h));
        Assert.DoesNotContain(await Lignes(e, dossier2.Id), x => x.EstHausseGasoil);
        Assert.Single(await Lignes(e, dans.Id), x => x.EstHausseGasoil);
        var journal = await a.AvecConnexionAsync(c => c.QueryAsync<string>("select operation from fg.journal where objet_type = 'hausses_gasoil' and objet_id = @h", new { h }));
        Assert.Contains("APPLICATION", journal);
        Assert.Contains("MODIFICATION", journal);
        Assert.Contains("ANNULATION", journal);

        // Les clients soumis sont mémorisés.
        Assert.Contains(await g.DonneursOrdreAsync(), t => t.Id == client && t.SoumisHausseGasoil);
    }
}
