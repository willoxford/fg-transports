using Dapper;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees;
using FgTransports.Donnees.Depots;
using FgTransports.Poste;
using Npgsql;

namespace FgTransports.Donnees.Tests;

/// <summary>Corrections de l'audit de sécurité (registre .security-audit, R1).</summary>
[Collection("base")]
public class SecuriteTests(BaseDeTest bdd)
{
    [Fact]
    public async Task SEC001_les_RIB_ne_se_lisent_en_base_qu_avec_le_droit_RIB()
    {
        await using var c = await bdd.ConnecterAsync("compta");
        await using var e = await bdd.ConnecterAsync("exploit");
        var t = await new DepotTiers(e).CreerAsync(new FicheTiers
        {
            Code = "SECRIB33BOR",
            RaisonSociale = "SECURITE RIB",
            CodePostal = "33000",
            Ville = "Bordeaux",
            EstDonneurOrdre = true,
        });
        await new DepotTiers(c).EnregistrerRibAsync(new RibTiers { TiersId = t.Id, Iban = "FR7630006000011234567890189", Titulaire = "SECURITE" });

        // Avec le droit : visible. Sans le droit, même en interrogeant la table directement : rien.
        Assert.Single(await new DepotTiers(c).ListerRibAsync(t.Id));
        Assert.Empty(await new DepotTiers(e).ListerRibAsync(t.Id));
        Assert.Equal(0, await e.AvecConnexionAsync(x => x.ExecuteScalarAsync<int>("select count(*) from fg.tiers_rib")));
    }

    [Fact]
    public async Task SEC002_le_journal_ne_montre_pas_les_identifiants_de_session()
    {
        await using var a = await bdd.ConnecterAsync("admin");
        // Le journal reste consultable…
        Assert.True(await a.AvecConnexionAsync(x => x.ExecuteScalarAsync<long>("select count(*) from fg.journal")) > 0);
        Assert.NotEmpty(await new DepotSysteme(a).JournalAsync(new FiltreJournal(null, null, null, null, null, null, 5)));
        // … mais pas l'identifiant de session, qui permettrait de prendre la place de quelqu'un.
        var ex = await Assert.ThrowsAsync<DroitManquantException>(() => a.AvecConnexionAsync(x => x.ExecuteScalarAsync<Guid?>("select session_id from fg.journal limit 1")));
        Assert.Contains("droit", ex.Message);
    }

    [Fact]
    public async Task SEC006_sans_session_ouverte_les_fonctions_de_lecture_ne_rendent_rien()
    {
        await using var cnx = new NpgsqlConnection(bdd.Parametres.ChaineConnexion());
        await cnx.OpenAsync();
        Assert.Empty(await cnx.QueryAsync("select * from fg.tarif_proposer(null, '33', 1, null)"));
        Assert.Empty(await cnx.QueryAsync("select * from fg.gasoil_dossiers_concernes(array(select id from fg.tiers), '2000-01-01', '2100-01-01', 5, null)"));
    }

