using Dapper;
using FgTransports.Domaine.Dossiers;
using FgTransports.Domaine.Tarifs;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees.Depots;
using Npgsql;

namespace FgTransports.Donnees.Tests;

/// <summary>Règles corrigées lors de l'audit de nuit (version 1.12.0, migration 0019).</summary>
[Collection("base")]
public class AuditNuitTests(BaseDeTest bdd)
{
    private static Task<long> Id(Base b, string sql, object? p = null) => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>(sql, p));

    private static async Task<long> Tiers(Base e, string code, bool donneur = true, bool chauffeur = false, bool sousTraitant = false)
        => (await new DepotTiers(e).LireParCodeAsync(code))?.Id
           ?? (await new DepotTiers(e).CreerAsync(new FicheTiers
           {
               Code = code,
               RaisonSociale = code + " SAS",
               CodePostal = "33610",
               Ville = "Cestas",
               PaysCode = "FR",
               EstDonneurOrdre = donneur,
               EstChauffeur = chauffeur,
               EstSousTraitant = sousTraitant,
               Email = "compta@exemple.fr"
           })).Id;

    private static async Task<FicheDossier> Livre(Base e, long donneur, decimal prix)
    {
        var d = await e.Dossiers().NouveauAsync();
        d.DonneurOrdreId = donneur;
        d.ExpediteurId = await Tiers(e, "ANEXP33CES", donneur: false);
        d.DestinataireId = await Tiers(e, "ANDES47AGE", donneur: false);
        d.SensId = await Id(e, "select id from fg.sens where code = 'BORD_LIV'");
        d.ServiceId = await Id(e, "select id from fg.services where code = 'REGIONAL'");
        d.DateEnlevement = DateTime.Today.AddDays(-3);
        d.RefEnlevement = "CMD1";
        d.Quantite = 1; d.PoidsKg = 100;
        d.Prefacturation = [new PrefacturationDossier { ArticleId = await Id(e, "select id from fg.articles where code = '301'"), PrixVente = prix }];
        await new DepotDossiers(e).CreerAsync(d);
        await e.Dossiers().PoserStatutAsync(d.Id, await Id(e, "select id from fg.statuts where marque_livre limit 1"));
        return d;
    }

    [Fact]
    public async Task Une_facture_entierement_creditee_n_est_plus_due_ni_relancee()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        var client = await Tiers(e, "ANAVO33CES");
        var d = await Livre(e, client, 200);
        var f = new DepotFacturation(c);
        var id = await f.EmettreAsync(client, [d.Id], DateTime.Today, false);
        var av = await f.AvoirAsync(id, null, DateTime.Today, "Erreur de client");

        var suivi = await f.SuiviAsync(tiersId: client);
        var facture = suivi.Single(x => x.Id == id);
        Assert.Equal(0m, facture.Reste);
        Assert.Equal(-240m, facture.Avoirs);
        Assert.Equal("Annulée par avoir", facture.Etat);
        Assert.Equal(0m, suivi.Single(x => x.Id == av).Reste);
        var relances = await f.RelancesAsync(DateTime.Today.AddDays(400));
        Assert.DoesNotContain(relances.SelectMany(r => r.Factures), x => x.Id == id);
        // Rien à créditer une seconde fois.
        await Assert.ThrowsAsync<ErreurMetier>(() => f.AvoirAsync(id, null, DateTime.Today, "encore"));
    }

    [Fact]
    public async Task Deux_avoirs_simultanes_sur_la_meme_facture_un_seul_passe()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c1 = await bdd.ConnecterAsync("compta");
        await using var c2 = await bdd.ConnecterAsync("compta");
        var client = await Tiers(e, "ANSIM33CES");
        var d = await Livre(e, client, 150);
        var id = await new DepotFacturation(c1).EmettreAsync(client, [d.Id], DateTime.Today, false);

        var essais = new[] { c1, c2 }.Select(async b =>
        {
            try { await new DepotFacturation(b).AvoirAsync(id, [d.Id], DateTime.Today, "Doublon"); return true; }
            catch (ErreurMetier) { return false; }
        });
        var resultats = await Task.WhenAll(essais);
        Assert.Equal(1, resultats.Count(r => r));
        Assert.Equal(1, await Id(c1, "select count(*) from fg.factures where facture_origine_id = @id", new { id }));
    }

    [Fact]
    public async Task Une_facture_ne_se_date_pas_dans_le_futur()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        var client = await Tiers(e, "ANFUT33CES");
        var d = await Livre(e, client, 90);
        var f = new DepotFacturation(c);
        var ex = await Assert.ThrowsAsync<ErreurMetier>(() => f.EmettreAsync(client, [d.Id], DateTime.Today.AddYears(1), false));
        Assert.Contains("futur", ex.Message);
        Assert.Contains(await f.AFacturerAsync(), x => x.DossierId == d.Id);
    }

    [Fact]
    public async Task Le_statut_d_un_dossier_facture_ne_change_pas_sans_droit()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        var client = await Tiers(e, "ANSTA33CES");
        var d = await Livre(e, client, 120);
        await new DepotFacturation(c).EmettreAsync(client, [d.Id], DateTime.Today, false);
        var manuel = await Id(e, "select id from fg.statuts where manuel and actif and not marque_livre order by ordre limit 1");
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => e.Dossiers().PoserStatutAsync(d.Id, manuel));
        Assert.Contains("verrouillé", ex.Message);
        Assert.Equal("FACTURE", await e.AvecConnexionAsync(x => x.ExecuteScalarAsync<string>(
            "select s.code from fg.dossiers d join fg.statuts s on s.id = d.statut_id where d.id = @Id", d)));
        await c.Dossiers().PoserStatutAsync(d.Id, manuel);   // la Compta, elle, le peut
    }

    [Fact]
    public async Task Degrouper_retire_le_chauffeur_inscrit_par_le_groupage()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var chauffeur = await Tiers(e, "ANCHA33TST", donneur: false, chauffeur: true);
        var d = await e.Dossiers().NouveauAsync();
        d.DonneurOrdreId = await Tiers(e, "ANGRO33BOR");
        d.SensId = await Id(e, "select id from fg.sens where code = 'LILLE_LIV'");
        d.ServiceId = await Id(e, "select id from fg.services where code = 'STANDARD'");
        d.DateEnlevement = DateTime.Today;
        await new DepotDossiers(e).CreerAsync(d);
        var ramasse = await Id(e, "select id from fg.etapes where dossier_id = @Id and nature = 'RAMASSE'", d);
        var groupages = new DepotGroupages(e);
        await groupages.CreerAsync(new FicheGroupage { Nature = "RAMASSE", ChauffeurId = chauffeur, DateDepart = DateTime.Now }, [ramasse]);
        Assert.Equal(chauffeur, (await new DepotDossiers(e).LireAsync(d.Id))!.EnlevementParId);
        await groupages.RetirerAsync([ramasse]);
        Assert.Null((await new DepotDossiers(e).LireAsync(d.Id))!.EnlevementParId);
    }

    [Fact]
    public async Task Fusion_de_deux_tiers_soumis_a_la_meme_hausse_gasoil_avec_documents()
    {
        await using var a = await bdd.ConnecterAsync("admin");
        var garde = await Tiers(a, "ANFUG33CES");
        var absorbe = await Tiers(a, "ANFUA33CES");
        await using (var proprio = new NpgsqlConnection(bdd.ChaineAdmin))
        {
            var hausse = await proprio.ExecuteScalarAsync<long>("""
                insert into fg.hausses_gasoil (periode_debut, periode_fin, pourcentage, article_base_id, article_hausse_id)
                select current_date - 10, current_date + 10, 3, (select id from fg.articles where code = '301'), (select id from fg.articles where code = '301')
                returning id
                """);
            await proprio.ExecuteAsync("insert into fg.hausses_gasoil_tiers (hausse_id, tiers_id) values (@hausse, @garde), (@hausse, @absorbe)",
                new { hausse, garde, absorbe });
            await proprio.ExecuteAsync("update fg.tiers set soumis_hausse_gasoil = true where id = @absorbe", new { absorbe });
            await proprio.ExecuteAsync("""
                insert into fg.documents (objet_type, objet_id, nom_fichier, chemin_relatif, taille_octets, empreinte_sha256)
                values ('tiers', @absorbe, 'contrat.pdf', '2026/12/0123456789abcdef0123456789abcdef.pdf', 1, 'x')
                """, new { absorbe });
        }
        await new DepotTiers(a).FusionnerAsync(garde, absorbe);
        Assert.Equal(1, await Id(a, "select count(*) from fg.documents where objet_type = 'tiers' and objet_id = @garde", new { garde }));
        Assert.True(await a.AvecConnexionAsync(x => x.ExecuteScalarAsync<bool>("select soumis_hausse_gasoil from fg.tiers where id = @garde", new { garde })));
    }

    [Fact]
    public async Task Deux_tranches_identiques_sont_refusees()
    {
        await using var c = await bdd.ConnecterAsync("compta");
        var g = new FicheGrille
        {
            Nom = "Tranches en double",
            ValableDu = new DateTime(2051, 1, 1),
            ValableAu = new DateTime(2051, 12, 31),
            Tranches = [new(1, 2), new(1, 2)],
            Prix = new() { [("33", 0)] = 40m },
        };
        var ex = await Assert.ThrowsAsync<ErreurMetier>(() => new DepotTarifs(c).EnregistrerAsync(g));
        Assert.Contains("chevauchent", ex.Message);
    }

    [Fact]
    public async Task Une_facture_fournisseur_validee_garde_son_etat_apres_un_litige()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        var st = await Tiers(e, "ANSTL59LES", donneur: false, sousTraitant: true);
        var d = await e.Dossiers().NouveauAsync();
        d.DonneurOrdreId = await Tiers(e, "ANDON33CES");
        d.DateEnlevement = DateTime.Today.AddDays(-5);
        d.Prefacturation = [new PrefacturationDossier { ArticleId = await Id(e, "select id from fg.articles where code = '301'"), PrixVente = 300, PrixAchat = 200, SousTraitantId = st }];
        await new DepotDossiers(e).CreerAsync(d);
        var f = new DepotFournisseurs(c);
        var id = await f.EnregistrerAsync(null, null, st, "LIT-1", DateTime.Today, null, 200, 40, null, [d.Id], null);
        var lue = (await f.LireAsync(id))!;
        await f.ChangerEtatAsync(id, lue.Version, "VALIDEE", null);
        lue = (await f.LireAsync(id))!;
        await f.ChangerEtatAsync(id, lue.Version, "LITIGE", "Palette manquante");
        lue = (await f.LireAsync(id))!;
        // En litige, une facture déjà validée ne se modifie pas…
        await Assert.ThrowsAsync<ErreurMetier>(() => f.EnregistrerAsync(id, lue.Version, st, "LIT-1", DateTime.Today, null, 1, 0, null, [d.Id], null));
        await Assert.ThrowsAsync<ErreurMetier>(() => f.SupprimerAsync(id, lue.Version));
        // … et à la sortie du litige, elle redevient validée.
        await f.ChangerEtatAsync(id, lue.Version, "RECUE", "Retrouvée");
        Assert.Equal("VALIDEE", (await f.LireAsync(id))!.Etat);
    }
    [Fact]
    public async Task Un_enregistrement_qui_echoue_laisse_la_fiche_comme_avant()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var depot = new DepotDossiers(e);
        var d = await depot.NouveauAsync();
        d.DonneurOrdreId = await Tiers(e, "ANECH33CES");
        d.DateEnlevement = DateTime.Today;
        var a301 = await Id(e, "select id from fg.articles where code = '301'");
        d.Prefacturation = [new PrefacturationDossier { ArticleId = a301, PrixVente = 10 }, new PrefacturationDossier { ArticleId = -5, PrixVente = 1 }];
        await Assert.ThrowsAnyAsync<Exception>(() => depot.CreerAsync(d));
        Assert.Equal(0, d.Id);                                  // toujours « nouveau »
        Assert.All(d.Prefacturation, p => Assert.Equal(0, p.Id));
        d.Prefacturation.RemoveAt(1);
        await depot.CreerAsync(d);                              // le second essai crée bien le dossier, avec sa ligne
        Assert.Single((await depot.LireAsync(d.Id))!.Prefacturation);

        // Même chose en modification : la ligne ajoutée n'est pas perdue au second essai.
        d = (await depot.LireAsync(d.Id))!;
        d.Prefacturation.Add(new PrefacturationDossier { ArticleId = a301, PrixVente = 5 });
        d.Prefacturation.Add(new PrefacturationDossier { ArticleId = -5, PrixVente = 1 });
        await Assert.ThrowsAnyAsync<Exception>(() => depot.ModifierAsync(d));
        d.Prefacturation.RemoveAt(2);
        await depot.ModifierAsync(d);
        Assert.Equal(2, (await depot.LireAsync(d.Id))!.Prefacturation.Count);
    }

    [Fact]
    public async Task La_liste_relit_les_dossiers_changes_avec_ses_filtres()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var client = await Tiers(e, "ANLIS33CES");
        var d = await Livre(e, client, 50);
        var ids = new[] { d.Id };
        Assert.Single(await e.Dossiers().ListerAsync(new FiltreDossiers(null, null, TiersId: client, Ids: ids)));
        Assert.Empty(await e.Dossiers().ListerAsync(new FiltreDossiers(DateTime.Today.AddYears(-5), DateTime.Today.AddYears(-4), Ids: ids)));
    }
    [Fact]
    public async Task Le_zero_de_tete_des_codes_postaux_francais_est_remis()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var t = await new DepotTiers(e).CreerAsync(new FicheTiers { Code = "ANCPZ01BOU", RaisonSociale = "AIN SAS", CodePostal = "1000", Ville = "Bourg", PaysCode = "FR", EstDonneurOrdre = true });
        Assert.Equal("01000", t.CodePostal);
        Assert.Equal("01000", (await new DepotTiers(e).LireAsync(t.Id))!.CodePostal);
        // Par n'importe quel chemin (reprise, import) : la base le remet aussi. Une adresse belge reste à 4 chiffres.
        await using var proprio = new NpgsqlConnection(bdd.ChaineAdmin);
        await proprio.ExecuteAsync("update fg.tiers set code_postal = '6000' where id = @Id", t);
        Assert.Equal("06000", await proprio.ExecuteScalarAsync<string>("select code_postal from fg.tiers where id = @Id", t));
        await proprio.ExecuteAsync("update fg.tiers set code_postal = '1000', pays_code = 'BE' where id = @Id", t);
        Assert.Equal("1000", await proprio.ExecuteScalarAsync<string>("select code_postal from fg.tiers where id = @Id", t));

        var d = await e.Dossiers().NouveauAsync();
        d.DonneurOrdreId = await Tiers(e, "ANCPD33CES");
        d.DateEnlevement = DateTime.Today;
        d.DestinatairePonctuel = new AdressePonctuelle("M. Martin", "1 rue Haute", null, null, "1100", "Ambérieu");
        await new DepotDossiers(e).CreerAsync(d);
        Assert.Equal("01100", (await new DepotDossiers(e).LireAsync(d.Id))!.DestinatairePonctuel!.CodePostal);
    }
}
