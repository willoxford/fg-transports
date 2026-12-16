using System.IO.Compression;
using Dapper;
using FgTransports.Donnees.Depots;
using Npgsql;

namespace FgTransports.Donnees.Tests;

/// <summary>Nouveautés de Winfret V.6 reprises (migration 0056) : n°06, n°09, n°13, n°14.</summary>
[Collection("base")]
public class NouveautesWinfretV6Tests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    [Fact]
    public async Task Confirme_par_la_derniere_confirmation_envoyee_pas_un_apercu()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var d = await Livre(e, await Tiers(e, "W6CONF" + Hasard()), 100);
        var imp = new DepotImpressions(e);
        Assert.Null((await e.Dossiers().LireLigneAsync(d.Id))!.ConfirmationPar);
        await imp.NoterAsync("dossiers", d.Id, "CONFIRMATION", "APERCU");
        Assert.Null((await e.Dossiers().LireLigneAsync(d.Id))!.ConfirmationPar);
        await imp.NoterAsync("dossiers", d.Id, "CMR", "IMPRESSION", "x", 1);
        Assert.Null((await e.Dossiers().LireLigneAsync(d.Id))!.ConfirmationPar);
        await imp.NoterAsync("dossiers", d.Id, "CONFIRMATION", "MAIL", destinataire: "st@exemple.fr");
        var l = (await e.Dossiers().LireLigneAsync(d.Id))!;
        Assert.Equal(e.Session.Login, l.ConfirmationPar);
        Assert.Contains("Dernière confirmation", l.ConfirmationInfo);
    }

    [Fact]
    public void Parametres_de_telephonie_presents()
    {
        Assert.Equal("oui", Valeur<string>("select valeur from fg.parametres where cle = 'telephonie.actif'"));
        Assert.Contains("{numero}", Valeur<string>("select valeur from fg.parametres where cle = 'telephonie.lien'"));
    }

    [Fact]
    public async Task Fiche_tiers_dematerialisation_et_controle_des_siren()
    {
        await using var e = await bdd.ConnecterAsync("compta");
        var faux = await Tiers(e, "W6SF" + Hasard());
        var juste = await Tiers(e, "W6SJ" + Hasard());
        var hors = await Tiers(e, "W6SH" + Hasard());
        Executer("update fg.tiers set est_donneur_ordre = true, pays_code = 'FR', siren = '347574858', tva_intra = null where id = @faux", new { faux });
        Executer("update fg.tiers set est_donneur_ordre = true, pays_code = 'FR', siren = '347574857', tva_intra = null where id = @juste", new { juste });

        var depot = new DepotTiers(e);
        var f = (await depot.LireAsync(hors))!;
        f.EstDonneurOrdre = true; f.PaysCode = "FR"; f.Siren = null; f.TvaIntra = null;
        f.HorsReforme = true; f.HorsReformeMotif = "Particulier"; f.DematAdresseVente = "  ";
        await depot.ModifierAsync(f);
        var relu = (await depot.LireAsync(hors))!;
        Assert.True(relu.HorsReforme);
        Assert.Equal("Particulier", relu.HorsReformeMotif);

        var anomalies = await depot.AnomaliesSirenAsync();
        Assert.Contains(anomalies, a => a.Id == faux && a.Anomalie == "SIREN faux (clé de contrôle)");
        Assert.DoesNotContain(anomalies, a => a.Id == juste || a.Id == hors);

        // Notre propre adresse électronique de facturation, agence par agence (Paramètres › Agences).
        Assert.Equal(1, Valeur<int>("select count(*) from information_schema.columns where table_schema = 'fg' and table_name = 'agences' and column_name = 'adresse_facturation_electronique'"));
    }

    [Fact]
    public async Task Export_des_documents_droit_et_journal()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var refus = await Assert.ThrowsAnyAsync<Exception>(() =>
            e.AvecConnexionAsync(c => c.ExecuteAsync("select fg.noter_export_documents(current_date, current_date, 1, '{}'::jsonb)")));
        Assert.Contains("droit", refus.Message);

        await using var c = await bdd.ConnecterAsync("compta");
        var periode = await Assert.ThrowsAnyAsync<Exception>(() =>
            c.AvecConnexionAsync(x => x.ExecuteAsync("select fg.noter_export_documents(current_date, current_date - 1, 1, '{}'::jsonb)")));
        Assert.Contains("période", periode.Message);
    }

    [Fact]
    public async Task Export_des_documents_dans_un_zip()
    {
        var dossierDocs = Path.Combine(Path.GetTempPath(), "fgdocs_" + Guid.NewGuid().ToString("N"));
        await using (var sa = new NpgsqlConnection(bdd.ChaineAdmin))
            await sa.ExecuteAsync("update fg.parametres set valeur = @dossierDocs where cle = 'documents.dossier'", new { dossierDocs });
        var fichier = Path.Combine(Path.GetTempPath(), "cmr-" + Guid.NewGuid().ToString("N") + ".pdf");
        var zip = Path.Combine(Path.GetTempPath(), "export-" + Guid.NewGuid().ToString("N") + ".zip");
        await File.WriteAllTextAsync(fichier, "%PDF export");
        try
        {
            await using var e = await bdd.ConnecterAsync("exploit");
            var d = await Livre(e, await Tiers(e, "W6EXP" + Hasard()), 100);
            var cmr = await Id(e, "select id from fg.categories_documents where code = 'CMR_SIGNEE'");
            await new DepotDocuments(e).JoindreAsync("dossiers", d.Id, fichier, cmr);
            var numero = d.Numero;

            await using var c = await bdd.ConnecterAsync("compta");
            var export = new DepotExportDocuments(c);
            // La base compte les jours à l'heure de Paris : entre minuit à Paris et minuit UTC, « aujourd'hui » diffère.
            var aujourdhui = TimeZoneInfo.ConvertTime(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Europe/Paris")).Date;
            var demande = new DemandeExport(aujourdhui, aujourdhui, false, [cmr], false);
            Assert.Contains(await export.DocumentsAsync(demande), x => x.Rattachement == numero);
            // Sur la date du dossier : il est livré aujourd'hui ou avant ; une période dans le futur ne le prend pas.
            Assert.DoesNotContain(await export.DocumentsAsync(demande with { Du = aujourdhui.AddYears(5), Au = aujourdhui.AddYears(5), SurDateDuDossier = true }),
                x => x.Rattachement == numero);

            var avant = Valeur<long>("select count(*) from fg.journal where objet_type = 'documents' and operation = 'EXPORT'");
            var bilan = await export.ExporterAsync(demande, zip);
            Assert.True(bilan.Fichiers >= 1);
            using (var a = ZipFile.OpenRead(zip))
                Assert.Contains(a.Entries, x => x.FullName.Contains(numero) && x.FullName.EndsWith(Path.GetFileName(fichier)));
            Assert.Equal(avant + 1, Valeur<long>("select count(*) from fg.journal where objet_type = 'documents' and operation = 'EXPORT'"));

            await Assert.ThrowsAsync<ErreurMetier>(() => export.ExporterAsync(demande with { Du = aujourdhui.AddYears(5), Au = aujourdhui.AddYears(5) }, zip));
        }
        finally
        {
            File.Delete(fichier);
            File.Delete(zip);
            try { Directory.Delete(dossierDocs, true); } catch (IOException) { }
        }
    }
}
