using Dapper;
using FgTransports.Domaine.Dossiers;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees.Depots;
using FgTransports.Reprise;
using Npgsql;

namespace FgTransports.Donnees.Tests;

/// <summary>Outils communs aux tests du deuxième audit de nuit.</summary>
public abstract class AuditNuit2Outils(BaseDeTest bdd)
{
    protected static Task<long> Id(Base b, string sql, object? p = null) => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>(sql, p));

    protected T Valeur<T>(string sql, object? p = null)
    {
        using var c = new NpgsqlConnection(bdd.ChaineAdmin);
        return c.ExecuteScalar<T>(sql, p)!;
    }

    protected void Executer(string sql, object? p = null)
    {
        using var c = new NpgsqlConnection(bdd.ChaineAdmin);
        c.Execute(sql, p);
    }

    protected static async Task<long> Tiers(Base e, string code)
        => (await new DepotTiers(e).LireParCodeAsync(code))?.Id
           ?? (await new DepotTiers(e).CreerAsync(new FicheTiers
           {
               Code = code,
               RaisonSociale = code + " SAS",
               CodePostal = "33610",
               Ville = "Cestas",
               PaysCode = "FR",
               EstDonneurOrdre = true,
               Email = "compta@exemple.fr"
           })).Id;

    protected static async Task<FicheDossier> Livre(Base e, long donneur, decimal prix)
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
        d.Prefacturation = [new PrefacturationDossier { ArticleId = await Id(e, "select id from fg.articles where code = '301'"), PrixVente = prix }];
        await new DepotDossiers(e).CreerAsync(d);
        await e.Dossiers().PoserStatutAsync(d.Id, await Id(e, "select id from fg.statuts where marque_livre limit 1"));
        return d;
    }

    protected static string Hasard() => Random.Shared.Next(1000000, 9999999).ToString();
}

/// <summary>Règles corrigées lors du deuxième audit de nuit (version 1.13.0, migration 0021).</summary>
[Collection("base")]
public class AuditNuit2Tests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{

    // ------------------------------------------------------------------ facturation

    [Fact]
    public async Task Avoir_total_d_une_facture_avec_une_ligne_sans_dossier()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        var client = await Tiers(e, "AN2LIBRE33");
        var d = await Livre(e, client, 100);
        var f = new DepotFacturation(c);
        var id = await f.EmettreAsync(client, [d.Id], DateTime.Today, false);
        // Une ligne sans dossier (comme une facture reprise de Winfret ou une ligne libre).
        Executer("""
            set session_replication_role = replica;
            insert into fg.factures_lignes (facture_id, ordre, dossier_id, dossier_numero, libelle, quantite, prix_unitaire, montant_ht, taux_tva)
            values (@id, 99, null, null, 'FRAIS DE DOSSIER', 1, 10, 10, 20);
            update fg.factures set total_ht = total_ht + 10, total_tva = total_tva + 2, total_ttc = total_ttc + 12 where id = @id;
            set session_replication_role = origin;
            """, new { id });

        var av = await f.AvoirAsync(id, null, DateTime.Today, "Annulation complète");

