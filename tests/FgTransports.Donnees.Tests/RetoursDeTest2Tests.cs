using Dapper;
using FgTransports.Documents;
using FgTransports.Domaine.Dossiers;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees;
using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

/// <summary>1.32.0 — deuxième session de retours de test de Ludovic (migration 0037).</summary>
[Collection("base")]
public class RetoursDeTest2Tests(BaseDeTest bdd)
{
    private static Task<long> Id(Base b, string sql, object? p = null) => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>(sql, p));

    private static async Task<long> Tiers(Base b, string code, string? email = null)
    {
        var t = await new DepotTiers(b).LireParCodeAsync(code);
        if (t is not null) return t.Id;
        return (await new DepotTiers(b).CreerAsync(new FicheTiers
        {
            Code = code,
            RaisonSociale = code,
            CodePostal = "33000",
            Ville = "Bordeaux",
            EstDonneurOrdre = true,
            Email = email,
        })).Id;
    }

    private static async Task<FicheDossier> Dossier(Base b, Action<FicheDossier>? regler = null)
    {
        var d = await new DepotDossiers(b).NouveauAsync();
        d.DonneurOrdreId = await Tiers(b, "RETDE33BOR", "contact@exemple.test");
        d.SensId = await Id(b, "select id from fg.sens where code = 'LILLE_LIV'");
        d.ServiceId = await Id(b, "select id from fg.services where code = 'STANDARD'");
        d.DateEnlevement = DateTime.Today;
        regler?.Invoke(d);
        return await new DepotDossiers(b).CreerAsync(d);
    }

    private static async Task<List<LignePlanning>> Lignes(Base b, long dossierId)
    {
        var p = (await new DepotPlannings(b).TypesAsync()).Select(t => t.Id).ToList();
        return (await new DepotPlannings(b).LignesAsync(new FiltrePlanning(p))).Where(l => l.DossierId == dossierId).ToList();
    }

    [Fact]
    public async Task Les_cases_d_instructions_s_enregistrent_a_part_du_texte_libre()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var d = await Dossier(e, x =>
        {
            x.DateLivraison = new DateTime(2027, 1, 15);
            x.InstructionsCochees = ["DATE_LIV", "TP"];
            x.Commentaires = "Code portail 1234";
        });
        var relu = (await new DepotDossiers(e).LireAsync(d.Id))!;
        Assert.Equal(["DATE_LIV", "TP"], relu.InstructionsCochees);
        Assert.Equal("Code portail 1234", relu.Commentaires);   // les cases n'écrivent plus dans le texte

        // Le texte imprimé (base) = le même que celui du logiciel (domaine).
        var sql = await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<string?>(
            "select fg.texte_instructions(@c, @d::date, @l)", new { c = relu.InstructionsCochees, d = relu.DateLivraison, l = relu.Commentaires }));
        Assert.Equal("Code portail 1234\nLIVRAISON LE 15/01/2027\nTRANSPALETTE", sql);   // 1.33.0 (n°43) : texte tapé d'abord
        var cases = await new DepotDossiers(e).InstructionsRapidesAsync();
        Assert.Equal(sql, InstructionsRapides.TexteComplet(cases, relu.InstructionsCochees, relu.DateLivraison, relu.Commentaires));

        // Sans date de livraison, la ligne de date attend ; rien de coché ni tapé : rien.
        Assert.Equal("Code portail 1234\nTRANSPALETTE", await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<string?>(
            "select fg.texte_instructions(@c, null, @l)", new { c = relu.InstructionsCochees, l = relu.Commentaires })));
        Assert.Null(await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<string?>("select fg.texte_instructions('{}', null, '  ')")));

        // La CMR imprime les cases puis le texte libre.
        var cmr = await new DepotImpressions(e).CmrAsync(d.Id);
        Assert.StartsWith("Code portail 1234\nLIVRAISON LE 15/01/2027\nTRANSPALETTE", cmr.Instructions);
    }

    [Fact]
    public async Task Une_etape_groupee_quitte_son_planning()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var d = await Dossier(e);
        var ramasse = (await Lignes(e, d.Id)).Single(l => l.Nature == "RAMASSE");
        await new DepotGroupages(e).CreerAsync(new FicheGroupage { Nature = "RAMASSE", DateDepart = DateTime.UtcNow }, [ramasse.EtapeId]);
        var apres = await Lignes(e, d.Id);
        Assert.DoesNotContain(apres, l => l.EtapeId == ramasse.EtapeId);
        Assert.All(apres, l => Assert.Null(l.GroupageId));
    }

    [Fact]
    public async Task Le_rapport_ADR_liste_les_dossiers_ADR_de_la_periode()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var adr = await Dossier(e, x =>
        {
            x.Adr = true; x.AdrOnu = "1203"; x.AdrClasse = "3"; x.AdrGroupe = "II"; x.AdrQuantite = "300 L"; x.AdrDesignation = "ESSENCE";
        });
        var normal = await Dossier(e);
        var lignes = await new DepotStatistiques(e).RapportAdrAsync(DateTime.Today.AddDays(-1), DateTime.Today.AddDays(1), null);
        var l = Assert.Single(lignes, x => x.Id == adr.Id);
        Assert.Equal(("1203", "3", "II", "300 L", "ESSENCE"), (l.Onu, l.Classe, l.Groupe, l.Quantite, l.Designation));
        Assert.Equal("RETDE33BOR", l.DonneurOrdre);
        Assert.DoesNotContain(lignes, x => x.Id == normal.Id);
        Assert.DoesNotContain(await new DepotStatistiques(e).RapportAdrAsync(DateTime.Today.AddDays(1), DateTime.Today.AddDays(2), null),
            x => x.Id == adr.Id);
    }

    [Fact]
    public async Task Le_mail_d_un_dossier_va_au_contact_du_donneur_d_ordre()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var d = await Dossier(e);
        Assert.Equal("contact@exemple.test", await new DepotImpressions(e).EmailDonneurOrdreAsync(d.Id));
    }

    [Fact]
    public void La_CMR_ne_repete_pas_le_colisage_et_met_l_ADR_en_tete()
    {
        var colis = new[]
        {
            new LigneColisDoc(2, "palettes", "BOISSONS"), new LigneColisDoc(1, "colis", " boissons "),
            new LigneColisDoc(3, "colis", null), new LigneColisDoc(1, "colis", "VERRE"),
        };
        Assert.Equal(["BOISSONS", "VERRE"], GabaritCmr.DetailColisage(colis));
        Assert.Equal("ADR : UN 1203 — classe 3", GabaritCmr.LigneAdr(new AdrDoc("1203", "3", "II", "ESSENCE", "300 L")));
        Assert.Equal("ADR : UN 1203", GabaritCmr.LigneAdr(new AdrDoc("1203", null, null, null, null)));
    }

    [Fact]
    public void Le_groupage_montre_les_instructions_sur_une_seule_ligne()
    {
        // 1.33.0 (n°34) : toutes les instructions sur une ligne, séparées par « • ».
        Assert.Equal("LIVRAISON LE 15/01/2027 • HAYON • Code portail", LignePlanning.SurUneLigne("\r\n  LIVRAISON LE 15/01/2027\r\nHAYON\n\nCode portail"));
        Assert.Equal("", LignePlanning.SurUneLigne(null));
        Assert.Equal("", LignePlanning.SurUneLigne(" \n "));
        Assert.Equal("HAYON", new LignePlanning { Commentaires = "HAYON" }.InstructionsSurUneLigne);
    }
}
