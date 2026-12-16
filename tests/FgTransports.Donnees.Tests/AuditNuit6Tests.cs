using System.Text;
using Dapper;
using FgTransports.Domaine.Dossiers;
using FgTransports.Donnees.Depots;
using FgTransports.Donnees.Installation;
using FgTransports.Reprise;
using Npgsql;

namespace FgTransports.Donnees.Tests;

/// <summary>Corrections de l'audit de nuit n°6 (version 1.44.0).</summary>
[Collection("base")]
public class AuditNuit6Tests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    private readonly BaseDeTest _bdd = bdd;

    // ------------------------------------------------------------------ fusion avec une fiche bloquée

    [Fact]
    public async Task Fusionner_dans_une_fiche_bloquee_rattache_quand_meme_les_dossiers()
    {
        await using var admin = await _bdd.ConnecterAsync("admin");
        await using var e = await _bdd.ConnecterAsync("exploit");
        var garde = await Tiers(admin, "N6G" + Hasard());
        var bloquee = await Tiers(admin, "N6A" + Hasard());
        var avecDossiers = await Tiers(admin, "N6B" + Hasard());
        var d = await Livre(e, avecDossiers, 80);
        Executer("update fg.tiers set bloque = true, motif_blocage = 'Impayés' where id = @bloquee", new { bloquee });

        // Groupe de 3 fiches : la 1re fusion rend la fiche gardée bloquée, la 2e rattache des dossiers.
        var t = new DepotTiers(admin);
        await t.FusionnerAsync(garde, bloquee);
        await t.FusionnerAsync(garde, avecDossiers);

        Assert.Equal(garde, Valeur<long>("select donneur_ordre_id from fg.dossiers where id = @Id", d));
        Assert.True(Valeur<bool>("select bloque from fg.tiers where id = @garde", new { garde }));
        // La marque de fusion ne survit pas à la fusion.
        Assert.Equal(0, Valeur<long>("select count(*) from fg.fusion_transactions where pg_xact_status(xid) = 'in progress'"));
        // Un nouveau dossier avec la fiche bloquée reste refusé.
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => Livre(e, garde, 50));
        Assert.Contains("Impayés", ex.Message);
    }

    [Fact]
    public void La_fusion_retire_sa_marque_avant_de_rendre_la_main()
    {
        var def = Valeur<string>("select pg_get_functiondef('fg.fusionner_tiers(bigint,bigint)'::regprocedure)");
        Assert.Contains("delete from fg.fusion_transactions where xid = pg_current_xact_id()", def);
        Assert.DoesNotContain("set_config('fg.fusion_tiers'", def);
    }

    // ------------------------------------------------------------------ reprise de l'export des tiers

    [Fact]
    public async Task Rejouer_l_export_des_tiers_n_efface_pas_ce_que_l_export_ne_contient_pas()
    {
        var dossier = Directory.CreateTempSubdirectory("fg-n6-tiers-").FullName;
        try
        {
            var code = "N6R" + Hasard()[..5];
            var f = ExportTiersFictif.Fichier(dossier,
            [
                ExportTiersFictif.Ligne(("Tiers", code), ("Nom", "REPRISE SIX"), ("CP", "33000"), ("Ville", "BORDEAUX"), ("DO", "True")),
                ExportTiersFictif.Total(1),
            ]);
            await using var a = await _bdd.ConnecterAsync("admin");
            Assert.True((await new ImportWinfret(a).ExecuterAsync(new SourceExportWinfret([f]))).Reussie);
            // Saisi dans FG Transports, absent de l'export.
            Executer("""
                update fg.tiers set contact = 'M. Martin', horaires = '8h-12h', compte_general_client = '41100000',
                                    fact_raison_sociale = 'SIEGE SIX', email_facturation = 'factures@six.example'
                 where code = @code
                """, new { code });

            var r = await new ImportWinfret(a).ExecuterAsync(new SourceExportWinfret([f]));
            Assert.True(r.Reussie, r.Erreur);
            using var c = new NpgsqlConnection(_bdd.ChaineAdmin);
            var t = c.QuerySingle("select contact, horaires, compte_general_client, fact_raison_sociale, email_facturation from fg.tiers where code = @code",
                new { code });
            Assert.Equal("M. Martin", (string)t.contact);
            Assert.Equal("8h-12h", (string)t.horaires);
            Assert.Equal("41100000", (string)t.compte_general_client);
            Assert.Equal("SIEGE SIX", (string)t.fact_raison_sociale);
            Assert.Equal("factures@six.example", (string)t.email_facturation);
        }
        finally { Directory.Delete(dossier, true); }
    }

    [Fact]
    public async Task Une_colonne_absente_de_l_export_ne_debloque_pas_les_tiers()
    {
        var dossier = Directory.CreateTempSubdirectory("fg-n6-col-").FullName;
        try
        {
            var code = "N6C" + Hasard()[..5];
            var complet = ExportTiersFictif.Fichier(dossier,
            [
                ExportTiersFictif.Ligne(("Tiers", code), ("Nom", "BLOQUE SIX"), ("CP", "59000"), ("Ville", "LILLE"), ("DO", "True"),
                    ("Fiche_Bloque", "True"), ("Etat_Tiers", "IMPAYES"), ("Tiers_Hayon", "True")),
                ExportTiersFictif.Total(1),
            ]);
            // Le même export, sans les colonnes Fiche_Bloque, Tiers_Hayon, Chauffeur.
            var sans = new[] { "Fiche_Bloque", "Tiers_Hayon", "Chauffeur" };
            var garder = ExportTiersFictif.Colonnes.Select((col, i) => (col, i)).Where(x => !sans.Contains(x.col)).Select(x => x.i).ToArray();
            var lignes = File.ReadAllLines(complet, Encoding.UTF8).Where(l => l.Length > 0)
                .Select(l => string.Join(';', garder.Select(i => l.Split(';')[i])));
            var partiel = Path.Combine(dossier, "partiel.csv");
            File.WriteAllLines(partiel, lignes, Encoding.UTF8);

            await using var a = await _bdd.ConnecterAsync("admin");
            Assert.True((await new ImportWinfret(a).ExecuterAsync(new SourceExportWinfret([complet]))).Reussie);
            var src = new SourceExportWinfret([partiel]);
            var r = await new ImportWinfret(a).ExecuterAsync(src);
            Assert.True(r.Reussie, r.Erreur);
            Assert.Contains("Fiche_Bloque", src.Resume!.ColonnesTiersAbsentes);

            using var c = new NpgsqlConnection(_bdd.ChaineAdmin);
            var t = c.QuerySingle("select bloque, motif_blocage, hayon_defaut, est_donneur_ordre from fg.tiers where code = @code", new { code });
            Assert.True((bool)t.bloque);
            Assert.Equal("IMPAYES", (string)t.motif_blocage);
            Assert.True((bool)t.hayon_defaut);
            Assert.True((bool)t.est_donneur_ordre);
        }
        finally { Directory.Delete(dossier, true); }
    }

    [Fact]
    public void Les_zeros_de_tete_perdus_par_Excel_sont_remis()
    {
        var l = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["Tiers"] = "ZERO",
            ["Nom"] = "ZERO SARL",
            ["CP"] = 1000d,
            ["Ville"] = "BOURG",
            ["DO"] = "True",
            ["Correspondant"] = "False",
            ["Siren"] = 55210055d,
        };
        var a = new AnalyseExport();
        a.AjouterFichier([l]);
        var (donnees, _) = a.Terminer();
        var t = donnees["tiers"].Single();
        Assert.Equal("01000", t["code_postal"]);
        Assert.Equal("055210055", t["siren"]);
        Assert.False(t.ContainsKey("bloque"));            // colonne absente : rien n'est dit sur le blocage
    }

    // ------------------------------------------------------------------ Claude et la hausse gasoil

    [Fact]
    public async Task Claude_peut_decaler_un_dossier_soumis_a_la_hausse_gasoil()
    {
        await using var admin = await _bdd.ConnecterAsync("admin");
        var login = "N6" + Hasard();
        await Migrateur.CreerUtilisateurAsync(_bdd.ChaineAdmin, login, "Test", "N6", "Exploitation", BaseDeTest.MotDePasseUtilisateurs, false, "SUD");
        await using var jordan = await Base.ConnecterAsync(_bdd.Parametres, login, BaseDeTest.MotDePasseUtilisateurs, BaseDeTest.Version, "PC-N6");
        Executer("update fg.modules set actif = true where code = 'claude' and not actif");
        var jeton = await new DepotSysteme(jordan).CreerJetonClaudeAsync("PC-N6");
        await using var claude = await Base.ConnecterClaudeAsync(_bdd.Parametres, jeton, BaseDeTest.Version, "PC-N6");

        var client = await Tiers(jordan, "N6GAS" + Hasard());
        var d = await jordan.Dossiers().NouveauAsync();
        d.DonneurOrdreId = client;
        d.ExpediteurId = await Tiers(jordan, "AN2EXP33");
        d.DestinataireId = await Tiers(jordan, "AN2DES47");
        d.SensId = await Id(jordan, "select id from fg.sens where code = 'BORD_LIV'");
        d.ServiceId = await Id(jordan, "select id from fg.services where code = 'REGIONAL'");
        d.DateEnlevement = new DateTime(2027, 3, 15);
        var b301 = await Id(jordan, "select id from fg.articles where code = '301'");
        d.Prefacturation = [new PrefacturationDossier { ArticleId = b301, PrixVente = 200 }];
        await new DepotDossiers(jordan).CreerAsync(d);

        var g = new DepotGasoil(admin);
        var a999 = (await g.ArticleAsync("gasoil.article_hausse", "999"))!.Value;
        await g.AppliquerAsync([client], new DateTime(2027, 3, 1), new DateTime(2027, 3, 31), 5m, b301, a999);
        long Lignes999() => Valeur<long>("select count(*) from fg.dossiers_prefacturation where dossier_id = @Id and hausse_gasoil_id is not null", d);
        Assert.Equal(1, Lignes999());

        // Claude décale l'enlèvement hors de la période, puis le remet : la ligne de hausse suit.
        var depot = new DepotDossiers(claude);
        var fiche = (await depot.LireAsync(d.Id))!;
        fiche.DateEnlevement = new DateTime(2027, 4, 2);
        await depot.ModifierAsync(fiche);
        Assert.Equal(0, Lignes999());
        fiche = (await depot.LireAsync(d.Id))!;
        fiche.DateEnlevement = new DateTime(2027, 3, 20);
        await depot.ModifierAsync(fiche);
        Assert.Equal(1, Lignes999());

        // Mais Claude ne change toujours pas un prix, ni n'ajoute de ligne à un dossier existant.
        await Assert.ThrowsAnyAsync<ErreurMetier>(() => claude.AvecConnexionAsync(c => c.ExecuteAsync(
            "update fg.dossiers_prefacturation set prix_vente = 1 where dossier_id = @Id and hausse_gasoil_id is null", d)));
        await Assert.ThrowsAnyAsync<ErreurMetier>(() => claude.AvecConnexionAsync(c => c.ExecuteAsync(
            """
            update fg.dossiers set ref_enlevement = 'X' where id = @Id;
            insert into fg.dossiers_prefacturation (dossier_id, article_id, prix_vente) values (@Id, (select id from fg.articles where code = '301'), 1);
            """, d)));
    }

    // ------------------------------------------------------------------ fusion d'un groupe : tout ou rien

    [Fact]
    public async Task Un_groupe_qui_echoue_n_est_pas_fusionne_a_moitie()
    {
        await using var admin = await _bdd.ConnecterAsync("admin");
        var garde = await Tiers(admin, "N6FG" + Hasard());
        var absorbe = await Tiers(admin, "N6FA" + Hasard());
        // La 2e fusion du groupe est impossible (fiche avec elle-même) : la 1re est annulée avec elle.
        await Assert.ThrowsAnyAsync<ErreurMetier>(() => new DepotTiers(admin).FusionnerGroupeAsync(garde, [absorbe, garde]));
        Assert.Null(Valeur<long?>("select fusionne_dans_id from fg.tiers where id = @absorbe", new { absorbe }));
        await new DepotTiers(admin).FusionnerGroupeAsync(garde, [absorbe]);
        Assert.Equal(garde, Valeur<long?>("select fusionne_dans_id from fg.tiers where id = @absorbe", new { absorbe }));
    }

    // ------------------------------------------------------------------ Npgsql 10 : heures

    [Fact]
    public async Task Une_heure_de_la_base_se_lit_en_TimeSpan()
    {
        await using var e = await _bdd.ConnecterAsync("exploit");
        Assert.Equal(new TimeSpan(8, 30, 0), await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<TimeSpan>("select time '08:30'")));
        var r = await e.AvecConnexionAsync(c => c.QuerySingleAsync<(TimeSpan Heure, DateTime Jour)>("select time '17:45', date '2026-12-16'"));
        Assert.Equal(new TimeSpan(17, 45, 0), r.Heure);
        Assert.Equal(new DateTime(2026, 12, 16), r.Jour);
    }
}
