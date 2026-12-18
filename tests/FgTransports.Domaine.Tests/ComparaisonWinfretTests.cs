using FgTransports.Domaine.Dossiers;
using Xunit;

namespace FgTransports.Domaine.Tests;

/// <summary>
/// Cas de référence relevés dans Winfret (documents fournis et exports de la liste des dossiers, montants anonymes) :
/// FG Transports doit donner le même résultat. Voir docs/plan-tests-et-retour-arriere.md, niveau 1.
/// Le 18/12/2026, les mêmes règles appliquées aux 92 072 dossiers des exports réels ont donné 0 écart.
/// </summary>
public class ComparaisonWinfretTests
{
    // Marge de Winfret (colonne « Marge ») = CA − Coût, y compris pour une ligne négative (dossier d'avoir).
    [Theory]
    [InlineData(420.50, 210.00, 210.50)]
    [InlineData(74.75, 80.00, -5.25)]
    [InlineData(-850.00, 0.00, -850.00)]
    [InlineData(-126.00, -160.00, 34.00)]
    [InlineData(0.00, 0.00, 0.00)]
    public void Marge_comme_Winfret(double ca, double cout, double marge)
        => Assert.Equal((decimal)marge, CalculsDossier.MargeTotale([new LignePrix(1, (decimal)ca, (decimal)cout)]).Montant);

    // Mètres linéaires de Winfret (colonne « MetreL ») : nombre de palettes × métrage de l'emballage.
    [Theory]
    [InlineData(1, 0.40, 0.40)]
    [InlineData(3, 0.40, 1.20)]
    [InlineData(33, 0.40, 13.20)]   // camion complet de palettes 80x120
    [InlineData(2, 0.50, 1.00)]     // palettes 100x120
    [InlineData(4, 0.60, 2.40)]     // palettes 120x120
    public void Metres_lineaires_comme_Winfret(int palettes, double mlUnitaire, double ml)
        => Assert.Equal((decimal)ml, CalculsDossier.MetrageLineaire([new LigneMarchandise(palettes, (decimal)mlUnitaire)]));

    // Poids taxable de Winfret : 1,20 ml → 1 200 kg (1 000 kg par ml), ou le poids réel s'il est plus lourd.
    [Theory]
    [InlineData(800.0, 1.20, 1200.0)]
    [InlineData(1500.0, 1.20, 1500.0)]
    [InlineData(null, 13.20, 13200.0)]
    public void Poids_taxable_comme_Winfret(double? poids, double ml, double taxable)
        => Assert.Equal((decimal)taxable, CalculsDossier.PoidsTaxable(poids is null ? null : (decimal)poids, (decimal)ml, 1000m));

    // CO2 de Winfret : 997 km, indice 86, lot de 520 kg → 44,5858 kg.
    [Fact]
    public void Co2_comme_Winfret() => Assert.Equal(44.5858m, CalculsDossier.Co2Kg(997m, 86m, 520m));
}
