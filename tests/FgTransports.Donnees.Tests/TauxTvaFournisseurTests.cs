using System.Data;
using FgTransports.Donnees.Depots;
using FgTransports.Donnees.Parametrage;

namespace FgTransports.Donnees.Tests;

/// <summary>Taux de TVA proposé à la saisie d'une facture de sous-traitant français : paramètre « fournisseurs.taux_tva » (migration 0060).</summary>
[Collection("base")]
public class TauxTvaFournisseurTests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    private const string Libelle = "Factures sous-traitants : taux de TVA proposé pour un sous-traitant français (%)";

    private static async Task Regler(Base admin, string valeur)
    {
        var d = DescripteursTables.Trouver("parametres");
        var t = await new DepotParametrage(admin).ChargerAsync(d);
        t.Rows.Cast<DataRow>().Single(r => (string)r["libelle"] == Libelle)["valeur"] = valeur;
        await new DepotParametrage(admin).EnregistrerAsync(d, t);
    }

    [Fact]
    public async Task Le_taux_se_regle_dans_les_parametres_divers()
    {
        await using var admin = await bdd.ConnecterAsync("admin");
        await using var compta = await bdd.ConnecterAsync("compta");
        Assert.Equal("Facturation", Valeur<string>("select groupe from fg.parametres where cle = 'fournisseurs.taux_tva'"));
        try
        {
            Assert.Equal(20m, await new DepotFournisseurs(compta).TauxTvaAsync());
            await Regler(admin, "5,5");
            Assert.Equal(5.5m, await new DepotFournisseurs(compta).TauxTvaAsync());
            await Regler(admin, "10 %");
            Assert.Equal(10m, await new DepotFournisseurs(compta).TauxTvaAsync());
        }
        finally
        {
            Executer("update fg.parametres set valeur = '20' where cle = 'fournisseurs.taux_tva'");
        }
    }

    [Theory]
    [InlineData("vingt")]
    [InlineData("-5")]
    [InlineData("150")]
    [InlineData("")]
    public async Task Un_taux_invalide_est_refuse(string valeur)
    {
        await using var admin = await bdd.ConnecterAsync("admin");
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => Regler(admin, valeur));
        Assert.Contains("entre 0 et 100", ex.Message);
        Assert.Equal("20", Valeur<string>("select valeur from fg.parametres where cle = 'fournisseurs.taux_tva'"));
    }

    [Fact]
    public async Task Sans_parametre_le_taux_reste_20()
    {
        await using var compta = await bdd.ConnecterAsync("compta");
        try
        {
            Executer("delete from fg.parametres where cle = 'fournisseurs.taux_tva'");
            Assert.Equal(20m, await new DepotFournisseurs(compta).TauxTvaAsync());
        }
        finally
        {
            Executer("""
                insert into fg.parametres (cle, valeur, libelle, groupe)
                values ('fournisseurs.taux_tva', '20', 'Factures sous-traitants : taux de TVA proposé pour un sous-traitant français (%)', 'Facturation')
                on conflict (cle) do nothing
                """);
        }
    }

    [Fact]
    public void Les_autres_parametres_ne_sont_pas_controles()
        => Executer("update fg.parametres set valeur = valeur where cle = 'fournisseurs.delai_jours'");
}
