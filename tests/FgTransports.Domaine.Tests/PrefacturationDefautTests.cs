using FgTransports.Domaine.Dossiers;
using Xunit;

namespace FgTransports.Domaine.Tests;

public class PrefacturationDefautTests
{
    [Fact]
    public void Lignes_sans_prix_remplacables_par_celles_du_nouveau_donneur_d_ordre()
    {
        Assert.True(PrefacturationDefaut.Remplacable([]));
        Assert.True(PrefacturationDefaut.Remplacable([new PrefacturationDossier { ArticleId = 1 }, new PrefacturationDossier { ArticleId = 2, PrixVente = 0 }]));
    }

    [Fact]
    public void Un_prix_tape_n_est_jamais_efface()
    {
        Assert.False(PrefacturationDefaut.Remplacable([new PrefacturationDossier { ArticleId = 1 }, new PrefacturationDossier { ArticleId = 2, PrixVente = 120 }]));
        Assert.False(PrefacturationDefaut.Remplacable([new PrefacturationDossier { ArticleId = 1, PrixAchat = 80 }]));
        Assert.False(PrefacturationDefaut.Remplacable([new PrefacturationDossier { ArticleId = 1, HausseGasoilId = 4 }]));
    }

    [Fact]
    public void Trois_lignes_au_plus() => Assert.Equal(3, PrefacturationDefaut.Maximum);
}
