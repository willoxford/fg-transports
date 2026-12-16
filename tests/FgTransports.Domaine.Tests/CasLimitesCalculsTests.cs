using FgTransports.Domaine.Dossiers;
using FgTransports.Domaine.Facturation;
using FgTransports.Domaine.Gasoil;
using FgTransports.Domaine.Tarifs;
using FgTransports.Domaine.Texte;
using FgTransports.Domaine.Tiers;
using Xunit;

namespace FgTransports.Domaine.Tests;

/// <summary>
/// Cas limites des calculs importants (audit complet du 16/12/2026) :
/// champ vide, zéro, valeur négative, très grand nombre, caractères spéciaux.
/// </summary>
public class CasLimitesCalculsTests
{
    // ---------- TVA d'une facture ----------

    [Fact]
    public void Tva_facture_sans_ligne_donne_une_liste_vide()
        => Assert.Empty(RegleFacturation.Tva([]));

    [Fact]
    public void Tva_lignes_a_zero_donne_zero()
    {
        var t = Assert.Single(RegleFacturation.Tva([(0m, 20m), (0m, 20m)]));
        Assert.Equal((20m, 0m, 0m), t);
    }

    [Fact]
    public void Tva_avoir_negatif_arrondi_symetrique_de_la_facture()
    {
        // 10,025 × 20 % = 2,005 → 2,01 ; l'avoir de -10,025 doit donner exactement l'opposé, -2,01.
        var facture = Assert.Single(RegleFacturation.Tva([(10.025m, 20m)]));
        var avoir = Assert.Single(RegleFacturation.Tva([(-10.025m, 20m)]));
        Assert.Equal(2.01m, facture.Montant);
        Assert.Equal(-facture.Montant, avoir.Montant);
    }

    [Fact]
    public void Tva_calculee_sur_la_somme_et_non_ligne_par_ligne()
    {
        // 3 lignes de 0,05 € : 0,01 × 3 ligne par ligne = 0,03, mais 0,15 × 20 % = 0,03 aussi ; 3 × 0,025 → 0,075 × 20 % = 0,015 → 0,02.
        var t = Assert.Single(RegleFacturation.Tva([(0.025m, 20m), (0.025m, 20m), (0.025m, 20m)]));
        Assert.Equal(0.02m, t.Montant);
    }

    [Fact]
    public void Tva_tres_grand_montant_reste_exacte_au_centime()
    {
        var t = Assert.Single(RegleFacturation.Tva([(999_999_999.99m, 20m), (0.01m, 20m)]));
        Assert.Equal(1_000_000_000m, t.Base);
        Assert.Equal(200_000_000m, t.Montant);
    }

    [Fact]
    public void Tva_plusieurs_taux_tries_du_plus_fort_au_plus_faible()
    {
        var t = RegleFacturation.Tva([(100m, 0m), (100m, 20m), (100m, 5.5m)]);
        Assert.Equal([20m, 5.5m, 0m], t.Select(x => x.Taux));
        Assert.Equal(5.50m, t[1].Montant);
    }

    // ---------- TVA proposée sur une facture fournisseur ----------

    [Theory]
    [InlineData("FRANCE", 0, 0)]
    [InlineData("FRANCE", -100, -20)]
    [InlineData("FRANCE", 0.025, 0.01)]
    [InlineData("UE", 1000, 0)]
    [InlineData("HORS_UE", 1000, 0)]
    [InlineData("", 1000, 0)]
    public void Tva_proposee_cas_limites(string regime, double ht, double attendu)
        => Assert.Equal((decimal)attendu, RegleFournisseurs.TvaProposee(regime, (decimal)ht));

    // ---------- Échéance ----------

    [Fact]
    public void Echeance_a_reception_est_le_jour_meme()
        => Assert.Equal(new DateTime(2026, 12, 16), RegleFacturation.Echeance(new DateTime(2026, 12, 16, 15, 30, 0), 0, false));

    [Fact]
    public void Echeance_fin_de_mois_un_31_janvier_tombe_fin_mars()
        => Assert.Equal(new DateTime(2027, 3, 31), RegleFacturation.Echeance(new DateTime(2027, 1, 31), 30, true));

    [Fact]
    public void Echeance_fin_de_mois_en_fevrier_bissextile()
        => Assert.Equal(new DateTime(2028, 2, 29), RegleFacturation.Echeance(new DateTime(2028, 1, 31), 1, true));

    [Fact]
    public void Echeance_qui_change_d_annee()
        => Assert.Equal(new DateTime(2027, 1, 15), RegleFacturation.Echeance(new DateTime(2026, 12, 16), 30, false));

