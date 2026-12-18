using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

/// <summary>Alerte « pas de sauvegarde réussie depuis N heures » (version 1.58.0, migration 0062).</summary>
[Collection("base")]
public class AlerteSauvegardeTests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    private readonly BaseDeTest _bdd = bdd;

    [Fact]
    public async Task Le_nombre_d_heures_se_regle_et_la_derniere_reussite_se_lit()
    {
        await using var admin = await _bdd.ConnecterAsync("admin");
        var s = new DepotSauvegardes(admin);
        var p = await s.ParametresAsync();
        Assert.Equal(26, p.AlerteHeures);
        Assert.True(p.CreeLe > DateTime.UtcNow.AddDays(-1));

        p.AlerteHeures = 48;
        await s.EnregistrerParametresAsync(p);
        Assert.Equal(48, (await s.ParametresAsync()).AlerteHeures);
        p.AlerteHeures = 26;
        await s.EnregistrerParametresAsync(p);

        // Hors des bornes : refusé par la base.
        await Assert.ThrowsAnyAsync<Exception>(() => admin.AvecConnexionAsync(c =>
            Dapper.SqlMapper.ExecuteAsync(c, "update fg.sauvegarde_parametres set alerte_heures = 1000 where id = 1")));

        Executer("insert into fg.sauvegardes (declenchement, statut, debut, fin) values ('MANUELLE', 'REUSSIE', now() - interval '30 hours', now() - interval '29 hours')");
        Executer("insert into fg.sauvegardes (declenchement, statut, debut, fin) values ('MANUELLE', 'ECHEC', now() - interval '2 hours', now() - interval '2 hours')");
        var derniere = await s.DerniereReussiteAsync();
        Assert.NotNull(derniere);
        Assert.InRange(DateTime.UtcNow - derniere!.Value.ToUniversalTime(), TimeSpan.FromHours(28.9), TimeSpan.FromHours(29.5));
        Executer("delete from fg.sauvegardes where cree_le > now() - interval '1 minute' and declenchement = 'MANUELLE' and statut in ('REUSSIE', 'ECHEC') and fin < now() - interval '1 hour'");
    }
}
