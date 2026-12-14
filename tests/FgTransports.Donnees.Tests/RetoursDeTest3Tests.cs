using Dapper;
using FgTransports.Domaine.Dossiers;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees;
using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

/// <summary>1.33.0 — troisième session de retours de test de Ludovic (migration 0039).</summary>
[Collection("base")]
public class RetoursDeTest3Tests(BaseDeTest bdd)
{
    private static Task<long> Id(Base b, string sql, object? p = null) => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>(sql, p));

    private static async Task<long> Tiers(Base b, string code, Action<FicheTiers>? regler = null)
    {
        var t = await new DepotTiers(b).LireParCodeAsync(code);
        if (t is not null) return t.Id;
        var f = new FicheTiers { Code = code, RaisonSociale = code, CodePostal = "33000", Ville = "Bordeaux", EstDonneurOrdre = true };
        regler?.Invoke(f);
        return (await new DepotTiers(b).CreerAsync(f)).Id;
    }

    private static async Task<FicheDossier> Dossier(Base b, Action<FicheDossier>? regler = null)
    {
        var d = await new DepotDossiers(b).NouveauAsync();
        d.DonneurOrdreId = await Tiers(b, "RET3DO");
        d.SensId = await Id(b, "select id from fg.sens where code = 'LILLE_LIV'");
        d.ServiceId = await Id(b, "select id from fg.services where code = 'STANDARD'");
        d.DateEnlevement = DateTime.Today;
        regler?.Invoke(d);
        return await new DepotDossiers(b).CreerAsync(d);
    }

    private static async Task<List<LignePlanning>> Lignes(Base b, long dossierId)
    {
        var p = (await new DepotPlannings(b).TypesAsync()).Select(t => t.Id).ToList();
        return (await new DepotPlannings(b).LignesAsync(new FiltrePlanning(p))).Where(l => l.DossierId == dossierId).ToList();
    }

    /// <summary>Met chaque étape du dossier dans un groupage de sa nature : le dossier sort de tous les plannings.</summary>
    private static async Task GrouperToutAsync(Base b, long dossierId)
    {
        // La traction n'apparaît dans son planning qu'une fois la ramasse groupée : on recommence tant qu'il reste des lignes.
        for (var tour = 0; tour < 5; tour++)
        {
            var lignes = (await Lignes(b, dossierId)).Where(l => l.Nature != "AFFRETEMENT").ToList();
            if (lignes.Count == 0) return;
            foreach (var l in lignes)
                await new DepotGroupages(b).CreerAsync(new FicheGroupage { Nature = l.Nature, DateDepart = DateTime.UtcNow }, [l.EtapeId]);
        }
    }

    [Fact]
    public async Task Les_sens_disent_livraison_et_non_livre()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var libelles = (await e.AvecConnexionAsync(c => c.QueryAsync<string>(
            "select libelle from fg.sens where code in ('BORD_LIV', 'LILLE_LIV') order by code"))).ToList();
        Assert.Equal(["Livraison zone Sud (Bordeaux)", "Livraison zone Nord (Lille)"], libelles);
    }

    [Fact]
    public async Task Un_lot_groupe_ne_se_supprime_pas()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var depot = new DepotDossiers(e);
        var libre = await Dossier(e);
        Assert.False(await depot.EstGroupeAsync(libre.Id));

        var d = await Dossier(e);
        var ramasse = (await Lignes(e, d.Id)).Single(l => l.Nature == "RAMASSE");
        await new DepotGroupages(e).CreerAsync(new FicheGroupage { Nature = "RAMASSE", DateDepart = DateTime.UtcNow }, [ramasse.EtapeId]);
        Assert.True(await depot.EstGroupeAsync(d.Id));
        var relu = (await depot.LireAsync(d.Id))!;
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => depot.SupprimerAsync(d.Id, relu.Version));
        Assert.Contains("insupprimable", ex.Message);
        Assert.NotNull(await depot.LireAsync(d.Id));
    }

    [Fact]
    public async Task Ajouter_au_groupage_propose_les_etapes_encore_a_grouper()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var d = await Dossier(e);
        var g = new DepotGroupages(e);
        var aGrouper = await g.EtapesAGrouperAsync("RAMASSE");
        Assert.Contains(aGrouper, l => l.DossierId == d.Id && l.Nature == "RAMASSE");
        Assert.All(aGrouper, l => Assert.Null(l.GroupageId));
        // Depuis la liste des dossiers (n°31) : seulement les étapes de ces dossiers, de la nature du groupage.
        var duDossier = await g.EtapesAGrouperDesDossiersAsync([d.Id], "RAMASSE");
        Assert.Equal(["RAMASSE"], duDossier.Select(l => l.Nature));
        Assert.All(duDossier, l => Assert.Equal(d.Id, l.DossierId));
    }

    [Fact]
    public async Task Un_dossier_archive_disparait_des_listes_de_travail_mais_pas_des_dossiers()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var depot = new DepotDossiers(e);
        var d = await Dossier(e, x => { x.DateEnlevement = DateTime.Today.AddDays(-1); x.DateLivraison = DateTime.Today.AddDays(-1); });

        // Pas encore archivé : en attente de CMR une fois sorti des plannings, et à facturer une fois livré.
        await GrouperToutAsync(e, d.Id);
        Assert.Empty(await Lignes(e, d.Id));
        Assert.Contains(await new DepotScansCmr(e).AttenteCmrAsync(), l => l.DossierId == d.Id);

        Assert.Equal(1, await depot.ArchiverAsync([d.Id]));
        Assert.DoesNotContain(await new DepotScansCmr(e).AttenteCmrAsync(), l => l.DossierId == d.Id);
        Assert.Empty(await e.AvecConnexionAsync(c => c.QueryAsync<long>("select etape_id from fg.v_etapes where dossier_id = @id", new { id = d.Id })));
        Assert.Empty(await e.AvecConnexionAsync(c => c.QueryAsync<long>("select dossier_id from fg.v_a_facturer where dossier_id = @id", new { id = d.Id })));
        Assert.Empty(await e.AvecConnexionAsync(c => c.QueryAsync<long>("select dossier_id from fg.v_palettes_non_apurees where dossier_id = @id", new { id = d.Id })));
        Assert.NotNull(await depot.LireLigneAsync(d.Id));   // toujours dans les dossiers
    }

    [Fact]
    public async Task Un_dossier_archive_ne_peut_pas_entrer_dans_un_groupage()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var d = await Dossier(e);
        var ramasse = (await Lignes(e, d.Id)).Single(l => l.Nature == "RAMASSE");
        await new DepotDossiers(e).ArchiverAsync([d.Id]);
        var autre = await Dossier(e);
        var r2 = (await Lignes(e, autre.Id)).Single(l => l.Nature == "RAMASSE");
        var g = await new DepotGroupages(e).CreerAsync(new FicheGroupage { Nature = "RAMASSE", DateDepart = DateTime.UtcNow }, [r2.EtapeId]);
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => new DepotGroupages(e).InsererAsync(g.Id, [ramasse.EtapeId]));
        Assert.Contains("archivé", ex.Message);
    }

    [Fact]
    public async Task En_attente_de_cmr_a_partir_du_lendemain_de_la_livraison_et_rouge_a_trois_jours()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var cmr = new DepotScansCmr(e);
        // Date du jour de la base (heure de Paris), pas celle du PC : le test reste juste autour de minuit.
        var jour = await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<DateTime>("select current_date"));
        var aujourdhui = await Dossier(e, x => x.DateLivraison = jour);
        var hier = await Dossier(e, x => { x.DateEnlevement = jour.AddDays(-1); x.DateLivraison = jour.AddDays(-1); });
        var ancien = await Dossier(e, x => { x.DateEnlevement = jour.AddDays(-3); x.DateLivraison = jour.AddDays(-3); });
        var encorePlanifie = await Dossier(e, x => { x.DateEnlevement = jour.AddDays(-5); x.DateLivraison = jour.AddDays(-5); });
        foreach (var d in new[] { aujourdhui, hier, ancien }) await GrouperToutAsync(e, d.Id);

        var lignes = await cmr.AttenteCmrAsync();
        Assert.DoesNotContain(lignes, l => l.DossierId == aujourdhui.Id);        // J : pas encore
        Assert.DoesNotContain(lignes, l => l.DossierId == encorePlanifie.Id);    // encore dans un planning
        var j1 = Assert.Single(lignes, l => l.DossierId == hier.Id);
        Assert.Equal(1, j1.JoursAttente);
        Assert.False(j1.EnRetard);
        var j3 = Assert.Single(lignes, l => l.DossierId == ancien.Id);
        Assert.True(j3.EnRetard);

        // Livré (CMR rangée) : il quitte la liste.
        await e.AvecConnexionAsync(c => c.ExecuteAsync("update fg.dossiers set livre_le = now() where id = @id", new { id = hier.Id }));
        Assert.DoesNotContain(await cmr.AttenteCmrAsync(), l => l.DossierId == hier.Id);
    }

    [Fact]
    public async Task Un_tiers_verifie_pas_un_doublon_n_est_plus_propose()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var depot = new DepotTiers(e);
        var a = await Tiers(e, "RET3AGBRU", f => { f.RaisonSociale = "Logiplus Bruges"; f.Siren = "111111118"; });
        var b = await Tiers(e, "RET3AGMER", f => { f.RaisonSociale = "Logiplus Mérignac"; f.Ville = "Mérignac"; f.CodePostal = "33700"; f.Siren = "111111118"; });
        bool Propose(IReadOnlyList<PaireDoublon> p) => p.Any(x => new[] { x.A.Id, x.B.Id }.Order().SequenceEqual(new[] { a, b }.Order()));

        var paires = await depot.ChercherDoublonsAsync();
        Assert.True(Propose(paires));
        Assert.True(paires.First(x => new[] { x.A.Id, x.B.Id }.Contains(a)).Immediat);

        await depot.MarquerPasDoublonAsync([a]);
        Assert.True((await depot.LireAsync(a))!.PasDoublon);
        Assert.False(Propose(await depot.ChercherDoublonsAsync()));
    }
}
