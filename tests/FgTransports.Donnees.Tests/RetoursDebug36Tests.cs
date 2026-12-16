using Dapper;
using FgTransports.Domaine.Dossiers;
using FgTransports.Donnees;
using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

/// <summary>
/// 1.56.0 — retours de debug n°36 (enlever un dossier de tous ses groupages, migration 0058) et n°37 (un dossier archivé
/// n'apparaît plus nulle part, sauf dans la liste des dossiers).
/// </summary>
[Collection("base")]
public class RetoursDebug36Tests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    private static async Task<FicheDossier> Dossier(Base b)
    {
        var d = await new DepotDossiers(b).NouveauAsync();
        d.DonneurOrdreId = await Tiers(b, "DBG36DO");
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

    /// <summary>Met chaque étape du dossier dans un groupage de sa nature ; renvoie les groupages créés.</summary>
    private static async Task<List<long>> GrouperToutAsync(Base b, long dossierId)
    {
        var groupages = new List<long>();
        for (var tour = 0; tour < 5; tour++)
        {
            var lignes = (await Lignes(b, dossierId)).Where(l => l.Nature != "AFFRETEMENT").ToList();
            if (lignes.Count == 0) break;
            foreach (var l in lignes)
                groupages.Add((await new DepotGroupages(b).CreerAsync(new FicheGroupage { Nature = l.Nature, DateDepart = DateTime.UtcNow }, [l.EtapeId])).Id);
        }
        return groupages;
    }

    private static Task<int> EtapesGroupees(Base b, long dossierId)
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<int>("select count(*)::int from fg.etapes where dossier_id = @dossierId and groupage_id is not null", new { dossierId }));

    [Fact]
    public async Task Enlever_de_tous_les_groupages_vide_les_groupages_du_dossier_et_le_note_au_journal()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var d = await Dossier(e);
        var autre = await Dossier(e);
        var groupages = await GrouperToutAsync(e, d.Id);
        await GrouperToutAsync(e, autre.Id);
        Assert.True(groupages.Count >= 2);
        var avant = await EtapesGroupees(e, d.Id);
        Assert.True(avant >= 2);

        var g = new DepotGroupages(e);
        Assert.Equal(avant, await g.RetirerDossierAsync(d.Id));
        Assert.Equal(0, await EtapesGroupees(e, d.Id));
        Assert.NotEmpty(await Lignes(e, d.Id));                    // le dossier revient à grouper dans les plannings
        Assert.True(await EtapesGroupees(e, autre.Id) >= 2);       // l'autre dossier n'est pas touché
        var journal = Valeur<string>("select resume from fg.journal where objet_type = 'dossiers' and objet_id = @id and operation = 'DEGROUPAGE' order by id desc limit 1", new { id = d.Id });
        Assert.Contains("enlevé de tous ses groupages", journal);

        // Une seconde fois : il n'est plus dans aucun groupage, rien à faire.
        Assert.Equal(0, await g.RetirerDossierAsync(d.Id));
    }

    [Fact]
    public async Task Enlever_de_tous_les_groupages_demande_le_droit_de_modifier_les_groupages()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var d = await Dossier(e);
        await GrouperToutAsync(e, d.Id);
        await using var c = await bdd.ConnecterAsync("compta");
        await Assert.ThrowsAsync<DroitManquantException>(() => new DepotGroupages(c).RetirerDossierAsync(d.Id));
    }

    [Fact]
    public async Task Un_dossier_archive_sort_des_palettes_a_verifier_des_arrivages_et_du_rangement_des_cmr()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var d = await Livre(e, await Tiers(e, "DBG37" + Hasard()), 100);
        var p = new DepotPalettes(e);
        Executer("update fg.dossiers set palettes_consignees = true, palettes_nombre = 12 where id = @id", new { id = d.Id });
        Assert.Equal("A_VERIFIER", await p.DepuisCmrAsync(d.Id, null, false, null, null));
        Assert.Contains(await p.AVerifierAsync(), x => x.DossierId == d.Id);
        var nombreAvant = await p.NombreAVerifierAsync();

        var traction = await Dossier(e);
        await GrouperToutAsync(e, traction.Id);
        var du = DateTime.Today.AddDays(-2); var au = DateTime.Today.AddDays(2);
        Assert.Contains(await new DepotGroupages(e).ArrivagesAsync(null, du, au), l => l.Numero == traction.Numero);

        var scans = new DepotScansCmr(e);
        Assert.False((await scans.DossiersAsync([d.Numero]))[d.Numero].Archive);

        var dossiers = new DepotDossiers(e);
        await dossiers.ArchiverAsync([d.Id, traction.Id]);

        Assert.DoesNotContain(await p.AVerifierAsync(), x => x.DossierId == d.Id);
        Assert.Equal(nombreAvant - 1, await p.NombreAVerifierAsync());
        Assert.DoesNotContain(await new DepotGroupages(e).ArrivagesAsync(null, du, au), l => l.Numero == traction.Numero);
        Assert.True((await scans.DossiersAsync([d.Numero]))[d.Numero].Archive);   // l'écran de rangement refuse d'y ranger la CMR
        Assert.NotNull(await dossiers.LireLigneAsync(d.Id));       // toujours dans la liste des dossiers
    }
}
