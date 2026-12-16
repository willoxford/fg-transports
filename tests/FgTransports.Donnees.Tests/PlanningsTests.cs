using Dapper;
using FgTransports.Domaine.Dossiers;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees;
using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

[Collection("base")]
public class PlanningsTests(BaseDeTest bdd)
{
    private static Task<long> Id(Base b, string sql, object? p = null) => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>(sql, p));

    private static async Task<long> Tiers(Base b, string code, bool chauffeur = false, bool sousTraitant = false)
    {
        var t = await new DepotTiers(b).LireParCodeAsync(code);
        if (t is not null) return t.Id;
        return (await new DepotTiers(b).CreerAsync(new FicheTiers
        {
            Code = code,
            RaisonSociale = code,
            CodePostal = "33000",
            Ville = "Bordeaux",
            EstDonneurOrdre = !chauffeur && !sousTraitant,
            EstChauffeur = chauffeur,
            EstSousTraitant = sousTraitant,
        })).Id;
    }

    private static async Task<FicheDossier> Dossier(Base b, string sens, string service, Action<FicheDossier>? reglage = null)
    {
        var d = await new DepotDossiers(b).NouveauAsync();
        d.DonneurOrdreId = await Tiers(b, "PLANI33BOR");
        d.SensId = await Id(b, "select id from fg.sens where code = @sens", new { sens });
        d.ServiceId = await Id(b, "select id from fg.services where code = @service", new { service });
        d.DateEnlevement = DateTime.Today;
        reglage?.Invoke(d);
        return await new DepotDossiers(b).CreerAsync(d);
    }

    private static async Task GrouperRamasse(Base b, FicheDossier d)
    {
        var ramasse = (await Lignes(b, d)).Single(l => l.Nature == "RAMASSE");
        await new DepotGroupages(b).CreerAsync(new FicheGroupage { Nature = "RAMASSE", DateDepart = DateTime.Now }, [ramasse.EtapeId]);
    }

    private static async Task<Dictionary<string, long>> Plannings(Base b)
        => (await new DepotPlannings(b).TypesAsync()).ToDictionary(t => t.Code, t => t.Id);

    private static async Task<List<LignePlanning>> Lignes(Base b, FicheDossier d)
    {
        var p = await Plannings(b);
        return (await new DepotPlannings(b).LignesAsync(new FiltrePlanning(p.Values.ToList()))).Where(l => l.DossierId == d.Id).ToList();
    }

    [Fact]
    public async Task Etapes_selon_le_sens_et_le_service()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var p = await Plannings(e);

        var standard = await Lignes(e, await Dossier(e, "LILLE_LIV", "STANDARD"));
        // Un nouveau dossier arrive d'abord en ramasse : la traction attend que la ramasse soit groupée, la livraison la traction.
        Assert.Equal([("RAMASSE", p["01"])], standard.Select(l => (l.Nature, l.TypePlanningId!.Value)));

        var regional = await Lignes(e, await Dossier(e, "BORD_LIV", "REGIONAL"));
        Assert.Equal(2, regional.Count(l => l.TypePlanningId == p["01"])); // deux lignes dans le même planning

        Assert.Single(await Lignes(e, await Dossier(e, "LILLE_LIV", "STOCK IN")));
        Assert.Empty(await Lignes(e, await Dossier(e, "BORD_LIV", "PRESTA")));
    }

    [Fact]
    public async Task On_truck_retire_l_etape()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var l = await Lignes(e, await Dossier(e, "BORD_LIV", "REGIONAL", d => d.EnlOnTruck = true));
        Assert.Equal(["LIVRAISON"], l.Select(x => x.Nature));
    }

    [Fact]
    public async Task Transbordement_les_etapes_du_sous_traitant_sortent_des_plannings()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var st = await Tiers(e, "SOUST33BOR", sousTraitant: true);
        var ch = await Tiers(e, "CHAUF33BOR", chauffeur: true);
        // Exemple du cahier des charges : Bordeaux → Lille STANDARD, notre chauffeur ramasse, un sous-traitant livre au départ de Mazères.
        var d = await Dossier(e, "LILLE_LIV", "STANDARD", x => { x.Transbordement = true; x.EnlevementParId = ch; x.LivraisonParId = st; });
        Assert.Equal(["RAMASSE"], (await Lignes(e, d)).Select(x => x.Nature));
        // Sans la case transbordement, les étapes viennent du service : ramasse, puis traction une fois la ramasse groupée.
        var sans = await Dossier(e, "LILLE_LIV", "STANDARD", x => { x.EnlevementParId = ch; x.LivraisonParId = st; });
        Assert.Equal(["RAMASSE"], (await Lignes(e, sans)).Select(x => x.Nature));
        await GrouperRamasse(e, sans);
        // 1.32.0 (retour de test n°26) : la ramasse groupée quitte le planning, seule la traction reste.
        Assert.Equal(["TRACTION"], (await Lignes(e, sans)).Select(x => x.Nature));
    }

    [Fact]
    public async Task Affretement_sort_du_planning_quand_chargeur_et_livreur_sont_attribues()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var st = await Tiers(e, "AFFRE33BOR", sousTraitant: true);
        var d = await Dossier(e, "LILLE_LIV", "AFFRETEMENT");
        var l = Assert.Single(await Lignes(e, d));
        Assert.Equal("AFFRETEMENT", l.Nature);
        await new DepotPlannings(e).AffecterAsync([l], st);
        Assert.Empty(await Lignes(e, d));
    }

    [Fact]
    public async Task Grouper_recopie_le_chauffeur_et_debloque_la_livraison_apres_traction()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var chris = await Tiers(e, "CHRIS33TST", chauffeur: true);
        var eddy = await Tiers(e, "EDDYL59TST", chauffeur: true);
        var d = await Dossier(e, "LILLE_LIV", "STANDARD");
        var ramasse = Assert.Single(await Lignes(e, d));
        Assert.Equal("RAMASSE", ramasse.Nature);
        var groupages = new DepotGroupages(e);

        var g = await groupages.CreerAsync(new FicheGroupage { Nature = "RAMASSE", ChauffeurId = chris, DateDepart = DateTime.Now }, [ramasse.EtapeId]);
        // Ramasse groupée : le lot passe dans le planning du quai (traction destination Lille).
        var traction = (await Lignes(e, d)).Single(l => l.Nature == "TRACTION");
        Assert.Equal((await Plannings(e))["04"], traction.TypePlanningId);
        Assert.DoesNotContain(await Lignes(e, d), l => l.Nature == "LIVRAISON");
        Assert.StartsWith("115", g.Numero);
        Assert.Equal(chris, (await new DepotDossiers(e).LireAsync(d.Id))!.EnlevementParId);

        // Changer le chauffeur du groupage met à jour le dossier.
        g.ChauffeurId = eddy;
        await groupages.ModifierAsync(g);
        Assert.Equal(eddy, (await new DepotDossiers(e).LireAsync(d.Id))!.EnlevementParId);

        // Après la traction, la livraison apparaît dans le planning de l'autre zone.
        var t = await groupages.CreerAsync(new FicheGroupage { Nature = "TRACTION", ChauffeurId = chris }, [traction.EtapeId]);
        var apres = await Lignes(e, d);
        var livraison = apres.Single(l => l.Nature == "LIVRAISON");
        Assert.Equal((await Plannings(e))["02"], livraison.TypePlanningId);
        var lg = await groupages.CreerAsync(new FicheGroupage { Nature = "LIVRAISON", ChauffeurId = eddy }, [livraison.EtapeId]);
        Assert.Equal(eddy, (await new DepotDossiers(e).LireAsync(d.Id))!.LivraisonParId);

        // Une étape ne peut pas être dans deux groupages.
        await Assert.ThrowsAsync<ErreurMetier>(() => groupages.InsererAsync(t.Id, [livraison.EtapeId]));
        var ligne = (await groupages.LireLigneAsync(lg.Id))!;
        Assert.Equal(1, ligne.Lots);

        // Retirer puis supprimer.
        await groupages.RetirerAsync([livraison.EtapeId]);
        Assert.Equal(0, (await groupages.LireLigneAsync(lg.Id))!.Lots);
        await groupages.SupprimerAsync((await groupages.LireAsync(lg.Id))!);
    }

    [Fact]
    public async Task Filtre_tiers_des_dossiers_trouve_le_chauffeur_de_traction_et_le_correspondant()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var tracteur = await Tiers(e, "TRACT33FIL", chauffeur: true);
        var relais = await Tiers(e, "RELAI45FIL", sousTraitant: true);
        var d = await Dossier(e, "LILLE_LIV", "STANDARD");
        await GrouperRamasse(e, d);
        var traction = (await Lignes(e, d)).Single(l => l.Nature == "TRACTION");
        var dossiers = new DepotDossiers(e);

        Assert.DoesNotContain(await dossiers.ListerAsync(new FiltreDossiers(null, null, TiersId: tracteur)), l => l.Id == d.Id);
        await new DepotGroupages(e).CreerAsync(new FicheGroupage { Nature = "TRACTION", ChauffeurId = tracteur, CorrespondantId = relais }, [traction.EtapeId]);

        // Le chauffeur d'une traction n'est ni « enlèvement par » ni « livraison par » : on le trouve par le groupage.
        var fiche = (await dossiers.LireAsync(d.Id))!;
        Assert.NotEqual(tracteur, fiche.EnlevementParId);
        Assert.NotEqual(tracteur, fiche.LivraisonParId);
        Assert.Contains(await dossiers.ListerAsync(new FiltreDossiers(null, null, TiersId: tracteur)), l => l.Id == d.Id);
        Assert.Contains(await dossiers.ListerAsync(new FiltreDossiers(null, null, TiersId: relais)), l => l.Id == d.Id);
        // Le filtre de dates s'applique toujours.
        Assert.DoesNotContain(await dossiers.ListerAsync(new FiltreDossiers(DateTime.Today.AddYears(-3), DateTime.Today.AddYears(-2), TiersId: tracteur)), l => l.Id == d.Id);
    }

    [Fact]
    public async Task Transbordement_avec_enlevement_sous_traite_la_livraison_apparait()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var st = await Tiers(e, "SOUST33TRB", sousTraitant: true);
        var d = await Dossier(e, "LILLE_LIV", "STANDARD", x => { x.Transbordement = true; x.EnlevementParId = st; });
        var lignes = await Lignes(e, d);
        // Le sous-traitant fait l'enlèvement et la traction : ni l'un ni l'autre dans nos plannings, mais la livraison, si.
        Assert.DoesNotContain(lignes, l => l.Nature == "RAMASSE");
        Assert.DoesNotContain(lignes, l => l.Nature == "TRACTION");
        Assert.Contains(lignes, l => l.Nature == "LIVRAISON");
    }

    [Fact]
    public async Task Statut_d_une_etape_seulement()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var d = await Dossier(e, "BORD_LIV", "REGIONAL");
        var lignes = await Lignes(e, d);
        var ramasse = lignes.Single(l => l.Nature == "RAMASSE");
        var aCharger = await Id(e, "select id from fg.statuts where code = 'A_CHARGER'");
        await new DepotPlannings(e).PoserStatutAsync([ramasse.EtapeId], aCharger);
        var apres = await Lignes(e, d);
        Assert.Equal("À CHARGER", apres.Single(l => l.Nature == "RAMASSE").StatutLibelle);
        Assert.Null(apres.Single(l => l.Nature == "LIVRAISON").StatutLibelle);
        Assert.Null((await new DepotDossiers(e).LireAsync(d.Id))!.StatutId); // le dossier n'est pas touché
    }

    [Fact]
    public async Task Groupage_jamais_cloture_et_arrivages_du_matin()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var admin = await bdd.ConnecterAsync("admin");
        var semi = await Id(admin, "insert into fg.vehicules (immatriculation, type_vehicule_id) values ('SR-TEST-' || floor(random()*100000)::text, (select id from fg.types_vehicule where code = 'SEMI')) returning id");
        var d = await Dossier(e, "LILLE_LIV", "STANDARD");
        await GrouperRamasse(e, d);
        var traction = (await Lignes(e, d)).Single(l => l.Nature == "TRACTION");
        var groupages = new DepotGroupages(e);
        var t = await groupages.CreerAsync(new FicheGroupage
        {
            Nature = "TRACTION",
            SensId = d.SensId,
            RemorqueId = semi,
            DateDepart = DateTime.Now.AddHours(-10),
            DateArrivee = DateTime.Now.AddHours(-2),
        }, [traction.EtapeId]);
        var nord = await Id(e, "select id from fg.agences where code = 'NORD'");
        var arrivages = await groupages.ArrivagesAsync(nord, DateTime.Today.AddDays(-1), DateTime.Today.AddDays(1));
        Assert.Contains(arrivages, a => a.Numero == d.Numero && a.Remorque!.StartsWith("SR-TEST-"));

        // Retour de test n°5 (16/12) : la clôture ne sert pas, un groupage reste toujours ouvert.
        t.Cloture = true;
        await groupages.ModifierAsync(t);
        Assert.False((await groupages.LireAsync(t.Id))!.Cloture);
        await groupages.RetirerAsync([traction.EtapeId]);
    }

    [Fact]
    public void Chauffeur_commun_du_pre_planning()
    {
        LignePlanning L(long? a) => new() { AffecteId = a };
        Assert.Equal(5, DepotPlannings.ChauffeurCommun([L(5), L(5)]));
        Assert.Null(DepotPlannings.ChauffeurCommun([L(5), L(6)]));
        Assert.Null(DepotPlannings.ChauffeurCommun([L(null), L(null)]));
    }

    [Fact]
    public async Task Changer_de_service_regenere_les_etapes_non_groupees()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var d = await Dossier(e, "BORD_LIV", "REGIONAL");
        var lu = (await new DepotDossiers(e).LireAsync(d.Id))!;
        lu.ServiceId = await Id(e, "select id from fg.services where code = 'STOCK IN'");
        await new DepotDossiers(e).ModifierAsync(lu);
        Assert.Equal(["RAMASSE"], (await Lignes(e, d)).Select(l => l.Nature));
    }

    [Fact]
    public async Task Stock_out_arrive_directement_en_livraison_et_regional_reste_dans_sa_zone()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var p = await Plannings(e);
        var stockOut = Assert.Single(await Lignes(e, await Dossier(e, "BORD_LIV", "STOCK OUT")));
        Assert.Equal(("LIVRAISON", p["01"]), (stockOut.Nature, stockOut.TypePlanningId!.Value));
        var regional = await Lignes(e, await Dossier(e, "LILLE_LIV", "REGIONAL"));
        Assert.All(regional, l => Assert.Equal(p["02"], l.TypePlanningId));
        Assert.DoesNotContain(regional, l => l.Nature == "TRACTION");
    }

    [Fact]
    public async Task Ramasse_degroupee_la_traction_ressort_du_planning_du_quai()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var d = await Dossier(e, "BORD_LIV", "STANDARD");
        await GrouperRamasse(e, d);
        Assert.Contains(await Lignes(e, d), l => l.Nature == "TRACTION");
        Assert.DoesNotContain(await Lignes(e, d), l => l.Nature == "RAMASSE");   // groupée : hors planning (n°26)
        var ramasse = (await new DepotGroupages(e).GroupagesDuDossierAsync(d.Id)).Single(x => x.GroupageId is not null);
        await new DepotGroupages(e).RetirerAsync([ramasse.EtapeId]);
        Assert.Equal(["RAMASSE"], (await Lignes(e, d)).Select(l => l.Nature));
    }
}