        Assert.Equal(-132m, Valeur<decimal>("select total_ttc from fg.factures where id = @av", new { av }));
        Assert.Equal(2, Valeur<int>("select count(*) from fg.factures_lignes where facture_id = @av", new { av }));
        Assert.True(Valeur<bool>("select facture_id is null and not verrouille from fg.dossiers where id = @Id", d));
        Assert.Equal(0, Valeur<int>("select count(*) from fg.dossiers_statuts where dossier_id is null"));
    }

    [Fact]
    public async Task Un_reglement_pointe_sur_un_avoir_n_est_pas_compte_deux_fois()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        var client = await Tiers(e, "AN2COMP33");
        var d1 = await Livre(e, client, 100);
        var d2 = await Livre(e, client, 50);
        var f = new DepotFacturation(c);
        var id = await f.EmettreAsync(client, [d1.Id, d2.Id], DateTime.Today, false);   // 180 € TTC
        var av = await f.AvoirAsync(id, [d2.Id], DateTime.Today, "Remise");             // -60 € TTC
        // Ancienne façon de faire (avant 1.12.0) : 120 € reçus, pointés +180 sur la facture et -60 sur l'avoir.
        var r = Valeur<long>("insert into fg.reglements (tiers_id, date_reglement, montant) values (@client, current_date, 120) returning id", new { client });
        Executer("insert into fg.reglements_affectations (reglement_id, facture_id, montant) values (@r, @id, 180), (@r, @av, -60)", new { r, id, av });

        var suivi = await f.SuiviAsync(tiersId: client);
        Assert.Equal(0m, suivi.Single(x => x.Id == id).Reste);
        Assert.Equal(0m, suivi.Single(x => x.Id == av).Reste);
    }

    // ------------------------------------------------------------------ sécurité

    [Fact]
    public async Task Sans_session_ni_parametres_ni_statut_ni_numero_de_facture()
    {
        await using var cnx = new NpgsqlConnection(bdd.Parametres.ChaineConnexion());
        await cnx.OpenAsync();
        // Un paramètre (clé d'API…) ne se lit pas sans être connecté.
        Assert.Null(await cnx.ExecuteScalarAsync<string?>("select fg.parametre('facture.conditions')"));
        var ex = await Assert.ThrowsAsync<PostgresException>(() => cnx.ExecuteAsync("select fg.poser_statut(1, 1, 'DOCUMENT')"));
        Assert.Equal("FG004", ex.SqlState);
        // Les fonctions internes ne s'appellent pas.
        ex = await Assert.ThrowsAsync<PostgresException>(() => cnx.ExecuteAsync("select fg.poser_statut_interne(1, 1, 'DOCUMENT')"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
        ex = await Assert.ThrowsAsync<PostgresException>(() => cnx.ExecuteAsync("select fg.gasoil_recalculer_dossier(1)"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);

        // Connecté : un numéro de facture ne se prend qu'en émettant une facture.
        await using var c = await bdd.ConnecterAsync("compta");
        var avant = Valeur<long>("select prochain from fg.numerotations where code = 'FACTURE'");
        await Assert.ThrowsAsync<DroitManquantException>(() => new DepotSysteme(c).ProchainNumeroAsync("FACTURE"));
        Assert.Equal(avant, Valeur<long>("select prochain from fg.numerotations where code = 'FACTURE'"));
        Assert.NotNull(await c.AvecConnexionAsync(x => x.ExecuteScalarAsync<string?>("select fg.parametre('facture.conditions')")));
    }

    [Fact]
    public async Task Un_statut_pose_par_un_poste_est_toujours_un_statut_manuel()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var d = await Livre(e, await Tiers(e, "AN2STAT33"), 80);
        var statut = await Id(e, "select id from fg.statuts where manuel and actif and not marque_livre order by ordre limit 1");
        await e.AvecConnexionAsync(x => x.ExecuteAsync("select fg.poser_statut(@Id, @statut, 'DOCUMENT')", new { d.Id, statut }));
        Assert.Equal("MANUEL", Valeur<string>("select origine from fg.dossiers_statuts where dossier_id = @Id order by id desc limit 1", d));
    }

    [Fact]
    public async Task Un_type_de_compte_desactive_coupe_l_acces()
    {
        Executer("""
            insert into fg.types_compte (nom, est_admin, actif) values ('Intérimaire test', false, true) on conflict do nothing;
            """);
        await Migrateur_CreerUtilisateur("interim2", "Intérimaire test");
        await using (var i = await bdd.ConnecterAsync("interim2")) Assert.NotEqual(Guid.Empty, i.Session.SessionId);
        Executer("update fg.types_compte set actif = false where nom = 'Intérimaire test'");
        try
        {
            await Assert.ThrowsAnyAsync<Exception>(() => bdd.ConnecterAsync("interim2"));
        }
        finally { Executer("update fg.types_compte set actif = true where nom = 'Intérimaire test'"); }
    }

    private async Task Migrateur_CreerUtilisateur(string login, string type)
    {
        if (Valeur<int>("select count(*) from fg.utilisateurs where login = @login", new { login }) > 0) return;
        await Installation.Migrateur.CreerUtilisateurAsync(bdd.ChaineAdmin, login, "Test", null, type, BaseDeTest.MotDePasseUtilisateurs, false, "SUD");
    }

    [Fact]
    public async Task Les_etapes_et_les_trajets_ne_se_suppriment_pas_sans_droit()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var d = await e.Dossiers().NouveauAsync();
        d.DonneurOrdreId = await Tiers(e, "AN2ETA33");
        d.ExpediteurId = await Tiers(e, "AN2EXP33");
        d.DestinataireId = await Tiers(e, "AN2DES47");
        d.SensId = await Id(e, "select id from fg.sens where code = 'BORD_LIV'");
        d.ServiceId = await Id(e, "select id from fg.services where code = 'REGIONAL'");
        d.DateEnlevement = DateTime.Today;
        d.Quantite = 1;
        await new DepotDossiers(e).CreerAsync(d);
        Assert.True(Valeur<int>("select count(*) from fg.etapes where dossier_id = @Id", d) > 0);
        Executer("insert into fg.trajets (pays_depart, cp_depart, ville_depart, pays_arrivee, cp_arrivee, ville_arrivee, km, source) " +
                 "values ('FR', '33000', 'AUDIT', 'FR', '59000', 'AUDIT', 800, 'MANUEL') on conflict do nothing");

        // La compta n'a pas le droit de modifier les groupages : elle ne vide pas les plannings, même en passant par la base.
        await using var c = await bdd.ConnecterAsync("compta");
        var ex = await Assert.ThrowsAsync<DroitManquantException>(() => c.AvecConnexionAsync(x => x.ExecuteAsync("delete from fg.etapes where dossier_id = @Id", d)));
        Assert.Contains("droit", ex.Message);
        await Assert.ThrowsAsync<DroitManquantException>(() => c.AvecConnexionAsync(x => x.ExecuteAsync("delete from fg.trajets where ville_depart = 'AUDIT'")));
        Assert.Equal(1, Valeur<int>("select count(*) from fg.trajets where ville_depart = 'AUDIT'"));
    }

    [Fact]
    public async Task Les_droits_n_enregistrent_que_les_cases_changees()
    {
        await using var admin = await bdd.ConnecterAsync("admin");
        var sys = new DepotSysteme(admin);
        var exploitation = (await sys.TypesCompteAsync()).Single(x => x.Nom == "Exploitation");
        var compta = (await sys.TypesCompteAsync()).Single(x => x.Nom == "Compta");
        // Deux droits que ces types n'ont pas (le test remet tout comme avant).
        var avant = await sys.DroitsAccordesAsync();
        var catalogue = (await sys.CatalogueDroitsAsync()).Select(x => x.Code).ToList();
        var pourCompta = catalogue.First(x => !avant.Contains((compta.Id, x)));
        var pourExploit = catalogue.First(x => !avant.Contains((exploitation.Id, x)));
        // Un collègue ajoute un droit à « Compta » pendant qu'on change « Exploitation » : son ajout reste.
        Executer("insert into fg.types_compte_droits (type_compte_id, droit_code) values (@Id, @pourCompta)", new { compta.Id, pourCompta });
        await sys.EnregistrerDroitsAsync([(exploitation.Id, pourExploit)], []);
        try
        {
            var apres = await sys.DroitsAccordesAsync();
            Assert.Contains((compta.Id, pourCompta), apres);
            Assert.Contains((exploitation.Id, pourExploit), apres);
            Assert.Equal(avant.Count + 2, apres.Count);
        }
        finally
        {
            await sys.EnregistrerDroitsAsync([], [(exploitation.Id, pourExploit), (compta.Id, pourCompta)]);
        }
        Assert.Equal(avant.OrderBy(x => x).ToList(), (await sys.DroitsAccordesAsync()).OrderBy(x => x).ToList());
    }

    // ------------------------------------------------------------------ adresse normalisée

    [Fact]
    public void Le_zero_de_tete_est_pose_avant_l_adresse_normalisee()
    {
        var code = "AN2CP" + Hasard();
        Executer("insert into fg.tiers (code, raison_sociale, adresse1, code_postal, ville, pays_code) values (@code, 'CP SAS', '1 rue du Lac', '1000', 'Bourg', 'FR')", new { code });
        Assert.EndsWith("|01000", Valeur<string>("select adresse_norm from fg.tiers where code = @code", new { code }));
    }

}

