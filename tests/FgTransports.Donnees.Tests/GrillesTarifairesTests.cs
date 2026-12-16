using Dapper;
using FgTransports.Domaine.Tarifs;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

/// <summary>
/// Grilles tarifaires (lot 10). Les grilles de ce test sont datées de 2050 pour ne pas gêner les autres tests.
/// </summary>
[Collection("base")]
public class GrillesTarifairesTests(BaseDeTest bdd)
{
    private static readonly DateTime Jour = new(2050, 6, 15);

    private static async Task<long> Tiers(Base e, string code)
        => (await new DepotTiers(e).LireParCodeAsync(code))?.Id
           ?? (await new DepotTiers(e).CreerAsync(new FicheTiers
           {
               Code = code,
               RaisonSociale = code + " SAS",
               CodePostal = "33610",
               Ville = "Cestas",
               PaysCode = "FR",
               EstDonneurOrdre = true
           })).Id;

    private static FicheGrille Grille(string nom, long? client, params (string Dep, int Tranche, decimal Prix)[] prix) => new()
    {
        Nom = nom,
        ClientId = client,
        ValableDu = new DateTime(2050, 1, 1),
        ValableAu = new DateTime(2050, 12, 31),
        Tranches = [new(1, 1), new(2, 2), new(3, 4)],
        Prix = prix.ToDictionary(p => (p.Dep, p.Tranche), p => p.Prix),
    };

    [Fact]
    public async Task Grille_client_avant_generale_hors_grille_validite_et_droits()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        var client = await Tiers(e, "GRILDO33");
        var autre = await Tiers(e, "GRILDO47");
        var tc = new DepotTarifs(c);

        // L'exploitation consulte mais ne modifie pas les grilles.
        await Assert.ThrowsAsync<DroitManquantException>(() => new DepotTarifs(e).EnregistrerAsync(Grille("Interdit", null)));

        var generale = await tc.EnregistrerAsync(Grille("Générale 2050", null, ("33", 0, 45), ("33", 1, 78.5m), ("33", 2, 120), ("2A", 0, 150)));
        var speciale = await tc.EnregistrerAsync(Grille("Spéciale GRILDO33 2050", client, ("33", 0, 40), ("33", 2, 110)));

        var te = new DepotTarifs(e);
        // Grille du client d'abord…
        var p = await te.ProposerAsync(client, "33", 1, Jour);
        Assert.Equal(40m, p!.Prix);
        Assert.True(p.GrilleClient);
        Assert.Equal("Spéciale GRILDO33 2050", p.GrilleNom);
        Assert.Equal(110m, (await te.ProposerAsync(client, "33", 4, Jour))!.Prix);   // 4 palettes : tranche 3-4
        // … puis la générale quand la grille du client n'a pas ce prix.
        var g = await te.ProposerAsync(client, "33", 2, Jour);
        Assert.Equal(78.5m, g!.Prix);
        Assert.False(g.GrilleClient);
        // Les autres clients ont la grille générale.
        Assert.Equal(45m, (await te.ProposerAsync(autre, "33", 1, Jour))!.Prix);
        Assert.Equal(150m, (await te.ProposerAsync(autre, "2a", 1, Jour))!.Prix);
        // Hors grille : département absent, trop de palettes, que des colis, hors validité.
        Assert.Null(await te.ProposerAsync(autre, "59", 1, Jour));
        Assert.Null(await te.ProposerAsync(autre, "33", 5, Jour));
        Assert.Null(await te.ProposerAsync(autre, "33", 0, Jour));
        Assert.Null(await te.ProposerAsync(autre, null, 1, Jour));
        Assert.Null(await te.ProposerAsync(autre, "33", 1, new DateTime(2051, 1, 2)));

        // Relire, modifier, et refuser un enregistrement sur une version périmée (aucun écrasement silencieux).
        var fiche = (await tc.LireAsync(generale))!;
        Assert.Equal(3, fiche.Tranches.Count);
        Assert.Equal(78.5m, fiche.Prix[("33", 1)]);
        Assert.Equal(4, fiche.Prix.Count);
        var vieille = (await tc.LireAsync(generale))!;
        fiche.Prix[("33", 1)] = 80m;
        fiche.Tranches.Add(new Tranche(5, 6));
        fiche.Prix[("33", 3)] = 150m;
        await tc.EnregistrerAsync(fiche);
        Assert.Equal(80m, (await te.ProposerAsync(autre, "33", 2, Jour))!.Prix);
        Assert.Equal(150m, (await te.ProposerAsync(autre, "33", 6, Jour))!.Prix);
        vieille.Prix[("33", 0)] = 1m;
        var conflit = await Assert.ThrowsAsync<ErreurMetier>(() => tc.EnregistrerAsync(vieille));
        Assert.Contains("modifiée par quelqu'un d'autre", conflit.Message);
        Assert.Equal(45m, (await te.ProposerAsync(autre, "33", 1, Jour))!.Prix);

        // Deux grilles générales actives sur la même période : refusé.
        var doublon = await Assert.ThrowsAsync<ErreurMetier>(() => tc.EnregistrerAsync(Grille("Autre générale", null, ("33", 0, 10))));
        Assert.Contains("Générale 2050", doublon.Message);
        // Tranches qui se chevauchent : refusé par la base aussi.
        var mauvaise = Grille("Chevauchement", autre);
        mauvaise.Tranches = [new(1, 2), new(2, 3)];
        await Assert.ThrowsAsync<ErreurMetier>(() => tc.EnregistrerAsync(mauvaise));

        // Module désactivé : plus aucun prix proposé.
        await using (var cnx = new Npgsql.NpgsqlConnection(bdd.ChaineAdmin))
        {
            await cnx.ExecuteAsync("update fg.modules set actif = false where code = 'grilles_tarifaires'");
            try { Assert.Null(await te.ProposerAsync(autre, "33", 1, Jour)); }
            finally { await cnx.ExecuteAsync("update fg.modules set actif = true where code = 'grilles_tarifaires'"); }
        }

        var liste = await te.ListerAsync();
        var r = Assert.Single(liste, x => x.Id == speciale);
        Assert.Equal("GRILDO33", r.ClientCode);
        Assert.Equal(1, r.NbDepartements);
        Assert.Equal(3, r.NbTranches);

        await tc.SupprimerAsync(speciale);
        await tc.SupprimerAsync(generale);
        Assert.Null(await te.ProposerAsync(client, "33", 1, Jour));
    }

    [Fact]
    public async Task Equivalent_palettes_des_emballages_et_parametres()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var emb = await new DepotDossiers(e).EmballagesAsync();
        Assert.Equal(0m, emb.Single(x => x.Code == "COLIS").EquivalentPalettes);
        Assert.Equal(1m, emb.Single(x => x.Code == "PAL80120").EquivalentPalettes);
        var t = new DepotTarifs(e);
        Assert.Equal("301", await t.ArticleTransportAsync());
        Assert.True(await t.ModuleActifAsync());
    }
}
