using System.Data;
using FgTransports.Donnees;
using FgTransports.Donnees.Depots;
using FgTransports.Donnees.Parametrage;

namespace FgTransports.Donnees.Tests;

[Collection("base")]
public class ParametrageTests(BaseDeTest bdd)
{
    [Fact]
    public async Task Toutes_les_tables_de_parametrage_se_chargent()
    {
        await using var admin = await bdd.ConnecterAsync("admin");
        var depot = new DepotParametrage(admin);
        foreach (var d in DescripteursTables.Tous)
        {
            var t = await depot.ChargerAsync(d);
            Assert.True(t.Columns.Contains("id") && t.Columns.Contains("version"), d.Table);
            foreach (var col in d.Colonnes.Where(c => c.Type == TypeColonne.Reference))
                await depot.ListeReferenceAsync(col);
        }
    }

    [Fact]
    public async Task Emballages_ajout_modification_suppression()
    {
        await using var admin = await bdd.ConnecterAsync("admin");
        var depot = new DepotParametrage(admin);
        var d = DescripteursTables.Trouver("emballages");
        var t = await depot.ChargerAsync(d);
        var palette = t.Rows.Cast<DataRow>().Single(r => (string)r["code"] == "PAL80120");
        Assert.Equal(0.400m, palette["ml_unitaire"]);

        var nouvelle = t.NewRow();
        nouvelle["code"] = "caisse"; nouvelle["libelle"] = "Caisse client"; nouvelle["ml_unitaire"] = 0.25m;
        t.Rows.Add(nouvelle);
        palette["libelle"] = "Palette 80x120 (EUR)";
        var bilan = await depot.EnregistrerAsync(d, t);
        Assert.Equal(new BilanEnregistrement(1, 1, 0), bilan);

        var relu = await depot.ChargerAsync(d);
        var caisse = relu.Rows.Cast<DataRow>().Single(r => (string)r["code"] == "CAISSE"); // mis en majuscules
        Assert.True((bool)caisse["actif"]);
        caisse.Delete();
        Assert.Equal(new BilanEnregistrement(0, 0, 1), await depot.EnregistrerAsync(d, relu));
    }

    [Fact]
    public async Task Champ_obligatoire_manquant()
    {
        await using var admin = await bdd.ConnecterAsync("admin");
        var depot = new DepotParametrage(admin);
        var d = DescripteursTables.Trouver("articles");
        var t = await depot.ChargerAsync(d);
        var r = t.NewRow(); r["code"] = "500"; t.Rows.Add(r);
        var ex = await Assert.ThrowsAsync<ErreurMetier>(() => depot.EnregistrerAsync(d, t));
        Assert.Contains("« Libellé » est obligatoire", ex.Message);
    }

    [Fact]
    public async Task Modification_simultanee_d_un_parametre()
    {
        await using var a1 = await bdd.ConnecterAsync("admin");
        await using var a2 = await bdd.ConnecterAsync("admin");
        var d = DescripteursTables.Trouver("modes_reglement");
        var t1 = await new DepotParametrage(a1).ChargerAsync(d);
        var t2 = await new DepotParametrage(a2).ChargerAsync(d);
        t1.Rows[0]["libelle"] = "Virement bancaire";
        await new DepotParametrage(a1).EnregistrerAsync(d, t1);
        t2.Rows[0]["libelle"] = "Virement SEPA";
        await Assert.ThrowsAsync<ConflitModificationException>(() => new DepotParametrage(a2).EnregistrerAsync(d, t2));
    }

    [Fact]
    public async Task L_exploitation_ne_modifie_pas_les_parametres()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var depot = new DepotParametrage(e);
        var d = DescripteursTables.Trouver("emballages");
        var t = await depot.ChargerAsync(d);
        t.Rows[0]["libelle"] = "piraté";
        await Assert.ThrowsAsync<DroitManquantException>(() => depot.EnregistrerAsync(d, t));
    }

    [Fact]
    public async Task Droits_par_type_de_compte()
    {
        await using var admin = await bdd.ConnecterAsync("admin");
        var sys = new DepotSysteme(admin);
        var exploitation = (await sys.TypesCompteAsync()).Single(x => x.Nom == "Exploitation");
        var accordes = (await sys.DroitsAccordesAsync()).ToList();
        accordes.Add((exploitation.Id, "tiers.rib"));
        await sys.EnregistrerDroitsAsync(accordes);
        try
        {
            await using var e = await bdd.ConnecterAsync("exploit");
            Assert.True(e.Session.Droits.A("tiers.rib"));
        }
        finally
        {
            accordes.Remove((exploitation.Id, "tiers.rib"));
            await sys.EnregistrerDroitsAsync(accordes);
        }
        await using var e2 = await bdd.ConnecterAsync("exploit");
        Assert.False(e2.Session.Droits.A("tiers.rib"));
    }

    [Fact]
    public async Task Reglages_des_sauvegardes()
    {
        await using var admin = await bdd.ConnecterAsync("admin");
        var depot = new DepotSauvegardes(admin);
        var p = await depot.ParametresAsync();
        Assert.Equal("12:30 ; 18:00 ; 02:00", p.Horaires);
        p.Horaires = "12:30 ; 18:00";
        await depot.EnregistrerParametresAsync(p);
        await depot.DemanderMaintenantAsync();
        Assert.Equal("EN_ATTENTE", (await depot.HistoriqueAsync()).First().Statut);
        await using var e = await bdd.ConnecterAsync("exploit");
        await Assert.ThrowsAsync<DroitManquantException>(() => new DepotSauvegardes(e).DemanderMaintenantAsync());
    }
}