/// <summary>Reprise Winfret (audit de nuit n°2) : base à part, pour ne pas fausser les contrôles des autres reprises.</summary>
[Collection("base reprise")]
public class AuditNuit2RepriseTests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{

    private static LigneSource L(params (string, object?)[] champs)
    {
        var l = new LigneSource();
        foreach (var (k, v) in champs) l[k] = v;
        return l;
    }

    private static SourceMemoire Source(string s, decimal poids, string? nomPays = "BELGIQUE")
    {
        var hier = DateTime.Today.AddDays(-1);
        var d = new Dictionary<string, IReadOnlyList<LigneSource>>
        {
            ["tiers"] =
            [
                L(("cle", "WA" + s), ("raison_sociale", "CLIENT A"), ("code_postal", "33000"), ("ville", "Bordeaux"), ("pays", "F"), ("est_donneur_ordre", true)),
                L(("cle", "WB" + s), ("raison_sociale", "CLIENT BELGE"), ("code_postal", "1000"), ("ville", "Bruxelles"), ("pays", "BELGIQUE"), ("est_donneur_ordre", true)),
            ],
            ["dossiers"] =
            [
                L(("cle", "8" + s), ("numero", "8" + s), ("sens", "BORD_LIV"), ("service", "STANDARD"), ("terme", "PAY"), ("donneur_code", "WA" + s),
                  ("expediteur_code", "WA" + s), ("destinataire_code", "WB" + s), ("quantite", 1), ("poids_kg", poids), ("date_enlevement", hier), ("livre", true)),
                L(("cle", "7" + s), ("numero", "7" + s), ("sens", "BORD_LIV"), ("service", "STANDARD"), ("terme", "PAY"), ("donneur_code", "WA" + s),
                  ("expediteur_code", "NON_AFFECTE"), ("exp_nom", "USINE"), ("exp_cp", "1000"), ("exp_ville", "Bruxelles"), ("exp_pays", nomPays),
                  ("destinataire_code", "WA" + s), ("quantite", 1), ("date_enlevement", hier), ("livre", true)),
                L(("cle", "6" + s), ("numero", "6" + s), ("sens", "BORD_LIV"), ("service", "STANDARD"), ("terme", "PAY"), ("donneur_code", "WA" + s),
                  ("expediteur_code", "WA" + s), ("destinataire_code", "WA" + s), ("quantite", 1), ("date_enlevement", hier)),
            ],
            ["factures"] =
            [
                // L'avoir vient avant sa facture dans l'ordre des clés : il doit quand même la retrouver.
                L(("cle", "A" + s), ("numero", "9" + s + "2"), ("client_code", "WA" + s), ("date_facture", hier), ("total_ht", -10m), ("total_tva", -2m),
                  ("total_ttc", -12m), ("nature", "AV"), ("facture_origine", "9" + s + "1")),
                L(("cle", "F" + s), ("numero", "9" + s + "1"), ("client_code", "WA" + s), ("date_facture", hier), ("total_ht", 100m), ("total_tva", 20m), ("total_ttc", 120m)),
                L(("cle", "G" + s), ("numero", "9" + s + "3"), ("client_code", "WA" + s), ("date_facture", DateTime.Today.AddDays(5)), ("total_ht", 1m), ("total_tva", 0m)),
            ],
            ["factures_lignes"] =
            [
                L(("facture_cle", "F" + s), ("dossier_cle", "8" + s), ("dossier_numero", "8" + s), ("article", "301"), ("quantite", 1), ("prix_unitaire", 100m),
                  ("montant_ht", 100m), ("taux_tva", 20m)),
                L(("facture_cle", "A" + s), ("libelle", "REMISE"), ("quantite", 1), ("prix_unitaire", 10m), ("montant_ht", 10m), ("taux_tva", 20m)),
            ],
            ["reglements"] = [L(("cle", "R" + s), ("client_code", "WA" + s), ("date_reglement", hier), ("montant", 108m))],
            ["reglements_affectations"] =
            [
                L(("reglement_cle", "R" + s), ("facture_numero", "9" + s + "1"), ("montant", 108m)),
                L(("reglement_cle", "R" + s), ("facture_numero", "INCONNUE" + s), ("montant", 5m)),
            ],
        };
        return new SourceMemoire("Test audit", d);
    }

