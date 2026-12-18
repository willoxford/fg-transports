using Dapper;
using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

/// <summary>Version 1.60.0 (migration 0064) : quatre protections de facturation acceptées par Ludovic le 18/12.</summary>
[Collection("base")]
public class ProtectionsFacturationTests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    private long Prochain() => Valeur<long>("select prochain from fg.numerotations where code = 'FACTURE'");

    [Fact]
    public async Task Une_facture_n_est_emise_qu_au_montant_affiche()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        var client = await Tiers(e, "PROTMT" + Hasard());
        var d = await Livre(e, client, 100);
        var f = new DepotFacturation(c);
        var affiche = (await f.AFacturerAsync()).Single(l => l.DossierId == d.Id).TotalVente;
        var avant = Prochain();

        // Le dossier a changé depuis l'affichage : rien n'est émis, aucun numéro n'est pris.
        var ex = await Assert.ThrowsAsync<ErreurMetier>(() => f.EmettreAsync(client, [d.Id], DateTime.Today, false,
            new Dictionary<long, decimal> { [d.Id] = affiche + 10 }));
        Assert.Contains("a changé depuis l'affichage", ex.Message);
        Assert.Equal(avant, Prochain());
        Assert.True(Valeur<bool>("select facture_id is null from fg.dossiers where id = @Id", d));

        // Au montant affiché : émise.
        var id = await f.EmettreAsync(client, [d.Id], DateTime.Today, false, new Dictionary<long, decimal> { [d.Id] = affiche });
        Assert.Equal(affiche, Valeur<decimal>("select total_ht from fg.factures where id = @id", new { id }));
    }

    [Fact]
    public async Task L_export_EBP_ne_donne_jamais_deux_fois_la_meme_facture()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c1 = await bdd.ConnecterAsync("compta");
        await using var c2 = await bdd.ConnecterAsync("compta");
        var client = await Tiers(e, "PROTEX" + Hasard());
        var d1 = await Livre(e, client, 100);
        var d2 = await Livre(e, client, 50);
        var id1 = await new DepotFacturation(c1).EmettreAsync(client, [d1.Id], DateTime.Today, false);
        var id2 = await new DepotFacturation(c1).EmettreAsync(client, [d2.Id], DateTime.Today, false);

        // Deux postes exportent en même temps : chaque facture n'est donnée qu'à un seul.
        var r = await Task.WhenAll(new DepotFacturation(c1).ReserverExportEbpAsync(DateTime.Today, DateTime.Today),
                                   new DepotFacturation(c2).ReserverExportEbpAsync(DateTime.Today, DateTime.Today));
        var toutes = r.SelectMany(x => x.Factures).ToList();
        Assert.Equal(toutes.Count, toutes.Distinct().Count());
        Assert.Contains(id1, toutes);
        Assert.Contains(id2, toutes);
        var porteur = r.Single(x => x.Factures.Contains(id1));
        Assert.NotNull(porteur.ReserveeLe);
        Assert.Contains("PROTEX", porteur.Contenu);

        // Un troisième export ne les redonne pas.
        Assert.DoesNotContain(id1, (await new DepotFacturation(c1).ReserverExportEbpAsync(DateTime.Today, DateTime.Today)).Factures);

        // Fichier non enregistré : elles redeviennent « à exporter » (toutes celles de la réservation).
        foreach (var x in r.Where(x => x.ReserveeLe is not null))
            await new DepotFacturation(c1).AnnulerExportEbpAsync(x.Factures, x.ReserveeLe!.Value);
        Assert.Equal(0, Valeur<int>("select count(*) from fg.factures where id in (@id1, @id2) and exportee_le is not null", new { id1, id2 }));
        var encore = await new DepotFacturation(c2).ReserverExportEbpAsync(DateTime.Today, DateTime.Today);
        Assert.Contains(id1, encore.Factures);
        Assert.Contains(id2, encore.Factures);

        // Annuler avec une autre date (un autre poste a exporté depuis) ne touche à rien.
        Assert.Equal(0, await new DepotFacturation(c1).AnnulerExportEbpAsync([id1], encore.ReserveeLe!.Value.AddSeconds(-5)));
        Assert.True(Valeur<bool>("select exportee_le is not null from fg.factures where id = @id1", new { id1 }));
    }

    [Fact]
    public async Task Exporter_reserve_le_droit_d_export()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await Assert.ThrowsAnyAsync<Exception>(() => new DepotFacturation(e).ReserverExportEbpAsync(DateTime.Today, DateTime.Today));
    }

    [Fact]
    public async Task Seule_la_derniere_facture_se_supprime_en_test_et_son_numero_est_repris()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        await using var admin = await bdd.ConnecterAsync("admin");
        if (!Valeur<bool>("select fg.base_locale()")) return;   // suppression de test impossible hors base locale
        var client = await Tiers(e, "PROTSUP" + Hasard());
        var d1 = await Livre(e, client, 100);
        var d2 = await Livre(e, client, 60);
        var f = new DepotFacturation(c);
        var a = await f.EmettreAsync(client, [d1.Id], DateTime.Today, false);
        var b = await f.EmettreAsync(client, [d2.Id], DateTime.Today, false);
        var numeroB = Valeur<string>("select numero from fg.factures where id = @b", new { b });

        // Pas la dernière : refusé, rien ne bouge.
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => new DepotFacturation(admin).SupprimerFactureTestAsync(a));
        Assert.Contains("dernière", ex.Message);
        Assert.Equal(1, Valeur<int>("select count(*) from fg.factures where id = @a", new { a }));

        // La dernière : supprimée, son numéro est rendu et repris par la facture suivante.
        var avant = Prochain();
        Assert.Equal(numeroB, await new DepotFacturation(admin).SupprimerFactureTestAsync(b));
        Assert.Equal(avant - 1, Prochain());
        var b2 = await f.EmettreAsync(client, [d2.Id], DateTime.Today, false);
        Assert.Equal(numeroB, Valeur<string>("select numero from fg.factures where id = @b2", new { b2 }));

        // Déjà exportée vers EBP : refusée (son numéro serait repris par une autre facture).
        Executer("update fg.factures set exportee_le = now() where id = @b2", new { b2 });
        var exp = await Assert.ThrowsAnyAsync<Exception>(() => new DepotFacturation(admin).SupprimerFactureTestAsync(b2));
        Assert.Contains("EBP", exp.Message);
        Executer("update fg.factures set exportee_le = null where id = @b2", new { b2 });

        // Puis on remonte : b2, puis a.
        await new DepotFacturation(admin).SupprimerFactureTestAsync(b2);
        await new DepotFacturation(admin).SupprimerFactureTestAsync(a);
        Assert.Equal(0, Valeur<int>("select count(*) from fg.factures where id in (@a, @b, @b2)", new { a, b, b2 }));
    }

    [Fact]
    public async Task La_liste_des_dossiers_s_arrete_a_5000_lignes_par_defaut()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        Assert.Equal("5000", Valeur<string>("select valeur from fg.parametres where cle = 'dossiers.limite_liste'"));
        Assert.Equal(5000, await new DepotDossiers(e).LimiteListeAsync());
    }
}
