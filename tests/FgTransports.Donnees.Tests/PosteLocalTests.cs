using Dapper;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees;
using FgTransports.Donnees.Depots;
using FgTransports.Donnees.Installation;
using FgTransports.Poste;
using Npgsql;

namespace FgTransports.Donnees.Tests;

/// <summary>
/// Installation de test locale (§3 bis) : un vrai PostgreSQL privé est créé dans un dossier temporaire,
/// puis on enchaîne installer, sauvegarder, mettre à jour, revenir en arrière, restaurer, réinitialiser, désinstaller.
/// Les programmes PostgreSQL sont pris dans FG_TEST_PG_BIN (par défaut /usr/lib/postgresql/16).
/// PostgreSQL refuse de tourner sous « root » : ce test est alors ignoré.
/// </summary>
public class PosteLocalTests : IDisposable
{
    private readonly string _racineTemp = Directory.CreateTempSubdirectory("fgposte").FullName;
    private static string PgBin => Environment.GetEnvironmentVariable("FG_TEST_PG_BIN") ?? "/usr/lib/postgresql/16";

    private static bool Possible => OperatingSystem.IsWindows() || (Environment.UserName != "root" && Directory.Exists(PgBin));

    private string Contenu(string version)
    {
        var d = Path.Combine(_racineTemp, "kit-" + version, "contenu");
        Directory.CreateDirectory(Path.Combine(d, "logiciel"));
        File.WriteAllText(Path.Combine(d, "logiciel", "FgTransports.Client.exe"), "client " + version);
        return d;
    }

    private GestionnaireLocal Nouveau()
    {
        var inst = new InstallationLocale(Path.Combine(_racineTemp, "FG-Transports-Test"));
        Directory.CreateDirectory(Path.GetDirectoryName(inst.DossierPostgres)!);
        if (!OperatingSystem.IsWindows()) Directory.CreateSymbolicLink(inst.DossierPostgres, PgBin);
        return new GestionnaireLocal(inst);
    }

    private static async Task<Base> Connecter(GestionnaireLocal g)
        => await Base.ConnecterAsync(ParametresConnexion.Lire(g.Installation.FichierConnexion), "LUDOVIC",
            DonneesExemple.MotDePasse, "9.9.9", "PC-TEST");

    private static async Task<List<string>> Codes(GestionnaireLocal g)
    {
        await using var b = await Connecter(g);
        return (await new DepotTiers(b).ListerAsync()).Select(t => t.Code).ToList();
    }

    private static async Task Creer(GestionnaireLocal g, string code)
    {
        await using var b = await Connecter(g);
        await new DepotTiers(b).CreerAsync(new FicheTiers { Code = code, RaisonSociale = code, CodePostal = "33000", Ville = "Bordeaux" });
    }