    [Fact]
    public async Task Reprise_facture_figee_numero_pris_pays_avoir_et_pointage()
    {
        var s = Hasard();
        await using var a = await bdd.ConnecterAsync("admin");
        // Un dossier saisi dans FG Transports porte déjà le numéro d'un dossier Winfret : il n'est pas écrasé.
        await using (var e = await bdd.ConnecterAsync("exploit"))
        {
            var d = await Livre(e, await Tiers(e, "AN2FG33"), 70);
            Executer("update fg.dossiers set numero = @n where id = @Id", new { n = "6" + s, d.Id });
        }

        var r = await new ImportWinfret(a).ExecuterAsync(Source(s, 500));
        Assert.True(r.Reussie);
        var anomalies = await new DepotReprise(a).AnomaliesAsync(r.ExecutionId);

        Assert.Contains(anomalies, x => x.Gravite == "ERREUR" && x.Message.Contains("6" + s));
        Assert.Equal("AN2FG33", Valeur<string>("select t.code from fg.dossiers d join fg.tiers t on t.id = d.donneur_ordre_id where d.numero = @n", new { n = "6" + s }));
        // Pays écrit en toutes lettres : Belgique, code postal laissé tel quel.
        Assert.Equal("BE", Valeur<string>("select pays_code from fg.tiers where code = @c", new { c = "WB" + s }));
        Assert.Equal("BE 1000", Valeur<string>("select (expediteur_ponctuel->>'PaysCode') || ' ' || (expediteur_ponctuel->>'CodePostal') from fg.dossiers where numero = @n", new { n = "7" + s }));
        // L'avoir retrouve sa facture, même lu avant elle.
        Assert.Equal(Valeur<long>("select id from fg.factures where numero = @n", new { n = "9" + s + "1" }),
                     Valeur<long>("select facture_origine_id from fg.factures where numero = @n", new { n = "9" + s + "2" }));
        // Facture datée dans le futur : refusée et signalée.
        Assert.Equal(0, Valeur<int>("select count(*) from fg.factures where numero = @n", new { n = "9" + s + "3" }));
        Assert.Contains(anomalies, x => x.Gravite == "ERREUR" && x.Cle == "G" + s);
        // Pointage sur une facture introuvable : signalé.
        Assert.Contains(anomalies, x => x.Entite == "reglements" && x.Message.Contains("INCONNUE" + s));

        // Reprise rejouée avec un poids changé : le dossier facturé ne bouge plus.
        await new ImportWinfret(a).ExecuterAsync(Source(s, 999));
        Assert.Equal(500m, Valeur<decimal>("select poids_kg from fg.dossiers where numero = @n", new { n = "8" + s }));
    }

