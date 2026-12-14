using System.Text.Json;
using Dapper;
using FgTransports.MiseAJour;
using FgTransports.Poste;
using FgTransports.Sauvegarde;
using Npgsql;

namespace FgTransports.Donnees.Tests;

/// <summary>
/// Passage du PC de test au serveur (§3 bis : un seul réglage) : choix du mode, vérification du partage,
/// chemin réseau des documents, chiffrement vérifié, refus des actions de la base de test en mode serveur.
/// Ces tests n'utilisent pas de base, sauf ceux de la publication (BaseDeTest).
/// </summary>
public class PassageServeurTests : IDisposable
{
    private readonly string _racine = Directory.CreateTempSubdirectory("fgpassage").FullName;
    private InstallationLocale Inst { get; }
    private string Partage => Path.Combine(_racine, "serveur", "FgTransports");

    public PassageServeurTests()
    {
        Inst = new InstallationLocale(Path.Combine(_racine, "FG-Transports-Test"));
        Inst.EcrireEtat(new EtatInstallation { Port = 55432, MotDePasseAdmin = "secret-du-pc", VersionActuelle = "1.0.0", InstalleeLe = DateTime.Now });
    }

    public void Dispose()
    {
        try { Directory.Delete(_racine, true); } catch { }
    }

    /// <summary>Un partage de serveur installé : connexion.json et une version active du logiciel.</summary>
    private void CreerPartage(string hote = "serveur.entreprise.test", bool avecVersion = true)
    {
        Directory.CreateDirectory(Partage);
        new ParametresConnexion { Hote = hote, Port = 5432, Base = "fgtransports", MotDePasse = "x" }.Ecrire(Path.Combine(Partage, "connexion.json"));
        if (!avecVersion) return;
        var logiciel = Path.Combine(_racine, "logiciel");
        Directory.CreateDirectory(logiciel);
        File.WriteAllText(Path.Combine(logiciel, "FgTransports.Client.exe"), "client serveur 1.0.0");
        GestionnaireVersions.Publier(logiciel, Partage, "1.0.0");
        GestionnaireVersions.Activer(Partage, "1.0.0");
    }

    // ------------------------------------------------------------------ chemins et connexion

