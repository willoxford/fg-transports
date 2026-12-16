using Dapper;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

/// <summary>Retours de la séance de debug du 16/12/2026 (version 1.49.0, migration 0054).</summary>
[Collection("base")]
public class RetoursDebug16Tests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    [Fact]
    public async Task Plannings_de_traction_renommes_par_leur_quai_et_sens_Bordeaux_en_premier()
    {
        Assert.Equal("Quai de Lille", Valeur<string>("select libelle from fg.types_planning where code = '03'"));
        Assert.Equal("Quai de Bordeaux", Valeur<string>("select libelle from fg.types_planning where code = '04'"));
        Assert.False(Valeur<bool>("select affiche_par_defaut from fg.types_planning where code = '03'"));
        Assert.True(Valeur<bool>("select affiche_par_defaut from fg.types_planning where code = '01'"));
        await using var e = await bdd.ConnecterAsync("exploit");
        var sens = await e.Dossiers().SensAsync();
        Assert.True(sens.ToList().FindIndex(s => s.Code == "BORD_LIV") < sens.ToList().FindIndex(s => s.Code == "LILLE_LIV"));
    }

    [Fact]
    public async Task Trois_lignes_de_prefacturation_par_defaut_au_plus()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var client = await Tiers(e, "DBG16PF" + Hasard());
        var article = await Id(e, "select id from fg.articles where code = '301'");
        var depot = new DepotTiers(e);
        await depot.EnregistrerPrefacturationAsync(client,
            [.. Enumerable.Range(1, 3).Select(i => new LignePrefacturationDefaut { TiersId = client, ArticleId = article, Ordre = i })]);
        Assert.Equal(3, (await depot.ListerPrefacturationAsync(client)).Count);
        var trop = (await depot.ListerPrefacturationAsync(client)).Append(new LignePrefacturationDefaut { TiersId = client, ArticleId = article, Ordre = 4 }).ToList();
        await Assert.ThrowsAnyAsync<Exception>(() => depot.EnregistrerPrefacturationAsync(client, trop));
        Assert.Equal(3, (await depot.ListerPrefacturationAsync(client)).Count);
    }

    [Fact]
    public async Task Changer_de_donneur_d_ordre_remplace_les_lignes_sans_prix_d_un_nouveau_dossier()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var a = await Tiers(e, "DBG16DOA" + Hasard());
        var b = await Tiers(e, "DBG16DOB" + Hasard());
        var art301 = await Id(e, "select id from fg.articles where code = '301'");
        var autre = await Id(e, "select id from fg.articles where id <> @art301 order by id limit 1", new { art301 });
        await new DepotTiers(e).EnregistrerPrefacturationAsync(a, [new LignePrefacturationDefaut { TiersId = a, ArticleId = art301, Ordre = 1 }]);
        await new DepotTiers(e).EnregistrerPrefacturationAsync(b, [new LignePrefacturationDefaut { TiersId = b, ArticleId = autre, Ordre = 1 }]);
        var depot = new DepotDossiers(e);
        var d = await depot.NouveauAsync();
        await depot.AppliquerDefautsDonneurOrdreAsync(d, a);
        Assert.Equal(art301, Assert.Single(d.Prefacturation).ArticleId);
        await depot.AppliquerDefautsDonneurOrdreAsync(d, b);
        Assert.Equal(autre, Assert.Single(d.Prefacturation).ArticleId);
        // Un prix tapé n'est jamais effacé.
        d.Prefacturation[0].PrixVente = 150;
        await depot.AppliquerDefautsDonneurOrdreAsync(d, a);
        Assert.Equal(autre, Assert.Single(d.Prefacturation).ArticleId);
    }

    [Fact]
    public async Task A_facturer_montre_la_TVA_qui_sera_appliquee()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        var client = await Tiers(e, "DBG16TVA" + Hasard());
        var d = await Livre(e, client, 100);
        var ligne = (await new DepotFacturation(c).AFacturerAsync()).Single(l => l.DossierId == d.Id);
        Assert.False(string.IsNullOrEmpty(ligne.Tva));
        Assert.Contains("%", ligne.Tva);
    }

    [Fact]
    public async Task Administrateur_supprime_une_facture_en_phase_de_test_et_les_dossiers_reviennent_a_facturer()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        await using var admin = await bdd.ConnecterAsync("admin");
        var client = await Tiers(e, "DBG16SUP" + Hasard());
        var d = await Livre(e, client, 100);
        var id = await new DepotFacturation(c).EmettreAsync(client, [d.Id], DateTime.Today, false);
        var numero = Valeur<string>("select numero from fg.factures where id = @id", new { id });

        // Pas administrateur : refusé. Suppression directe : toujours refusée, même avec le passe-droit posé à la main.
        await Assert.ThrowsAnyAsync<Exception>(() => new DepotFacturation(c).SupprimerFactureTestAsync(id));
        await Assert.ThrowsAnyAsync<Exception>(() => admin.AvecConnexionAsync(x => x.ExecuteAsync(
            "select set_config('fg.suppression_facture_test', 'on', false); delete from fg.factures_lignes where facture_id = @id", new { id })));

        // Base sur une autre machine (cas de l'intégration continue, et du serveur) : refus, la facture reste.
        if (!Valeur<bool>("select fg.base_locale()"))
        {
            var ex = await Assert.ThrowsAnyAsync<Exception>(() => new DepotFacturation(admin).SupprimerFactureTestAsync(id));
            Assert.Contains("serveur", ex.Message);
            Assert.Equal(1, Valeur<int>("select count(*) from fg.factures where id = @id", new { id }));
            return;
        }
        Assert.Equal(numero, await new DepotFacturation(admin).SupprimerFactureTestAsync(id));
        Assert.Equal(0, Valeur<int>("select count(*) from fg.factures where id = @id", new { id }));
        Assert.True(Valeur<bool>("select facture_id is null and facture_le is null and not verrouille from fg.dossiers where id = @Id", d));
        Assert.Contains((await new DepotFacturation(c).AFacturerAsync()), l => l.DossierId == d.Id);
        Assert.Equal(1, Valeur<int>("select count(*) from fg.journal where objet_type = 'factures' and objet_id = @id and operation = 'SUPPRESSION_TEST'", new { id }));
    }

    [Fact]
    public async Task Suppression_de_facture_coupee_par_le_reglage()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        await using var admin = await bdd.ConnecterAsync("admin");
        var client = await Tiers(e, "DBG16NON" + Hasard());
        var d = await Livre(e, client, 80);
        var id = await new DepotFacturation(c).EmettreAsync(client, [d.Id], DateTime.Today, false);
        Executer("update fg.parametres set valeur = 'non' where cle = 'facturation.suppression_test'");
        try
        {
            var ex = await Assert.ThrowsAnyAsync<Exception>(() => new DepotFacturation(admin).SupprimerFactureTestAsync(id));
            Assert.Contains("coupée", ex.Message);
            Assert.Equal(1, Valeur<int>("select count(*) from fg.factures where id = @id", new { id }));
        }
        finally { Executer("update fg.parametres set valeur = 'oui' where cle = 'facturation.suppression_test'"); }
    }
}
