using Dapper;
using FgTransports.Claude;
using FgTransports.Domaine.Dossiers;
using FgTransports.Donnees.Depots;
using FgTransports.Donnees.Installation;

namespace FgTransports.Donnees.Tests;

/// <summary>
/// Batterie de tests « utilisateurs » : des journées de travail jouées de bout en bout, à plusieurs, comme dans l'entreprise
/// (exploitants, compta, administrateur, Claude). Chaque test raconte une situation réelle.
/// </summary>
[Collection("base")]
public class ScenariosUtilisateursTests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    private readonly BaseDeTest _bdd = bdd;

    private static async Task<FicheDossier> Relire(Base b, long id) => (await new DepotDossiers(b).LireAsync(id))!;

    private async Task<string> Exploitant(string prenom)
    {
        var login = prenom.ToUpperInvariant() + Hasard()[..4];
        await Migrateur.CreerUtilisateurAsync(_bdd.ChaineAdmin, login, "Test", prenom, "Exploitation", BaseDeTest.MotDePasseUtilisateurs, false, "SUD");
        return login;
    }

    private Task<Base> Connecter(string login, string machine)
        => Base.ConnecterAsync(_bdd.Parametres, login, BaseDeTest.MotDePasseUtilisateurs, BaseDeTest.Version, machine);

    private async Task<Base> Claude(Base personne, string machine)
    {
        Executer("update fg.modules set actif = true where code = 'claude' and not actif");
        var jeton = await new DepotSysteme(personne).CreerJetonClaudeAsync(machine);
        return await Base.ConnecterClaudeAsync(_bdd.Parametres, jeton, BaseDeTest.Version, machine);
    }

    private decimal? HausseGasoil(long dossier)
        => Valeur<decimal?>("select sum(prix_vente) from fg.dossiers_prefacturation where dossier_id = @dossier and hausse_gasoil_id is not null", new { dossier });

    // ------------------------------------------------------------------ 1. deux exploitants, un dossier

    [Fact]
    public async Task Deux_exploitants_sur_le_meme_dossier_aucun_ecrasement()
    {
        var jordan = await Connecter(await Exploitant("Jordan"), "PC-JORDAN");
        var florian = await Connecter(await Exploitant("Florian"), "PC-FLORIAN");
        await using var _1 = jordan; await using var _2 = florian;
        var d = await Livre(jordan, await Tiers(jordan, "SU1" + Hasard()[..5]), 90);

        // Jordan ouvre le dossier, Florian aussi : Florian est en lecture seule et ne peut rien enregistrer.
        Assert.True((await new DepotSysteme(jordan).OuvrirFicheAsync("dossiers", d.Id)).ALaMain);
        var etat = await new DepotSysteme(florian).OuvrirFicheAsync("dossiers", d.Id);
        Assert.False(etat.ALaMain);
        Assert.Contains("Jordan", etat.Texte);
        var copieFlorian = await Relire(florian, d.Id);
        copieFlorian.RefLivraison = "FLORIAN";
        await Assert.ThrowsAsync<ErreurMetier>(() => new DepotDossiers(florian).ModifierAsync(copieFlorian));

        // Jordan modifie et ferme ; Florian rouvre : il a la main, mais sa vieille copie est refusée (pas d'écrasement).
        var copieJordan = await Relire(jordan, d.Id);
        copieJordan.RefLivraison = "JORDAN";
        await new DepotDossiers(jordan).ModifierAsync(copieJordan);
        await new DepotSysteme(jordan).FermerFicheAsync("dossiers", d.Id);
        Assert.True((await new DepotSysteme(florian).OuvrirFicheAsync("dossiers", d.Id)).ALaMain);
        await Assert.ThrowsAsync<ConflitModificationException>(() => new DepotDossiers(florian).ModifierAsync(copieFlorian));
        Assert.Equal("JORDAN", (await Relire(florian, d.Id)).RefLivraison);

        // Avec une copie fraîche, ça passe.
        var fraiche = await Relire(florian, d.Id);
        fraiche.RefLivraison = "FLORIAN";
        await new DepotDossiers(florian).ModifierAsync(fraiche);
        Assert.Equal("FLORIAN", (await Relire(jordan, d.Id)).RefLivraison);
    }

    // ------------------------------------------------------------------ 2. PC planté / mot de passe changé : la fiche se libère

    [Fact]
    public async Task Fiche_liberee_quand_le_PC_du_collegue_plante_ou_qu_il_change_son_mot_de_passe()
    {
        var loginJ = await Exploitant("Jordan");
        var jordan = await Connecter(loginJ, "PC-JORDAN");
        var florian = await Connecter(await Exploitant("Florian"), "PC-FLORIAN");
        await using var _1 = jordan; await using var _2 = florian;
        var client = await Tiers(jordan, "SU2" + Hasard()[..5]);
        var d1 = await Livre(jordan, client, 50);
        var d2 = await Livre(jordan, client, 60);
        Assert.True((await new DepotSysteme(jordan).OuvrirFicheAsync("dossiers", d1.Id)).ALaMain);
        Assert.True((await new DepotSysteme(jordan).OuvrirFicheAsync("dossiers", d2.Id)).ALaMain);

        // Le PC de Jordan ne donne plus signe de vie depuis 5 minutes : Florian prend la main sur d1.
        Executer("update fg.sessions set derniere_activite = now() - interval '5 minutes' where id = @id", new { id = jordan.Session.SessionId });
        Assert.True((await new DepotSysteme(florian).OuvrirFicheAsync("dossiers", d1.Id)).ALaMain);

        // Jordan revient (nouvelle session) et change son mot de passe depuis un autre PC : son ancienne session tombe,
        // et ses fiches avec.
        Executer("update fg.sessions set derniere_activite = now() where id = @id", new { id = jordan.Session.SessionId });
        Assert.False((await new DepotSysteme(florian).OuvrirFicheAsync("dossiers", d2.Id)).ALaMain);
        await using var jordanAilleurs = await Connecter(loginJ, "PC-PORTABLE");
        await jordanAilleurs.ChangerMotDePasseAsync(BaseDeTest.MotDePasseUtilisateurs, "Nouveau2026!");
        Assert.False(await jordan.SignalerPresenceAsync());
        Assert.True((await new DepotSysteme(florian).OuvrirFicheAsync("dossiers", d2.Id)).ALaMain);
        // L'ancienne session ne voit plus rien et ne peut plus rien enregistrer.
        Assert.Null(await new DepotDossiers(jordan).LireAsync(d2.Id));
        var copie = await Relire(florian, d2.Id);
        copie.Commentaires = "après déconnexion";
        await Assert.ThrowsAnyAsync<ErreurMetier>(() => new DepotDossiers(jordan).ModifierAsync(copie));
    }

    // ------------------------------------------------------------------ 3. le mois de la compta

    [Fact]
    public async Task Mois_complet_hausse_gasoil_facture_avoir_remboursement()
    {
        await using var jordan = await Connecter(await Exploitant("Jordan"), "PC-JORDAN");
        await using var admin = await _bdd.ConnecterAsync("admin");
        await using var coline = await _bdd.ConnecterAsync("compta");
        var x = Hasard()[..5];
        var client = await Tiers(jordan, "SU3A" + x);
        var oublie = await Tiers(jordan, "SU3B" + x);

        // Dossiers du mois de février 2025 (période propre au test).
        async Task<FicheDossier> DuMois(long c, decimal prix, int jour)
        {
            var d = await Livre(jordan, c, prix);
            Executer("update fg.dossiers set date_enlevement = make_date(2025, 2, @jour) where id = @id", new { id = d.Id, jour });
            return await Relire(jordan, d.Id);
        }
        var d1 = await DuMois(client, 100, 3);
        var d2 = await DuMois(client, 200, 10);
        var d3 = await DuMois(oublie, 300, 12);

        // Début de mois suivant : hausse gasoil 10 % sur février, puis on ajoute le client oublié, puis on passe à 12 %.
        var g = new DepotGasoil(admin);
        var b301 = (await g.ArticleAsync("gasoil.article_base", "301"))!.Value;
        var a999 = (await g.ArticleAsync("gasoil.article_hausse", "999"))!.Value;
        var h = await g.AppliquerAsync([client], new DateTime(2025, 2, 1), new DateTime(2025, 2, 28), 10m, b301, a999);
        Assert.Equal(10m, HausseGasoil(d1.Id));
        Assert.Null(HausseGasoil(d3.Id));
        await g.ModifierClientsAsync(h, [client, oublie]);
        Assert.Equal(30m, HausseGasoil(d3.Id));

        // Coline facture d1 et d2 (avec la hausse), alors que Jordan a d2 ouvert.
        Assert.True((await new DepotSysteme(jordan).OuvrirFicheAsync("dossiers", d2.Id)).ALaMain);
        var f = new DepotFacturation(coline);
        var facture = await f.EmettreAsync(client, [d1.Id, d2.Id], DateTime.Today, false);
        Assert.Equal(330m, Valeur<decimal>("select total_ht from fg.factures where id = @facture", new { facture }));   // 100 + 200 + hausse 10 + 20

        // Après facturation, on passe à 12 % : seuls les dossiers non facturés bougent.
        await g.ModifierPourcentageAsync(h, 12m);
        Assert.Equal(10m, HausseGasoil(d1.Id));
        Assert.Equal(36m, HausseGasoil(d3.Id));
        // Retirer le client facturé de la hausse ne touche pas à ses dossiers facturés.
        await g.ModifierClientsAsync(h, [oublie]);
        Assert.Equal(10m, HausseGasoil(d1.Id));
        Assert.Equal(20m, HausseGasoil(d2.Id));

        // Jordan corrige la référence du dossier facturé (permis), mais pas le poids (bloqué).
        var vu = await Relire(jordan, d2.Id);
        vu.RefLivraison = "BL CORRIGÉ";
        await new DepotDossiers(jordan).ModifierAsync(vu);
        vu = await Relire(jordan, d2.Id);
        vu.PoidsKg = 999;
        await Assert.ThrowsAnyAsync<ErreurMetier>(() => new DepotDossiers(jordan).ModifierAsync(vu));

        // Le client paie tout, puis on lui fait un avoir sur d2 et on le rembourse.
        var ttc = Valeur<decimal>("select total_ttc from fg.factures where id = @facture", new { facture });
        await f.EnregistrerReglementAsync(client, DateTime.Today, null, ttc, "VIR", null, [(facture, ttc)]);
        var avoir = await f.AvoirAsync(facture, [d2.Id], DateTime.Today, "Litige casse");
        var aRendre = -(await f.SuiviAsync(tiersId: client)).Single(s => s.Id == facture).Reste;
        Assert.Equal(-Valeur<decimal>("select total_ttc from fg.factures where id = @avoir", new { avoir }), aRendre);
        await f.EnregistrerRemboursementAsync(client, DateTime.Today, null, aRendre, "VIR SORTANT", null, [(facture, aRendre)]);
        Assert.Equal(0m, (await f.SuiviAsync(tiersId: client)).Single(s => s.Id == facture).Reste);

        // L'avoir a remis d2 en non facturé ; son client n'est plus dans la hausse : la ligne 999 disparaît.
        Assert.True(Valeur<bool>("select facture_id is null from fg.dossiers where id = @Id", d2));
        Assert.Null(HausseGasoil(d2.Id));
        // On le remet dans la hausse (12 %) : refusé tant que Jordan a le dossier ouvert (cadenas, audit n°4),
        // puis la ligne revient au bon taux avant sa nouvelle facture.
        var cadenas = await Assert.ThrowsAnyAsync<Exception>(() => g.ModifierClientsAsync(h, [oublie, client]));
        Assert.Contains("ouvert par", cadenas.Message);
        await new DepotSysteme(jordan).FermerFicheAsync("dossiers", d2.Id);
        await g.ModifierClientsAsync(h, [oublie, client]);
        Assert.Equal(24m, HausseGasoil(d2.Id));
    }

    // ------------------------------------------------------------------ 4. Claude dans la journée

    [Fact]
    public async Task Claude_cree_un_dossier_oublie_mais_respecte_les_fiches_ouvertes_et_la_facture()
    {
        var loginJ = await Exploitant("Jordan");
        await using var jordan = await Connecter(loginJ, "PC-JORDAN");
        await using var coline = await _bdd.ConnecterAsync("compta");
        await using var claude = await Claude(jordan, "PC-JORDAN");
        var x = Hasard()[..5];
        var code = "SU4" + x;
        var client = await Tiers(jordan, code);
        await Tiers(jordan, "AN2DES47");
        var s = new ServiceClaude(claude);

        // « Mince, j'ai oublié de créer la commande de ce matin, tu peux le faire ? »
        var r = await s.CreerDossierAsync(code, new ChampsDossier
        {
            ExpediteurPonctuel = new AdresseClaude("Usine Martin", "ZI Nord", "33450", "Izon"),
            Destinataire = "AN2DES47",
            DateEnlevement = DateTime.Today.ToString("dd/MM/yyyy"),
            RefEnlevement = "CMD-OUBLI",
            Marchandises = [new MarchandiseClaude(2, null, "Palettes")],
            PoidsKg = 800,
        });
        var numero = r.Split(' ')[1];
        var id = (await new DepotDossiers(jordan).IdParNumeroAsync(numero))!.Value;
        Assert.Contains(" (via Claude)", Valeur<string>("select utilisateur_login from fg.journal where objet_type = 'dossiers' and objet_id = @id and operation = 'CREATION'", new { id }));

        // Jordan a le dossier ouvert : Claude ne peut pas le modifier.
        Assert.True((await new DepotSysteme(jordan).OuvrirFicheAsync("dossiers", id)).ALaMain);
        await Assert.ThrowsAnyAsync<ErreurMetier>(() => s.ModifierDossierAsync(numero, new ChampsDossier { RefLivraison = "X" }));
        await new DepotSysteme(jordan).FermerFicheAsync("dossiers", id);
        Assert.Contains("RDV 9H", await s.ModifierDossierAsync(numero, new ChampsDossier { RefLivraison = "RDV 9H" }));

        // Le dossier est facturé : Claude peut changer une référence, pas les marchandises ; il ne facture jamais.
        await coline.AvecConnexionAsync(c => c.ExecuteAsync(
            "insert into fg.dossiers_prefacturation (dossier_id, ordre, article_id, quantite, prix_vente) select @id, 9, id, 1, 80 from fg.articles where code = '301'", new { id }));
        await new DepotDossiers(jordan).PoserStatutAsync(id, await Id(jordan, "select id from fg.statuts where marque_livre limit 1"));
        await new DepotFacturation(coline).EmettreAsync(client, [id], DateTime.Today, false);
        Assert.Contains("BL-2", await s.ModifierDossierAsync(numero, new ChampsDossier { RefEnlevement = "BL-2" }));
        await Assert.ThrowsAnyAsync<ErreurMetier>(() => s.ModifierDossierAsync(numero, new ChampsDossier { Marchandises = [new MarchandiseClaude(5)] }));
        await Assert.ThrowsAsync<DroitManquantException>(() => new DepotFacturation(claude).AvoirAsync(
            Valeur<long>("select facture_id from fg.dossiers where id = @id", new { id }), null, DateTime.Today, "par Claude"));

        // Jordan change son mot de passe : Claude est débranché.
        await jordan.ChangerMotDePasseAsync(BaseDeTest.MotDePasseUtilisateurs, "Autre2026!");
        Assert.False(await claude.SignalerPresenceAsync());
    }

    // ------------------------------------------------------------------ 5. droits par métier

    [Fact]
    public async Task Chacun_ne_fait_que_son_metier()
    {
        await using var jordan = await Connecter(await Exploitant("Jordan"), "PC-JORDAN");
        await using var coline = await _bdd.ConnecterAsync("compta");
        var client = await Tiers(jordan, "SU5" + Hasard()[..5]);
        var d = await Livre(jordan, client, 70);

        // L'exploitation ne facture pas, ne saisit pas de règlement, ne touche pas aux paramètres ni aux utilisateurs.
        await Assert.ThrowsAsync<DroitManquantException>(() => new DepotFacturation(jordan).EmettreAsync(client, [d.Id], DateTime.Today, false));
        await Assert.ThrowsAsync<DroitManquantException>(() => new DepotFacturation(jordan).EnregistrerReglementAsync(client, DateTime.Today, null, 10, null, null, []));
        await Assert.ThrowsAnyAsync<ErreurMetier>(() => jordan.AvecConnexionAsync(c => c.ExecuteAsync("select fg.definir_mot_de_passe(@u, 'Piratage2026', false)", new { u = coline.Session.UtilisateurId })));
        await Assert.ThrowsAnyAsync<Exception>(() => jordan.AvecConnexionAsync(c => c.ExecuteAsync("update fg.parametres set valeur = '0' where cle = 'securite.inactivite_minutes'")));
        Assert.Equal("120", Valeur<string>("select valeur from fg.parametres where cle = 'securite.inactivite_minutes'"));

        // La compta facture ; la facture émise ne se modifie ni ne se supprime, même par l'administrateur.
        var facture = await new DepotFacturation(coline).EmettreAsync(client, [d.Id], DateTime.Today, false);
        await using var admin = await _bdd.ConnecterAsync("admin");
        await Assert.ThrowsAnyAsync<Exception>(() => admin.AvecConnexionAsync(c => c.ExecuteAsync("update fg.factures set total_ht = 1 where id = @facture", new { facture })));
        await Assert.ThrowsAnyAsync<Exception>(() => admin.AvecConnexionAsync(c => c.ExecuteAsync("delete from fg.factures where id = @facture", new { facture })));
    }

    // ------------------------------------------------------------------ 6. sécurité du matin

    [Fact]
    public async Task Nouvel_employe_mot_de_passe_provisoire_et_essais_ratés()
    {
        var login = "NOUVEAU" + Hasard()[..4];
        await Migrateur.CreerUtilisateurAsync(_bdd.ChaineAdmin, login, "Recrue", "Paul", "Exploitation", "Bienvenue2026", true, "SUD");

        // Il se trompe 3 fois, puis réussit : pas de blocage.
        for (var i = 0; i < 3; i++)
            await Assert.ThrowsAsync<ErreurMetier>(() => Base.ConnecterAsync(_bdd.Parametres, login, "faux", BaseDeTest.Version, "PC-PAUL"));
        await using var paul = await Base.ConnecterAsync(_bdd.Parametres, login, "Bienvenue2026", BaseDeTest.Version, "PC-PAUL");
        Assert.True(paul.Session.DoitChangerMotDePasse);

        // Tant qu'il n'a pas changé son mot de passe : ni dossiers, ni Claude.
        Assert.Empty(await new DepotDossiers(paul).ListerAsync(new FiltreDossiers(null, null, Limite: 5)));
        await Assert.ThrowsAnyAsync<ErreurMetier>(() => new DepotSysteme(paul).CreerJetonClaudeAsync("PC-PAUL"));
        await paul.ChangerMotDePasseAsync("Bienvenue2026", "MonPropre2026");
        Assert.True(await paul.SignalerPresenceAsync());

        // Quelqu'un essaie 10 fois son identifiant depuis un autre PC : Paul se connecte quand même depuis son PC.
        for (var i = 0; i < 10; i++)
            await Assert.ThrowsAsync<ErreurMetier>(() => Base.ConnecterAsync(_bdd.Parametres, login, "devine" + i, BaseDeTest.Version, "PC-INCONNU"));
        await using var encore = await Base.ConnecterAsync(_bdd.Parametres, login, "MonPropre2026", BaseDeTest.Version, "PC-PAUL");
        Assert.Contains("BLOCAGE", Valeur<string>("select string_agg(operation, ',') from fg.journal where objet_type = 'utilisateurs' and objet_id = @u", new { u = encore.Session.UtilisateurId }));
    }

    // ------------------------------------------------------------------ 7. remboursement en deux fois

    [Fact]
    public async Task Avoir_partiel_rembourse_en_deux_fois()
    {
        await using var jordan = await Connecter(await Exploitant("Jordan"), "PC-JORDAN");
        await using var coline = await _bdd.ConnecterAsync("compta");
        var client = await Tiers(jordan, "SU7" + Hasard()[..5]);
        var d1 = await Livre(jordan, client, 100);
        var d2 = await Livre(jordan, client, 50);
        var f = new DepotFacturation(coline);
        var facture = await f.EmettreAsync(client, [d1.Id, d2.Id], DateTime.Today, false);     // 180 TTC
        await f.EnregistrerReglementAsync(client, DateTime.Today, null, 180, null, null, [(facture, 180m)]);
        await f.AvoirAsync(facture, [d2.Id], DateTime.Today, "Remise");                          // -60 TTC
        Assert.Equal(-60m, (await f.SuiviAsync(tiersId: client)).Single(x => x.Id == facture).Reste);
        await f.EnregistrerRemboursementAsync(client, DateTime.Today, null, 25, "CHQ 1", null, [(facture, 25m)]);
        Assert.Equal(-35m, (await f.SuiviAsync(tiersId: client)).Single(x => x.Id == facture).Reste);
        await Assert.ThrowsAsync<ErreurMetier>(() => f.EnregistrerRemboursementAsync(client, DateTime.Today, null, 40, null, null, [(facture, 40m)]));
        await f.EnregistrerRemboursementAsync(client, DateTime.Today, null, 35, "CHQ 2", null, [(facture, 35m)]);
        Assert.Equal(0m, (await f.SuiviAsync(tiersId: client)).Single(x => x.Id == facture).Reste);
        var lignes = (await f.ReglementsAsync(DateTime.Today)).Where(r => r.TiersId == client).ToList();
        Assert.Equal(120m, lignes.Sum(r => r.Montant));                                           // 180 reçus − 60 rendus
        Assert.Equal(2, lignes.Count(r => r.Sens == "REMBOURSEMENT"));
        // Un remboursement pointé sur une facture qui n'est pas à ce client est refusé.
        var autre = await Tiers(jordan, "SU7B" + Hasard()[..5]);
        await Assert.ThrowsAsync<ErreurMetier>(() => f.EnregistrerRemboursementAsync(autre, DateTime.Today, null, 1, null, null, [(facture, 1m)]));
    }

    // ------------------------------------------------------------------ 8. deux comptables, même dossier, même seconde

    [Fact]
    public async Task Deux_factures_en_meme_temps_sur_le_meme_dossier_une_seule_passe()
    {
        await using var jordan = await Connecter(await Exploitant("Jordan"), "PC-JORDAN");
        await using var c1 = await _bdd.ConnecterAsync("compta");
        await using var c2 = await _bdd.ConnecterAsync("compta");
        var client = await Tiers(jordan, "SU8" + Hasard()[..5]);
        var d = await Livre(jordan, client, 100);
        var t1 = Task.Run(() => new DepotFacturation(c1).EmettreAsync(client, [d.Id], DateTime.Today, false));
        var t2 = Task.Run(() => new DepotFacturation(c2).EmettreAsync(client, [d.Id], DateTime.Today, false));
        var resultats = await Task.WhenAll(t1.ContinueWith(t => t.IsCompletedSuccessfully), t2.ContinueWith(t => t.IsCompletedSuccessfully));
        Assert.Equal(1, resultats.Count(ok => ok));
        Assert.Equal(1, Valeur<int>("select count(distinct facture_id) from fg.factures_lignes where dossier_id = @Id", d));
    }

    // ------------------------------------------------------------------ 9. fiche tiers et Claude

    [Fact]
    public async Task Fiche_tiers_ouverte_et_recherches_de_Claude()
    {
        await using var jordan = await Connecter(await Exploitant("Jordan"), "PC-JORDAN");
        await using var florian = await Connecter(await Exploitant("Florian"), "PC-FLORIAN");
        var x = Hasard()[..5];
        var id = await Tiers(jordan, "SU9" + x);
        Assert.True((await new DepotSysteme(jordan).OuvrirFicheAsync("tiers", id)).ALaMain);
        var t = (await new DepotTiers(florian).LireAsync(id))!;
        t.Telephone = "0556000000";
        await Assert.ThrowsAnyAsync<ErreurMetier>(() => new DepotTiers(florian).ModifierAsync(t));
        await new DepotSysteme(jordan).FermerFicheAsync("tiers", id);
        t = (await new DepotTiers(florian).LireAsync(id))!;
        t.Telephone = "0556000000";
        await new DepotTiers(florian).ModifierAsync(t);

        // Claude de Florian retrouve le client par son code ou un bout de nom, et ses dossiers par référence.
        await using var claude = await Claude(florian, "PC-FLORIAN");
        var s = new ServiceClaude(claude);
        Assert.Contains("0556000000", await s.LireTiersAsync("su9" + x));
        var d = await Livre(jordan, id, 40);
        Assert.Contains(d.Numero, await s.RechercherAsync(d.Numero));
        var liste = await s.ListerDossiersAsync(DateTime.Today.AddDays(-7).ToString("dd/MM/yyyy"), DateTime.Today.ToString("dd/MM/yyyy"), "SU9" + x, null);
        Assert.Contains(d.Numero, liste);
        Assert.Contains("ERREUR", await Liaison.ExecuterAsync(_ => throw new ErreurMetier("test")));
    }

    // ------------------------------------------------------------------ 10. fausses manœuvres

    [Fact]
    public async Task Fausses_manoeuvres_refusees_avec_un_message_clair()
    {
        await using var jordan = await Connecter(await Exploitant("Jordan"), "PC-JORDAN");
        await using var coline = await _bdd.ConnecterAsync("compta");
        var x = Hasard()[..5];
        var client = await Tiers(jordan, "SU10" + x);

        // Supprimer un dossier facturé : refusé.
        var d = await Livre(jordan, client, 100);
        await new DepotFacturation(coline).EmettreAsync(client, [d.Id], DateTime.Today, false);
        var vu = await Relire(jordan, d.Id);
        await Assert.ThrowsAnyAsync<ErreurMetier>(() => new DepotDossiers(jordan).SupprimerAsync(vu.Id, vu.Version));

        // Facturer deux fois le même dossier : refusé.
        await Assert.ThrowsAnyAsync<ErreurMetier>(() => new DepotFacturation(coline).EmettreAsync(client, [d.Id], DateTime.Today, false));

        // Claude : demandes incomplètes ou floues.
        await using var claude = await Claude(jordan, "PC-JORDAN");
        var s = new ServiceClaude(claude);
        var sansAdresse = await Assert.ThrowsAsync<ErreurMetier>(() => s.CreerDossierAsync("SU10" + x, new ChampsDossier { DateEnlevement = "demain" }));
        Assert.Contains("illisible", sansAdresse.Message);
        var sansExp = await Assert.ThrowsAsync<ErreurMetier>(() => s.CreerDossierAsync("SU10" + x, new ChampsDossier { Destinataire = "SU10" + x }));
        Assert.Contains("expéditeur", sansExp.Message);
        var emballage = await Assert.ThrowsAsync<ErreurMetier>(() => s.CreerDossierAsync("SU10" + x, new ChampsDossier
        { Expediteur = "SU10" + x, Destinataire = "SU10" + x, Marchandises = [new MarchandiseClaude(1, "CONTENEUR-ESPACE")] }));
        Assert.Contains("Emballage", emballage.Message);
        var statut = await Assert.ThrowsAsync<ErreurMetier>(() => s.ChangerStatutAsync(d.Numero, "TÉLÉPORTÉ"));
        Assert.Contains("inconnu", statut.Message);
        await Assert.ThrowsAsync<ErreurMetier>(() => s.LireDossierAsync("000000"));
        // Rien n'a été créé par ces essais ratés.
        Assert.Equal(1, Valeur<int>("select count(*) from fg.dossiers where donneur_ordre_id = @client", new { client }));
    }

    // ------------------------------------------------------------------ 11. instructions rapides

    [Fact]
    public async Task Instructions_rapides_dans_l_ordre_demande()
    {
        await using var jordan = await Connecter(await Exploitant("Jordan"), "PC-JORDAN");
        var cases = await new DepotDossiers(jordan).InstructionsRapidesAsync();
        Assert.Equal(["DATE_LIV", "PORTEUR", "HAYON", "TP"], cases.Take(4).Select(c => c.Code));
        Assert.True(cases[0].CocheDefaut);
        Assert.Equal("LIVRAISON LE 15/12/2026",
            FgTransports.Domaine.Dossiers.InstructionsRapides.Ligne(cases[0], new DateTime(2026, 12, 15)));
    }

    // ------------------------------------------------------------------ 12. sens DEPART de Winfret

    [Theory]
    [InlineData("59810", "FR", "LILLE_LIV")]
    [InlineData("62100", null, "LILLE_LIV")]
    [InlineData("1000", "BE", "LILLE_LIV")]
    [InlineData("33000", "FR", "BORD_LIV")]
    [InlineData("75001", "FR", "BORD_LIV")]
    public void Sens_DEPART_range_selon_le_departement_de_livraison(string cp, string? pays, string attendu)
        => Assert.Equal(attendu, Valeur<string>("select code from fg.sens where id = fg.sens_selon_livraison(@cp, @pays)", new { cp, pays }));

    // ------------------------------------------------------------------ audit de nuit n°3

    [Fact]
    public void Sens_DEPART_sans_adresse_de_livraison_reste_a_ranger()
        => Assert.True(Valeur<bool>("select fg.sens_selon_livraison('', null) is null and fg.sens_selon_livraison(null, 'FR') is null"));

    [Fact]
    public async Task Changer_le_sens_d_un_dossier_livre_ne_cree_pas_d_etapes_de_planning()
    {
        await using var jordan = await Connecter(await Exploitant("Jordan"), "PC-JORDAN");
        var client = await Tiers(jordan, "SU11" + Hasard()[..5]);
        var d = await Livre(jordan, client, 100);
        Executer("delete from fg.etapes where dossier_id = @Id", d);
        Executer("update fg.dossiers set sens_id = (select id from fg.sens where id <> d.sens_id and actif order by id limit 1) from fg.dossiers d where d.id = @Id and fg.dossiers.id = d.id", d);
        Assert.Equal(0, Valeur<int>("select count(*) from fg.etapes where dossier_id = @Id", d));
    }

    [Fact]
    public async Task Avoir_sur_un_dossier_jamais_livre_garde_son_statut()
    {
        await using var jordan = await Connecter(await Exploitant("Jordan"), "PC-JORDAN");
        await using var coline = await _bdd.ConnecterAsync("compta");
        var client = await Tiers(jordan, "SU12" + Hasard()[..5]);
        var livre = await Livre(jordan, client, 100);
        var pasLivre = await Livre(jordan, client, 50);
        var f = new DepotFacturation(coline);
        var facture = await f.EmettreAsync(client, [livre.Id, pasLivre.Id], DateTime.Today, false);
        // Cas des dossiers repris de Winfret : facturés sans date de livraison, avec un autre statut.
        Executer("update fg.dossiers set livre_le = null, statut_id = (select id from fg.statuts where not marque_livre order by ordre limit 1) where id = @Id", pasLivre);
        var statutAvant = Valeur<long>("select statut_id from fg.dossiers where id = @Id", pasLivre);
        await f.AvoirAsync(facture, null, DateTime.Today, "Erreur de client");
        Assert.Equal(statutAvant, Valeur<long>("select statut_id from fg.dossiers where id = @Id", pasLivre));
        Assert.True(Valeur<bool>("select s.marque_livre from fg.dossiers d join fg.statuts s on s.id = d.statut_id where d.id = @Id", livre));
    }
}