    [Fact]
    public async Task Reprise_pays_inconnu_signale()
    {
        var s = Hasard();
        await using var a = await bdd.ConnecterAsync("admin");
        var r = await new ImportWinfret(a).ExecuterAsync(Source(s, 500, nomPays: "ATLANTIDE"));
        Assert.Contains(await new DepotReprise(a).AnomaliesAsync(r.ExecutionId), x => x.Gravite == "ALERTE" && x.Message.Contains("ATLANTIDE"));
        Assert.Equal("FR", Valeur<string>("select expediteur_ponctuel->>'PaysCode' from fg.dossiers where numero = @n", new { n = "7" + s }));
    }

    [Fact]
    public async Task Reprise_lecture_des_lignes_ratee_aucune_facture_vide()
    {
        var s = Hasard();
        await using var a = await bdd.ConnecterAsync("admin");
        var src = Source(s, 500);
        src.EnEchec.Add("factures_lignes");
        var r = await new ImportWinfret(a).ExecuterAsync(src);
        Assert.Contains("factures_lignes", r.RequetesEnEchec);
        Assert.False(r.Integrees.ContainsKey("factures"));
        Assert.False(r.Integrees.ContainsKey("reglements"));
        Assert.Equal(0, Valeur<int>("select count(*) from fg.factures where numero = @n", new { n = "9" + s + "1" }));
        Assert.Contains(await new DepotReprise(a).AnomaliesAsync(r.ExecutionId), x => x.Entite == "factures" && x.Gravite == "ERREUR");
        // Les dossiers, eux, sont repris.
        Assert.Equal(1, Valeur<int>("select count(*) from fg.dossiers where numero = @n", new { n = "8" + s }));
    }

