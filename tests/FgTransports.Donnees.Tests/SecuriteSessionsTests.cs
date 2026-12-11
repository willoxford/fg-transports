using Dapper;
using FgTransports.Donnees.Depots;
using FgTransports.Donnees.Installation;
using Npgsql;

namespace FgTransports.Donnees.Tests;

/// <summary>1.17.0 — failles S10 et S11 de l'audit n°2 (migration 0025).</summary>
[Collection("base")]
public class SecuriteSessionsTests(BaseDeTest bdd)
{
    private void Executer(string sql, object? p = null)
    {
        using var c = new NpgsqlConnection(bdd.ChaineAdmin);
        c.Execute(sql, p);
    }

    private static string Hasard() => Random.Shared.Next(100000, 999999).ToString();

    private async Task<string> Utilisateur(string mdp = BaseDeTest.MotDePasseUtilisateurs, bool provisoire = false)
    {
        var login = "SEC" + Hasard();
        await Migrateur.CreerUtilisateurAsync(bdd.ChaineAdmin, login, "Securite", null, "Exploitation", mdp, provisoire, "SUD");
        return login;
    }

    private Task<Base> Connecter(string login, string machine = "PC-SEC", string mdp = BaseDeTest.MotDePasseUtilisateurs)
        => Base.ConnecterAsync(bdd.Parametres, login, mdp, BaseDeTest.Version, machine);

    [Fact]
    public async Task Session_expiree_apres_inactivite_ou_duree_maximale()
    {
        var login = await Utilisateur();
        await using var veille = await Connecter(login);
        await using var longue = await Connecter(login);
        Assert.True(await veille.SignalerPresenceAsync());

        Executer("update fg.sessions set derniere_activite = now() - interval '3 hours' where id = @id", new { id = veille.Session.SessionId });
        Assert.False(await veille.SignalerPresenceAsync());        // un signe de vie ne la ranime pas
        Assert.Empty(await new DepotDossiers(veille).ListerAsync(new FiltreDossiers(null, null, Limite: 5)));

        Executer("update fg.sessions set ouverte_le = now() - interval '17 hours' where id = @id", new { id = longue.Session.SessionId });
        Assert.False(await longue.SignalerPresenceAsync());
        await Assert.ThrowsAsync<SessionExpireeException>(async () =>
        {
            var d = await new DepotDossiers(longue).NouveauAsync();
            await new DepotDossiers(longue).CreerAsync(d);
        });
    }

    [Fact]
    public async Task Changer_son_mot_de_passe_deconnecte_les_autres_postes()
    {
        var login = await Utilisateur();
        await using var ici = await Connecter(login, "PC-ICI");
        await using var ailleurs = await Connecter(login, "PC-AILLEURS");
        await ici.ChangerMotDePasseAsync(BaseDeTest.MotDePasseUtilisateurs, "Nouveau2026!");
        Assert.True(await ici.SignalerPresenceAsync());
        Assert.False(await ailleurs.SignalerPresenceAsync());
        await Assert.ThrowsAsync<ErreurMetier>(() => ici.ChangerMotDePasseAsync("Nouveau2026!", "Nouveau2026!"));

        // Un administrateur qui attribue un mot de passe coupe toutes les sessions de la personne.
        await using var encore = await Connecter(login, "PC-ICI", "Nouveau2026!");
        await using var admin = await bdd.ConnecterAsync("admin");
        var uid = encore.Session.UtilisateurId;
        await admin.AvecConnexionAsync(c => c.ExecuteAsync("select fg.definir_mot_de_passe(@uid, 'Provisoire2026', true)", new { uid }));
        Assert.False(await encore.SignalerPresenceAsync());
        Assert.True(await admin.SignalerPresenceAsync());
    }

    [Fact]
    public async Task Mot_de_passe_provisoire_impose_par_la_base()
    {
        var login = await Utilisateur("Provisoire1", provisoire: true);
        await using var b = await Connecter(login, mdp: "Provisoire1");
        Assert.True(b.Session.DoitChangerMotDePasse);
        // En contournant le logiciel : rien n'est lisible ni modifiable tant que le mot de passe n'est pas changé.
        Assert.False(await b.SignalerPresenceAsync());
        Assert.Empty(await new DepotTiers(b).ListerAsync());
        await b.ChangerMotDePasseAsync("Provisoire1", "Definitif2026");
        Assert.True(await b.SignalerPresenceAsync());
        Assert.NotEmpty(await new DepotTiers(b).ListerAsync());
    }

    [Fact]
    public async Task Blocage_ne_revele_pas_les_identifiants_et_epargne_les_PC_habituels()
    {
        var login = await Utilisateur();
        await using (await Connecter(login, "PC-BUREAU")) { }   // son PC habituel
        var inconnu = "PERSONNE" + Hasard();

        async Task<string?> Code(string l, string machine, string mdp)
        {
            try { await using var b = await Connecter(l, machine, mdp); return null; }
            catch (ErreurMetier ex) { return ex.Code; }
        }

        // Même réponse pour un identifiant qui existe et un qui n'existe pas.
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal("FG001", await Code(login, "PC-PIRATE", "faux"));
            Assert.Equal("FG001", await Code(inconnu, "PC-PIRATE", "faux"));
        }
        Assert.Equal("FG003", await Code(login, "PC-PIRATE", BaseDeTest.MotDePasseUtilisateurs));
        Assert.Equal("FG003", await Code(inconnu, "PC-PIRATE", "faux"));
        Assert.Equal("FG003", await Code(login, "PC-INCONNU", BaseDeTest.MotDePasseUtilisateurs)); // autre PC jamais utilisé : bloqué aussi

        // Sur son PC habituel, la personne se connecte quand même.
        Assert.Null(await Code(login, "PC-BUREAU", BaseDeTest.MotDePasseUtilisateurs));
    }
}
