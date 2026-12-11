using Dapper;
using FgTransports.Donnees;
using FgTransports.Donnees.Depots;
using FgTransports.Donnees.Installation;
using Npgsql;

namespace FgTransports.Donnees.Tests;

[Collection("base")]
public class SocleTests(BaseDeTest bdd)
{
    [Fact]
    public async Task Les_migrations_ne_sont_appliquees_qu_une_fois()
    {
        var deuxieme = await Migrateur.MigrerAsync(bdd.ChaineAdmin);
        Assert.Empty(deuxieme);
    }

    [Fact]
    public async Task La_societe_a_un_siren_valide_et_coherent_avec_sa_tva()
    {
        await using var c = new NpgsqlConnection(bdd.ChaineAdmin);
        var (siren, siret, tva) = await c.QuerySingleAsync<(string, string, string)>("select siren, siret, tva_intra from fg.societes where par_defaut");
        Assert.Equal("347574857", siren);
        Assert.Equal("34757485700046", siret);
        Assert.True(Domaine.Tiers.Identifiants.SirenValide(siret));
        Assert.Equal(siren, Domaine.Tiers.Identifiants.SirenDepuisTva(tva));
    }

    [Fact]
    public async Task Connexion_et_droits_de_l_utilisateur()
    {
        await using var b = await bdd.ConnecterAsync("Exploit");
        Assert.Equal("EXPLOIT", b.Session.Login);
        Assert.Equal("Jordan Exploit", b.Session.NomComplet);
        Assert.Equal("Exploitation", b.Session.TypeCompte);
        Assert.True(b.Session.Droits.A("tiers.modifier"));
        Assert.False(b.Session.Droits.A("tiers.rib"));
        Assert.True(await b.SignalerPresenceAsync());
    }

    [Fact]
    public async Task Mauvais_mot_de_passe_refuse()
    {
        var ex = await Assert.ThrowsAsync<ErreurMetier>(() =>
            Base.ConnecterAsync(bdd.Parametres, "compta", "faux", BaseDeTest.Version, "PC"));
        Assert.Equal("FG001", ex.Code);
        Assert.Equal("Identifiant ou mot de passe incorrect.", ex.Message);
    }

    [Fact]
    public async Task Compte_bloque_cinq_minutes_apres_cinq_erreurs()
    {
        await Migrateur.CreerUtilisateurAsync(bdd.ChaineAdmin, "victime", "Victime", null, "Exploitation", BaseDeTest.MotDePasseUtilisateurs, false);
        for (var i = 0; i < 5; i++)
            await Assert.ThrowsAsync<ErreurMetier>(() => Base.ConnecterAsync(bdd.Parametres, "victime", "faux", BaseDeTest.Version, "PC"));
        var ex = await Assert.ThrowsAsync<ErreurMetier>(() =>
            Base.ConnecterAsync(bdd.Parametres, "victime", BaseDeTest.MotDePasseUtilisateurs, BaseDeTest.Version, "PC"));
        Assert.Equal("FG003", ex.Code);
    }

    [Fact]
    public async Task Poste_trop_ancien_refuse_par_la_base()
    {
        await using var admin = await bdd.ConnecterAsync("admin");
        await using var ancien = await bdd.ConnecterAsync("exploit", "1.0.0");
        var systeme = new DepotSysteme(admin);
        await systeme.DefinirVersionMinimaleAsync("1.1.0");
        try
        {
            var ex = await Assert.ThrowsAsync<VersionTropAncienneException>(() => bdd.ConnecterAsync("exploit", "1.0.5"));
            Assert.Equal("1.1.0", ex.VersionMinimale);
            // La session déjà ouverte avec l'ancienne version n'est plus acceptée.
            Assert.False(await ancien.SignalerPresenceAsync());
            Assert.Empty(await new DepotTiers(ancien).ListerAsync());
            await using var recent = await bdd.ConnecterAsync("exploit", "1.1.0");
            Assert.NotEmpty(await new DepotTiers(recent).ListerAsync());
        }
        finally
        {
            await using var admin2 = await bdd.ConnecterAsync("admin", "9.9.9");
            await new DepotSysteme(admin2).DefinirVersionMinimaleAsync("1.0.0");
        }
    }

