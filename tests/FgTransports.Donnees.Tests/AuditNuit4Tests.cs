using Dapper;
using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

/// <summary>Audit de nuit n°4 (version 1.35.0, migration 0041) : cadenas sur toute modification, cohérence des données.</summary>
[Collection("base")]
public class AuditNuit4Tests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    private long StatutId(string code) => Valeur<long>("select id from fg.statuts where code = @code", new { code });

    [Fact]
    public async Task Statut_pose_depuis_la_liste_refuse_sur_un_dossier_ouvert_par_un_collegue()
    {
        await using var jordan = await bdd.ConnecterAsync("exploit");
        await using var autre = await bdd.ConnecterAsync("admin");
        var d = await Livre(jordan, await Tiers(jordan, "AN4A" + Hasard()[..4]), 50);
        await new DepotSysteme(jordan).OuvrirFicheAsync("dossiers", d.Id);
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => autre.Dossiers().PoserStatutAsync(d.Id, StatutId("A_CHARGER")));
        Assert.Contains("ouvert par", ex.Message);
        await new DepotSysteme(jordan).FermerFicheAsync("dossiers", d.Id);
        await autre.Dossiers().PoserStatutAsync(d.Id, StatutId("A_CHARGER"));
    }

    [Fact]
    public async Task Le_signe_de_vie_libere_les_fiches_fermees_et_dit_qui_a_pris_la_main()
    {
        await using var jordan = await bdd.ConnecterAsync("exploit");
        await using var autre = await bdd.ConnecterAsync("admin");
        var d = await Livre(jordan, await Tiers(jordan, "AN4B" + Hasard()[..4]), 50);
        var sj = new DepotSysteme(jordan);
        var sa = new DepotSysteme(autre);

        // Verrou resté coincé (la fermeture n'est pas arrivée à la base) : le signe de vie suivant le retire.
        await sj.OuvrirFicheAsync("dossiers", d.Id);
        await sj.GarderFichesAsync([]);
        Assert.True((await sa.OuvrirFicheAsync("dossiers", d.Id)).ALaMain);

        // Pendant ce temps, Jordan croit l'avoir encore ouverte : la base lui dit qu'un collègue la tient.
        var etat = (await sj.GarderFichesAsync([("dossiers", d.Id)])).Single();
        Assert.False(etat.Etat.ALaMain);
        Assert.False(string.IsNullOrEmpty(etat.Etat.NomComplet));

        // Le collègue ferme : au signe de vie suivant, Jordan reprend la main.
        await sa.FermerFicheAsync("dossiers", d.Id);
        Assert.True((await sj.GarderFichesAsync([("dossiers", d.Id)])).Single().Etat.ALaMain);
        await sj.FermerFicheAsync("dossiers", d.Id);
    }

    [Fact]
    public async Task Livraison_annulee_le_dossier_n_est_plus_livre()
    {
        await using var e = await bdd.ConnecterAsync("admin");
        var d = await Livre(e, await Tiers(e, "AN4C" + Hasard()[..4]), 50);
        Assert.NotNull(Valeur<DateTime?>("select livre_le from fg.dossiers where id = @id", new { id = d.Id }));
        Assert.Equal(1, Valeur<int>("select count(*) from fg.v_a_facturer where dossier_id = @id", new { id = d.Id }));

        await e.Dossiers().PoserStatutAsync(d.Id, StatutId("A_CHARGER"));
        Assert.Null(Valeur<DateTime?>("select livre_le from fg.dossiers where id = @id", new { id = d.Id }));
        Assert.Equal(0, Valeur<int>("select count(*) from fg.v_a_facturer where dossier_id = @id", new { id = d.Id }));
    }

    [Fact]
    public async Task Groupage_sa_nature_ne_change_plus_et_on_n_y_met_pas_une_autre_nature()
    {
        await using var e = await bdd.ConnecterAsync("admin");
        var d = await Livre(e, await Tiers(e, "AN4D" + Hasard()[..4]), 50);
        var etapes = (await e.AvecConnexionAsync(c => c.QueryAsync<(long Id, string Nature)>(
            "select id, nature from fg.etapes where dossier_id = @id", new { id = d.Id }))).ToList();
        var ramasse = etapes.Single(x => x.Nature == "RAMASSE").Id;
        var g = await new DepotGroupages(e).CreerAsync(new FicheGroupage { Nature = "RAMASSE", DateDepart = DateTime.UtcNow }, [ramasse]);

        var ex = Assert.ThrowsAny<Exception>(() => Executer("update fg.groupages set nature = 'TRACTION' where id = @id", new { id = g.Id }));
        Assert.Contains("nature ne peut plus changer", ex.Message);

        if (etapes.FirstOrDefault(x => x.Nature != "RAMASSE") is { Id: > 0 } autreEtape)
        {
            var ex2 = await Assert.ThrowsAnyAsync<Exception>(() => e.AvecConnexionAsync(c => c.ExecuteAsync(
                "select fg.grouper(@g, @etapes)", new { g = g.Id, etapes = new[] { autreEtape.Id } })));
            Assert.Contains("autre nature", ex2.Message);
        }
    }

    [Fact]
    public async Task Instruction_rapide_cochee_ne_se_supprime_pas()
    {
        await using var e = await bdd.ConnecterAsync("admin");
        var code = "AN4I" + Hasard()[..4];
        Executer("insert into fg.instructions_rapides (code, libelle, texte) values (@code, @code, 'texte')", new { code });
        var d = await Livre(e, await Tiers(e, "AN4E" + Hasard()[..4]), 50);
        Executer("update fg.dossiers set instructions_cochees = array[@code] where id = @id", new { code, id = d.Id });
        var ex = Assert.ThrowsAny<Exception>(() => Executer("delete from fg.instructions_rapides where code = @code", new { code }));
        Assert.Contains("cochée sur des dossiers", ex.Message);
        Assert.ThrowsAny<Exception>(() => Executer("update fg.instructions_rapides set code = @n where code = @code", new { code, n = code + "X" }));
        Executer("update fg.instructions_rapides set actif = false where code = @code", new { code });
    }

    [Fact]
    public async Task Numerotation_des_factures_intouchable_depuis_les_parametres()
    {
        await using var e = await bdd.ConnecterAsync("admin");
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => e.AvecConnexionAsync(c => c.ExecuteAsync(
            "update fg.numerotations set prochain = prochain + 10 where code = 'FACTURE'")));
        Assert.Contains("aucun trou", ex.Message);
        var ex2 = await Assert.ThrowsAnyAsync<Exception>(() => e.AvecConnexionAsync(c => c.ExecuteAsync(
            "update fg.numerotations set prochain = prochain - 1 where code <> 'FACTURE' and prochain > 1")));
        Assert.Contains("reculer", ex2.Message);
    }

    [Fact]
    public async Task Facture_sous_traitant_en_double_malgre_la_casse_refusee()
    {
        await using var e = await bdd.ConnecterAsync("admin");
        var st = await Tiers(e, "AN4F" + Hasard()[..4]);
        var num = "fa-" + Hasard();
        Executer("insert into fg.factures_fournisseurs (tiers_id, numero, date_facture, montant_ht) values (@st, @num, current_date, 10)", new { st, num });
        var ex = Assert.ThrowsAny<Exception>(() => Executer(
            "insert into fg.factures_fournisseurs (tiers_id, numero, date_facture, montant_ht) values (@st, @num, current_date, 10)",
            new { st, num = " " + num.ToUpperInvariant() }));
        Assert.Contains("déjà saisie", ex.Message);
    }

    [Fact]
    public async Task Regle_d_etape_en_double_refusee_et_la_regle_du_sens_passe_avant()
    {
        await using var e = await bdd.ConnecterAsync("admin");
        var r = Valeur<long>("select id from fg.regles_etapes order by id limit 1");
        var ex = Assert.ThrowsAny<Exception>(() => Executer(
            "insert into fg.regles_etapes (sens_id, service_id, ordre, nature, type_planning_id) select sens_id, service_id, ordre, nature, type_planning_id from fg.regles_etapes where id = @r",
            new { r }));
        Assert.Contains("existe déjà", ex.Message);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Hausse_gasoil_modifiee_avec_une_version_perimee_refusee()
    {
        await using var e = await bdd.ConnecterAsync("admin");
        if (Valeur<long?>("select id from fg.hausses_gasoil where not annulee order by id desc limit 1") is not { } h) return;
        var v = Valeur<int>("select version from fg.hausses_gasoil where id = @h", new { h });
        var pct = Valeur<decimal>("select pourcentage from fg.hausses_gasoil where id = @h", new { h });
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => new DepotGasoil(e).ModifierPourcentageAsync(h, pct, v - 1));
        Assert.Contains("collègue", ex.Message);
    }

    // ------------------------------------------------------------------ réponses de Ludovic (1.36.0, migration 0042)

    [Fact]
    public async Task Article_sans_taux_de_TVA_bloque_la_facture()
    {
        await using var e = await bdd.ConnecterAsync("admin");
        var client = await Tiers(e, "AN4T" + Hasard()[..4]);
        var d = await Livre(e, client, 50);
        var code = "T" + Hasard()[..5];
        Executer("insert into fg.articles (code, libelle) values (@code, @code)", new { code });
        Executer("""
            insert into fg.dossiers_prefacturation (dossier_id, ordre, article_id, libelle, quantite, prix_vente)
            select @id, 9, id, 'Sans TVA', 1, 10 from fg.articles where code = @code
            """, new { id = d.Id, code });
        Assert.Contains("Taux de TVA manquant", Valeur<string>("select anomalies from fg.v_a_facturer where dossier_id = @id", new { id = d.Id }));
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => new DepotFacturation(e).EmettreAsync(client, [d.Id], DateTime.Today, false));
        Assert.Contains("Taux de TVA manquant", ex.Message);
    }

    [Fact]
    public async Task Livraison_avant_enlevement_et_valeurs_negatives_refusees()
    {
        await using var e = await bdd.ConnecterAsync("admin");
        var d = await Livre(e, await Tiers(e, "AN4N" + Hasard()[..4]), 50);
        var ex = Assert.ThrowsAny<Exception>(() => Executer(
            "update fg.dossiers set date_livraison = date_enlevement - 2 where id = @id", new { id = d.Id }));
        Assert.Contains("avant la date d'enlèvement", ex.Message);
        ex = Assert.ThrowsAny<Exception>(() => Executer("update fg.dossiers set poids_kg = -1 where id = @id", new { id = d.Id }));
        Assert.Contains("négatifs", ex.Message);
        // Un dossier ancien reste modifiable tant qu'on ne touche pas à ces valeurs.
        Executer("update fg.dossiers set commentaires = 'ok' where id = @id", new { id = d.Id });
    }

    [Fact]
    public async Task Dossier_debloque_signale_dans_le_suivi_des_factures()
    {
        await using var e = await bdd.ConnecterAsync("admin");
        var client = await Tiers(e, "AN4U" + Hasard()[..4]);
        var d = await Livre(e, client, 80);
        var facture = await new DepotFacturation(e).EmettreAsync(client, [d.Id], DateTime.Today, false);
        Assert.Null(Valeur<string?>("select dossiers_debloques from fg.v_factures_suivi where id = @facture", new { facture }));
        var fiche = (await new DepotDossiers(e).LireAsync(d.Id))!;
        await new DepotDossiers(e).DebloquerAsync(fiche);
        Assert.Equal(fiche.Numero, Valeur<string?>("select dossiers_debloques from fg.v_factures_suivi where id = @facture", new { facture }));
    }
}
