using Dapper;
using FgTransports.Domaine.Dossiers;
using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

/// <summary>Retours de debug du 16/12/2026, suite : avoir ligne par ligne (n°31), anomalies de CMR (n°32), migration 0055.</summary>
[Collection("base")]
public class RetoursDebug16bTests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    /// <summary>Dossier livré avec deux lignes : le transport (301) et une seconde ligne (le « hayon »).</summary>
    private static async Task<FicheDossier> LivreDeuxLignes(Base e, long donneur, decimal transport, decimal hayon)
    {
        var d = await e.Dossiers().NouveauAsync();
        d.DonneurOrdreId = donneur;
        d.ExpediteurId = await Tiers(e, "AN2EXP33");
        d.DestinataireId = await Tiers(e, "AN2DES47");
        d.SensId = await Id(e, "select id from fg.sens where code = 'BORD_LIV'");
        d.ServiceId = await Id(e, "select id from fg.services where code = 'REGIONAL'");
        d.DateEnlevement = DateTime.Today.AddDays(-3);
        d.RefEnlevement = "CMD1";
        d.Quantite = 1; d.PoidsKg = 100;
        var art301 = await Id(e, "select id from fg.articles where code = '301'");
        var autre = await Id(e, "select id from fg.articles where code <> '301' and actif and taux_tva_id is not null order by id limit 1");
        d.Prefacturation = [new PrefacturationDossier { ArticleId = art301, PrixVente = transport },
                            new PrefacturationDossier { ArticleId = autre, PrixVente = hayon }];
        await new DepotDossiers(e).CreerAsync(d);
        await e.Dossiers().PoserStatutAsync(d.Id, await Id(e, "select id from fg.statuts where marque_livre limit 1"));
        return d;
    }

    private bool Facture(long dossier) => Valeur<bool>("select facture_id is not null from fg.dossiers where id = @dossier", new { dossier });

    [Fact]
    public async Task Avoir_sur_une_seule_ligne_le_dossier_reste_facture()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        var client = await Tiers(e, "DBG16AL" + Hasard());
        var d = await LivreDeuxLignes(e, client, 200, 35);
        var f = new DepotFacturation(c);
        var id = await f.EmettreAsync(client, [d.Id], DateTime.Today, false);
        var lignes = await f.LignesPourAvoirAsync(id);
        Assert.Equal(2, lignes.Count);
        Assert.All(lignes, l => Assert.False(l.Creditee));
        var hayon = lignes.Single(l => l.MontantHt == 35);

        // Avoir sur le hayon seulement : -35 € HT, le dossier reste facturé (il n'est pas refacturé en entier).
        var a1 = await f.AvoirLignesAsync(id, [hayon.Id], DateTime.Today, "Hayon non utilisé");
        Assert.Equal(-35m, Valeur<decimal>("select total_ht from fg.factures where id = @a1", new { a1 }));
        Assert.True(Facture(d.Id));
        Assert.DoesNotContain(await f.AFacturerAsync(), l => l.DossierId == d.Id);
        lignes = await f.LignesPourAvoirAsync(id);
        Assert.True(lignes.Single(l => l.Id == hayon.Id).Creditee);
        Assert.False(lignes.Single(l => l.Id != hayon.Id).Creditee);

        // La même ligne deux fois : refusé.
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => f.AvoirLignesAsync(id, [hayon.Id], DateTime.Today, "encore"));
        Assert.Contains("déjà", ex.Message);

        // Avoir par dossier ensuite : il ne crédite que ce qui reste (le transport), puis le dossier revient à facturer.
        var a2 = await f.AvoirAsync(id, [d.Id], DateTime.Today, "Annulation du reste");
        Assert.Equal(-200m, Valeur<decimal>("select total_ht from fg.factures where id = @a2", new { a2 }));
        Assert.False(Facture(d.Id));
        Assert.Contains(await f.AFacturerAsync(), l => l.DossierId == d.Id);
        // Plus rien à créditer.
        await Assert.ThrowsAnyAsync<Exception>(() => f.AvoirAsync(id, null, DateTime.Today, "rien"));
        Assert.Equal(0m, Valeur<decimal>(
            "select sum(total_ht) from fg.factures where id = @id or facture_origine_id = @id", new { id }));
    }

    [Fact]
    public async Task Avoir_sur_toutes_les_lignes_d_un_dossier_le_remet_a_facturer()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        var client = await Tiers(e, "DBG16AT" + Hasard());
        var d1 = await LivreDeuxLignes(e, client, 120, 20);
        var d2 = await Livre(e, client, 90);
        var f = new DepotFacturation(c);
        var id = await f.EmettreAsync(client, [d1.Id, d2.Id], DateTime.Today, false);
        var lignesD1 = (await f.LignesPourAvoirAsync(id)).Where(l => l.DossierId == d1.Id).Select(l => l.Id).ToList();
        await f.AvoirLignesAsync(id, lignesD1, DateTime.Today, "Erreur de prix");
        Assert.False(Facture(d1.Id));   // toutes ses lignes créditées : à refacturer
        Assert.True(Facture(d2.Id));    // l'autre lot de la facture n'est pas touché
        // L'avoir sur un dossier déjà entièrement crédité est refusé.
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => f.AvoirAsync(id, [d1.Id], DateTime.Today, "encore"));
        Assert.Contains("déjà", ex.Message);
    }

    [Fact]
    public async Task Avoir_par_ligne_controles()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        var client = await Tiers(e, "DBG16AC" + Hasard());
        var d = await Livre(e, client, 50);
        var f = new DepotFacturation(c);
        var id = await f.EmettreAsync(client, [d.Id], DateTime.Today, false);
        var autre = await f.EmettreAsync(client, [(await Livre(e, client, 60)).Id], DateTime.Today, false);
        var ligneAutre = (await f.LignesPourAvoirAsync(autre)).Single().Id;
        var ligne = (await f.LignesPourAvoirAsync(id)).Single().Id;
        // Ligne d'une autre facture, liste vide, motif vide : refusés.
        await Assert.ThrowsAnyAsync<Exception>(() => f.AvoirLignesAsync(id, [ligneAutre], DateTime.Today, "x"));
        await Assert.ThrowsAnyAsync<Exception>(() => f.AvoirLignesAsync(id, [], DateTime.Today, "x"));
        await Assert.ThrowsAnyAsync<Exception>(() => f.AvoirLignesAsync(id, [ligne], DateTime.Today, " "));
        // Sans le droit de faire un avoir (exploitation) : refusé.
        await Assert.ThrowsAnyAsync<Exception>(() => new DepotFacturation(e).AvoirLignesAsync(id, [ligne], DateTime.Today, "x"));
        // Un avoir ne se fait pas sur un avoir.
        var av = await f.AvoirLignesAsync(id, [ligne], DateTime.Today, "ok");
        var ligneAvoir = (await f.LignesPourAvoirAsync(av)).Single().Id;
        await Assert.ThrowsAnyAsync<Exception>(() => f.AvoirLignesAsync(av, [ligneAvoir], DateTime.Today, "x"));
        // La ligne de l'avoir désigne la ligne créditée.
        Assert.Equal(ligne, Valeur<long>("select ligne_origine_id from fg.factures_lignes where id = @ligneAvoir", new { ligneAvoir }));
    }

    [Fact]
    public async Task Anomalie_de_CMR_notee_puis_effacee_au_rangement()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var client = await Tiers(e, "DBG16CMR" + Hasard());
        var d = await Livre(e, client, 40);
        var scans = new DepotScansCmr(e);
        await scans.NoterAnomalieAsync(d.Id, "signature absente en case 24 (destinataire)");
        await scans.NoterAnomalieAsync(d.Id, "signature absente en case 22 (expéditeur)");   // la dernière lecture remplace
        Assert.Equal("signature absente en case 22 (expéditeur)",
            Valeur<string>("select texte from fg.cmr_anomalies where dossier_id = @Id", d));
        await scans.NoterAnomalieAsync(d.Id, null);
        Assert.Equal(0, Valeur<int>("select count(*) from fg.cmr_anomalies where dossier_id = @Id", d));
        Assert.Equal(SignaturesCmr.SeuilDefaut, SignaturesCmr.LireSeuil(await scans.SeuilSignatureAsync()));
    }
}
