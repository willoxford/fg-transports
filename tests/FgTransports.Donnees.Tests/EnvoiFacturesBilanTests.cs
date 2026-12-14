using Dapper;
using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

/// <summary>1.34.0 — bilan avant l'envoi des factures (idées de l'outil « Envoi CMR », migration 0040).</summary>
[Collection("base")]
public class EnvoiFacturesBilanTests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    private readonly BaseDeTest _bdd = bdd;

    [Fact]
    public async Task Le_bilan_signale_les_dossiers_factures_sans_cmr_signee()
    {
        await using var e = await _bdd.ConnecterAsync("exploit");
        await using var c = await _bdd.ConnecterAsync("compta");
        var client = await Tiers(e, "BILAN" + Hasard());
        var d = await Livre(e, client, 80);
        var f = new DepotFacturation(c);
        var id = await f.EmettreAsync(client, [d.Id], DateTime.Today, true);

        Assert.Empty(await f.CmrSigneesAsync(id));
        Assert.Equal([d.Numero], await f.DossiersSansCmrAsync(id));
    }

    [Fact]
    public async Task La_taille_maximale_des_mails_est_un_parametre_a_15_mo()
    {
        await using var c = await _bdd.ConnecterAsync("compta");
        Assert.Equal("15", await new DepotImpressions(c).ParametreAsync("facture.taille_max_mail_mo"));
    }
}
