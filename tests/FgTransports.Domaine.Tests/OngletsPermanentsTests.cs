using FgTransports.Domaine.Systeme;
using Xunit;

namespace FgTransports.Domaine.Tests;

public class OngletsPermanentsTests
{
    [Fact]
    public void Code_du_droit_d_un_onglet()
    {
        Assert.Equal("onglet.a_facturer", OngletsPermanents.Droit("A_FACTURER"));
        Assert.Equal("onglet.suivi_factures", OngletsPermanents.Droit(" suivi-factures "));
    }

    [Fact]
    public void Onglets_selon_les_droits_du_type_de_compte_l_accueil_toujours()
    {
        var droits = new HashSet<string> { "onglet.dossiers", "onglet.tiers" };
        Assert.True(OngletsPermanents.Affiche("DOSSIERS", droits.Contains));
        Assert.False(OngletsPermanents.Affiche("GROUPAGES", droits.Contains));
        Assert.True(OngletsPermanents.Affiche("ACCUEIL", _ => false));
    }
}
