using FgTransports.Domaine.Systeme;
using Xunit;

namespace FgTransports.Domaine.Tests;

public class OngletsPermanentsTests
{
    [Fact]
    public void Par_defaut_les_ecrans_de_tous_les_jours()
        => Assert.Equal(new[] { "A_FACTURER", "ACCUEIL", "DOSSIERS", "PLANNINGS", "TIERS" }, OngletsPermanents.Lire(null).Order());

    [Fact]
    public void Lecture_souple_et_accueil_toujours_garde()
        => Assert.Equal(new[] { "ACCUEIL", "DOSSIERS", "SUIVI_FACTURES" }, OngletsPermanents.Lire(" dossiers ; suivi-factures,DOSSIERS ").Order());
}
