using Dapper;
using FgTransports.Domaine.Dossiers;
using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

/// <summary>Lot 9 — travail à plusieurs : verrou des fiches, blocage partiel après facture (migration 0022).</summary>
[Collection("base")]
public class TravailAPlusieursTests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    private static async Task<FicheDossier> Relire(Base b, long id) => (await new DepotDossiers(b).LireAsync(id))!;

    // ------------------------------------------------------------------ verrou des fiches

    [Fact]
    public async Task Dossier_ouvert_par_un_collegue_en_lecture_seule()
    {
        await using var jordan = await bdd.ConnecterAsync("exploit");
        await using var autre = await bdd.ConnecterAsync("admin");
        var d = await Livre(jordan, await Tiers(jordan, "TAP1" + Hasard()[..4]), 80);
        Assert.True((await new DepotSysteme(jordan).OuvrirFicheAsync("dossiers", d.Id)).ALaMain);

        var etat = await new DepotSysteme(autre).OuvrirFicheAsync("dossiers", d.Id);
        Assert.False(etat.ALaMain);
        var vu = await Relire(autre, d.Id);
        vu.Commentaires = "modifié par l'autre";
        var ex = await Assert.ThrowsAsync<ErreurMetier>(() => new DepotDossiers(autre).ModifierAsync(vu));
        Assert.Contains("ouvert par Jordan Exploit", ex.Message);
        Assert.Contains("lecture seule", ex.Message);
        await Assert.ThrowsAsync<ErreurMetier>(() => new DepotDossiers(autre).SupprimerAsync(vu.Id, vu.Version));

        // Celui qui a la main enregistre normalement.
        var mien = await Relire(jordan, d.Id);
        mien.Commentaires = "par Jordan";
        await new DepotDossiers(jordan).ModifierAsync(mien);

        // Il ferme : le collègue prend la main et peut modifier.
        await new DepotSysteme(jordan).FermerFicheAsync("dossiers", d.Id);
        Assert.True((await new DepotSysteme(autre).OuvrirFicheAsync("dossiers", d.Id)).ALaMain);
        vu = await Relire(autre, d.Id);
        vu.Commentaires = "modifié par l'autre";
        await new DepotDossiers(autre).ModifierAsync(vu);
        await new DepotSysteme(autre).FermerFicheAsync("dossiers", d.Id);
    }

    [Fact]
    public async Task Le_planning_ne_modifie_pas_un_dossier_ouvert_par_un_collegue()
    {
        // Audit n°4 (14/12/2026) : « on cadenasse les modifications quand une personne est dessus, qu'importe la modif ».
        await using var jordan = await bdd.ConnecterAsync("exploit");
        await using var autre = await bdd.ConnecterAsync("admin");
        var d = await Livre(jordan, await Tiers(jordan, "TAP2" + Hasard()[..4]), 80);
        await new DepotSysteme(jordan).OuvrirFicheAsync("dossiers", d.Id);
        var chauffeur = await Tiers(autre, "TAPCH" + Hasard()[..4]);
        var etape = await Id(autre, "select id from fg.etapes where dossier_id = @id and nature = 'RAMASSE' limit 1", new { id = d.Id });
        var ligne = new LignePlanning { EtapeId = etape, DossierId = d.Id, Nature = "RAMASSE" };
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => new DepotPlannings(autre).AffecterAsync([ligne], chauffeur));
        Assert.Contains("ouvert par", ex.Message);
        Assert.Null(Valeur<long?>("select enlevement_par_id from fg.dossiers where id = @id", new { id = d.Id }));
        await new DepotSysteme(jordan).FermerFicheAsync("dossiers", d.Id);
        await new DepotPlannings(autre).AffecterAsync([ligne], chauffeur);
        Assert.Equal(chauffeur, Valeur<long>("select enlevement_par_id from fg.dossiers where id = @id", new { id = d.Id }));
    }

    [Fact]
    public async Task Le_verrou_ne_tombe_pas_avec_le_temps_mais_tombe_si_le_poste_ne_repond_plus()
    {
        await using var autre = await bdd.ConnecterAsync("admin");
        var d = await Livre(autre, await Tiers(autre, "TAP3" + Hasard()[..4]), 80);
        await using (var jordan = await bdd.ConnecterAsync("exploit"))
        {
            await new DepotSysteme(jordan).OuvrirFicheAsync("dossiers", d.Id);
            // Ouvert depuis des heures, mais le poste se signale : toujours en main.
            Executer("update fg.verrous set pris_le = now() - interval '8 hours' where objet_type = 'dossiers' and objet_id = @id", new { id = d.Id });
            Assert.False((await new DepotSysteme(autre).OuvrirFicheAsync("dossiers", d.Id)).ALaMain);
            // Le poste ne répond plus (PC arrêté, plantage) : la fiche se libère.
            Executer("update fg.sessions set derniere_activite = now() - interval '10 minutes' where id in (select session_id from fg.verrous where objet_type = 'dossiers' and objet_id = @id)", new { id = d.Id });
            Assert.True((await new DepotSysteme(autre).OuvrirFicheAsync("dossiers", d.Id)).ALaMain);
            await new DepotSysteme(autre).FermerFicheAsync("dossiers", d.Id);
        }
        // Fermer le logiciel libère aussi ses fiches.
        await using (var jordan = await bdd.ConnecterAsync("exploit"))
            await new DepotSysteme(jordan).OuvrirFicheAsync("dossiers", d.Id);
        Assert.True((await new DepotSysteme(autre).OuvrirFicheAsync("dossiers", d.Id)).ALaMain);
        await new DepotSysteme(autre).FermerFicheAsync("dossiers", d.Id);
    }

    [Fact]
    public async Task Groupage_et_tiers_ouverts_par_un_collegue_en_lecture_seule()
    {
        await using var jordan = await bdd.ConnecterAsync("exploit");
        await using var autre = await bdd.ConnecterAsync("admin");
        var g = await new DepotGroupages(jordan).CreerAsync(new FicheGroupage
        {
            Nature = "RAMASSE",
            AgenceId = await Id(jordan, "select id from fg.agences order by id limit 1"),
            DateDepart = DateTime.Today.AddHours(7),
        }, []);
        await new DepotSysteme(jordan).OuvrirFicheAsync("groupages", g.Id);
        var vu = (await new DepotGroupages(autre).LireAsync(g.Id))!;
        vu.Reference = "AUTRE";
        Assert.Contains("ouvert par Jordan Exploit", (await Assert.ThrowsAsync<ErreurMetier>(() => new DepotGroupages(autre).ModifierAsync(vu))).Message);
        await new DepotSysteme(jordan).FermerFicheAsync("groupages", g.Id);
        await new DepotGroupages(autre).ModifierAsync(vu);

        var t = (await new DepotTiers(jordan).LireAsync(await Tiers(jordan, "TAP4" + Hasard()[..4])))!;
        await new DepotSysteme(jordan).OuvrirFicheAsync("tiers", t.Id);
        var tv = (await new DepotTiers(autre).LireAsync(t.Id))!;
        tv.Telephone = "0102030405";
        Assert.Contains("ouvert par Jordan Exploit", (await Assert.ThrowsAsync<ErreurMetier>(() => new DepotTiers(autre).ModifierAsync(tv))).Message);
        await new DepotSysteme(jordan).FermerFicheAsync("tiers", t.Id);
        await new DepotTiers(autre).ModifierAsync(tv);
    }

    // ------------------------------------------------------------------ facture et dossier ouvert

    [Fact]
    public async Task Un_dossier_ouvert_est_facture_quand_meme_et_seule_la_partie_facturee_se_bloque()
    {
        await using var jordan = await bdd.ConnecterAsync("exploit");
        await using var compta = await bdd.ConnecterAsync("compta");
        var client = await Tiers(jordan, "TAP5" + Hasard()[..4]);
        var d = await Livre(jordan, client, 150);
        await new DepotSysteme(jordan).OuvrirFicheAsync("dossiers", d.Id);

        // La compta facture le dossier, même ouvert par Jordan.
        await new DepotFacturation(compta).EmettreAsync(client, [d.Id], DateTime.Today, false);
        Assert.True(Valeur<bool>("select verrouille from fg.dossiers where id = @id", new { id = d.Id }));

        // Jordan modifie le reste du dossier : accepté.
        var x = await Relire(jordan, d.Id);
        x.Commentaires = "Livré au quai 3";
        x.RefLivraison = "BL-778";
        x.DateLivraison = DateTime.Today;
        await new DepotDossiers(jordan).ModifierAsync(x);
        Assert.Equal("Livré au quai 3", Valeur<string>("select commentaires from fg.dossiers where id = @id", new { id = d.Id }));

        // Prix, marchandises, poids, client : refusés.
        x = await Relire(jordan, d.Id);
        x.Prefacturation[0].PrixVente = 999;
        Assert.Contains("préfacturation", (await Assert.ThrowsAsync<ErreurMetier>(() => new DepotDossiers(jordan).ModifierAsync(x))).Message);
        x = await Relire(jordan, d.Id);
        x.PoidsKg = 5000;
        await Assert.ThrowsAsync<ErreurMetier>(() => new DepotDossiers(jordan).ModifierAsync(x));
        x = await Relire(jordan, d.Id);
        x.Marchandises.Add(new MarchandiseDossier { Quantite = 3, EmballageId = await Id(jordan, "select id from fg.emballages order by id limit 1") });
        await Assert.ThrowsAsync<ErreurMetier>(() => new DepotDossiers(jordan).ModifierAsync(x));
        x = await Relire(jordan, d.Id);
        x.DonneurOrdreId = await Tiers(jordan, "TAP6" + Hasard()[..4]);
        await Assert.ThrowsAsync<ErreurMetier>(() => new DepotDossiers(jordan).ModifierAsync(x));
        Assert.Equal(150m, Valeur<decimal>("select total_vente from fg.dossiers where id = @id", new { id = d.Id }));
        await new DepotSysteme(jordan).FermerFicheAsync("dossiers", d.Id);
    }
}