    [Fact]
    public async Task Cycle_complet_de_l_installation_de_test()
    {
        if (!Possible) return;
        var g = Nouveau();
        var inst = g.Installation;
        try
        {
            // Installer
            await g.InstallerAsync(Contenu("1.0.0"), "1.0.0", null);
            Assert.True(inst.EstInstallee);
            Assert.Equal("client 1.0.0", File.ReadAllText(await g.PreparerLancementAsync()));
            var exemple = await Codes(g);
            Assert.Contains("ATLAN33MER", exemple);
            await using (var b = await Connecter(g))
            {
                // Données d'exemple de la facturation : une facture en retard (à relancer) et une réglée.
                var suivi = await new DepotFacturation(b).SuiviAsync();
                Assert.Equal(2, suivi.Count);
                Assert.Contains(suivi, f => f.Reste == 0);
                Assert.NotEmpty(await new DepotFacturation(b).RelancesAsync(DateTime.Today));
                // Facturation fournisseur : des lignes attendues et une facture reçue en écart.
                var achats = await new DepotFournisseurs(b).LignesAsync();
                Assert.Contains(achats, l => l.Etat == "ATTENDUE");
                Assert.Contains(achats, l => l.Etat == "ECART");
            }
            Assert.Throws<InvalidOperationException>(() => g.InstallerAsync(Contenu("1.0.0"), "1.0.0", null).GetAwaiter().GetResult());

            // Saisie, puis sauvegarde
            await Creer(g, "AVANT33BOR");
            var sauvegarde = await g.SauvegarderAsync("manuelle");
            Assert.Contains(g.ListerSauvegardes(), s => s.Fichier == sauvegarde && s.Libelle == "Manuelle");

            // Mettre à jour : les données sont conservées
            await g.AppliquerMiseAJourAsync(Contenu("1.1.0"), "1.1.0", null);
            var etat = inst.LireEtat();
            Assert.Equal("1.1.0", etat.VersionActuelle);
            Assert.Equal("1.0.0", etat.VersionPrecedente);
            Assert.Equal("client 1.1.0", File.ReadAllText(await g.PreparerLancementAsync()));
            Assert.Contains("AVANT33BOR", await Codes(g));
            await Assert.ThrowsAsync<InvalidOperationException>(() => g.AppliquerMiseAJourAsync(Contenu("1.1.0"), "1.1.0", null));

            // Saisie après la mise à jour, puis retour à la version précédente
            await Creer(g, "APRES33BOR");
            Assert.Equal("1.0.0", g.RetourPossible()?.Version);
            var securite = await g.RevenirAsync();
            Assert.Equal("1.0.0", inst.LireEtat().VersionActuelle);
            Assert.Null(g.RetourPossible());
            Assert.Equal("client 1.0.0", File.ReadAllText(await g.PreparerLancementAsync()));
            var apresRetour = await Codes(g);
            Assert.Contains("AVANT33BOR", apresRetour);
            Assert.DoesNotContain("APRES33BOR", apresRetour);

            // La saisie faite après la mise à jour n'est pas perdue : elle est dans la copie de sécurité.
            await g.RestaurerAsync(securite);
            Assert.Contains("APRES33BOR", await Codes(g));

            // Réinitialiser : seulement les données d'exemple
            await g.ReinitialiserAsync();
            var neuf = await Codes(g);
            Assert.DoesNotContain("AVANT33BOR", neuf);
            Assert.DoesNotContain("APRES33BOR", neuf);
            Assert.Equal(exemple.Order(), neuf.Order());

            // Désinstaller en gardant une copie
            var garde = Path.Combine(_racineTemp, "copie");
            var copie = await g.DesinstallerAsync(garde);
            Assert.False(Directory.Exists(inst.Racine));
            Assert.True(File.Exists(copie));
        }
        finally
        {
            try { await g.Serveur.ArreterAsync(); } catch { }
        }
    }

