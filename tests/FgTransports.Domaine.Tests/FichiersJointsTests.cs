using FgTransports.Domaine.Securite;

namespace FgTransports.Domaine.Tests;

public class FichiersJointsTests
{
    [Theory]
    [InlineData("facture.pdf", false)]
    [InlineData("CMR signée.JPG", false)]
    [InlineData("commande.xlsx", false)]
    [InlineData("mail client.msg", false)]
    [InlineData("sans extension", false)]
    [InlineData("facture.pdf.exe", true)]
    [InlineData("FACTURE.EXE", true)]
    [InlineData("script.ps1", true)]
    [InlineData("raccourci.lnk", true)]
    [InlineData("lettre.js", true)]
    [InlineData("piege.hta", true)]
    [InlineData("installe.msi", true)]
    [InlineData("astuce.exe.", true)]
    [InlineData("astuce.bat  ", true)]
    [InlineData(null, false)]
    public void Un_programme_est_reconnu(string? nom, bool executable)
        => Assert.Equal(executable, FichiersJoints.EstExecutable(nom));

    [Theory]
    [InlineData("facture.pdf", "facture.pdf")]
    [InlineData(@"..\..\Windows\facture.pdf", "facture.pdf")]
    [InlineData("../../etc/passwd", "passwd")]
    [InlineData("a:b?c*.pdf", "a_b_c_.pdf")]
    [InlineData("..", "document")]
    [InlineData("", "document")]
    [InlineData(null, "document")]
    public void Le_nom_de_la_copie_ne_contient_aucun_dossier(string? nom, string attendu)
        => Assert.Equal(attendu, FichiersJoints.NomSur(nom));

    [Fact]
    public void Un_document_est_toujours_lu_dans_le_dossier_des_documents()
    {
        var racine = Path.Combine(Path.GetTempPath(), "fgdocs");
        Assert.Equal(Path.Combine(racine, "2026", "12", "abc.pdf"), FichiersJoints.CheminDansRacine(racine, "2026/12/abc.pdf"));
        Assert.Null(FichiersJoints.CheminDansRacine(racine, "../secret.pdf"));
        Assert.Null(FichiersJoints.CheminDansRacine(racine, "2026/../../secret.pdf"));
        Assert.Null(FichiersJoints.CheminDansRacine(racine, "/etc/passwd"));
        Assert.Null(FichiersJoints.CheminDansRacine(racine, @"C:\Windows\notepad.exe"));
        Assert.Null(FichiersJoints.CheminDansRacine(racine, "2026//abc.pdf"));
        Assert.Null(FichiersJoints.CheminDansRacine(racine, ""));
        Assert.Null(FichiersJoints.CheminDansRacine("", "2026/12/abc.pdf"));
    }
}
