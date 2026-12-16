using FgTransports.Domaine.Systeme;
using Xunit;

namespace FgTransports.Domaine.Tests;

public class ExportDocumentsTests
{
    [Fact]
    public void Un_dossier_par_categorie_et_le_numero_devant()
        => Assert.Equal("CMR signée/D10676628 - scan.pdf", new ExportDocuments().Chemin("CMR signée", "D10676628", "scan.pdf"));

    [Fact]
    public void Deux_fichiers_de_meme_nom_ne_s_ecrasent_pas()
    {
        var e = new ExportDocuments();
        Assert.Equal("CMR/D1 - scan.pdf", e.Chemin("CMR", "D1", "scan.pdf"));
        Assert.Equal("CMR/D1 - scan (2).pdf", e.Chemin("CMR", "D1", "scan.pdf"));
        Assert.Equal("cmr/d1 - SCAN (3).pdf", e.Chemin("cmr", "d1", "SCAN.pdf"));   // Windows ne distingue pas les majuscules
    }

    [Fact]
    public void Noms_interdits_nettoyes_et_categorie_vide()
    {
        var c = new ExportDocuments().Chemin(null, "F/2026:12", "..\\..\\autre.pdf");
        Assert.Equal("Sans catégorie/F_2026_12 - autre.pdf", c);
        Assert.DoesNotContain("..", c);
    }
}
