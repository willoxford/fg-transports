using Dapper;
using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

/// <summary>Audit de nuit n°7 (migration 0059) : corrections sur les versions 1.46 à 1.56.</summary>
[Collection("base")]
public class AuditNuit7Tests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    private bool Facture(long dossierId) => Valeur<bool>("select facture_id is not null and verrouille from fg.dossiers where id = @dossierId", new { dossierId });

    [Fact]
    public async Task Supprimer_un_avoir_en_test_remet_les_dossiers_sur_la_facture_d_origine()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        await using var admin = await bdd.ConnecterAsync("admin");
        if (!Valeur<bool>("select fg.base_locale()")) return;   // suppression de test impossible hors base locale
        var client = await Tiers(e, "AUD7AV" + Hasard());
        var d = await Livre(e, client, 100);
        var f = new DepotFacturation(c);
        var id = await f.EmettreAsync(client, [d.Id], DateTime.Today, false);
        var avoir = await f.AvoirAsync(id, [d.Id], DateTime.Today, "Erreur");
        Assert.False(Facture(d.Id));

        await new DepotFacturation(admin).SupprimerFactureTestAsync(avoir);
        // Le dossier est de nouveau facturé sur la facture d'origine : il ne peut pas être facturé une seconde fois.
        Assert.Equal(id, Valeur<long>("select facture_id from fg.dossiers where id = @Id", d));
        Assert.True(Facture(d.Id));
        Assert.DoesNotContain(await f.AFacturerAsync(), l => l.DossierId == d.Id);
    }

    [Fact]
    public async Task Supprimer_un_avoir_refuse_si_le_dossier_a_ete_refacture()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        await using var admin = await bdd.ConnecterAsync("admin");
        if (!Valeur<bool>("select fg.base_locale()")) return;
        var client = await Tiers(e, "AUD7RF" + Hasard());
        var d = await Livre(e, client, 100);
        var f = new DepotFacturation(c);
        var id = await f.EmettreAsync(client, [d.Id], DateTime.Today, false);
        var avoir = await f.AvoirAsync(id, [d.Id], DateTime.Today, "Erreur");
        var nouvelle = await f.EmettreAsync(client, [d.Id], DateTime.Today, false);
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => new DepotFacturation(admin).SupprimerFactureTestAsync(avoir));
        Assert.Contains("refacturés", ex.Message);
        Assert.Equal(nouvelle, Valeur<long>("select facture_id from fg.dossiers where id = @Id", d));
    }

    [Fact]
    public void Il_reste_toujours_un_type_de_compte_administrateur_utilise()
    {
        // Même avec tous les droits sur la table (propriétaire de la base), la base refuse.
        var ex = Assert.ThrowsAny<Exception>(() => Executer("update fg.types_compte set actif = false"));
        Assert.Contains("administrateur", ex.Message);
        Assert.True(Valeur<bool>("select exists (select 1 from fg.types_compte where est_admin and actif)"));
    }

    [Fact]
    public async Task Palettes_lecture_identique_efface_l_ancien_doute_et_dossier_archive_refuse()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var d = await Livre(e, await Tiers(e, "AUD7PAL" + Hasard()), 100);
        var p = new DepotPalettes(e);
        Assert.Equal("ENREGISTRE", await p.DepuisCmrAsync(d.Id, [26, 0, 26, 0], true, null, null));
        Assert.Equal("A_VERIFIER", await p.DepuisCmrAsync(d.Id, [26, 4, 26, 0], true, null, null));
        Assert.Contains(await p.AVerifierAsync(), x => x.DossierId == d.Id);
        Assert.Equal("IDENTIQUE", await p.DepuisCmrAsync(d.Id, [26, 0, 26, 0], true, null, null));
        Assert.DoesNotContain(await p.AVerifierAsync(), x => x.DossierId == d.Id);

        await new DepotDossiers(e).ArchiverAsync([d.Id]);
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => p.DepuisCmrAsync(d.Id, [26, 0, 26, 0], true, null, null));
        Assert.Contains("archivé", ex.Message);
    }

    [Fact]
    public async Task Valider_un_lot_palettes_refuse_si_la_grille_a_change()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var d = await Livre(e, await Tiers(e, "AUD7VAL" + Hasard()), 100);
        var p = new DepotPalettes(e);
        await p.DepuisCmrAsync(d.Id, [26, 0, 26, 0], true, null, null);
        await p.DepuisCmrAsync(d.Id, [26, 4, 26, 0], true, null, null);
        var a = (await p.AVerifierAsync()).Single(x => x.DossierId == d.Id);
        Executer("update fg.palettes_mouvements set rendues = 2, version = version + 1 where dossier_id = @Id", d);
        await using var admin = await bdd.ConnecterAsync("admin");
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => new DepotPalettes(admin).ValiderAVerifierAsync(a, 26, 4, 26, 0));
        Assert.Contains("modifiée entre-temps", ex.Message);
        Assert.Equal(2, Valeur<int>("select rendues from fg.palettes_mouvements where dossier_id = @Id", d));
    }

    [Fact]
    public async Task Enlever_de_tous_les_groupages_refuse_si_les_groupages_ont_change()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var d = await Livre(e, await Tiers(e, "AUD7GR" + Hasard()), 100);
        var etapes = (await e.AvecConnexionAsync(x => x.QueryAsync<(long Id, string Nature)>(
            "select id, nature from fg.etapes where dossier_id = @Id order by ordre", d))).ToList();
        var g = new DepotGroupages(e);
        var premiere = etapes[0];
        await g.CreerAsync(new FicheGroupage { Nature = premiere.Nature, DateDepart = DateTime.UtcNow }, [premiere.Id]);
        // La confirmation n'a montré aucun groupage : un groupage ajouté entre-temps n'est pas retiré.
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => g.RetirerDossierAsync(d.Id, []));
        Assert.Contains("ont changé", ex.Message);
        Assert.Equal(1, await g.RetirerDossierAsync(d.Id, [premiere.Id]));
    }
}