    // ---------- Hausse gasoil ----------

    [Theory]
    [InlineData(0, 5, 0)]
    [InlineData(100, 0, 0)]
    [InlineData(100, -2.5, -2.5)]
    [InlineData(33.33, 3.3, 1.1)]
    [InlineData(10_000_000, 12.345, 1_234_500)]
    public void Hausse_gasoil_cas_limites(double baseHt, double pourcentage, double attendu)
        => Assert.Equal((decimal)attendu, HausseGasoil.Montant((decimal)baseHt, (decimal)pourcentage));

    // ---------- Dossier : poids taxable, CO2, palettes ----------

    [Fact]
    public void Poids_taxable_sans_poids_ni_metrage_vaut_zero()
        => Assert.Equal(0m, CalculsDossier.PoidsTaxable(null, 0m, 1000m));

    [Fact]
    public void Poids_taxable_garde_le_plus_eleve()
    {
        Assert.Equal(1200m, CalculsDossier.PoidsTaxable(500m, 1.2m, 1000m));
        Assert.Equal(25_000m, CalculsDossier.PoidsTaxable(25_000m, 13.6m, 1000m));
        Assert.Equal(13_600m, CalculsDossier.PoidsTaxable(null, 13.6m, 1000m));
    }

    [Theory]
    [InlineData(null, 86.0, 520.0)]
    [InlineData(997.0, null, 520.0)]
    [InlineData(997.0, 86.0, null)]
    [InlineData(0.0, 86.0, 520.0)]
    [InlineData(-10.0, 86.0, 520.0)]
    [InlineData(997.0, 86.0, -1.0)]
    public void Co2_sans_donnee_ou_negatif_n_est_pas_calcule(double? km, double? indice, double? poids)
        => Assert.Null(CalculsDossier.Co2Kg((decimal?)km, (decimal?)indice, (decimal?)poids));

    [Fact]
    public void Nombre_de_palettes_cas_limites()
    {
        Assert.Equal(0, GrilleTarifaire.NombrePalettes([]));
        Assert.Equal(0, GrilleTarifaire.NombrePalettes([(0m, 1m), (-3m, 1m)]));
        Assert.Equal(1, GrilleTarifaire.NombrePalettes([(0.1m, 1m)]));
        Assert.Equal(33, GrilleTarifaire.NombrePalettes([(66m, 0.5m)]));
        Assert.Equal(100_000, GrilleTarifaire.NombrePalettes([(100_000m, 1m)]));
    }

    // ---------- Prix tapé ou lu dans un tableau ----------

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("abc", null)]
    [InlineData("-5", null)]
    [InlineData("0", 0.0)]
    [InlineData("78,50", 78.5)]
    [InlineData("78.5", 78.5)]
    [InlineData("1 250,00 €", 1250.0)]
    [InlineData("1.250,00", 1250.0)]
    [InlineData("12,345", 12.35)]
    [InlineData("1e5", null)]
    [InlineData("99999999999999999999999999999999", null)]
    [InlineData("12;DROP TABLE", null)]
    public void Lire_prix_cas_limites(string? texte, double? attendu)
        => Assert.Equal(attendu is null ? null : (decimal)attendu.Value, GrilleTarifaire.LirePrix(texte));

    // ---------- Date tapée ----------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("31/02/2026")]
    [InlineData("32/01")]
    [InlineData("<script>")]
    public void Date_invalide_n_est_pas_interpretee(string? texte)
        => Assert.Null(SaisieDate.Interpreter(texte, new DateTime(2026, 12, 16)));

    // ---------- Code tiers ----------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("DUP ONT")]
    [InlineData("DUPONT'33")]
    [InlineData("DÉPÔT")]
    [InlineData("dupont")]
    [InlineData("🚚TRANS")]
    [InlineData("A;DROP")]
    public void Code_tiers_refuse_vide_et_caracteres_speciaux(string? code)
        => Assert.NotNull(GenerateurCodeTiers.VerifierCodeSaisi(code));

    [Fact]
    public void Code_tiers_trop_long_refuse()
        => Assert.NotNull(GenerateurCodeTiers.VerifierCodeSaisi(new string('A', 500)));

    [Theory]
    [InlineData("Dépôt d'Évry 33", "DEPOTDEVRY33")]
    [InlineData("🚚 trans-sud_2", "TRANS-SUD_2")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Code_tiers_mis_en_forme(string? saisi, string attendu)
        => Assert.Equal(attendu, GenerateurCodeTiers.MettreEnForme(saisi));
}
