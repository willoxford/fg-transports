using FgTransports.Domaine.Texte;

namespace FgTransports.Domaine.Tests;

public class SaisieDateTests
{
    private static readonly DateTime Auj = new(2026, 12, 9);
    private static DateTime? L(string t) => SaisieDate.Interpreter(t, Auj);

    [Theory]
    [InlineData("10", 2026, 12, 10)]
    [InlineData("5", 2026, 12, 5)]
    [InlineData("1012", 2026, 12, 10)]
    [InlineData("503", 2026, 3, 5)]
    [InlineData("101226", 2026, 12, 10)]
    [InlineData("15012027", 2027, 1, 15)]
    [InlineData("10/12", 2026, 12, 10)]
    [InlineData("1/2/27", 2027, 2, 1)]
    [InlineData("01.02.2027", 2027, 2, 1)]
    [InlineData("1-2-2027", 2027, 2, 1)]
    [InlineData("10/12/2026", 2026, 12, 10)]
    [InlineData("a", 2026, 12, 9)]
    [InlineData("Aujourd'hui", 2026, 12, 9)]
    [InlineData("d", 2026, 12, 10)]
    [InlineData("demain", 2026, 12, 10)]
    [InlineData("h", 2026, 12, 8)]
    [InlineData("+3", 2026, 12, 12)]
    [InlineData("+30", 2027, 1, 8)]
    [InlineData("-2", 2026, 12, 7)]
    [InlineData("10 décembre 2026", 2026, 12, 10)]
    public void Saisies_comprises(string texte, int a, int m, int j) => Assert.Equal(new DateTime(a, m, j), L(texte));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("32")]
    [InlineData("3113")]
    [InlineData("31/02")]
    [InlineData("29/02/27")]
    [InlineData("12345")]
    [InlineData("bonjour")]
    [InlineData("10/12/202")]
    public void Saisies_refusees(string texte) => Assert.Null(L(texte));

    [Fact]
    public void Annee_bissextile() => Assert.Equal(new DateTime(2028, 2, 29), L("29/02/28"));
}