    [Fact]
    public async Task Sans_session_la_base_ne_montre_ni_n_accepte_rien()
    {
        await using var cnx = new NpgsqlConnection(bdd.Parametres.ChaineConnexion());
        await cnx.OpenAsync();
        Assert.Equal(0, await cnx.ExecuteScalarAsync<long>("select count(*) from fg.tiers"));
        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            cnx.ExecuteAsync("insert into fg.tiers (code, raison_sociale, code_postal, ville) values ('PIRATE', 'X', '1', 'Y')"));
        Assert.Contains(ex.SqlState, new[] { PostgresErrorCodes.InsufficientPrivilege, "FG005" });
        // Le mot de passe chiffré n'est jamais lisible.
        await Assert.ThrowsAsync<PostgresException>(() => cnx.ExecuteAsync("select mot_de_passe_hash from fg.utilisateurs"));
    }

    [Fact]
    public async Task Changer_son_mot_de_passe()
    {
        await Migrateur.CreerUtilisateurAsync(bdd.ChaineAdmin, "nouveau", "Nouveau", null, "Secrétariat", "Provisoire1", true);
        await using (var b = await Base.ConnecterAsync(bdd.Parametres, "nouveau", "Provisoire1", BaseDeTest.Version, "PC"))
        {
            Assert.True(b.Session.DoitChangerMotDePasse);
            var court = await Assert.ThrowsAsync<ErreurMetier>(() => b.ChangerMotDePasseAsync("Provisoire1", "court"));
            Assert.Equal("FG008", court.Code);
            await b.ChangerMotDePasseAsync("Provisoire1", "Definitif2026");
        }
        await using var b2 = await Base.ConnecterAsync(bdd.Parametres, "nouveau", "Definitif2026", BaseDeTest.Version, "PC");
        Assert.False(b2.Session.DoitChangerMotDePasse);
    }

    [Fact]
    public async Task Numerotation_sans_doublon_en_acces_simultane()
    {
        const int postes = 8, parPoste = 25;
        var bases = new List<Base>();
        for (var i = 0; i < postes; i++) bases.Add(await bdd.ConnecterAsync(i % 2 == 0 ? "exploit" : "compta"));
        try
        {
            var taches = bases.Select(b => Task.Run(async () =>
            {
                var depot = new DepotSysteme(b);
                var l = new List<long>();
                for (var j = 0; j < parPoste; j++) l.Add(long.Parse(await depot.ProchainNumeroAsync("GROUPAGE")));
                return l;
            }));
            var tous = (await Task.WhenAll(taches)).SelectMany(x => x).Order().ToList();
            Assert.Equal(postes * parPoste, tous.Distinct().Count());
            // Numéros consécutifs, sans trou.
            Assert.Equal(tous[^1] - tous[0] + 1, tous.Count);
        }
        finally
        {
            foreach (var b in bases) await b.DisposeAsync();
        }
    }

    [Fact]
    public async Task Numero_non_consomme_si_la_transaction_echoue()
    {
        await using var b = await bdd.ConnecterAsync("exploit");
        var depot = new DepotSysteme(b);
        var avant = long.Parse(await depot.ProchainNumeroAsync("DOSSIER"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => b.EnTransactionAsync(async (c, tx) =>
        {
            await c.ExecuteScalarAsync<string>("select fg.prochain_numero('DOSSIER')", transaction: tx);
            throw new InvalidOperationException("abandon");
        }));
        var apres = long.Parse(await depot.ProchainNumeroAsync("DOSSIER"));
        Assert.Equal(avant + 1, apres);
    }

    [Fact]
    public async Task Les_preferences_sont_propres_a_chaque_utilisateur()
    {
        await using var a = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        await new DepotSysteme(a).EcrirePreferenceAsync("colonnes.tiers", "A");
        await new DepotSysteme(a).EcrirePreferenceAsync("colonnes.tiers", "A2");
        await new DepotSysteme(c).EcrirePreferenceAsync("colonnes.tiers", "C");
        Assert.Equal("A2", await new DepotSysteme(a).LirePreferenceAsync("colonnes.tiers"));
        Assert.Equal("C", await new DepotSysteme(c).LirePreferenceAsync("colonnes.tiers"));
    }

    [Fact]
    public async Task Verrou_le_premier_a_la_main_les_autres_en_lecture_seule()
    {
        await using var a = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        Assert.True((await new DepotSysteme(a).OuvrirFicheAsync("tiers", 424242)).ALaMain);
        Assert.True((await new DepotSysteme(a).OuvrirFicheAsync("tiers", 424242)).ALaMain); // rouvrir chez soi : on garde la main
        var autre = await new DepotSysteme(c).OuvrirFicheAsync("tiers", 424242);
        Assert.False(autre.ALaMain);
        Assert.Equal("Jordan Exploit", autre.NomComplet);
        Assert.StartsWith("Ouvert par Jordan Exploit", autre.Texte);
        await new DepotSysteme(a).FermerFicheAsync("tiers", 424242);
        Assert.True((await new DepotSysteme(c).OuvrirFicheAsync("tiers", 424242)).ALaMain);
        Assert.False((await new DepotSysteme(a).OuvrirFicheAsync("tiers", 424242)).ALaMain);
        await new DepotSysteme(c).FermerFicheAsync("tiers", 424242);
    }

    [Fact]
    public async Task Le_journal_ne_se_modifie_pas()
    {
        await using var admin = await bdd.ConnecterAsync("admin");
        await admin.JournaliserAsync("tiers", 1, "EXPORT", "Export Excel de la liste des tiers");
        var journal = await new DepotSysteme(admin).JournalAsync(new FiltreJournal(null, null, null, null, null, "Export Excel"));
        var ligne = journal.First();
        Assert.Equal("ADMIN", ligne.UtilisateurLogin);

        // Ni le logiciel…
        await using (var cnx = await admin.OuvrirAsync())
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() => cnx.ExecuteAsync("delete from fg.journal where id = @id", new { ligne.Id }));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
        }
        // … ni même un administrateur de PostgreSQL.
        await using var sa = new NpgsqlConnection(bdd.ChaineAdmin);
        await sa.OpenAsync();
        var ex2 = await Assert.ThrowsAsync<PostgresException>(() => sa.ExecuteAsync("update fg.journal set resume = 'falsifié' where id = @id", new { ligne.Id }));
        Assert.Equal("FG006", ex2.SqlState);
        var ex3 = await Assert.ThrowsAsync<PostgresException>(() => sa.ExecuteAsync("truncate fg.journal"));
        Assert.Equal("FG006", ex3.SqlState);
    }

    [Fact]
    public async Task Seuls_les_ayants_droit_voient_le_journal()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        Assert.Empty(await new DepotSysteme(e).JournalAsync(new FiltreJournal(null, null, null, null, null, null)));
    }

    [Fact]
    public async Task Les_changements_sont_signales_en_temps_reel()
    {
        await using var a = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        var recu = new TaskCompletionSource<Changement>(TaskCreationOptions.RunContinuationsAsynchronously);
        var connecte = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var ecouteur = new EcouteurChangements(c);
        ecouteur.EtatLiaison += ok => { if (ok) connecte.TrySetResult(); };
        ecouteur.ChangementRecu += ch => { if (ch.Table == "tiers") recu.TrySetResult(ch); };
        ecouteur.Demarrer();
        await connecte.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var t = await new DepotTiers(a).CreerAsync(new Domaine.Tiers.FicheTiers
            { Code = "TEMPS59LIL", RaisonSociale = "TEMPS REEL", CodePostal = "59000", Ville = "Lille" });

        var ch = await recu.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(t.Id, ch.Id);
        Assert.Equal('I', ch.Operation);
        Assert.Equal(a.Session.UtilisateurId, ch.UtilisateurId);
    }
}
