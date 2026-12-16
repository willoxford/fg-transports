using FgTransports.Domaine;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

/// <summary>1.29.0 — étapes de recouvrement paramétrables, envoi facture / CMR selon la fiche client, alerte du matin (migration 0034).</summary>
[Collection("base")]
public class RecouvrementTests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    private readonly BaseDeTest _bdd = bdd;

    [Fact]
    public async Task Procedure_relance_1_2_3_mise_en_demeure_puis_huissier_a_la_main()
    {
        await using var e = await _bdd.ConnecterAsync("exploit");
        await using var c = await _bdd.ConnecterAsync("compta");
        var client = await Tiers(e, "RECOUV" + Hasard());
        var d = await Livre(e, client, 100);
        var f = new DepotFacturation(c);
        var id = await f.EmettreAsync(client, [d.Id], DateTime.Today, false);

        var etapes = await f.EtapesRecouvrementAsync();
        Assert.Equal(["RELANCE1", "RELANCE2", "RELANCE3", "MISE_EN_DEMEURE", "HUISSIER"], etapes.Select(x => x.Code));
        Assert.Null(etapes[^1].Jours);                                                   // huissier : à la main

        var loin = DateTime.Today.AddDays(400);
        foreach (var attendu in new[] { "RELANCE1", "RELANCE2", "RELANCE3", "MISE_EN_DEMEURE" })
        {
            var r = Assert.Single((await f.RelancesAsync(loin)).Where(x => x.TiersId == client));
            Assert.Equal(attendu, r.Etape.Code);
            Assert.Contains(r.Factures, x => x.Id == id);
            var lettre = await f.LettreRelanceAsync(r, loin);
            Assert.Equal(r.Etape.Libelle, lettre.Etape);
            await f.NoterRecouvrementAsync([id], r.Etape.Id, DateTime.Today);
        }
        Assert.DoesNotContain(await f.RelancesAsync(loin), x => x.TiersId == client);     // huissier jamais proposé tout seul

        var huissier = etapes[^1];
        await f.NoterRecouvrementAsync([id], huissier.Id, DateTime.Today);
        var ligne = (await f.SuiviAsync(tiersId: client)).Single(x => x.Id == id);
        Assert.Equal(("Huissier", "#7F1D1D"), (ligne.Etat, ligne.Couleur));
        Assert.Equal(DateTime.Today, ligne.DatesEtapes[huissier.Id.ToString()]);
        Assert.Equal(5, ligne.EtapesFaites.Count);

        await f.RetirerRecouvrementAsync([id], huissier.Id);
        ligne = (await f.SuiviAsync(tiersId: client)).Single(x => x.Id == id);
        Assert.Equal("Mise en demeure", ligne.Etat);
        Assert.Equal(2, Valeur<int>("select count(*) from fg.journal where objet_type = 'factures' and objet_id = @id and (resume like 'Huissier%' or resume like 'Étape retirée%')", new { id }));

        // Sans le droit de suivre les factures, on ne note rien.
        await Assert.ThrowsAnyAsync<Exception>(() => new DepotFacturation(e).NoterRecouvrementAsync([id], huissier.Id));
    }

    [Fact]
    public async Task Facture_a_l_adresse_de_facturation_et_CMR_a_part_au_contact()
    {
        await using var e = await _bdd.ConnecterAsync("exploit");
        await using var c = await _bdd.ConnecterAsync("compta");
        var tiers = new DepotTiers(e);
        var fiche = new FicheTiers
        {
            Code = "CMRAPART" + Hasard(),
            RaisonSociale = "CMR À PART",
            CodePostal = "33610",
            Ville = "Cestas",
            PaysCode = "FR",
            EstDonneurOrdre = true,
            Email = "exploitation@client.fr",
            EmailFacturation = "compta@client.fr",
            CmrMailSepare = true
        };
        var client = (await tiers.CreerAsync(fiche)).Id;
        Assert.True((await tiers.LireAsync(client))!.CmrMailSepare);
        var d = await Livre(e, client, 50);
        var f = new DepotFacturation(c);
        var id = await f.EmettreAsync(client, [d.Id], DateTime.Today, true);

        var aEnvoyer = (await f.AEnvoyerAsync()).Single(x => x.Id == id);
        Assert.Equal("compta@client.fr", aEnvoyer.Envoi.AdresseFacture);
        Assert.Equal("exploitation@client.fr", aEnvoyer.Envoi.AdresseCmr);
        Assert.True(aEnvoyer.Envoi.CmrAPart);
        Assert.StartsWith("À part", aEnvoyer.EnvoiCmr);

        await f.NoterSuiviAsync([id], "ENVOI");
        Assert.DoesNotContain(await f.AEnvoyerAsync(), x => x.Id == id);                  // envoyée : passe au suivi
    }

    [Fact]
    public async Task Alerte_du_matin_pour_les_types_de_compte_coches()
    {
        await using var c = await _bdd.ConnecterAsync("compta");
        await using var e = await _bdd.ConnecterAsync("exploit");
        Assert.Equal(new TimeSpan(8, 0, 0), await new DepotFacturation(c).HeureAlerteRecouvrementAsync());
        Assert.Null(await new DepotFacturation(e).HeureAlerteRecouvrementAsync());
        Assert.True(Valeur<bool>("select alerte_recouvrement from fg.types_compte where nom = 'Direction'"));
        Assert.True(Valeur<bool>("select alerte_recouvrement from fg.types_compte where nom = 'Secrétariat'"));
    }
}
