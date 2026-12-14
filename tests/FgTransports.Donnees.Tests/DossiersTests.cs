using Dapper;
using FgTransports.Domaine.Dossiers;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees;
using FgTransports.Donnees.Depots;
using Npgsql;

namespace FgTransports.Donnees.Tests;

[Collection("base")]
public class DossiersTests(BaseDeTest bdd)
{
    private static async Task<long> Tiers(Base b, string code, bool donneur = true)
    {
        var t = await new DepotTiers(b).LireParCodeAsync(code);
        if (t is not null) return t.Id;
        return (await new DepotTiers(b).CreerAsync(new FicheTiers { Code = code, RaisonSociale = code, CodePostal = "33000", Ville = "Bordeaux", EstDonneurOrdre = donneur })).Id;
    }

    private static async Task<long> Id(Base b, string sql) => await b.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>(sql));

    [Fact]
    public async Task Types_de_pieces_jointes_avec_le_statut_qu_ils_posent()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var types = await new DepotListes(e).TypesDocumentsAsync();
        Assert.Equal("OTCLIENT", types.Single(t => t.Code == "COMMANDE_CLIENT").StatutPose);
        Assert.Equal("LIVRÉ", types.Single(t => t.Code == "CMR_SIGNEE").StatutPose);
        var bl = types.Single(t => t.Code == "BL");
        Assert.Equal("Bon de livraison (BL)", bl.Libelle);
        Assert.Null(bl.StatutPose);
        Assert.Equal("le dossier passe en OTCLIENT", types.Single(t => t.Code == "COMMANDE_CLIENT").Explication);
    }

    [Fact]
    public async Task Creer_un_dossier_avec_calculs_numero_et_totaux()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var depot = new DepotDossiers(e);
        var d = await depot.NouveauAsync();
        d.DonneurOrdreId = await Tiers(e, "DOSSI33BOR");
        d.Marchandises = [new MarchandiseDossier { Quantite = 3, EmballageId = await Id(e, "select id from fg.emballages where code = 'PAL80120'") }];
        d.PoidsKg = 520;
        d.Km = 997;
        d.Prefacturation = [new PrefacturationDossier { ArticleId = await Id(e, "select id from fg.articles where code = '301'"), PrixVente = 450, PrixAchat = 380 }];
        await depot.CreerAsync(d);

        Assert.StartsWith("106", d.Numero);
        Assert.Equal(1.20m, d.Ml);
        Assert.Equal(1200m, d.PoidsTaxableKg);
        Assert.Equal(44.5858m, d.Co2Kg);
        Assert.Equal(450m, d.TotalVente);
        Assert.Equal(380m, d.TotalAchat);

        var lu = (await depot.LireAsync(d.Id))!;
        Assert.Equal(3m, lu.Quantite);
        Assert.Single(lu.Marchandises);
        lu.Prefacturation[0].PrixVente = 500;
        lu.MlForce = true; lu.Ml = 2.5m;
        await depot.ModifierAsync(lu);
        Assert.Equal(500m, lu.TotalVente);
        Assert.Equal(2.5m, (await depot.LireAsync(d.Id))!.Ml);

        var ligne = (await depot.ListerAsync(new FiltreDossiers(null, null))).Single(x => x.Id == d.Id);
        Assert.Equal("DOSSI33BOR", ligne.DoCode);
        Assert.Equal(120m, ligne.Marge);
        Assert.Equal("EXPLOIT", ligne.Poste);
    }

    [Fact]
    public async Task Adresse_ponctuelle_et_valeurs_du_donneur_d_ordre()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var tiers = new DepotTiers(e);
        var doId = await Tiers(e, "DEFAU33BOR");
        var fiche = (await tiers.LireAsync(doId))!;
        fiche.HayonDefaut = true; fiche.PalettesEuropeDefaut = true; fiche.FacturableDefaut = false;
        await tiers.ModifierAsync(fiche);
        await tiers.EnregistrerPrefacturationAsync(doId, [new LignePrefacturationDefaut { ArticleId = await Id(e, "select id from fg.articles where code = '319'"), PrixVente = 15 }]);

        var depot = new DepotDossiers(e);
        var d = await depot.NouveauAsync();
        d.DonneurOrdreId = doId;
        await depot.AppliquerDefautsDonneurOrdreAsync(d, doId);
        Assert.True(d.Hayon && d.PalettesConsignees && !d.Facturable);
        Assert.Equal(15m, Assert.Single(d.Prefacturation).PrixVente);

        d.DestinatairePonctuel = new AdressePonctuelle("M. MARTIN", "1 rue Y", null, null, "47000", "Agen");
        await depot.CreerAsync(d);
        var lu = (await depot.LireAsync(d.Id))!;
        Assert.Equal("Agen", lu.DestinatairePonctuel!.Ville);
        var ligne = (await depot.ListerAsync(new FiltreDossiers(null, null, CpOuVille: "agen"))).Single(x => x.Id == d.Id);
        Assert.Equal("M. MARTIN", ligne.DesNom);
    }

    [Fact]
    public async Task Plusieurs_dossiers_passes_en_FOC_puis_en_PAY_d_un_coup()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var depot = new DepotDossiers(e);
        var livre = await Id(e, "select id from fg.statuts where code = 'LIVRE'");
        var ids = new List<long>();
        for (var i = 0; i < 3; i++)
        {
            var d = await depot.NouveauAsync();
            d.DonneurOrdreId = await Tiers(e, "FOCPA33BOR");
            await depot.CreerAsync(d);
            ids.Add(d.Id);
        }
        await depot.PoserStatutAsync([ids[0], ids[1]], livre);   // livrés et facturables : restent « LIVRÉ »
        await using (var sa = new NpgsqlConnection(bdd.ChaineAdmin))
            await sa.ExecuteAsync("update fg.dossiers set verrouille = true, facture_le = now() where id = @id", new { id = ids[1] });

        var (changes, verrouilles) = await depot.ChangerFacturableAsync(ids, false);
        Assert.Equal(2, changes);
        Assert.Equal(1, verrouilles);
        Assert.False((await depot.LireAsync(ids[0]))!.Facturable);
        Assert.Equal("LIVRÉ", (await depot.LireLigneAsync(ids[0]))!.StatutLibelle);   // plus « à facturer »
        Assert.Equal("LIVRÉ", (await depot.HistoriqueStatutsAsync(ids[0])).OrderByDescending(h => h.Quand).First().Statut);   // noté dans l'historique
        Assert.True((await depot.LireAsync(ids[1]))!.Facturable);                    // facturé : pas touché
        Assert.False((await depot.LireAsync(ids[2]))!.Facturable);

        (changes, _) = await depot.ChangerFacturableAsync([ids[0], ids[2]], true);
        Assert.Equal(2, changes);
        Assert.Equal("LIVRÉ", (await depot.LireLigneAsync(ids[0]))!.StatutLibelle);
        Assert.True((await depot.LireAsync(ids[2]))!.Facturable);
    }

    [Fact]
    public async Task Statuts_automatiques_par_les_documents_joints()
    {
        var dossierDocs = Path.Combine(Path.GetTempPath(), "fgdocs_" + Guid.NewGuid().ToString("N"));
        await using (var sa = new NpgsqlConnection(bdd.ChaineAdmin))
            await sa.ExecuteAsync("update fg.parametres set valeur = @dossierDocs where cle = 'documents.dossier'", new { dossierDocs });
        var fichier = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".pdf");
        await File.WriteAllTextAsync(fichier, "%PDF");
        try
        {
            await using var e = await bdd.ConnecterAsync("exploit");
            var depot = new DepotDossiers(e);
            var d = await depot.NouveauAsync();
            d.DonneurOrdreId = await Tiers(e, "STATU33BOR");
            await depot.CreerAsync(d);
            Assert.Null(d.StatutId);

            var cmd = await Id(e, "select id from fg.categories_documents where code = 'COMMANDE_CLIENT'");
            var cmr = await Id(e, "select id from fg.categories_documents where code = 'CMR_SIGNEE'");
            await new DepotDocuments(e).JoindreAsync("dossiers", d.Id, fichier, cmd);
            Assert.Equal("OTCLIENT", (await depot.LireLigneAsync(d.Id))!.StatutLibelle);

            var aCharger = await Id(e, "select id from fg.statuts where code = 'A_CHARGER'");
            await depot.PoserStatutAsync([d.Id], aCharger);
            Assert.Equal("À CHARGER", (await depot.LireLigneAsync(d.Id))!.StatutLibelle);

            // CMR signée : LIVRÉ, et il le reste (décision du 11/12/2026) ; l'écran « À facturer » le liste quand même.
            await new DepotDocuments(e).JoindreAsync("dossiers", d.Id, fichier, cmr);
            Assert.Equal("LIVRÉ", (await depot.LireLigneAsync(d.Id))!.StatutLibelle);
            var hist = await depot.HistoriqueStatutsAsync(d.Id);
            Assert.Equal(["LIVRÉ", "À CHARGER", "OTCLIENT"], hist.Select(h => h.Statut));
            Assert.NotNull((await depot.LireAsync(d.Id))!.LivreLe);

            // « À FACTURER » ne se pose pas à la main
            var af = await Id(e, "select id from fg.statuts where code = 'A_FACTURER'");
            await Assert.ThrowsAsync<ErreurMetier>(() => depot.PoserStatutAsync(d.Id, af));
        }
        finally
        {
            File.Delete(fichier);
            if (Directory.Exists(dossierDocs)) Directory.Delete(dossierDocs, true);
        }
    }

    [Fact]
    public async Task Dossier_facture_verrouille_sauf_pour_compta()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        var depot = new DepotDossiers(e);
        var d = await depot.NouveauAsync();
        d.DonneurOrdreId = await Tiers(e, "VERRO33BOR");
        await depot.CreerAsync(d);
        await using (var sa = new NpgsqlConnection(bdd.ChaineAdmin))
            await sa.ExecuteAsync("update fg.dossiers set verrouille = true, facture_le = now() where id = @Id", d);

        // Depuis le 11/12/2026 : le reste du dossier reste modifiable, seule la partie facturée est figée.
        var vueE = (await depot.LireAsync(d.Id))!;
        vueE.Commentaires = "modif";
        await depot.ModifierAsync(vueE);
        vueE = (await depot.LireAsync(d.Id))!;
        vueE.PoidsKg = 1234;
        var ex = await Assert.ThrowsAsync<ErreurMetier>(() => depot.ModifierAsync(vueE));
        Assert.Equal("FG012", ex.Code);
        await Assert.ThrowsAsync<ErreurMetier>(() => depot.SupprimerAsync(d.Id, vueE.Version));

        var vueC = (await new DepotDossiers(c).LireAsync(d.Id))!;
        vueC.PoidsKg = 1234;
        vueC.Commentaires = "correction compta";
        await new DepotDossiers(c).ModifierAsync(vueC);
        Assert.Equal("correction compta", (await depot.LireAsync(d.Id))!.Commentaires);
    }

    [Fact]
    public async Task Modification_simultanee_d_un_dossier()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        var d = await new DepotDossiers(e).NouveauAsync();
        d.DonneurOrdreId = await Tiers(e, "SIMUL33BOR");
        await new DepotDossiers(e).CreerAsync(d);
        var a = (await new DepotDossiers(e).LireAsync(d.Id))!;
        var bb = (await new DepotDossiers(c).LireAsync(d.Id))!;
        bb.RefEnlevement = "B"; await new DepotDossiers(c).ModifierAsync(bb);
        a.RefEnlevement = "A";
        await Assert.ThrowsAsync<ConflitModificationException>(() => new DepotDossiers(e).ModifierAsync(a));
    }

    [Fact]
    public async Task Trajets_memorises_dans_les_deux_sens()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var depot = new DepotDossiers(e);
        var t = CleTrajet.Creer("FR", "33210", "Mazères", "FR", "59810", "Lesquin");
        Assert.Null(await depot.KmMemorisesAsync(t));
        await depot.MemoriserTrajetAsync(t, 870);
        Assert.Equal(870m, await depot.KmMemorisesAsync(CleTrajet.Creer("fr", "33210", "MAZERES", "FR", "59810", "lesquin")));
        Assert.Equal(870m, await depot.KmMemorisesAsync(t.Inverse()));

        var csv = Path.GetTempFileName();
        await File.WriteAllLinesAsync(csv, ["cp_dep;ville_dep;cp_arr;ville_arr;km", "47000;Agen;59000;Lille;860,5", "ligne;fausse"]);
        var (ok, ko) = await depot.ImporterTrajetsAsync(csv);
        File.Delete(csv);
        Assert.Equal(1, ok);
        Assert.Equal(2, ko);
        Assert.Equal(860.5m, await depot.KmMemorisesAsync(CleTrajet.Creer("FR", "59000", "LILLE", "FR", "47000", "AGEN")));
    }

    [Fact]
    public async Task Recherche_globale()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var depot = new DepotDossiers(e);
        var d = await depot.NouveauAsync();
        d.DonneurOrdreId = await Tiers(e, "RECHE33BOR");
        d.RefEnlevement = "CMD-778899";
        await depot.CreerAsync(d);
        Assert.Contains(await depot.RechercherAsync("778899"), r => r.Type == "Dossier" && r.Id == d.Id);
        Assert.Contains(await depot.RechercherAsync(d.Numero), r => r.Id == d.Id);
        Assert.Contains(await depot.RechercherAsync("reche33"), r => r.Type == "Tiers");
    }

    [Fact]
    public async Task Exploitation_ne_debloque_pas_un_dossier()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var d = await new DepotDossiers(e).NouveauAsync();
        d.DonneurOrdreId = await Tiers(e, "DEBLO33BOR");
        await new DepotDossiers(e).CreerAsync(d);
        await using (var sa = new NpgsqlConnection(bdd.ChaineAdmin))
            await sa.ExecuteAsync("update fg.dossiers set verrouille = true where id = @Id", d);
        await Assert.ThrowsAsync<DroitManquantException>(() => e.AvecConnexionAsync(c => c.ExecuteAsync("update fg.dossiers set verrouille = false where id = @Id", d)));
    }

    [Fact]
    public async Task CMR_lue_dans_un_scan_rangee_dans_le_bon_dossier_qui_passe_livre()
    {
        var dossierDocs = Path.Combine(Path.GetTempPath(), "fgdocs_" + Guid.NewGuid().ToString("N"));
        await using (var sa = new NpgsqlConnection(bdd.ChaineAdmin))
            await sa.ExecuteAsync("update fg.parametres set valeur = @dossierDocs where cle = 'documents.dossier'", new { dossierDocs });
        var fichier = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".pdf");
        await File.WriteAllTextAsync(fichier, "%PDF");
        try
        {
            await using var e = await bdd.ConnecterAsync("exploit");
            var depot = new DepotDossiers(e);
            var d = await depot.NouveauAsync();
            d.DonneurOrdreId = await Tiers(e, "SCANC33BOR");
            await depot.CreerAsync(d);
            var scans = new DepotScansCmr(e);
            Assert.Equal([d.Numero], await scans.ExistantsAsync([d.Numero, "99999999999"]));
            var avant = (await scans.DossiersAsync([d.Numero]))[d.Numero];
            Assert.False(avant.DejaUneCmr);

            await scans.JoindreAsync(d.Id, fichier);
            Assert.Equal("LIVRÉ", (await depot.LireLigneAsync(d.Id))!.StatutLibelle);
            Assert.NotNull((await depot.LireAsync(d.Id))!.LivreLe);
            Assert.True((await scans.DossiersAsync([d.Numero]))[d.Numero].DejaUneCmr);
        }
        finally
        {
            File.Delete(fichier);
            if (Directory.Exists(dossierDocs)) Directory.Delete(dossierDocs, true);
        }
    }
}
