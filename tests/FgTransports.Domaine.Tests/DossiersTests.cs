using FgTransports.Domaine.Dossiers;

namespace FgTransports.Domaine.Tests;

public class DossiersTests
{
    [Fact]
    public void Metrage_lineaire_3_palettes_80x120()
        => Assert.Equal(1.20m, CalculsDossier.MetrageLineaire([new LigneMarchandise(3, 0.40m)]));

    [Fact]
    public void Metrage_lineaire_plusieurs_lignes()
        => Assert.Equal(1.90m, CalculsDossier.MetrageLineaire([new LigneMarchandise(3, 0.40m), new LigneMarchandise(1, 0.50m), new LigneMarchandise(1, 0.20m)]));

    [Fact]
    public void Metrage_lineaire_arrondi_au_centieme()
        => Assert.Equal(0.67m, CalculsDossier.MetrageLineaire([new LigneMarchandise(1, 0.333m), new LigneMarchandise(1, 0.333m)]));

    [Theory]
    [InlineData(800.0, 1.20, 1200.0)]   // l'exemple Winfret : 1,20 ml → 1 200 kg
    [InlineData(1500.0, 1.20, 1500.0)]  // poids réel plus élevé
    [InlineData(null, 0.40, 400.0)]
    public void Poids_taxable(double? poids, double ml, double attendu)
        => Assert.Equal((decimal)attendu, CalculsDossier.PoidsTaxable(poids is null ? null : (decimal)poids, (decimal)ml, 1000m));

    [Fact]
    public void Co2_exemple_winfret()
        => Assert.Equal(44.5858m, CalculsDossier.Co2Kg(997m, 86m, 520m));

    [Fact]
    public void Co2_inconnu_sans_km_ou_poids()
    {
        Assert.Null(CalculsDossier.Co2Kg(null, 86m, 520m));
        Assert.Null(CalculsDossier.Co2Kg(997m, 86m, 0m));
    }

    [Fact]
    public void Marge_en_montant_et_en_pourcentage()
    {
        var m = CalculsDossier.MargeTotale([new LignePrix(1, 450m, 380m), new LignePrix(1, 25m, null), new LignePrix(2, 10.005m, null)]);
        Assert.Equal(495.01m, m.Vente);     // 450 + 25 + 2 × 10,005 = 20,01
        Assert.Equal(380m, m.Achat);
        Assert.Equal(115.01m, m.Montant);
        Assert.Equal(23.2m, m.Pourcentage);
    }

    [Fact]
    public void Marge_sans_vente()
        => Assert.Null(CalculsDossier.MargeTotale([new LignePrix(1, null, 100m)]).Pourcentage);

    private static EtatDossierPourAlertes Etat(bool facturable = true, decimal ca = 100, bool affEnl = false, bool affLiv = false,
        bool achat = true, bool refOblig = false, string? refEnl = "R1", bool pal = false, int? nb = null, bool adr = false,
        string? onu = null, bool donneur = true, bool onTruck = false, string? com = null)
        => new(facturable, ca, affEnl, affLiv, achat, refOblig, refEnl, pal, nb, adr, onu, donneur, onTruck, com);

    [Fact]
    public void Aucune_alerte_pour_un_dossier_complet() => Assert.Empty(AlertesDossier.Calculer(Etat()));

    [Fact]
    public void Alertes_discretes()
    {
        Assert.Contains("CA à 0 : aucun prix de vente saisi.", AlertesDossier.Calculer(Etat(ca: 0)));
        Assert.Empty(AlertesDossier.Calculer(Etat(facturable: false, ca: 0)));
        Assert.Contains("Dossier affrété sans prix d'achat.", AlertesDossier.Calculer(Etat(affLiv: true, achat: false)));
        Assert.Single(AlertesDossier.Calculer(Etat(refOblig: true, refEnl: "")));
        Assert.Single(AlertesDossier.Calculer(Etat(pal: true)));
        Assert.Single(AlertesDossier.Calculer(Etat(adr: true)));
        Assert.Single(AlertesDossier.Calculer(Etat(donneur: false)));
        Assert.Single(AlertesDossier.Calculer(Etat(onTruck: true)));
    }

