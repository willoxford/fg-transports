using Dapper;
using FgTransports.Documents;
using FgTransports.Domaine.Dossiers;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

[Collection("base")]
public class FacturationTests(BaseDeTest bdd)
{
    private static async Task<long> Tiers(Base e, string code, string pays = "FR", string? tva = null, bool donneur = true)
        => (await new DepotTiers(e).LireParCodeAsync(code))?.Id
           ?? (await new DepotTiers(e).CreerAsync(new FicheTiers
           {
               Code = code,
               RaisonSociale = code + " SAS",
               CodePostal = pays == "FR" ? "33610" : "1000",
               Ville = pays == "FR" ? "Cestas" : "Bruxelles",
               PaysCode = pays,
               TvaIntra = tva,
               EstDonneurOrdre = donneur,
               Email = "compta@exemple.fr"
           })).Id;

    /// <summary>Un dossier livré (CMR signée posée), prêt à facturer.</summary>
    private static async Task<FicheDossier> Livre(Base e, Base admin, long donneur, decimal prix, decimal? hayon = null, string? refEnl = "CMD1")
    {
        var d = await e.Dossiers().NouveauAsync();
        d.DonneurOrdreId = donneur;
        d.ExpediteurId = await Tiers(e, "FAEXP33CES", donneur: false);
        d.DestinataireId = await Tiers(e, "FADES47AGE", donneur: false);
        d.SensId = await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>("select id from fg.sens where code = 'BORD_LIV'"));
        d.ServiceId = await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>("select id from fg.services where code = 'REGIONAL'"));
        d.DateEnlevement = DateTime.Today.AddDays(-3);
        d.RefEnlevement = refEnl;
        d.Quantite = 2; d.PoidsKg = 800;
        var a301 = await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>("select id from fg.articles where code = '301'"));
        var a328 = await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>("select id from fg.articles where code = '328'"));
        d.Prefacturation = [new PrefacturationDossier { ArticleId = a301, PrixVente = prix }];
        if (hayon is { } h) d.Prefacturation.Add(new PrefacturationDossier { ArticleId = a328, PrixVente = h });
        await new DepotDossiers(e).CreerAsync(d);
        var livre = await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>("select id from fg.statuts where marque_livre limit 1"));
        await e.Dossiers().PoserStatutAsync(d.Id, livre);
        return d;
    }

    [Fact]
    public async Task Facture_numerotation_immuable_avoir_reglement_export()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        await using var a = await bdd.ConnecterAsync("admin");
        var client = await Tiers(e, "FACDO33CES");
        var d1 = await Livre(e, a, client, 300, hayon: 25);
        var d2 = await Livre(e, a, client, 150.55m);
        var f = new DepotFacturation(c);

        var af = await f.AFacturerAsync();
        Assert.Contains(af, x => x.DossierId == d1.Id && !x.EnAnomalie);

        // L'exploitation ne facture pas.
        await Assert.ThrowsAsync<DroitManquantException>(() => new DepotFacturation(e).EmettreAsync(client, [d1.Id], DateTime.Today, true));

        var apercu = await f.ApercuAsync(client, [d1.Id, d2.Id], DateTime.Today);
        Assert.Equal(475.55m, apercu.TotalHt);
        Assert.Equal(95.11m, apercu.TotalTva);

        var id = await f.EmettreAsync(client, [d1.Id, d2.Id], DateTime.Today, true);
        var doc = await f.DocumentAsync(id);
        Assert.Equal(475.55m, doc.TotalHt);
        Assert.Equal(95.11m, doc.TotalTva);                // 20 % de 475,55 = 95,11
        Assert.Equal(570.66m, doc.TotalTtc);
        Assert.Equal(DateTime.Today.AddDays(30), doc.DateEcheance);    // 30 jours date de facture (règle pour tous)
        Assert.Equal(3, doc.Lignes.Count);
        Assert.Contains("encaissements", doc.MentionTva);

        // Le PDF Factur-X contient le XML.
        var pdf = await f.PdfAsync(id);
        var texte = System.Text.Encoding.Latin1.GetString(pdf);
        Assert.Contains("factur-x.xml", texte);
        Assert.Contains("/AFRelationship", texte);
        Assert.Contains("pdfaid:part", texte);

        // Dossiers facturés : verrouillés, plus à facturer, et la facture ne se modifie plus.
        Assert.DoesNotContain(await f.AFacturerAsync(), x => x.DossierId == d1.Id);
        Assert.True(await e.AvecConnexionAsync(cx => cx.ExecuteScalarAsync<bool>("select verrouille from fg.dossiers where id = @Id", d1)));
        await Assert.ThrowsAnyAsync<Exception>(() => a.AvecConnexionAsync(cx => cx.ExecuteAsync("update fg.factures set total_ttc = 1 where id = @id", new { id })));
        // même le propriétaire de la base ne peut pas la modifier
        await using (var proprio = new Npgsql.NpgsqlConnection(bdd.ChaineAdmin))
        {
            var ex = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => proprio.ExecuteAsync("update fg.factures set total_ttc = 1 where id = @id", new { id }));
            Assert.Contains("ne se modifie jamais", ex.MessageText);
            await Assert.ThrowsAsync<Npgsql.PostgresException>(() => proprio.ExecuteAsync("update fg.factures_lignes set montant_ht = 0 where facture_id = @id", new { id }));
            await proprio.ExecuteAsync("update fg.factures set relance1_le = current_date where id = @id; update fg.factures set relance1_le = null where id = @id", new { id });   // le suivi, lui, change
        }
        await Assert.ThrowsAnyAsync<Exception>(() => a.AvecConnexionAsync(cx => cx.ExecuteAsync("delete from fg.factures where id = @id", new { id })));
        await Assert.ThrowsAnyAsync<Exception>(() => f.EmettreAsync(client, [d1.Id], DateTime.Today, true));   // déjà facturé

        // Suivi : envoi, puis règlement partiel pointé.
        await f.NoterSuiviAsync([id], "ENVOI");
        var reg = await f.EnregistrerReglementAsync(client, DateTime.Today, null, 500, "VIR 123", null, [(id, 500m)]);
        var suivi = Assert.Single(await f.SuiviAsync(tiersId: client));
        Assert.Equal(70.66m, suivi.Reste);
        Assert.NotNull(suivi.EnvoyeeLe);
        Assert.Equal("Réglée en partie", suivi.Etat);
        await Assert.ThrowsAsync<ErreurMetier>(() => f.EnregistrerReglementAsync(client, DateTime.Today, null, 100, null, null, [(id, 100m)])); // dépasse le reste

        // Avoir sur d2 : la facture reste intacte, d2 revient à facturer.
        var av = await f.AvoirAsync(id, [d2.Id], DateTime.Today, "Erreur de prix");
        var avoir = await f.DocumentAsync(av);
        Assert.True(avoir.Avoir);
        Assert.Equal(-150.55m, avoir.TotalHt);
        Assert.Equal(-30.11m, avoir.TotalTva);
        Assert.Contains(await f.AFacturerAsync(), x => x.DossierId == d2.Id);
        Assert.Equal(570.66m, (await f.DocumentAsync(id)).TotalTtc);
        await Assert.ThrowsAsync<ErreurMetier>(() => f.AvoirAsync(id, [d2.Id], DateTime.Today, "encore"));   // pas deux avoirs
        // Refacturation de d2.
        var id2 = await f.EmettreAsync(client, [d2.Id], DateTime.Today, false);
        Assert.Equal(180.66m, (await f.DocumentAsync(id2)).TotalTtc);

        // Export EBP : équilibré, puis noté.
        var (contenu, ids, nb) = await f.ExportEbpAsync(DateTime.Today, DateTime.Today, false);
        Assert.Contains(id, ids);
        Assert.Contains("445710", contenu);
        Assert.True(nb >= 9);
        await f.NoterSuiviAsync(ids, "EXPORT");
        Assert.Empty((await f.ExportEbpAsync(DateTime.Today, DateTime.Today, false)).Factures);

        // Journal.
        var ops = await a.AvecConnexionAsync(cx => cx.QueryAsync<string>("select operation from fg.journal where objet_type = 'factures'"));
        Assert.Contains("EMISSION", ops);
        Assert.Contains("AVOIR", ops);
    }

    [Fact]
    public async Task Tva_client_ue_autoliquidation_et_anomalies()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        var be = await Tiers(e, "FACBE10BRU", "BE", "BE0403170701");
        var d = await Livre(e, c, be, 400);
        var f = new DepotFacturation(c);
        var id = await f.EmettreAsync(be, [d.Id], DateTime.Today, false);
        var doc = await f.DocumentAsync(id);
        Assert.Equal("UE", doc.RegimeTva);
        Assert.Equal(0m, doc.TotalTva);
        Assert.Equal(400m, doc.TotalTtc);
        Assert.Contains("Autoliquidation", doc.MentionTva);
        Assert.Contains("BE0403170701", doc.MentionTva);
        var xml = System.Text.Encoding.UTF8.GetString(FacturX.Xml(doc));
        Assert.Contains("<ram:CategoryCode>AE</ram:CategoryCode>", xml);

        // Anomalie : CA à 0 → refusé.
        var zero = await Livre(e, c, be, 0);
        Assert.Contains("CA à 0", Assert.Single(await f.AFacturerAsync(), x => x.DossierId == zero.Id).Anomalies);
        await Assert.ThrowsAsync<ErreurMetier>(() => f.EmettreAsync(be, [zero.Id], DateTime.Today, false));
    }

    [Fact]
    public async Task Numeros_sans_doublon_en_acces_simultane()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var client = await Tiers(e, "FACSI33CES");
        var dossiers = new List<long>();
        for (var i = 0; i < 6; i++) dossiers.Add((await Livre(e, e, client, 100 + i)).Id);
        var postes = new List<Base>();
        for (var i = 0; i < 6; i++) postes.Add(await bdd.ConnecterAsync("compta"));
        try
        {
            var ids = await Task.WhenAll(dossiers.Select((d, i) => new DepotFacturation(postes[i]).EmettreAsync(client, [d], DateTime.Today, false)));
            var numeros = await postes[0].AvecConnexionAsync(cx => cx.QueryAsync<long>("select numero::bigint from fg.factures where id = any(@ids) order by 1", new { ids }));
            var l = numeros.ToList();
            Assert.Equal(6, l.Distinct().Count());
            Assert.Equal(l[0] + 5, l[^1]);                    // suite continue, sans trou
        }
        finally { foreach (var p in postes) await p.DisposeAsync(); }
    }

    [Fact]
    public async Task Une_facture_ne_peut_pas_etre_datee_avant_la_precedente()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        await using var a = await bdd.ConnecterAsync("admin");
        var client = await Tiers(e, "FACHR33CES");
        var d1 = await Livre(e, a, client, 100);
        var d2 = await Livre(e, a, client, 120);
        var f = new DepotFacturation(c);
        await f.EmettreAsync(client, [d1.Id], DateTime.Today, false);
        var ex = await Assert.ThrowsAsync<ErreurMetier>(() => f.EmettreAsync(client, [d2.Id], DateTime.Today.AddDays(-1), false));
        Assert.Contains("chronologique", ex.Message);
        // Rien n'a été émis : le dossier est toujours à facturer et aucun numéro n'est perdu.
        Assert.Contains(await f.AFacturerAsync(), x => x.DossierId == d2.Id);
        await f.EmettreAsync(client, [d2.Id], DateTime.Today, false);
    }
}
