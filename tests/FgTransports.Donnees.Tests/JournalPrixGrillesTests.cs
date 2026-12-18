using Dapper;
using FgTransports.Domaine.Tarifs;
using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

/// <summary>
/// Journal des modifications sur les prix des grilles tarifaires (version 1.58.0, migration 0061).
/// Grilles datées de 2051 pour ne pas gêner les autres tests.
/// </summary>
[Collection("base")]
public class JournalPrixGrillesTests(BaseDeTest bdd)
{
    private static FicheGrille Grille(string nom, params (string Dep, int Tranche, decimal Prix)[] prix) => new()
    {
        Nom = nom,
        ValableDu = new DateTime(2051, 1, 1),
        ValableAu = new DateTime(2051, 12, 31),
        Tranches = [new(1, 1), new(2, 3)],
        Prix = prix.ToDictionary(p => (p.Dep, p.Tranche), p => p.Prix),
    };

    private static async Task<List<(string Operation, string Resume, string Details, string Login)>> Journal(Base b, long id)
        => (await b.AvecConnexionAsync(c => c.QueryAsync<(string, string, string, string)>(
               "select operation, resume, details::text, utilisateur_login from fg.journal where objet_type = 'grilles_tarifaires' and objet_id = @id and operation = 'PRIX' order by id",
               new { id }))).AsList();

    [Fact]
    public async Task Chaque_prix_change_ajoute_ou_retire_est_trace_avec_avant_et_apres()
    {
        await using var admin = await bdd.ConnecterAsync("admin");
        var t = new DepotTarifs(admin);

        var id = await t.EnregistrerAsync(Grille("Journal 2051", ("33", 0, 45), ("33", 1, 78.5m), ("47", 0, 60)));
        var j = await Journal(admin, id);
        Assert.Single(j);
        Assert.Contains("3 prix saisi", j[0].Resume);
        Assert.Equal("ADMIN", j[0].Login.ToUpperInvariant());

        // Un prix changé, un retiré, un ajouté ; le reste identique.
        var fiche = (await t.LireAsync(id))!;
        fiche.Prix[("33", 1)] = 82m;
        fiche.Prix.Remove(("47", 0));
        fiche.Prix[("2A", 1)] = 150m;
        await t.EnregistrerAsync(fiche);
        j = await Journal(admin, id);
        Assert.Equal(2, j.Count);
        Assert.Contains("3 prix", j[1].Resume);
        var details = j[1].Details;
        Assert.Matches("\"2-3 palettes / 33\": \\{\"apres\": 82(\\.00)?, \"avant\": 78\\.50?\\}", details);
        Assert.Contains("1-1 palettes / 47", details);
        Assert.Contains("2-3 palettes / 2A", details);
        Assert.DoesNotContain("1-1 palettes / 33", details);   // inchangé : pas noté

        // Enregistrer sans rien changer aux prix (seulement le commentaire) : rien de plus sur les prix.
        fiche = (await t.LireAsync(id))!;
        fiche.Commentaire = "Relu";
        await t.EnregistrerAsync(fiche);
        Assert.Equal(2, (await Journal(admin, id)).Count);

        // Supprimer la grille garde la trace de tous ses prix.
        await t.SupprimerAsync(id);
        j = await Journal(admin, id);
        Assert.Equal(3, j.Count);
        Assert.Contains("supprimée avec ses 3 prix", j[2].Resume);
        Assert.Contains("1-1 palettes / 33", j[2].Details);
    }

    [Fact]
    public async Task Le_journal_des_prix_ne_contourne_pas_les_droits()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await Assert.ThrowsAsync<DroitManquantException>(() => new DepotTarifs(e).EnregistrerAsync(Grille("Interdit 2051", ("33", 0, 1))));
        // L'ancienne fonction (sans journal) n'est plus appelable par le logiciel.
        Assert.False(await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<bool>(
            "select has_function_privilege('fg_app', 'fg.grille_enregistrer_sans_journal(bigint, integer, text, bigint, date, date, boolean, text, jsonb, jsonb)', 'execute')")));
    }
}