    [Fact]
    public async Task SEC004_SEC007_un_programme_ne_se_joint_pas_et_un_document_reste_dans_son_dossier()
    {
        var dossier = Path.Combine(Path.GetTempPath(), "fgsec_" + Guid.NewGuid().ToString("N"));
        await using (var sa = new NpgsqlConnection(bdd.ChaineAdmin))
            await sa.ExecuteAsync("update fg.parametres set valeur = @dossier where cle = 'documents.dossier'", new { dossier });
        var programme = Path.Combine(Path.GetTempPath(), "facture_" + Guid.NewGuid().ToString("N") + ".pdf.exe");
        var pdf = Path.Combine(Path.GetTempPath(), "cmr_" + Guid.NewGuid().ToString("N") + ".pdf");
        await File.WriteAllTextAsync(programme, "MZ");
        await File.WriteAllTextAsync(pdf, "%PDF-1.4 cmr");
        try
        {
            await using var e = await bdd.ConnecterAsync("exploit");
            var t = await new DepotTiers(e).CreerAsync(new FicheTiers
            {
                Code = "SECDOC33BOR",
                RaisonSociale = "SECURITE DOCUMENTS",
                CodePostal = "33000",
                Ville = "Bordeaux",
                EstDonneurOrdre = true,
            });
            var depot = new DepotDocuments(e);
            var refus = await Assert.ThrowsAsync<ErreurMetier>(() => depot.JoindreAsync("tiers", t.Id, programme, null));
            Assert.Contains("programme", refus.Message);
            Assert.Empty(await depot.ListerAsync("tiers", t.Id));

            var doc = await depot.JoindreAsync("tiers", t.Id, pdf, null);
            var copie = await depot.CopieAOuvrirAsync(doc);
            Assert.Equal("%PDF-1.4 cmr", await File.ReadAllTextAsync(copie));
            Assert.StartsWith(Path.GetTempPath(), copie);

            // La base refuse un chemin qui sortirait du dossier des documents.
            await Assert.ThrowsAnyAsync<Exception>(() => e.AvecConnexionAsync(x => x.ExecuteAsync(
                "update fg.documents set chemin_relatif = '../../Windows/notepad.exe' where id = @Id", doc)));
            // Et le logiciel refuse d'ouvrir un document dont le nom ou le chemin aurait été trafiqué.
            doc.CheminRelatif = "../../secret.pdf";
            await Assert.ThrowsAsync<ErreurMetier>(() => depot.CheminAsync(doc));
            doc.NomFichier = "lettre.pdf.lnk";
            await Assert.ThrowsAsync<ErreurMetier>(() => depot.CopieAOuvrirAsync(doc));
        }
        finally
        {
            File.Delete(programme);
            File.Delete(pdf);
            if (Directory.Exists(dossier)) Directory.Delete(dossier, true);
        }
    }

    [Theory]
    [InlineData("sha256:8FCB9D021CB8A328D31B6FB395F9B5F22AD3F54CAAC058825544C74B9FFE425B", "8fcb9d021cb8a328d31b6fb395f9b5f22ad3f54caac058825544c74b9ffe425b")]
    [InlineData("sha1:8fcb9d021cb8a328d31b6fb395f9b5f22ad3f54c", null)]
    [InlineData("sha256:pas-une-empreinte", null)]
    [InlineData(null, null)]
    public void SEC003_empreinte_publiee_par_github(string? digest, string? attendu)
        => Assert.Equal(attendu, MisesAJourEnLigne.LireEmpreinte(digest));

    [Theory]
    [InlineData("https://github.com/willoxford/fg-transports/releases/download/v1.11.0/FG-Transports-MiseAJour-1.11.0.zip", true)]
    [InlineData("http://github.com/willoxford/fg-transports/releases/download/v1.11.0/FG-Transports-MiseAJour-1.11.0.zip", false)]
    [InlineData("https://github.com/quelquun/autre/releases/download/v1.11.0/FG-Transports-MiseAJour-1.11.0.zip", false)]
    [InlineData("https://exemple.invalid/FG-Transports-MiseAJour-1.11.0.zip", false)]
    [InlineData(null, false)]
    public void SEC003_on_ne_telecharge_que_depuis_la_page_des_versions(string? url, bool ok)
        => Assert.Equal(ok, MisesAJourEnLigne.UrlDeConfiance(url));

    [Fact]
    public async Task SEC003_un_fichier_modifie_n_est_pas_intact()
    {
        var f = Path.Combine(Path.GetTempPath(), "FG-Transports-MiseAJour-" + Guid.NewGuid().ToString("N") + ".zip");
        await File.WriteAllTextAsync(f, "version publiée");
        try
        {
            var empreinte = MisesAJourEnLigne.Empreinte(f);
            Assert.True(MisesAJourEnLigne.EstIntact(f, empreinte));
            Assert.False(MisesAJourEnLigne.EstIntact(f, null));
            await File.AppendAllTextAsync(f, " + ajout");
            Assert.False(MisesAJourEnLigne.EstIntact(f, empreinte));

            var v = new VersionPubliee("1.11.0", "", null, null, 0, "en ligne")
            {
                Empreintes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [Path.GetFileName(f)] = empreinte },
            };
            Assert.Equal(empreinte, v.EmpreintePour(f));
            Assert.Null(v.EmpreintePour("autre.zip"));
        }
        finally { File.Delete(f); }
    }
}
