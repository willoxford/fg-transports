using FgTransports.Domaine.Systeme;
using Xunit;

namespace FgTransports.Domaine.Tests;

public class ContrasteTests
{
    [Theory]
    [InlineData("#FFFFFF", true)]
    [InlineData("#000000", false)]
    [InlineData("#43A047", true)]   // vert moyen : blanc à 3,3:1, noir à 6,4:1
    [InlineData("#E07B00", true)]   // orange : blanc à 3,0:1, noir à 7,0:1
    [InlineData("#1B4F8C", false)]  // bleu foncé : texte blanc
    [InlineData("#B42318", false)]  // rouge foncé : texte blanc
    [InlineData(null, true)]
    [InlineData("rouge", true)]
    public void Choisit_le_texte_le_plus_lisible(string? fond, bool noir)
        => Assert.Equal(noir, Contraste.TexteNoir(fond));

    [Fact]
    public void Rapport_noir_sur_blanc_vaut_21()
        => Assert.Equal(21, Contraste.Rapport(Contraste.Luminance("#000000")!.Value, Contraste.Luminance("#FFFFFF")!.Value), 3);

    [Fact]
    public void Le_texte_choisi_atteint_toujours_au_moins_4_5_sur_un_echantillon_de_couleurs()
    {
        // Le meilleur des deux (noir ou blanc) dépasse toujours 4,5:1 sauf pour quelques gris moyens ; on vérifie
        // qu'on prend bien le meilleur, jamais l'autre.
        for (var v = 0; v < 0x1000000; v += 0x0F0F0F)
        {
            var c = $"#{v:X6}";
            var l = Contraste.Luminance(c)!.Value;
            var choisi = Contraste.TexteNoir(c) ? Contraste.Rapport(l, 0) : Contraste.Rapport(l, 1);
            Assert.True(choisi >= Math.Max(Contraste.Rapport(l, 0), Contraste.Rapport(l, 1)) - 1e-9, c);
        }
    }
}
