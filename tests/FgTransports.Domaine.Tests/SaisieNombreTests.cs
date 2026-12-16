using FgTransports.Domaine.Ecrans;
using Xunit;

namespace FgTransports.Domaine.Tests;

public class SaisieNombreTests
{
    [Theory]
    [InlineData(typeof(decimal), true)]
    [InlineData(typeof(decimal?), true)]
    [InlineData(typeof(double), true)]
    [InlineData(typeof(float?), true)]
    [InlineData(typeof(int), false)]
    [InlineData(typeof(string), false)]
    [InlineData(null, false)]
    public void Seuls_les_nombres_a_virgule_sont_concernes(Type? type, bool attendu)
        => Assert.Equal(attendu, SaisieNombre.EstAVirgule(type));

    [Theory]
    [InlineData("0.40", "0,40")]
    [InlineData(".", ",")]
    [InlineData("12,5", "12,5")]
    public void Le_point_devient_une_virgule(string tape, string attendu)
        => Assert.Equal(attendu, SaisieNombre.Normaliser(tape));
}
