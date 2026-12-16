using Dapper;
using FgTransports.Domaine.Dossiers;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees;
using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

/// <summary>1.31.0 — retours de test de Ludovic (migration 0036).</summary>
[Collection("base")]
public class RetoursDeTestTests(BaseDeTest bdd)
{
    private static Task<long> Id(Base b, string sql, object? p = null) => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>(sql, p));

    private static async Task<long> Tiers(Base b, string code, string? description = null)
    {
        var t = await new DepotTiers(b).LireParCodeAsync(code);
        if (t is not null) return t.Id;
        return (await new DepotTiers(b).CreerAsync(new FicheTiers
        {
            Code = code,
            RaisonSociale = code,
            CodePostal = "33000",
            Ville = "Bordeaux",
            EstDonneurOrdre = true,
            DescriptionMarchandises = description,
        })).Id;
    }

    private static async Task<FicheDossier> Dossier(Base b)
    {
        var d = await new DepotDossiers(b).NouveauAsync();
        d.DonneurOrdreId = await Tiers(b, "RETOU33BOR");
        d.SensId = await Id(b, "select id from fg.sens where code = 'LILLE_LIV'");
        d.ServiceId = await Id(b, "select id from fg.services where code = 'STANDARD'");
        d.DateEnlevement = DateTime.Today;
        return await new DepotDossiers(b).CreerAsync(d);
    }

    private static async Task<List<LignePlanning>> Lignes(Base b, long dossierId)
    {
        var p = (await new DepotPlannings(b).TypesAsync()).Select(t => t.Id).ToList();
        return (await new DepotPlannings(b).LignesAsync(new FiltrePlanning(p))).Where(l => l.DossierId == dossierId).ToList();
    }

    [Fact]
    public async Task La_description_des_marchandises_du_tiers_s_enregistre()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var id = await Tiers(e, "DRINK33BOR", "BOISSONS SUR PALETTES");
        var t = (await new DepotTiers(e).LireAsync(id))!;
        Assert.Equal("BOISSONS SUR PALETTES", t.DescriptionMarchandises);
        t.DescriptionMarchandises = "CANETTES";
        await new DepotTiers(e).ModifierAsync(t);
        Assert.Equal("CANETTES", (await new DepotTiers(e).LireAsync(id))!.DescriptionMarchandises);
    }

    [Fact]
    public async Task Archiver_enleve_le_dossier_des_plannings_sans_rien_changer_d_autre()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var depot = new DepotDossiers(e);
        var d = await Dossier(e);
        var avant = (await depot.LireAsync(d.Id))!;
        Assert.NotEmpty(await Lignes(e, d.Id));

        Assert.Equal(1, await depot.ArchiverAsync([d.Id, d.Id]));
        Assert.Equal(0, await depot.ArchiverAsync([d.Id]));   // déjà archivé : rien ne change
        Assert.Empty(await Lignes(e, d.Id));
        var apres = (await depot.LireAsync(d.Id))!;
        Assert.Equal(avant.Version, apres.Version);           // fiche non modifiée (ni statut, ni groupage)
        Assert.Equal(avant.StatutId, apres.StatutId);
        var ligne = (await depot.LireLigneAsync(d.Id))!;
        Assert.True(ligne.Archive);
        Assert.Equal("EXPLOIT", ligne.ArchivePar?.ToUpperInvariant());
        Assert.Contains(await depot.ArchivesAsync(d.Numero), l => l.Id == d.Id);
        await using var admin = await bdd.ConnecterAsync("admin");
        var journal = await admin.AvecConnexionAsync(c => c.QueryAsync<string>(
            "select operation from fg.journal where objet_type = 'dossiers' and objet_id = @id", new { id = d.Id }));
        Assert.Contains("ARCHIVAGE", journal);

        Assert.Equal(1, await depot.DesarchiverAsync([d.Id]));
        Assert.NotEmpty(await Lignes(e, d.Id));
        Assert.False((await depot.LireLigneAsync(d.Id))!.Archive);
        Assert.DoesNotContain(await depot.ArchivesAsync(d.Numero), l => l.Id == d.Id);
    }

    [Fact]
    public async Task L_onglet_groupages_du_dossier_montre_chaque_etape_et_son_groupage()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var d = await Dossier(e);
        var etapes = await new DepotGroupages(e).GroupagesDuDossierAsync(d.Id);
        Assert.NotEmpty(etapes);
        Assert.All(etapes, x => Assert.Equal("pas encore groupée", x.GroupageAffiche));

        var ramasse = (await Lignes(e, d.Id)).Single(l => l.Nature == "RAMASSE");
        var g = await new DepotGroupages(e).CreerAsync(new FicheGroupage { Nature = "RAMASSE", DateDepart = DateTime.UtcNow }, [ramasse.EtapeId]);
        etapes = await new DepotGroupages(e).GroupagesDuDossierAsync(d.Id);
        var r = etapes.Single(x => x.EtapeId == ramasse.EtapeId);
        Assert.Equal(g.Id, r.GroupageId);
        Assert.Equal(g.Numero, r.GroupageAffiche);
        Assert.Equal("Ramasse", r.TypeGroupage);
        Assert.Equal("Ramasse", r.EtapeLibelle);
    }

    [Fact]
    public async Task Le_sens_des_groupages_se_regle_par_planning()
    {
        await using var admin = await bdd.ConnecterAsync("admin");
        var sens = await Id(admin, "select id from fg.sens order by id limit 1");
        var planning = await Id(admin, "select id from fg.types_planning order by id limit 1");
        var ancien = await admin.AvecConnexionAsync(c => c.ExecuteScalarAsync<long?>("select sens_defaut_id from fg.types_planning where id = @planning", new { planning }));
        try
        {
            await admin.AvecConnexionAsync(c => c.ExecuteAsync("update fg.types_planning set sens_defaut_id = @sens where id = @planning", new { sens, planning }));
            Assert.Equal(sens, (await new DepotPlannings(admin).TypesAsync()).Single(t => t.Id == planning).SensDefautId);
        }
        finally
        {
            await admin.AvecConnexionAsync(c => c.ExecuteAsync("update fg.types_planning set sens_defaut_id = @ancien where id = @planning", new { ancien, planning }));
        }
    }
}
