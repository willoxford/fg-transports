using Dapper;
using FgTransports.Donnees;
using FgTransports.Donnees.Depots;
using FgTransports.Donnees.Installation;
using FgTransports.Sauvegarde;
using Npgsql;

namespace FgTransports.Donnees.Tests;

[Collection("base")]
public class SauvegardeTests(BaseDeTest bdd)
{
    [Fact]
    public async Task Sauvegarde_pendant_le_travail_puis_restauration_complete()
    {
        const string mdpSauvegarde = "mdp_sauvegarde_test";
        await Migrateur.DefinirMotDePasseRoleAsync(bdd.ChaineAdmin, Migrateur.RoleSauvegarde, mdpSauvegarde);
        var dossier = Path.Combine(Path.GetTempPath(), "fgsauv_" + Guid.NewGuid().ToString("N"));
        var copie = dossier + "_copie";
        var docs = dossier + "_docs";
        Directory.CreateDirectory(Path.Combine(docs, "2026", "12"));
        await File.WriteAllTextAsync(Path.Combine(docs, "2026", "12", "cmr.pdf"), "cmr");
        var cible = bdd.NomBase + "_restauree";

        await using var admin = await bdd.ConnecterAsync("admin");
        var p = await new DepotSauvegardes(admin).ParametresAsync();
        p.Dossier = dossier; p.DossierCopie = copie;
        await new DepotSauvegardes(admin).EnregistrerParametresAsync(p);
        await new DepotTiers(admin).CreerAsync(new Domaine.Tiers.FicheTiers { Code = "SAUVE33BOR", RaisonSociale = "AVANT SAUVEGARDE", CodePostal = "33000", Ville = "Bordeaux" });

        var config = new ConfigurationService
        {
            Connexion = bdd.Parametres,
            DossierDocuments = docs,
        };
        config.Connexion.Utilisateur = Migrateur.RoleSauvegarde;
        config.Connexion.MotDePasse = mdpSauvegarde;
        var moteur = new MoteurSauvegarde(config);

        try
        {
            // Un utilisateur garde une transaction ouverte pendant la sauvegarde : la sauvegarde ne l'attend pas et ne le bloque pas.
            await using var cnx = await admin.OuvrirAsync();
            await using var tx = await cnx.BeginTransactionAsync();
            await cnx.ExecuteAsync("update fg.tiers set telephone = '0000' where code = 'SAUVE33BOR'", transaction: tx);

            var r = await moteur.ExecuterAsync("MANUELLE", null, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(60));
            Assert.True(r.Reussie, r.Message);
            await tx.CommitAsync();

            Assert.True(File.Exists(r.Fichier));
            Assert.True(File.Exists(Path.Combine(copie, Path.GetFileName(r.Fichier!))));
            Assert.True(File.Exists(Path.Combine(dossier, "documents", "2026", "12", "cmr.pdf")));
            var ligne = (await new DepotSauvegardes(admin).HistoriqueAsync()).First();
            Assert.Equal("REUSSIE", ligne.Statut);
            Assert.Null(await new DepotSauvegardes(admin).DernierEchecNonResoluAsync());

            // Restauration dans une base neuve, puis comparaison.
            var adminServeur = new NpgsqlConnectionStringBuilder(BaseDeTest.ChaineAdminServeur).ConnectionString;
            await Restauration.RestaurerAsync(r.Fichier!, adminServeur, cible, null);
            async Task<(long Tiers, long Journal, string? Tel)> Compter(string baseNom)
            {
                await using var c = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(adminServeur) { Database = baseNom, Pooling = false }.ConnectionString);
                return await c.QuerySingleAsync<(long, long, string?)>(
                    "select (select count(*) from fg.tiers), (select count(*) from fg.journal where id <= (select max(id) from fg.journal)), (select telephone from fg.tiers where code = 'SAUVE33BOR')");
            }
            var restauree = await Compter(cible);
            Assert.True(restauree.Tiers >= 4);
            Assert.Null(restauree.Tel); // la modification non validée au moment de la sauvegarde n'y est pas

            // Le logiciel fonctionne sur la base restaurée.
            var param = bdd.Parametres; param.Base = cible;
            await using var b = await Base.ConnecterAsync(param, "compta", BaseDeTest.MotDePasseUtilisateurs, BaseDeTest.Version, "PC");
            Assert.Contains(await new DepotTiers(b).ListerAsync(), t => t.Code == "SAUVE33BOR");
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using (var c = new NpgsqlConnection(BaseDeTest.ChaineAdminServeur))
                await c.ExecuteAsync($"drop database if exists {cible} with (force)");
            foreach (var d in new[] { dossier, copie, docs }) if (Directory.Exists(d)) Directory.Delete(d, true);
        }
    }

    [Fact]
    public async Task Echec_signale_si_le_dossier_n_est_pas_regle()
    {
        await Migrateur.DefinirMotDePasseRoleAsync(bdd.ChaineAdmin, Migrateur.RoleSauvegarde, "x_mdp");
        var config = new ConfigurationService { Connexion = bdd.Parametres };
        config.Connexion.Utilisateur = Migrateur.RoleSauvegarde; config.Connexion.MotDePasse = "x_mdp";
        var r = await new MoteurSauvegarde(config).SauvegarderAsync(null, null, 30, CancellationToken.None);
        Assert.False(r.Reussie);
        Assert.Contains("n'est pas réglé", r.Message);
    }

    [Fact]
    public void Purge_garde_les_trois_plus_recentes()
    {
        var d = Directory.CreateTempSubdirectory().FullName;
        try
        {
            for (var i = 1; i <= 5; i++)
            {
                var f = Path.Combine(d, $"{MoteurSauvegarde.PrefixeFichier}2026010{i}_120000.dump");
                File.WriteAllText(f, "x");
                File.SetLastWriteTime(f, DateTime.Now.AddDays(-100 + i));
            }
            // Les copies de sécurité nommées ne sont jamais purgées.
            var copie = Path.Combine(d, $"{MoteurSauvegarde.PrefixeFichier}20250101_120000_avant-retour-a-la-version-1.0.0.dump");
            File.WriteAllText(copie, "x");
            File.SetLastWriteTime(copie, DateTime.Now.AddDays(-400));
            Assert.Equal(2, MoteurSauvegarde.Purger(d, 30));
            Assert.Equal(4, Directory.GetFiles(d).Length);
            Assert.True(File.Exists(copie));
        }
        finally { Directory.Delete(d, true); }
    }
}