    [Fact]
    public void Cle_de_trajet_normalisee_et_inverse()
    {
        var a = CleTrajet.Creer("fr", "33 210", "Mazères", null, "59810", "LESQUIN");
        var b = CleTrajet.Creer("FR", "33210", "MAZERES", "FR", "59810", "Lesquin");
        Assert.Equal(a, b);
        Assert.Equal(CleTrajet.Creer("FR", "59810", "Lesquin", "FR", "33210", "Mazères"), a.Inverse());
        Assert.False(CleTrajet.Creer("FR", "", "", "FR", "59810", "Lesquin").Complete);
    }
}

public class DossierIncompletTests
{
    private static SaisieDossier Complet(Func<SaisieDossier, SaisieDossier>? changer = null)
    {
        var d = new SaisieDossier(true, true, true, new DateTime(2026, 12, 10),
            [new MarchandiseDossier { Quantite = 2, EmballageId = 1 }], true, 150m)
            { Sens = true, Service = true, PoidsKg = 800m, Ml = 0.8m, DateLivraison = new DateTime(2026, 12, 11) };
        return changer is null ? d : changer(d);
    }

    [Fact]
    public void Rien_ne_manque_dans_un_dossier_complet() => Assert.Empty(DossierIncomplet.Manquants(Complet()));

    [Fact]
    public void Dossier_vide_liste_toutes_les_informations_obligatoires_et_le_prix_a_part()
    {
        var vide = new SaisieDossier(false, false, false, null, [new MarchandiseDossier()], true, 0m)
            { };
        // n°32 : tout ceci bloque l'enregistrement.
        Assert.Equal(["le sens", "le service", "le donneur d'ordre", "l'expéditeur", "le destinataire",
            "la marchandise (quantité et emballage)", "le poids", "le métrage", "la date d'enlèvement", "la date de livraison"],
            DossierIncomplet.Obligatoires(vide));
        // Le prix de vente est seulement signalé.
        Assert.Equal(["le prix de vente"], DossierIncomplet.AVerifier(vide));
    }

    [Fact]
    public void Poids_ou_metrage_a_zero_bloquent()
    {
        Assert.Equal(["le poids"], DossierIncomplet.Obligatoires(Complet(d => d with { PoidsKg = 0m })));
        Assert.Equal(["le métrage"], DossierIncomplet.Obligatoires(Complet(d => d with { Ml = 0m })));
        Assert.Empty(DossierIncomplet.Obligatoires(Complet(d => d with { ChiffreAffaires = 0 })));
    }

    [Fact]
    public void Marchandise_sans_emballage_ou_sans_quantite_ne_compte_pas()
    {
        Assert.Contains("la marchandise (quantité et emballage)",
            DossierIncomplet.Manquants(Complet(d => d with { Marchandises = [new MarchandiseDossier { Quantite = 3 }] })));
        Assert.Contains("la marchandise (quantité et emballage)",
            DossierIncomplet.Manquants(Complet(d => d with { Marchandises = [new MarchandiseDossier { Quantite = 0, EmballageId = 1 }] })));
        Assert.Empty(DossierIncomplet.Manquants(Complet(d => d with
            { Marchandises = [new MarchandiseDossier { Quantite = 0 }, new MarchandiseDossier { Quantite = 1, EmballageId = 4 }] })));
    }

    [Fact]
    public void Prix_de_vente_pas_demande_pour_un_dossier_non_facturable()
    {
        Assert.Equal(["le prix de vente"], DossierIncomplet.Manquants(Complet(d => d with { ChiffreAffaires = 0 })));
        Assert.Empty(DossierIncomplet.Manquants(Complet(d => d with { Facturable = false, ChiffreAffaires = 0 })));
    }
}