    [Fact]
    public void Chemin_reseau_des_documents_vu_des_postes()
    {
        Assert.Equal(@"\\serveur.entreprise.test\FgTransports\Documents",
            ParametresConnexion.CheminReseau("serveur.entreprise.test", "FgTransports", "Documents"));
        Assert.Equal(@"\\serveur\FgTransports\Documents", ParametresConnexion.CheminReseau(@" \\serveur\ ", @"FgTransports\", @"\Documents"));
        Assert.Equal(@"\\serveur\FgTransports", ParametresConnexion.CheminReseau("serveur", "FgTransports"));
        Assert.Throws<ArgumentException>(() => ParametresConnexion.CheminReseau("", "FgTransports"));
        Assert.Throws<ArgumentException>(() => ParametresConnexion.CheminReseau(@"D:\FgTransports", "FgTransports"));
        Assert.Throws<ArgumentException>(() => ParametresConnexion.CheminReseau("serveur", @"a\b"));
    }

    [Theory]
    [InlineData("localhost", true)]
    [InlineData("LOCALHOST", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("[::1]", true)]
    [InlineData("", true)]
    [InlineData("serveur.entreprise.test", false)]
    [InlineData("10.20.30.40", false)]
    public void Hote_local_ou_serveur(string hote, bool local) => Assert.Equal(local, ParametresConnexion.EstHoteLocal(hote));

    [Fact]
    public void Chiffrement_prefer_par_defaut_et_verification_complete_avec_un_certificat_racine()
    {
        Assert.Equal(SslMode.Prefer, new ParametresConnexion().Constructeur().SslMode);
        Assert.Equal(SslMode.Disable, new ParametresConnexion { Ssl = "Disable" }.Constructeur().SslMode);

        Directory.CreateDirectory(Partage);
        var fichier = Path.Combine(Partage, "connexion.json");
        new ParametresConnexion { Hote = "serveur.entreprise.test", CertificatRacine = "certificat-racine.crt" }.Ecrire(fichier);
        Assert.DoesNotContain("DossierFichier", File.ReadAllText(fichier));
        var lu = ParametresConnexion.Lire(fichier);
        var b = lu.Constructeur();
        Assert.Equal(SslMode.VerifyFull, b.SslMode);
        Assert.Equal(Path.Combine(Partage, "certificat-racine.crt"), b.RootCertificate);
        // Un « Disable » explicite reste un Disable ; un VerifyCA reste un VerifyCA.
        Assert.Equal(SslMode.Disable, new ParametresConnexion { Ssl = "Disable", CertificatRacine = "/c.crt" }.ModeSsl());
        Assert.Equal(SslMode.VerifyCA, new ParametresConnexion { Ssl = "VerifyCA", CertificatRacine = "/c.crt" }.ModeSsl());
    }

    [Fact]
    public void Connexion_d_administration_au_serveur_reprend_le_serveur_des_postes_sans_enregistrer_le_mot_de_passe()
    {
        var postes = new ParametresConnexion { Hote = "serveur.entreprise.test", Port = 5433, Base = "fgtransports", Utilisateur = "fg_app", MotDePasse = "app" };
        var b = new NpgsqlConnectionStringBuilder(PassageServeur.ChaineAdminServeur(postes, "postgres", "mdp-admin"));
        Assert.Equal("serveur.entreprise.test", b.Host);
        Assert.Equal(5433, b.Port);
        Assert.Equal("fgtransports", b.Database);
        Assert.Equal("postgres", b.Username);
        Assert.Equal("mdp-admin", b.Password);
        Assert.False(b.Pooling);
        Assert.Equal("fg_app", postes.Utilisateur);   // les réglages des postes ne sont pas modifiés
        Assert.Throws<ArgumentException>(() => PassageServeur.ChaineAdminServeur(postes, "postgres", ""));
    }

    [Fact]
    public void Le_service_de_sauvegarde_prend_le_dossier_des_documents_de_la_base_sinon_son_reglage()
    {
        var existants = new HashSet<string> { @"\\serveur\FgTransports\Documents", @"D:\FgTransports\Documents" };
        Assert.Equal(@"\\serveur\FgTransports\Documents",
            MoteurSauvegarde.ChoisirDossierDocuments(@"\\serveur\FgTransports\Documents", @"D:\FgTransports\Documents", existants.Contains));
        // Chemin de la base invisible du service (ou vide) : le réglage du service sert de secours.
        Assert.Equal(@"D:\FgTransports\Documents",
            MoteurSauvegarde.ChoisirDossierDocuments(@"C:\FG-Transports-Test\systeme\documents", @"D:\FgTransports\Documents", existants.Contains));
        Assert.Equal(@"D:\FgTransports\Documents", MoteurSauvegarde.ChoisirDossierDocuments("", @"D:\FgTransports\Documents", existants.Contains));
        Assert.Equal(@"D:\FgTransports\Documents",
            MoteurSauvegarde.ChoisirDossierDocuments(@"\\injoignable\x", @"D:\FgTransports\Documents", _ => throw new IOException()));
        Assert.Null(MoteurSauvegarde.ChoisirDossierDocuments(null, null, existants.Contains));
    }

    // ------------------------------------------------------------------ le réglage et sa vérification

    [Fact]
    public void Une_installation_existante_reste_en_mode_local_le_mode_serveur_ne_s_active_jamais_tout_seul()
    {
        // installation.json d'une version précédente : pas de champ PartageServeur.
        var ancien = JsonSerializer.Serialize(new { Port = 55432, MotDePasseAdmin = "x", VersionActuelle = "1.0.0" });
        File.WriteAllText(Inst.FichierEtat, ancien);
        Assert.False(Inst.LireEtat().ModeServeur);
        Assert.False(new GestionnaireLocal(Inst).ModeServeur);
        Assert.False(new EtatInstallation().ModeServeur);
        Assert.False(new EtatInstallation { PartageServeur = "  " }.ModeServeur);
        // Le mode n'est pas enregistré à part : seul le chemin du partage compte.
        Assert.DoesNotContain("\"ModeServeur\"", JsonSerializer.Serialize(new EtatInstallation { PartageServeur = @"\\serveur\FgTransports" }));
    }

    [Fact]
    public void Verification_du_partage()
    {
        Assert.Equal(@"\\serveur\FgTransports", PassageServeur.NormaliserChemin(" \"\\\\serveur\\FgTransports\\\" "));
        Assert.False(PassageServeur.VerifierPartage("", Inst).Valide);
        Assert.False(PassageServeur.VerifierPartage("FgTransports", Inst).Valide);                 // chemin incomplet
        Assert.Contains("introuvable", PassageServeur.VerifierPartage(Partage, Inst).Problemes[0]);   // pas encore installé
        Assert.Contains("installation de test", PassageServeur.VerifierPartage(Inst.DossierConfig, Inst).Problemes[0]);

        Directory.CreateDirectory(Partage);
        Assert.Contains(PassageServeur.VerifierPartage(Partage, Inst).Problemes, p => p.Contains("connexion.json"));

        CreerPartage(hote: "localhost", avecVersion: false);
        var v = PassageServeur.VerifierPartage(Partage, Inst);
        Assert.Contains(v.Problemes, p => p.Contains("le PC lui-même"));
        Assert.Contains(v.Problemes, p => p.Contains("Aucune version"));

        CreerPartage();
        v = PassageServeur.VerifierPartage(Partage + Path.DirectorySeparatorChar, Inst);
        Assert.True(v.Valide, string.Join(" / ", v.Problemes));
        Assert.Equal(Partage, v.Chemin);
        Assert.Equal("1.0.0", v.VersionServeur);
        Assert.Equal("serveur.entreprise.test", v.Connexion!.Hote);
    }

    [Fact]
    public async Task Passage_refuse_si_le_partage_ne_convient_pas_rien_n_est_change()
    {
        var g = new GestionnaireLocal(Inst);
        Directory.CreateDirectory(Partage);
        await Assert.ThrowsAsync<InvalidOperationException>(() => g.PasserAuServeurAsync(Partage, testerBase: false));
        Assert.False(Inst.LireEtat().ModeServeur);
    }

    // ------------------------------------------------------------------ mode serveur

    [Fact]
    public async Task En_mode_serveur_lancer_prend_le_serveur_et_les_actions_de_la_base_de_test_sont_refusees()
    {
        CreerPartage();
        var g = new GestionnaireLocal(Inst);
        var avant = File.ReadAllText(Inst.FichierEtat);

        await g.PasserAuServeurAsync(Partage, testerBase: false);
        var etat = Inst.LireEtat();
        Assert.True(etat.ModeServeur);
        Assert.Equal(Partage, etat.PartageServeur);
        // Le reste de installation.json est inchangé (un seul réglage) ; rien n'est écrit sur le partage.
        Assert.Equal("secret-du-pc", etat.MotDePasseAdmin);
        Assert.Equal("1.0.0", etat.VersionActuelle);
        Assert.Equal(["connexion.json", "versions"], Directory.GetFileSystemEntries(Partage).Select(Path.GetFileName).Order().ToArray());
        Assert.DoesNotContain("secret-du-pc", File.ReadAllText(Path.Combine(Partage, "connexion.json")));
        Assert.NotEqual(avant, File.ReadAllText(Inst.FichierEtat));

        // Lancer : la version du serveur, copiée sur ce PC, avec connexion.json du partage ; la base de test n'est pas démarrée.
        var l = await g.PreparerLancementCompletAsync();
        Assert.True(l.ModeServeur);
        Assert.Equal(Path.Combine(Partage, "connexion.json"), l.FichierConnexion);
        Assert.StartsWith(Inst.DossierVersionsServeur, l.Programme);
        Assert.Equal("client serveur 1.0.0", File.ReadAllText(l.Programme));
        Assert.False(Directory.Exists(Inst.DossierDonnees));

        // Sauvegarder, restaurer, réinitialiser, revenir, mettre à jour la base de test : refusés, avec un message clair.
        var refus = await Assert.ThrowsAsync<ModeServeurException>(() => g.SauvegarderAsync("manuelle"));
        Assert.Contains("base du serveur", refus.Message);
        Assert.Contains("Revenir à la base de test", refus.Message);
        await Assert.ThrowsAsync<ModeServeurException>(() => g.RestaurerAsync(Path.Combine(_racine, "x.dump")));
        await Assert.ThrowsAsync<ModeServeurException>(() => g.ReinitialiserAsync());
        await Assert.ThrowsAsync<ModeServeurException>(() => g.RevenirAsync());
        await Assert.ThrowsAsync<ModeServeurException>(() => g.AppliquerMiseAJourAsync(_racine, "1.1.0", null));
        await Assert.ThrowsAsync<InvalidOperationException>(() => g.PasserAuServeurAsync(Partage, testerBase: false));

        // Retour arrière : la base de test reprend, avec ses réglages d'avant.
        await g.RevenirEnLocalAsync();
        etat = Inst.LireEtat();
        Assert.False(etat.ModeServeur);
        Assert.Null(etat.PartageServeur);
        Assert.Equal("secret-du-pc", etat.MotDePasseAdmin);
        await Assert.ThrowsAsync<InvalidOperationException>(() => g.RevenirEnLocalAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => g.PublierSurServeurAsync(_racine, "1.1.0", null, "postgres", "x", false));
    }
}

/// <summary>Publication depuis le PC de test passé au serveur, sur une vraie base (celle des tests joue le serveur).</summary>
[Collection("base reprise")]
public class PassageServeurPublicationTests : IAsyncLifetime
{
    private readonly BaseDeTest _bdd = new();
    private readonly string _racine = Directory.CreateTempSubdirectory("fgpassagepub").FullName;
    private string Partage => Path.Combine(_racine, "partage");

    public async Task InitializeAsync()
    {
        await _bdd.InitializeAsync();
        var logiciel = Path.Combine(_racine, "logiciel-1.0.0");
        Directory.CreateDirectory(logiciel);
        File.WriteAllText(Path.Combine(logiciel, "FgTransports.Client.exe"), "1.0.0");
        GestionnaireVersions.Publier(logiciel, Partage, "1.0.0");
        GestionnaireVersions.Activer(Partage, "1.0.0");
        _bdd.Parametres.Ecrire(Path.Combine(Partage, "connexion.json"));
    }

    public async Task DisposeAsync()
    {
        await _bdd.DisposeAsync();
        try { Directory.Delete(_racine, true); } catch { }
    }

    /// <summary>Le service de sauvegarde du serveur, simulé : il traite la demande en attente.</summary>
    private async Task ServiceSimuleAsync(string statut, string? fichier, string? message)
    {
        await using var c = new NpgsqlConnection(_bdd.ChaineAdmin);
        for (var i = 0; i < 100; i++)
        {
            var n = await c.ExecuteAsync("update fg.sauvegardes set statut = @statut, fichier = @fichier, message = @message, fin = now() where statut = 'EN_ATTENTE'",
                new { statut, fichier, message });
            if (n > 0) return;
            await Task.Delay(100);
        }
    }

    [Fact]
    public async Task La_sauvegarde_du_serveur_est_demandee_au_service_et_attendue()
    {
        var demande = PassageServeur.DemanderSauvegardeServeurAsync(_bdd.ChaineAdmin, TimeSpan.FromSeconds(20), TimeSpan.FromMilliseconds(100));
        await ServiceSimuleAsync("REUSSIE", @"D:\FgTransports\Sauvegardes\fgtransports_20261214_210000.dump", "ok");
        Assert.EndsWith("fgtransports_20261214_210000.dump", await demande);

        demande = PassageServeur.DemanderSauvegardeServeurAsync(_bdd.ChaineAdmin, TimeSpan.FromSeconds(20), TimeSpan.FromMilliseconds(100));
        await ServiceSimuleAsync("ECHEC", null, "disque plein");
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => demande);
        Assert.Contains("disque plein", ex.Message);

        // Service arrêté : on n'attend pas indéfiniment, et rien n'est changé.
        ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            PassageServeur.DemanderSauvegardeServeurAsync(_bdd.ChaineAdmin, TimeSpan.FromMilliseconds(300), TimeSpan.FromMilliseconds(100)));
        Assert.Contains("FG Transports - Sauvegarde", ex.Message);
    }

    [Fact]
    public async Task Mettre_a_jour_en_mode_serveur_publie_sur_le_serveur_sans_toucher_a_la_base_de_test()
    {
        var inst = new InstallationLocale(Path.Combine(_racine, "FG-Transports-Test"));
        inst.EcrireEtat(new EtatInstallation { VersionActuelle = "1.0.0", PartageServeur = Partage, ServeurDepuis = DateTime.Now });
        var contenu = Path.Combine(_racine, "kit-1.1.0", "contenu");
        Directory.CreateDirectory(Path.Combine(contenu, "logiciel"));
        File.WriteAllText(Path.Combine(contenu, "logiciel", "FgTransports.Client.exe"), "1.1.0");

        var admin = new NpgsqlConnectionStringBuilder(BaseDeTest.ChaineAdminServeur);
        var sauvegardes = 0;
        var message = await new GestionnaireLocal(inst).PublierSurServeurAsync(contenu, "1.1.0", null, admin.Username!, admin.Password!, false,
            sauvegarder: (chaine, _) =>
            {
                sauvegardes++;
                Assert.Equal(_bdd.NomBase, new NpgsqlConnectionStringBuilder(chaine).Database);
                return Task.FromResult("sauvegarde-serveur.dump");
            });
        Assert.Contains("sauvegarde-serveur.dump", message);
        Assert.Equal(1, sauvegardes);
        Assert.Equal("1.1.0", GestionnaireVersions.LireEtat(Partage)!.Actuelle);
        // La base de test du PC n'est ni démarrée ni modifiée ; sa version locale reste celle d'avant.
        Assert.False(Directory.Exists(inst.DossierDonnees));
        Assert.Equal("1.0.0", inst.LireEtat().VersionActuelle);
        await Assert.ThrowsAsync<VersionTropAncienneException>(() => _bdd.ConnecterAsync("exploit", "1.0.0"));
    }
}