    [Fact]
    public async Task Une_mise_a_jour_qui_echoue_remet_tout_comme_avant()
    {
        if (!Possible) return;
        var g = Nouveau();
        try
        {
            await g.InstallerAsync(Contenu("1.0.0"), "1.0.0", null);
            await Creer(g, "GARDE33BOR");
            // On provoque un échec de la mise à jour de la base : la structure va être réappliquée sur une base existante.
            var etat = g.Installation.LireEtat();
            await using (var c = new NpgsqlConnection(g.Serveur.ChaineAdmin(etat)))
                await c.ExecuteAsync("drop table fg.migrations");

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => g.AppliquerMiseAJourAsync(Contenu("1.1.0"), "1.1.0", null));
            Assert.Contains("Rien n'est perdu", ex.Message);
            Assert.Equal("1.0.0", g.Installation.LireEtat().VersionActuelle);
            Assert.False(Directory.Exists(g.Installation.DossierVersion("1.1.0")));
            Assert.Contains("GARDE33BOR", await Codes(g));
        }
        finally
        {
            try { await g.Serveur.ArreterAsync(); } catch { }
        }
    }

    [Fact]
    public async Task Une_mise_a_jour_interrompue_est_reparee_au_lancement_suivant()
    {
        if (!Possible) return;
        var g = Nouveau();
        try
        {
            await g.InstallerAsync(Contenu("1.0.0"), "1.0.0", null);
            await Creer(g, "AVANT33BOR");
            // Comme si le PC s'était éteint en pleine mise à jour : sauvegarde faite, marqueur posé, base à moitié changée.
            var sauvegarde = await g.SauvegarderAsync("avant mise a jour 1.1.0", g.Installation.DossierSauvegardesMisesAJour);
            var etat = g.Installation.LireEtat();
            etat.MiseAJourEnCours = "1.1.0";
            etat.SauvegardeMiseAJourEnCours = sauvegarde;
            g.Installation.EcrireEtat(etat);
            GestionnaireLocal.CopierDossier(Path.Combine(Contenu("1.1.0"), "logiciel"), g.Installation.DossierVersion("1.1.0"));
            await Creer(g, "MOITIE33BOR");

            Assert.Equal("client 1.0.0", File.ReadAllText(await g.PreparerLancementAsync()));
            var codes = await Codes(g);
            Assert.Contains("AVANT33BOR", codes);
            Assert.DoesNotContain("MOITIE33BOR", codes);
            Assert.Null(g.Installation.LireEtat().MiseAJourEnCours);
            Assert.False(Directory.Exists(g.Installation.DossierVersion("1.1.0")));
            Assert.False(await g.ReparerMiseAJourInterrompueAsync());
        }
        finally
        {
            try { await g.Serveur.ArreterAsync(); } catch { }
        }
    }

    [Fact]
    public async Task Une_sauvegarde_illisible_ou_trop_recente_ne_fait_rien_perdre()
    {
        if (!Possible) return;
        var g = Nouveau();
        try
        {
            await g.InstallerAsync(Contenu("1.0.0"), "1.0.0", null);
            await Creer(g, "GARDE33BOR");

            // Fichier abîmé : refusé, les données actuelles sont intactes.
            var abime = Path.Combine(g.Installation.DossierSauvegardes, "fgtransports_20260101_120000_abimee.dump");
            File.WriteAllText(abime, "pas une sauvegarde");
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => g.RestaurerAsync(abime));
            Assert.Contains("pas été touchées", ex.Message);
            Assert.Contains("GARDE33BOR", await Codes(g));

            // Sauvegarde d'une version plus récente du logiciel : refusée aussi.
            var etat = g.Installation.LireEtat();
            await using (var c = new NpgsqlConnection(g.Serveur.ChaineAdmin(etat)))
                await c.ExecuteAsync("insert into fg.migrations (numero, nom, empreinte) values (99999, '99999_futur.sql', 'x')");
            var future = await g.SauvegarderAsync("future");
            await using (var c = new NpgsqlConnection(g.Serveur.ChaineAdmin(etat)))
                await c.ExecuteAsync("delete from fg.migrations where numero = 99999");
            await Creer(g, "ENCORE33BOR");
            ex = await Assert.ThrowsAsync<InvalidOperationException>(() => g.RestaurerAsync(future));
            Assert.Contains("plus récente", ex.Message);
            var codes = await Codes(g);
            Assert.Contains("ENCORE33BOR", codes);
        }
        finally
        {
            try { await g.Serveur.ArreterAsync(); } catch { }
        }
    }

    [Fact]
    public void On_n_installe_pas_dans_un_dossier_qui_contient_deja_des_fichiers()
    {
        var d = Path.Combine(_racineTemp, "Documents");
        Assert.True(GestionnaireLocal.DossierInstallable(d));
        Directory.CreateDirectory(Path.Combine(d, "systeme", "pgsql"));
        Assert.True(GestionnaireLocal.DossierInstallable(d));
        File.WriteAllText(Path.Combine(d, "facture client.pdf"), "x");
        Assert.False(GestionnaireLocal.DossierInstallable(d));
    }

    [Theory]
    [InlineData("FG-Transports-Test-1.2.3.zip", "1.2.3")]
    [InlineData("FG-Transports-MiseAJour-1.0.10.zip", "1.0.10")]
    [InlineData("FG-Transports-Test-1.2.3 (1).zip", null)]
    [InlineData("autre.zip", null)]
    public void Version_dans_le_nom_du_fichier(string nom, string? version)
        => Assert.Equal(version, MisesAJourEnLigne.VersionDansNom(nom));

    [Fact]
    public void Comparaison_des_versions_et_recherche_dans_les_telechargements()
    {
        Assert.True(MisesAJourEnLigne.EstPlusRecente("1.0.10", "1.0.9"));
        Assert.False(MisesAJourEnLigne.EstPlusRecente("1.0.0", "1.0.0"));
        var d = Path.Combine(_racineTemp, "Telechargements");
        Directory.CreateDirectory(d);
        foreach (var n in new[] { "FG-Transports-Test-1.0.9.zip", "FG-Transports-MiseAJour-1.0.10.zip", "photo.zip" })
            File.WriteAllText(Path.Combine(d, n), "");
        Assert.Equal("1.0.10", MisesAJourEnLigne.DansDossier(d)?.Version);
    }

    public void Dispose()
    {
        NpgsqlConnection.ClearAllPools();
        try { Directory.Delete(_racineTemp, true); } catch { }
    }
}
