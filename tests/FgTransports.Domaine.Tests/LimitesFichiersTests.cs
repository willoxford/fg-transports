using FgTransports.Domaine.Securite;
using Xunit;

namespace FgTransports.Domaine.Tests;

/// <summary>SEC-030 : tailles maximales des fichiers lus en entier (version 1.58.0).</summary>
public class LimitesFichiersTests
{
    [Fact]
    public void Un_fichier_reel_passe_un_fichier_enorme_est_refuse_avec_un_message_clair()
    {
        Assert.Null(LimitesFichiers.ControlerTaille("exporte1.xls", 25 * LimitesFichiers.Mo, LimitesFichiers.ImportOctets));
        Assert.Null(LimitesFichiers.ControlerTaille("limite.xls", LimitesFichiers.ImportOctets, LimitesFichiers.ImportOctets));
        var m = LimitesFichiers.ControlerTaille("enorme.pdf", 2_000 * LimitesFichiers.Mo + 1, LimitesFichiers.ScanPdfOctets);
        Assert.NotNull(m);
        Assert.Contains("enorme.pdf", m);
        Assert.Contains("2001 Mo", m);
        Assert.Contains("au plus 300 Mo", m);
    }

    [Fact]
    public void Un_pdf_de_trop_de_pages_est_refuse()
    {
        Assert.Null(LimitesFichiers.ControlerPages("cmr.pdf", 120));
        Assert.Null(LimitesFichiers.ControlerPages("cmr.pdf", LimitesFichiers.ScanPdfPages));
        Assert.Contains("1001 pages", LimitesFichiers.ControlerPages("cmr.pdf", 1001));
    }
}
