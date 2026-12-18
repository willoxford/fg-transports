using Dapper;
using FgTransports.Claude;
using FgTransports.Domaine.Facturation;
using FgTransports.Domaine.Securite;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees.Depots;
using FgTransports.Donnees.Installation;
using FgTransports.MiseAJour;
using FgTransports.Poste;
using FgTransports.Sauvegarde;
using Npgsql;

namespace FgTransports.Donnees.Tests;

/// <summary>Corrections de l'audit de sécurité R2 (registre .security-audit, SEC-014 à SEC-031).</summary>
[Collection("base")]
public class SecuriteR2Tests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    private readonly BaseDeTest _bdd = bdd;

    private Task<Base> Connecter(string login, string machine = "PC-R2", string mdp = BaseDeTest.MotDePasseUtilisateurs)
        => Base.ConnecterAsync(_bdd.Parametres, login, mdp, BaseDeTest.Version, machine);

    private async Task<string> Utilisateur(string type = "Exploitation")
    {
        var login = "R2" + Hasard();
        await Migrateur.CreerUtilisateurAsync(_bdd.ChaineAdmin, login, "Test", "R2", type, BaseDeTest.MotDePasseUtilisateurs, false, "SUD");
        return login;
    }

    private async Task<Base> Claude(Base personne, string machine)
    {
        Executer("update fg.modules set actif = true where code = 'claude' and not actif");
        var jeton = await new DepotSysteme(personne).CreerJetonClaudeAsync(machine);
        return await Base.ConnecterClaudeAsync(_bdd.Parametres, jeton, BaseDeTest.Version, machine);
    }

    // ------------------------------------------------------------------ SEC-014 : mise à jour depuis Téléchargements

    [Fact]
    public async Task SEC014_un_fichier_inconnu_de_la_page_des_versions_est_refuse()
    {
        var dossier = Directory.CreateTempSubdirectory("fg-sec014").FullName;
        try
        {
            var vrai = Path.Combine(dossier, "FG-Transports-MiseAJour-1.43.0.zip");
            var faux = Path.Combine(dossier, "FG-Transports-MiseAJour-99.0.0.zip");
            await File.WriteAllTextAsync(vrai, "version publiée");
            await File.WriteAllTextAsync(faux, "programme piégé");
            var publiee = new VersionPubliee("1.43.0", "", "https://github.com/x", null, 0, "en ligne")
            {
                Empreintes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                { [Path.GetFileName(vrai)] = MisesAJourEnLigne.Empreinte(vrai) },
            };

            // La page a répondu : un fichier qu'elle ne connaît pas est refusé, jamais « à confirmer ».
            Assert.Equal(ControleFichier.Inconnu, MisesAJourEnLigne.Controler(faux, publiee, telecharge: false));
            Assert.Equal(ControleFichier.Intact, MisesAJourEnLigne.Controler(vrai, publiee, telecharge: false));
            await File.AppendAllTextAsync(vrai, "!");
            Assert.Equal(ControleFichier.Different, MisesAJourEnLigne.Controler(vrai, publiee, telecharge: false));
            // Téléchargé sans empreinte : refusé. Pas d'internet du tout : seul cas où l'on demande.
            Assert.Equal(ControleFichier.Inconnu, MisesAJourEnLigne.Controler(faux, null, telecharge: true));
            Assert.Equal(ControleFichier.AConfirmer, MisesAJourEnLigne.Controler(faux, null, telecharge: false));

            // Un numéro « plus récent » que la dernière version publiée n'est même pas proposé.
            Assert.False(MisesAJourEnLigne.FichierLocalAcceptable("99.0.0", "1.42.0", publiee));
            Assert.True(MisesAJourEnLigne.FichierLocalAcceptable("1.43.0", "1.42.0", publiee));
            Assert.False(MisesAJourEnLigne.FichierLocalAcceptable("1.42.0", "1.42.0", null));
            Assert.True(MisesAJourEnLigne.FichierLocalAcceptable("99.0.0", "1.42.0", null));
            // Audit du 18/12/2026 : la page a répondu par une erreur (limite d'appels) → rien de Téléchargements n'est accepté.
            var erreur = VersionPubliee.SansReponse("erreur 403");
            Assert.False(MisesAJourEnLigne.FichierLocalAcceptable("99.0.0", "1.42.0", erreur));
            Assert.Equal(ControleFichier.Inconnu, MisesAJourEnLigne.Controler(faux, erreur, telecharge: false));
        }
        finally { Directory.Delete(dossier, true); }
    }

    // ------------------------------------------------------------------ SEC-015 : droit « Bloquer un tiers »

    [Fact]
    public async Task SEC015_poser_soi_meme_le_reglage_de_fusion_ne_donne_pas_le_droit_de_bloquer()
    {
        await using var e = await _bdd.ConnecterAsync("exploit");
        var id = await Tiers(e, "R2BLQ" + Hasard());
        var ex = await Assert.ThrowsAnyAsync<ErreurMetier>(() => e.AvecConnexionAsync(c => c.ExecuteAsync(
            "set fg.fusion_tiers = 'on'; update fg.tiers set bloque = true, motif_blocage = 'essai' where id = @id; reset fg.fusion_tiers", new { id })));
        Assert.Contains("Bloquer ou débloquer", ex.Message);
        Assert.False(Valeur<bool>("select bloque from fg.tiers where id = @id", new { id }));
        Assert.False(Valeur<bool>("select has_table_privilege('fg_app', 'fg.fusion_transactions', 'insert')"));
    }

    // ------------------------------------------------------------------ SEC-016 : droits de consultation

    [Fact]
    public async Task SEC016_factures_et_reglements_ne_se_lisent_qu_avec_un_droit_de_facturation()
    {
        await using var e = await _bdd.ConnecterAsync("exploit");
        await using var c = await _bdd.ConnecterAsync("compta");
        var client = await Tiers(e, "R2FAC" + Hasard());
        var d = await Livre(e, client, 120);
        var facture = await new DepotFacturation(c).EmettreAsync(client, [d.Id], DateTime.Today, false);

        Assert.Equal(1, await c.AvecConnexionAsync(x => x.ExecuteScalarAsync<long>("select count(*) from fg.factures where id = @facture", new { facture })));
        foreach (var t in new[] { "factures", "factures_lignes", "factures_tva", "factures_fichiers", "reglements", "reglements_affectations" })
            Assert.Equal(0, await e.AvecConnexionAsync(x => x.ExecuteScalarAsync<long>($"select count(*) from fg.{t}")));
        Assert.Equal(0, await e.AvecConnexionAsync(x => x.ExecuteScalarAsync<long>("select count(*) from fg.v_factures_suivi")));
        // L'exploitation garde ses statistiques (fonctions de la base, droits vérifiés par elles).
        Assert.True(Valeur<bool>("select prosecdef from pg_proc where proname = 'stats_mois' and pronamespace = 'fg'::regnamespace"));
    }

    // ------------------------------------------------------------------ SEC-017 : blocage après 5 erreurs

    [Fact]
    public async Task SEC017_des_essais_en_parallele_ne_depassent_pas_cinq_erreurs()
    {
        var login = await Utilisateur();
        async Task<string?> Code()
        {
            try { await using var b = await Connecter(login, "PC-PARALLELE", "faux"); return null; }
            catch (ErreurMetier ex) { return ex.Code; }
        }
        var codes = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Task.Run(Code)));
        Assert.Equal(5, codes.Count(x => x == "FG001"));
        Assert.Equal(5, codes.Count(x => x == "FG003"));
        // Le compteur par PC porte l'adresse réseau réelle, pas seulement le nom déclaré.
        Assert.True(Valeur<long>("select count(*) from fg.echecs_connexion where login = @l and machine like 'PC-PARALLELE@%'", new { l = login }) == 1);
    }

    // ------------------------------------------------------------------ SEC-022 : écritures de Claude limitées

    [Fact]
    public void SEC022_Claude_ne_peut_pas_ecrire_en_serie()
    {
        var limite = new LimiteEcritures(3);
        var t = new DateTime(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);
        Assert.True(limite.Prendre(t));
        Assert.True(limite.Prendre(t.AddMinutes(1)));
        Assert.True(limite.Prendre(t.AddMinutes(2)));
        Assert.False(limite.Prendre(t.AddMinutes(3)));
        Assert.True(limite.Prendre(t.AddMinutes(61)));   // une heure après la première
        Assert.Equal(30, LimiteEcritures.ParHeureParDefaut);
    }

    // ------------------------------------------------------------------ SEC-023 : fonctions sans session

    [Fact]
    public async Task SEC023_fonctions_de_la_base_inutilisables_sans_session()
    {
        Assert.False(Valeur<bool>("select has_function_privilege('fg_app', 'fg.generer_etapes(bigint)', 'execute')"));
        Assert.False(Valeur<bool>("select has_function_privilege('fg_app', 'fg.dossier_recalculer_totaux(bigint)', 'execute')"));

        // Sans session ouverte (seulement le mot de passe technique) : refusé.
        await using (var brute = new NpgsqlConnection(new NpgsqlConnectionStringBuilder
        {
            Host = _bdd.Parametres.Hote,
            Port = _bdd.Parametres.Port,
            Database = _bdd.NomBase,
            Username = Migrateur.RoleApplication,
            Password = BaseDeTest.MotDePasseApp,
            Pooling = false
        }.ConnectionString))
        {
            await brute.OpenAsync();
            var ex = await Assert.ThrowsAsync<PostgresException>(() => brute.ExecuteAsync("select fg.exiger_version('tiers', 1, 1)"));
            Assert.Equal("FG001", ex.SqlState);
        }
        // Avec une session : seulement les tables prévues.
        await using var e = await _bdd.ConnecterAsync("exploit");
        var refus = await Assert.ThrowsAnyAsync<Exception>(() => e.AvecConnexionAsync(c => c.ExecuteAsync("select fg.exiger_version('tiers_rib', 1, 1)")));
        Assert.Contains("table", refus.Message);
    }

    // ------------------------------------------------------------------ SEC-024 : documents dangereux

    [Theory]
    [InlineData("contrat.docm", true)]
    [InlineData("tableau.xlsm", true)]
    [InlineData("notes.one", true)]
    [InlineData("page.html", true)]
    [InlineData("logo.svg", true)]
    [InlineData("facture.pdf", false)]
    [InlineData("photo.jpg", false)]
    [InlineData("devis.docx", false)]
    public void SEC024_documents_a_macros_et_pages_web_refuses(string nom, bool refuse)
        => Assert.Equal(refuse, FichiersJoints.EstExecutable(nom));

    [Theory]
    [InlineData("devis.docx", true)]
    [InlineData("tarifs.xls", true)]
    [InlineData("facture.pdf", false)]
    public void SEC024_documents_bureautiques_ouverts_en_mode_protege(string nom, bool protege)
        => Assert.Equal(protege, FichiersJoints.OuvrirEnModeProtege(nom));

    // ------------------------------------------------------------------ SEC-025 : Claude et la facturation

    [Fact]
    public async Task SEC025_Claude_ne_change_ni_les_lignes_a_facturer_ni_les_reglages_de_facturation()
    {
        var login = await Utilisateur();
        await using var jordan = await Connecter(login, "PC-R2-CLAUDE");
        await using var claude = await Claude(jordan, "PC-R2-CLAUDE");
        var client = await Tiers(jordan, "R2CLA" + Hasard());
        var d = await Livre(jordan, client, 150);

        var prix = await Assert.ThrowsAnyAsync<ErreurMetier>(() => claude.AvecConnexionAsync(c => c.ExecuteAsync(
            "update fg.dossiers_prefacturation set prix_vente = 1 where dossier_id = @id", new { id = d.Id })));
        Assert.Contains("facturation", prix.Message);
        var mail = await Assert.ThrowsAnyAsync<ErreurMetier>(() => claude.AvecConnexionAsync(c => c.ExecuteAsync(
            "update fg.tiers set email_facturation = 'pirate@exemple.invalid' where id = @client", new { client })));
        Assert.Contains("facturation", mail.Message);
        Assert.Equal(150m, Valeur<decimal>("select sum(prix_vente) from fg.dossiers_prefacturation where dossier_id = @id", new { id = d.Id }));

        // La personne elle-même garde la main.
        await jordan.AvecConnexionAsync(c => c.ExecuteAsync("update fg.tiers set email_facturation = 'compta@client.fr' where id = @client", new { client }));
    }

    // ------------------------------------------------------------------ SEC-026 : noms venus du serveur

    [Theory]
    [InlineData("1.43.0", true)]
    [InlineData("..", false)]
    [InlineData("..\\..\\Windows", false)]
    [InlineData("1.43.0/../../x", false)]
    [InlineData("C:\\temp", false)]
    [InlineData("", false)]
    public void SEC026_seuls_les_numeros_de_version_sont_acceptes(string nom, bool ok)
        => Assert.Equal(ok, GestionnaireVersions.NomVersionValide(nom));

    [Fact]
    public void SEC026_un_fichier_du_manifeste_reste_dans_le_dossier_de_la_version()
    {
        var racine = Path.Combine(Path.GetTempPath(), "fg-versions", "1.43.0");
        Assert.StartsWith(racine, GestionnaireVersions.CheminSous(racine, Path.Combine("sous", "FgTransports.Client.exe")));
        Assert.Throws<InvalidDataException>(() => GestionnaireVersions.CheminSous(racine, Path.Combine("..", "..", "piege.exe")));
        Assert.Throws<InvalidDataException>(() => GestionnaireVersions.CheminSous(racine, Path.GetFullPath(Path.Combine(racine, "..", "autre.exe"))));
    }

    // ------------------------------------------------------------------ SEC-027 : IBAN dans le journal

    [Fact]
    public async Task SEC027_le_journal_ne_garde_pas_l_IBAN_complet()
    {
        await using var c = await _bdd.ConnecterAsync("compta");
        var tiers = await Tiers(c, "R2RIB" + Hasard());
        await new DepotTiers(c).EnregistrerRibAsync(new RibTiers
        { TiersId = tiers, Titulaire = "Client", Iban = "FR7630006000011234567890189", Bic = "AGRIFRPPXXX", ParDefaut = true });
        var details = Valeur<string>("select string_agg(details::text, ' ') from fg.journal where objet_type = 'tiers_rib' and details::text like '%0189%'");
        Assert.NotNull(details);
        Assert.DoesNotContain("FR7630006000011234567890189", details);
        Assert.DoesNotContain("AGRIFRPPXXX", details);
        Assert.Contains("FR76 •••• 0189", details);
    }

    // ------------------------------------------------------------------ SEC-029 : export comptable

    [Fact]
    public void SEC029_un_libelle_ne_devient_pas_une_formule_dans_Excel()
    {
        var f = ExportEbp.Fichier([new EcritureComptable("VE", new DateTime(2026, 12, 15), "411000", "C1", "F1", "=HYPERLINK(\"x\")", 10m, 0m, null)]);
        Assert.Contains(";'=HYPERLINK", f);
        Assert.DoesNotContain(";=HYPERLINK", f);
    }

    // ------------------------------------------------------------------ SEC-019 : restauration

    [Fact]
    public async Task SEC019_une_base_restauree_anormale_est_refusee()
    {
        var nom = "fgr2_" + Guid.NewGuid().ToString("N")[..10];
        await Migrateur.CreerBaseSiAbsenteAsync(BaseDeTest.ChaineAdminServeur, nom);
        var chaine = new NpgsqlConnectionStringBuilder(BaseDeTest.ChaineAdminServeur) { Database = nom, Pooling = false }.ConnectionString;
        try
        {
            await using var c = new NpgsqlConnection(chaine);
            await c.OpenAsync();
            await RestaurationSure.PreparerAsync(c);
            // Une « sauvegarde » où la table des migrations est remplacée par une vue (qui pourrait appeler n'importe quoi).
            await c.ExecuteAsync("create schema fg; create view fg.migrations as select 1 as numero, 'x'::text as empreinte;");
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RestaurationSure.VerifierAsync(c));
            Assert.Contains("restauration refusée", ex.Message);
            Assert.False(await c.ExecuteScalarAsync<bool>("select has_database_privilege('fg_proprietaire', current_database(), 'create')"));
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var a = new NpgsqlConnection(BaseDeTest.ChaineAdminServeur);
            await a.OpenAsync();
            await a.ExecuteAsync($"drop database if exists {nom} with (force)");
        }
    }
}