    [Fact]
    public void Reprise_dates_iso_et_francaises()
    {
        Assert.Equal(new DateTime(2026, 12, 10), Valeur<DateTime>("select fg.reprise_date('2026-12-10')"));
        Assert.Equal(new DateTime(2026, 12, 10), Valeur<DateTime>("select fg.reprise_date('10/12/2026')"));
        Assert.Equal(new DateTime(2026, 12, 10), Valeur<DateTime>("select fg.reprise_date('2026-12-10 08:30:00')"));
        Assert.Null(Valeur<DateTime?>("select fg.reprise_date('12-10-2026')"));
    }
}

public class AuditNuit2SansBaseTests
{
    [Fact]
    public void Une_lecture_ratee_empeche_les_etapes_qui_en_dependent()
    {
        var sautees = Entites.EtapesASauter(Entites.Integration, ["factures_lignes"]);
        Assert.Equal(["factures", "reglements", "fin"], sautees);
        Assert.Equal(["groupages", "groupages_dossiers"], Entites.EtapesASauter(Entites.Integration, ["groupages"]));
        Assert.Contains("dossiers_prefacturation", Entites.EtapesASauter(Entites.Integration, ["tiers"]));
        Assert.Empty(Entites.EtapesASauter(Entites.Integration, []));
        Assert.Equal(["tiers_partiels", "preparer_exports", "dossiers", "dossiers_marchandises", "dossiers_prefacturation", "finir_exports", "fin"],
            Entites.EtapesASauter(Entites.IntegrationExports, ["tiers_partiels"]));
    }

    [Theory]
    [InlineData("FR", "33610", "33")]
    [InlineData("FR", "20000", "2A")]
    [InlineData("FR", "20290", "2B")]
    [InlineData("FR", "97100", "971")]
    [InlineData("", "1000", "01")]
    [InlineData("BE", "1000", "BE")]
    [InlineData("de", "80331", "DE")]
    public void Gros_numero_de_l_etiquette(string pays, string cp, string attendu)
        => Assert.Equal(attendu, DepotImpressions.GrosNumeroEtiquette(pays, cp));

    [Theory]
    [InlineData(null, 10L, 20L, 10L)]
    [InlineData(null, null, 20L, 20L)]
    [InlineData(5L, 10L, 20L, 5L)]
    public void Sous_traitant_d_une_ligne_d_achat(long? ligne, long? livraison, long? enlevement, long attendu)
        => Assert.Equal(attendu, DepotImpressions.SousTraitantDeLaLigne(ligne, livraison, enlevement));
}
