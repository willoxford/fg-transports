using Dapper;
using FgTransports.Domaine.Dossiers;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees.Depots;
using Npgsql;

namespace FgTransports.Donnees.Tests;

[Collection("base")]
public class FournisseursTests(BaseDeTest bdd)
{
    private static async Task<long> Tiers(Base e, string code, bool sousTraitant = false, string pays = "FR", string? tva = null)
        => (await new DepotTiers(e).LireParCodeAsync(code))?.Id
           ?? (await new DepotTiers(e).CreerAsync(new FicheTiers { Code = code, RaisonSociale = code + " SAS", CodePostal = pays == "FR" ? "33610" : "1000",
                Ville = pays == "FR" ? "Cestas" : "Bruxelles", PaysCode = pays, TvaIntra = tva, EstDonneurOrdre = !sousTraitant, EstSousTraitant = sousTraitant })).Id;

    private static async Task<FicheDossier> Affrete(Base e, long? sousTraitant, decimal achat)
    {
        var d = await e.Dossiers().NouveauAsync();
        d.DonneurOrdreId = await Tiers(e, "FFDON33CES");
        d.DateEnlevement = DateTime.Today.AddDays(-5);
        var a301 = await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>("select id from fg.articles where code = '301'"));
        d.Prefacturation = [new PrefacturationDossier { ArticleId = a301, PrixVente = achat + 100, PrixAchat = achat, SousTraitantId = sousTraitant }];
        await new DepotDossiers(e).CreerAsync(d);
        return d;
    }

    [Fact]
    public async Task Taux_de_TVA_propose_regle_dans_les_parametres()
    {
        await using var c = await bdd.ConnecterAsync("compta");
        var f = new DepotFournisseurs(c);
        await using var sa = new NpgsqlConnection(bdd.ChaineAdmin);
        var avant = await sa.ExecuteScalarAsync<string?>("select valeur from fg.parametres where cle = 'fournisseurs.taux_tva'");
        Assert.Equal("20", avant);   // valeur de départ : comme avant la version 1.58.0
        try
        {
            Assert.Equal(20m, await f.TauxTvaAsync());
            await sa.ExecuteAsync("update fg.parametres set valeur = '5,5' where cle = 'fournisseurs.taux_tva'");
            Assert.Equal(5.5m, await f.TauxTvaAsync());
            await sa.ExecuteAsync("update fg.parametres set valeur = '' where cle = 'fournisseurs.taux_tva'");
            Assert.Null(await f.TauxTvaAsync());
        }
        finally { await sa.ExecuteAsync("update fg.parametres set valeur = @avant where cle = 'fournisseurs.taux_tva'", new { avant }); }
    }

    [Fact]
    public async Task Attendues_recues_ecart_validation_paiement_litige_export()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        var st = await Tiers(e, "FFSTR59LES", sousTraitant: true);
        var d1 = await Affrete(e, st, 200);
        var d2 = await Affrete(e, st, 150);
        var sans = await Affrete(e, null, 90);
        var f = new DepotFournisseurs(c);

        var lignes = await f.LignesAsync();
        Assert.Equal("ATTENDUE", lignes.Single(l => l.DossierId == d1.Id).Etat);
        Assert.Equal(200, lignes.Single(l => l.DossierId == d1.Id).MontantAttendu);
        Assert.True(lignes.Single(l => l.DossierId == sans.Id).SansSousTraitant);

        // L'exploitation consulte mais ne saisit pas.
        await Assert.ThrowsAsync<DroitManquantException>(() =>
            new DepotFournisseurs(e).EnregistrerAsync(null, null, st, "X1", DateTime.Today, null, 350, 70, null, [d1.Id], null));

        // Un PDF pour deux dossiers, montant différent : écart automatique.
        var dossierDocs = Path.Combine(Path.GetTempPath(), "fgdocs_" + Guid.NewGuid().ToString("N"));
        await using (var sa = new NpgsqlConnection(bdd.ChaineAdmin))
            await sa.ExecuteAsync("update fg.parametres set valeur = @dossierDocs where cle = 'documents.dossier'", new { dossierDocs });
        var pdf = Path.Combine(Path.GetTempPath(), $"ff-{Guid.NewGuid():N}.pdf");
        await File.WriteAllTextAsync(pdf, "%PDF-1.4 facture");
        long id;
        try { id = await f.EnregistrerAsync(null, null, st, "F2026-118", DateTime.Today, DateTime.Today.AddDays(30), 360, 72, null, [d1.Id, d2.Id], pdf); }
        finally { File.Delete(pdf); }
        var lue = (await f.LireAsync(id))!;
        Assert.Equal("ECART", lue.Etat);
        Assert.Equal(10, lue.Ecart);
        Assert.Equal(432, lue.MontantTtc);
        Assert.NotNull(lue.DocumentId);
        Assert.All((await f.LignesAsync()).Where(l => l.FactureFournisseurId == id), l => Assert.Equal("ECART", l.Etat));

        // Même numéro pour le même sous-traitant : refusé. Dossier déjà rattaché : refusé.
        await Assert.ThrowsAsync<ErreurMetier>(() => f.EnregistrerAsync(null, null, st, "F2026-118", DateTime.Today, null, 1, 0, null, [d1.Id], null));
        await Assert.ThrowsAsync<ErreurMetier>(() => f.EnregistrerAsync(null, null, st, "F2026-119", DateTime.Today, null, 200, 40, null, [d1.Id], null));

        // Valider avec un écart demande une raison.
        var ex = await Assert.ThrowsAsync<ErreurMetier>(() => f.ChangerEtatAsync(id, lue.Version, "VALIDEE", null));
        Assert.Contains("Écart", ex.Message);
        // On corrige le montant : plus d'écart.
        await f.EnregistrerAsync(id, lue.Version, st, "F2026-118", DateTime.Today, DateTime.Today.AddDays(30), 350, 70, null, [d1.Id, d2.Id], null);
        lue = (await f.LireAsync(id))!;
        Assert.Equal("RECUE", lue.Etat);
        // Conflit : une ancienne version est refusée.
        await Assert.ThrowsAsync<ErreurMetier>(() => f.ChangerEtatAsync(id, lue.Version - 1, "VALIDEE", null));
        // Payer avant validation : refusé.
        await Assert.ThrowsAsync<ErreurMetier>(() => f.ChangerEtatAsync(id, lue.Version, "PAYEE", null));
        await f.ChangerEtatAsync(id, lue.Version, "VALIDEE", null);
        lue = (await f.LireAsync(id))!;
        Assert.Equal("VALIDEE", lue.Etat);
        Assert.Equal("COMPTA", lue.ValideePar, ignoreCase: true);
        // Validée : plus modifiable.
        await Assert.ThrowsAsync<ErreurMetier>(() => f.EnregistrerAsync(id, lue.Version, st, "F2026-118", DateTime.Today, null, 1, 0, null, [d1.Id], null));
        await f.ChangerEtatAsync(id, lue.Version, "PAYEE", null, DateTime.Today);
        lue = (await f.LireAsync(id))!;
        Assert.Equal("PAYEE", lue.Etat);

        // Litige à tout moment, avec un motif ; à la sortie, la facture retrouve son état.
        await Assert.ThrowsAsync<ErreurMetier>(() => f.ChangerEtatAsync(id, lue.Version, "LITIGE", " "));
        await f.ChangerEtatAsync(id, lue.Version, "LITIGE", "Palette cassée");
        lue = (await f.LireAsync(id))!;
        Assert.Equal("LITIGE", lue.Etat);
        await f.ChangerEtatAsync(id, lue.Version, "RECUE", "Réglé avec le chauffeur");
        lue = (await f.LireAsync(id))!;
        Assert.Equal("PAYEE", lue.Etat);   // à la sortie du litige, elle retrouve son état d'avant

        // Export EBP : équilibré, puis plus de retour en arrière.
        var (contenu, ids, nb) = await f.ExportEbpAsync(DateTime.Today, DateTime.Today, false);
        Assert.Contains(id, ids);
        Assert.True(nb >= 3);
        Assert.Contains("F2026-118", contenu);
        await f.NoterExportAsync(ids);
        lue = (await f.LireAsync(id))!;
        Assert.NotNull(lue.ExporteeLe);
        await Assert.ThrowsAsync<ErreurMetier>(() => f.ChangerEtatAsync(id, lue.Version, "RECUE", null));
        await Assert.ThrowsAsync<ErreurMetier>(() => f.SupprimerAsync(id, lue.Version));
        Assert.DoesNotContain(id, (await f.ExportEbpAsync(DateTime.Today, DateTime.Today, false)).Factures);
    }

    [Fact]
    public async Task Suppression_et_sous_traitant_de_livraison()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        var st = await Tiers(e, "FFLIV59LES", sousTraitant: true);
        // Pas de sous-traitant sur la ligne : on prend « Livraison par » s'il est sous-traitant.
        var d = await e.Dossiers().NouveauAsync();
        d.DonneurOrdreId = await Tiers(e, "FFDON33CES");
        d.LivraisonParId = st;
        var a301 = await e.AvecConnexionAsync(x => x.ExecuteScalarAsync<long>("select id from fg.articles where code = '301'"));
        d.Prefacturation = [new PrefacturationDossier { ArticleId = a301, PrixVente = 300, PrixAchat = 180 }];
        await new DepotDossiers(e).CreerAsync(d);
        var f = new DepotFournisseurs(c);
        Assert.Contains(await f.LignesRattachablesAsync(st, null), l => l.DossierId == d.Id && l.MontantAttendu == 180);

        var id = await f.EnregistrerAsync(null, null, st, "L-1", DateTime.Today, null, 180, 36, null, [d.Id], null);
        Assert.Equal("RECUE", (await f.LireAsync(id))!.Etat);
        await f.SupprimerAsync(id, (await f.LireAsync(id))!.Version);
        Assert.Null(await f.LireAsync(id));
        Assert.Equal("ATTENDUE", (await f.LignesAsync()).Single(l => l.DossierId == d.Id).Etat);
    }
}
