using FgTransports.Donnees;
using Npgsql;
using Xunit;

namespace FgTransports.Donnees.Tests;

/// <summary>
/// Audit complet du 16/12/2026 : un message clair pour l'utilisateur, les détails techniques dans le journal du poste.
/// </summary>
public class FiabiliteErreursTests : IDisposable
{
    private readonly string _dossier = Path.Combine(Path.GetTempPath(), "fg-journal-" + Guid.NewGuid().ToString("N"));
    private readonly string _ancien = JournalTechnique.Dossier;

    public FiabiliteErreursTests() => JournalTechnique.Dossier = _dossier;

    public void Dispose()
    {
        JournalTechnique.Dossier = _ancien;
        if (Directory.Exists(_dossier)) Directory.Delete(_dossier, true);
    }

    [Fact]
    public void Connexion_perdue_pendant_une_operation_donne_un_message_clair_et_note_le_detail()
    {
        var e = Assert.IsType<ErreurMetier>(TraductionErreurs.Traduire(new NpgsqlException("Exception while reading from stream")));
        Assert.Equal("RESEAU", e.Code);
        Assert.DoesNotContain("stream", e.Message);
        Assert.Contains("stream", File.ReadAllText(JournalTechnique.FichierDuMois(DateTime.Now)));
    }

    [Theory]
    [InlineData("40001")]
    [InlineData("40P01")]
    [InlineData("55P03")]
    public void Operations_simultanees_annulees_par_la_base_donnent_un_message_clair(string etat)
    {
        var e = Assert.IsType<ErreurMetier>(TraductionErreurs.Traduire(new PostgresException("could not serialize access", "ERROR", "ERROR", etat)));
        Assert.Contains("collègue", e.Message);
        Assert.DoesNotContain("serialize", e.Message);
    }

    [Fact]
    public void Controle_refuse_sans_nom_technique_a_l_ecran()
    {
        var e = Assert.IsType<ErreurMetier>(TraductionErreurs.Traduire(
            new PostgresException("new row violates check constraint", "ERROR", "ERROR", "23514", constraintName: "dossiers_poids_check")));
        Assert.DoesNotContain("dossiers_poids_check", e.Message);
    }

    [Fact]
    public void Erreur_metier_FG_passe_telle_quelle()
    {
        var e = Assert.IsType<ErreurMetier>(TraductionErreurs.Traduire(new PostgresException("Le dossier est archivé.", "ERROR", "ERROR", "FG013")));
        Assert.Equal("Le dossier est archivé.", e.Message);
    }

    [Fact]
    public void Journal_garde_six_mois_et_ne_bloque_jamais()
    {
        var maintenant = new DateTime(2026, 12, 16);
        for (var m = 8; m >= 0; m--) JournalTechnique.Noter("essai", null, maintenant.AddMonths(-m));
        var fichiers = Directory.GetFiles(_dossier).Select(Path.GetFileName).Order().ToList();
        Assert.Equal(JournalTechnique.MoisGardes, fichiers.Count);
        Assert.Equal("client-2026-07.log", fichiers[0]);

        JournalTechnique.Dossier = "\0interdit";   // chemin impossible : aucune erreur ne remonte
        JournalTechnique.Noter("essai", new InvalidOperationException("x"));
    }
}
