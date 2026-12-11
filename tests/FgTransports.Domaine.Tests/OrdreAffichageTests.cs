using FgTransports.Domaine.Systeme;
using Xunit;

namespace FgTransports.Domaine.Tests;

public class OrdreAffichageTests
{
    private static readonly string[] Plannings = ["01", "02", "03", "04", "05"];

    [Fact]
    public void Sans_preference_l_ordre_d_origine_est_garde()
        => Assert.Equal(Plannings, OrdreAffichage.Trier(Plannings, x => x, []));

    [Fact]
    public void L_ordre_glisse_par_l_utilisateur_est_respecte()
        => Assert.Equal(["03", "01", "02", "04", "05"], OrdreAffichage.Trier(Plannings, x => x, ["03", "01", "02", "04", "05"]));

    [Fact]
    public void Un_nouveau_planning_se_met_a_la_fin_et_un_planning_supprime_est_ignore()
        => Assert.Equal(["02", "01", "03", "04", "05"], OrdreAffichage.Trier(Plannings, x => x, ["02", "99", "01", "02"]));
}
