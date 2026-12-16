using Dapper;
using FgTransports.Claude;
using FgTransports.Donnees.Depots;
using Npgsql;

namespace FgTransports.Donnees.Tests;

/// <summary>Lot 10 — Claude branché sur le compte d'une personne (migration 0023).</summary>
[Collection("base")]
public class ClaudeTests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    private readonly BaseDeTest _bdd = bdd;

    private async Task<Base> Claude(string login, string machine)
    {
        Executer("update fg.modules set actif = true where code = 'claude' and not actif");
        await using var b = await _bdd.ConnecterAsync(login);
        var jeton = await new DepotSysteme(b).CreerJetonClaudeAsync(machine);
        return await Base.ConnecterClaudeAsync(_bdd.Parametres, jeton, BaseDeTest.Version, machine);
    }

    [Fact]
    public async Task Claude_agit_avec_les_droits_de_la_personne_mais_jamais_la_facturation()
    {
        await using var claude = await Claude("compta", "PC-COMPTA");
        var d = claude.Session.Droits;
        Assert.True(d.A("dossiers.consulter"));
        Assert.False(d.A("factures.emettre"));
        Assert.False(d.A("dossiers.factures"));
        Assert.False(d.A("reglements.saisir"));
        Assert.False(d.A("tiers.rib"));
    }

    [Fact]
    public async Task Meme_un_administrateur_ne_facture_pas_par_Claude()
    {
        await using var exploit = await _bdd.ConnecterAsync("exploit");
        var client = await Tiers(exploit, "CLA1" + Hasard()[..4]);
        var dossier = await Livre(exploit, client, 120);
        await using var claude = await Claude("admin", "PC-ADMIN");
        Assert.True(claude.Session.Droits.A("dossiers.creer"));
        Assert.False(claude.Session.Droits.A("parametres.modifier"));
        await Assert.ThrowsAsync<DroitManquantException>(() => new DepotFacturation(claude).EmettreAsync(client, [dossier.Id], DateTime.Today, false));
        Assert.Equal(0, Valeur<int>("select count(*) from fg.factures where tiers_id = @client", new { client }));
    }

    [Fact]
    public async Task Claude_cree_un_dossier_et_le_journal_le_dit()
    {
        await using var claude = await Claude("exploit", "PC-JORDAN");
        var client = await Tiers(claude, "CLA2" + Hasard()[..4]);
        var d = await claude.Dossiers().NouveauAsync();
        d.DonneurOrdreId = client;
        d.Commentaires = "Créé par Claude";
        await new DepotDossiers(claude).CreerAsync(d);
        var qui = Valeur<string>("select utilisateur_login from fg.journal where objet_type = 'dossiers' and objet_id = @id and operation = 'CREATION' limit 1", new { id = d.Id });
        Assert.Equal("EXPLOIT (via Claude)", qui);
    }

    [Fact]
    public async Task Sans_le_module_allume_rien_ne_passe_par_Claude()
    {
        await using var claude = await Claude("exploit", "PC-MODULE");
        await using var b = await _bdd.ConnecterAsync("exploit");
        var jeton = await new DepotSysteme(b).CreerJetonClaudeAsync("PC-MODULE2");
        try
        {
            Executer("update fg.modules set actif = false where code = 'claude'");
            Assert.False(await claude.SignalerPresenceAsync()); // session en cours fermée
            var ex = await Assert.ThrowsAsync<ErreurMetier>(() => Base.ConnecterClaudeAsync(_bdd.Parametres, jeton, BaseDeTest.Version, "PC-MODULE2"));
            Assert.Contains("Modules", ex.Message);
            var ex2 = await Assert.ThrowsAsync<ErreurMetier>(() => new DepotSysteme(b).CreerJetonClaudeAsync("PC-MODULE3"));
            Assert.Contains("administrateur", ex2.Message);
        }
        finally { Executer("update fg.modules set actif = true where code = 'claude'"); }
        await using var revenu = await Base.ConnecterClaudeAsync(_bdd.Parametres, jeton, BaseDeTest.Version, "PC-MODULE2");
        Assert.True(revenu.Session.Droits.A("dossiers.consulter"));
    }

    [Fact]
    public async Task Debrancher_Claude_coupe_tout_de_suite()
    {
        Executer("update fg.modules set actif = true where code = 'claude' and not actif");
        await using var b = await _bdd.ConnecterAsync("exploit");
        var sys = new DepotSysteme(b);
        var jeton = await sys.CreerJetonClaudeAsync("PC-DEBRANCHE");
        await using var claude = await Base.ConnecterClaudeAsync(_bdd.Parametres, jeton, BaseDeTest.Version, "PC-DEBRANCHE");
        Assert.Contains(await sys.JetonsClaudeAsync(), j => j.Machine == "PC-DEBRANCHE");

        // Claude ne peut pas se créer de lien lui-même.
        await Assert.ThrowsAsync<DroitManquantException>(() => new DepotSysteme(claude).CreerJetonClaudeAsync("AUTRE"));

        Assert.Equal(1, await sys.RevoquerJetonsClaudeAsync("PC-DEBRANCHE"));
        Assert.False(await claude.SignalerPresenceAsync());
        var ex = await Assert.ThrowsAsync<ErreurMetier>(() => Base.ConnecterClaudeAsync(_bdd.Parametres, jeton, BaseDeTest.Version, "PC-DEBRANCHE"));
        Assert.Contains("Rebranchez Claude", ex.Message);
        await Assert.ThrowsAsync<ErreurMetier>(() => Base.ConnecterClaudeAsync(_bdd.Parametres, "jeton-invente", BaseDeTest.Version, "X"));
    }

    [Fact]
    public async Task Rebrancher_remplace_l_ancien_lien_de_ce_PC()
    {
        Executer("update fg.modules set actif = true where code = 'claude' and not actif");
        await using var b = await _bdd.ConnecterAsync("exploit");
        var sys = new DepotSysteme(b);
        var ancien = await sys.CreerJetonClaudeAsync("PC-REBRANCHE");
        var nouveau = await sys.CreerJetonClaudeAsync("PC-REBRANCHE");
        await Assert.ThrowsAsync<ErreurMetier>(() => Base.ConnecterClaudeAsync(_bdd.Parametres, ancien, BaseDeTest.Version, "PC-REBRANCHE"));
        await using var ok = await Base.ConnecterClaudeAsync(_bdd.Parametres, nouveau, BaseDeTest.Version, "PC-REBRANCHE");
        Assert.Equal("EXPLOIT", ok.Session.Login);
        // Le jeton n'est jamais gardé en clair dans la base.
        Assert.Equal(0, Valeur<int>("select count(*) from fg.jetons_claude where empreinte = @nouveau", new { nouveau }));
    }

    [Fact]
    public void La_facturation_ne_peut_pas_etre_permise_a_Claude()
    {
        var ex = Assert.Throws<PostgresException>(() => Executer("update fg.droits set permis_claude = true where code = 'factures.emettre'"));
        Assert.Equal("droits_claude_sans_facturation", ex.ConstraintName);
    }

    [Fact]
    public async Task Outil_creer_dossier_avec_codes_et_adresse_ponctuelle()
    {
        await using var claude = await Claude("exploit", "PC-OUTIL1");
        var code = "CLO1" + Hasard()[..4];
        await Tiers(claude, code);
        await Tiers(claude, "AN2DES47");
        var s = new ServiceClaude(claude);
        var listes = await s.ListesDeChoixAsync();
        Assert.Contains("BORD_LIV", listes);
        var r = await s.CreerDossierAsync(code.ToLowerInvariant(), new ChampsDossier
        {
            ExpediteurPonctuel = new AdresseClaude("Chantier Dupont", "2 rue des Lilas", "33000", "Bordeaux"),
            Destinataire = "AN2DES47",
            DateEnlevement = "15/12/2026",
            RefEnlevement = "BL778",
            Sens = "bord_liv",
            Marchandises = [new MarchandiseClaude(3, null, "Palettes de tuiles")],
            PoidsKg = 1200,
        });
        Assert.StartsWith("Dossier ", r);
        var numero = r.Split(' ')[1];
        var d = await new DepotDossiers(claude).LireAsync((await new DepotDossiers(claude).IdParNumeroAsync(numero))!.Value);
        Assert.Equal(new DateTime(2026, 12, 15), d!.DateEnlevement);
        Assert.Equal("Bordeaux", d.ExpediteurPonctuel!.Ville);
        Assert.Equal(3, d.Quantite);
        Assert.Contains("Chantier Dupont", await s.LireDossierAsync(numero));

        var m = await s.ModifierDossierAsync(numero, new ChampsDossier { RefLivraison = "RDV 8H" });
        Assert.Contains("RDV 8H", m);
        Assert.Equal("BL778", (await new DepotDossiers(claude).LireAsync(d.Id))!.RefEnlevement);
    }

    [Fact]
    public async Task Outils_refusent_ce_qui_est_flou_avec_un_message_clair()
    {
        await using var claude = await Claude("exploit", "PC-OUTIL2");
        var s = new ServiceClaude(claude);
        var inconnu = await Assert.ThrowsAsync<ErreurMetier>(() => s.CreerDossierAsync("ZZZ-PERSONNE-" + Hasard(), new ChampsDossier()));
        Assert.Contains("Aucun tiers", inconnu.Message);
        var x = Hasard()[..5];
        await Tiers(claude, "CLOA" + x);
        await Tiers(claude, "CLOB" + x);
        var deux = await Assert.ThrowsAsync<ErreurMetier>(() => s.LireTiersAsync(x));
        Assert.Contains("Précisez", deux.Message);
        Assert.Throws<ErreurMetier>(() => ServiceClaude.LireDate("32/13/2026", "date"));
        Assert.Equal(new DateTime(2026, 12, 1), ServiceClaude.LireDate("2026-12-01", "date"));
    }

    [Fact]
    public async Task Outil_ne_modifie_pas_un_dossier_ouvert_par_quelqu_un()
    {
        await using var jordan = await _bdd.ConnecterAsync("exploit");
        var d = await Livre(jordan, await Tiers(jordan, "CLO3" + Hasard()[..4]), 50);
        Assert.True((await new DepotSysteme(jordan).OuvrirFicheAsync("dossiers", d.Id)).ALaMain);
        await using var claude = await Claude("admin", "PC-OUTIL3");
        var ex = await Assert.ThrowsAsync<ErreurMetier>(() => new ServiceClaude(claude).ModifierDossierAsync(d.Numero, new ChampsDossier { Commentaires = "x" }));
        Assert.Contains("lecture seule", ex.Message);
    }

    [Fact]
    public void Declaration_a_Claude_garde_ses_autres_reglages()
    {
        var dossier = Directory.CreateTempSubdirectory("fgclaude").FullName;
        var config = Path.Combine(dossier, "claude_desktop_config.json");
        File.WriteAllText(config, """{ "mcpServers": { "autre": { "command": "x.exe" } }, "theme": "dark" }""");
        Assert.True(LiaisonClaude.Declarer(@"C:\FG\FgClaude.exe", @"C:\FG\connexion.json", config));
        Assert.False(LiaisonClaude.Declarer(@"C:\FG\FgClaude.exe", @"C:\FG\connexion.json", config)); // rien à changer
        var texte = File.ReadAllText(config);
        Assert.Contains("\"autre\"", texte);
        Assert.Contains("\"theme\"", texte);
        Assert.Contains("fg-transports", texte);
        Assert.True(LiaisonClaude.Declarer(@"C:\FG\1.16.0\FgClaude.exe", @"C:\FG\connexion.json", config)); // nouveau dossier après mise à jour
        LiaisonClaude.Retirer(config);
        texte = File.ReadAllText(config);
        Assert.DoesNotContain("fg-transports", texte);
        Assert.Contains("\"autre\"", texte);

        File.WriteAllText(config, "{ illisible");
        LiaisonClaude.Declarer("a.exe", "c.json", config);
        Assert.True(File.Exists(config + ".illisible"));

        var jeton = Path.Combine(dossier, "jeton.dat");
        LiaisonClaude.EcrireJeton("abc123", jeton);
        Assert.Equal("abc123", LiaisonClaude.LireJeton(jeton));
        LiaisonClaude.EffacerJeton(jeton);
        Assert.Null(LiaisonClaude.LireJeton(jeton));
        Directory.Delete(dossier, true);
    }
}
