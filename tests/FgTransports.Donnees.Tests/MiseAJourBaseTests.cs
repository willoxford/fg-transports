using FgTransports.Donnees.Installation;
using Npgsql;

namespace FgTransports.Donnees.Tests;

/// <summary>
/// Essai de mise à jour réelle : une base au niveau d'une version précédente, remplie de données d'exemple,
/// reçoit les migrations récentes (comme « Mettre à jour » chez Ludovic). Audit de nuit n°5.
/// </summary>
public class MiseAJourBaseTests
{
    [Theory]
    [InlineData(39)]   // version 1.33/1.34
    [InlineData(41)]   // version 1.35
    public async Task Une_base_remplie_d_une_version_precedente_se_met_a_jour(int niveau)
    {
        var nom = "fgmaj_" + Guid.NewGuid().ToString("N")[..10];
        var chaine = new NpgsqlConnectionStringBuilder(BaseDeTest.ChaineAdminServeur) { Database = nom, Pooling = false }.ConnectionString;
        try
        {
            await Migrateur.CreerBaseSiAbsenteAsync(BaseDeTest.ChaineAdminServeur, nom);
            await Migrateur.MigrerAsync(chaine, jusqua: niveau);
            await DonneesExemple.ChargerAsync(chaine);

            var appliquees = await Migrateur.MigrerAsync(chaine);
            Assert.Equal(Migrateur.MigrationsDisponibles().Count(m => m.Numero > niveau), appliquees.Count);

            await using var c = new NpgsqlConnection(chaine);
            await c.OpenAsync();
            async Task<long> Nombre(string sql) { await using var cmd = new NpgsqlCommand(sql, c); return Convert.ToInt64(await cmd.ExecuteScalarAsync()); }
            Assert.True(await Nombre("select count(*) from fg.dossiers") > 0);
            Assert.True(await Nombre("select count(*) from fg.v_a_facturer") >= 0);
            Assert.True(await Nombre("select count(*) from fg.v_factures_suivi") >= 0);
            // Factures émises avant la mise à jour : leur TVA par taux se lit toujours (recalculée des lignes).
            Assert.Equal(0, await Nombre("""
                select count(*) from fg.factures f
                 where f.total_tva <> coalesce((select sum(montant) from fg.tva_facture(f.id)), 0)
                """));
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var a = new NpgsqlConnection(BaseDeTest.ChaineAdminServeur);
            await a.OpenAsync();
            await using var d = new NpgsqlCommand($"drop database if exists {nom} with (force)", a);
            await d.ExecuteNonQueryAsync();
        }
    }
}
