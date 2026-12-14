using FgTransports.Domaine.Dossiers;

namespace FgTransports.Domaine.Tests;

/// <summary>1.31.0 — retours de test de Ludovic (carnet du 14/12/2026).</summary>
public class RetoursDeTestTests
{
    // ------------------------------------------------------------ n°5 : métrage sans case « saisi à la main »

    [Fact]
    public void Le_metrage_est_calcule_d_apres_les_emballages_meme_si_un_autre_a_ete_tape()
    {
        var (ml, force) = CalculsDossier.MetrageSaisi([new LigneMarchandise(3, 0.40m), new LigneMarchandise(2, 0.60m)], 9m);
        Assert.Equal(2.40m, ml);
        Assert.False(force);
    }

    [Fact]
    public void Sans_metrage_d_emballage_le_metrage_tape_est_garde()
    {
        Assert.Equal((5.5m, true), CalculsDossier.MetrageSaisi([new LigneMarchandise(4, 0m)], 5.5m));
        Assert.Equal((0m, false), CalculsDossier.MetrageSaisi([new LigneMarchandise(4, 0m)], 0m));
        Assert.Equal((0m, false), CalculsDossier.MetrageSaisi([], 0m));
    }

    // ------------------------------------------------------------ n°4 : description des marchandises de l'expéditeur

    [Fact]
    public void Une_nouvelle_ligne_reprend_la_description_de_l_expediteur()
    {
        Assert.Equal("BOISSONS", DescriptionMarchandises.NouvelleLigne(" BOISSONS ").Description);
        Assert.Null(DescriptionMarchandises.NouvelleLigne("  ").Description);
        Assert.Equal(1, DescriptionMarchandises.NouvelleLigne(null).Quantite);
    }

    [Fact]
    public void Changer_d_expediteur_remplit_les_lignes_vides_sans_toucher_au_texte_tape()
    {
        var vide = new MarchandiseDossier();
        var tapee = new MarchandiseDossier { Description = "PIECES MOTEUR" };
        var ancienneDefaut = new MarchandiseDossier { Description = "BOISSONS" };
        var n = DescriptionMarchandises.Appliquer([vide, tapee, ancienneDefaut], "BOISSONS", "EMBALLAGES CARTON");
        Assert.Equal(2, n);
        Assert.Equal("EMBALLAGES CARTON", vide.Description);
        Assert.Equal("PIECES MOTEUR", tapee.Description);
        Assert.Equal("EMBALLAGES CARTON", ancienneDefaut.Description);
    }

    [Fact]
    public void Un_expediteur_sans_description_efface_seulement_celle_de_l_ancien()
    {
        var ancienneDefaut = new MarchandiseDossier { Description = "BOISSONS" };
        var tapee = new MarchandiseDossier { Description = "PALETTES" };
        Assert.Equal(1, DescriptionMarchandises.Appliquer([ancienneDefaut, tapee], "BOISSONS", null));
        Assert.Null(ancienneDefaut.Description);
        Assert.Equal("PALETTES", tapee.Description);
        Assert.Equal(0, DescriptionMarchandises.Appliquer([new MarchandiseDossier()], null, null));
    }

    // ------------------------------------------------------------ n°12 : dates de groupage sans heure

    [Fact]
    public void Un_nouveau_groupage_part_aujourd_hui_et_arrive_demain()
    {
        var (depart, arrivee) = DatesGroupage.ParDefaut(new DateTime(2026, 12, 31, 16, 45, 0));
        Assert.Equal(new DateTime(2026, 12, 31), depart);
        Assert.Equal(new DateTime(2027, 1, 1), arrivee);
    }

    [Fact]
    public void Un_jour_enregistre_se_relit_au_meme_jour_sans_heure()
    {
        var jour = new DateTime(2026, 12, 15, 9, 30, 0);
        var stocke = DatesGroupage.VersStockage(jour);
        Assert.Equal(DateTimeKind.Utc, stocke!.Value.Kind);
        Assert.Equal(new DateTime(2026, 12, 15), DatesGroupage.VersJour(stocke));
        Assert.Equal(new DateTime(2026, 12, 15), DatesGroupage.VersJour(DateTime.SpecifyKind(stocke.Value, DateTimeKind.Unspecified)));
        Assert.Null(DatesGroupage.VersStockage(null));
        Assert.Null(DatesGroupage.VersJour(null));
    }
}
