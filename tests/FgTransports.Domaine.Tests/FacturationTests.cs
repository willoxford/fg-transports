using System.Text;
using FgTransports.Documents;
using FgTransports.Domaine.Facturation;

namespace FgTransports.Domaine.Tests;

public class FacturationTests
{
    [Theory]
    [InlineData(null, "FR", false, null, "FRANCE")]
    [InlineData(null, "BE", true, "BE0123456789", "UE")]        // client pro de l'UE : autoliquidation
    [InlineData(null, "BE", true, null, "FRANCE")]              // UE sans n° de TVA : particulier, TVA française
    [InlineData(null, "CH", false, "CHE123", "HORS_UE")]
    [InlineData("FRANCE", "BE", true, "BE0123456789", "FRANCE")] // choix forcé sur la fiche
    public void Regime_de_TVA_deduit_du_client(string? fiche, string pays, bool ue, string? tva, string attendu)
        => Assert.Equal(attendu, RegleFacturation.RegimeTva(fiche, pays, ue, tva));

    [Fact]
    public void Echeance_a_reception_ou_a_delai()
    {
        var d = new DateTime(2026, 12, 8);
        Assert.Equal(d, RegleFacturation.Echeance(d, 0, false));
        Assert.Equal(new DateTime(2027, 1, 7), RegleFacturation.Echeance(d, 30, false));
        Assert.Equal(new DateTime(2027, 1, 31), RegleFacturation.Echeance(d, 30, true));
    }

    [Fact]
    public void TVA_arrondie_par_taux_sur_la_somme_des_bases()
    {
        var t = RegleFacturation.Tva([(10.05m, 20m), (10.05m, 20m), (100m, 0m)]);
        Assert.Equal(2, t.Count);
        Assert.Equal((20m, 20.10m, 4.02m), t[0]);
        Assert.Equal((0m, 100m, 0m), t[1]);
        // 0,125 → 0,13 (demi vers le haut, pas l'arrondi « du banquier »)
        Assert.Equal(0.13m, RegleFacturation.Tva([(0.625m, 20m)])[0].Montant);
    }

    private static readonly EtapeRecouvrement[] Etapes =
    [
        new(1, "RELANCE1", "Relance 1", 10, 7, "Relance n° 1", "Texte 1", true),
        new(2, "RELANCE2", "Relance 2", 20, 15, "Relance n° 2", "Texte 2", true),
        new(3, "RELANCE3", "Relance 3", 30, 30, "Relance n° 3", "Texte 3", false),     // désactivée : sautée
        new(4, "MISE_EN_DEMEURE", "Mise en demeure", 40, 45, "Mise en demeure", "Texte 4", true),
        new(5, "HUISSIER", "Huissier", 50, null, null, null, true),                   // sans délai : notée à la main
    ];

    [Fact]
    public void Etapes_de_recouvrement_dans_l_ordre_regle_apres_l_echeance()
    {
        var ech = new DateTime(2026, 11, 1);
        var o = Recouvrement.Ordonner(Enumerable.Reverse(Etapes));
        Assert.Equal(["RELANCE1", "RELANCE2", "MISE_EN_DEMEURE", "HUISSIER"], o.Select(e => e.Code));
        var aucune = new Dictionary<long, DateTime>();
        Assert.Null(Recouvrement.Due(ech, 100, o, aucune, ech.AddDays(6)));
        Assert.Equal("RELANCE1", Recouvrement.Due(ech, 100, o, aucune, ech.AddDays(7))?.Code);
        Assert.Equal("RELANCE1", Recouvrement.Due(ech, 100, o, aucune, ech.AddDays(60))?.Code);   // en retard : d'abord la 1
        var une = new Dictionary<long, DateTime> { [1] = ech.AddDays(7) };
        Assert.Null(Recouvrement.Due(ech, 100, o, une, ech.AddDays(14)));
        Assert.Equal("RELANCE2", Recouvrement.Due(ech, 100, o, une, ech.AddDays(15))?.Code);
        var deux = new Dictionary<long, DateTime> { [1] = ech, [2] = ech };
        Assert.Equal("MISE_EN_DEMEURE", Recouvrement.Due(ech, 100, o, deux, ech.AddDays(45))?.Code);   // la 3 désactivée est sautée
        var demeure = new Dictionary<long, DateTime> { [1] = ech, [2] = ech, [4] = ech };
        Assert.Null(Recouvrement.Due(ech, 100, o, demeure, ech.AddDays(400)));        // huissier : jamais proposé tout seul
        Assert.Equal("Mise en demeure", Recouvrement.Derniere(o, demeure)?.Libelle);
        Assert.Null(Recouvrement.Due(ech, 0, o, aucune, ech.AddDays(400)));           // réglée : jamais relancée
        var sautee = new Dictionary<long, DateTime> { [4] = ech };                     // étape notée à la main sans les précédentes
        Assert.Null(Recouvrement.Due(ech, 100, o, sautee, ech.AddDays(400)));
    }

    [Theory]
    [InlineData("08:00", 8, 0)]
    [InlineData("7h30", 7, 30)]
    [InlineData(" 9:05 ", 9, 5)]
    [InlineData("", -1, 0)]
    [InlineData("25:00", -1, 0)]
    [InlineData("matin", -1, 0)]
    public void Heure_de_l_alerte_du_matin(string p, int h, int m)
        => Assert.Equal(h < 0 ? null : new TimeSpan(h, m, 0), Recouvrement.HeureAlerte(p));

    [Fact]
    public void Alerte_du_matin_une_fois_par_jour_apres_l_heure()
    {
        var huit = new TimeSpan(8, 0, 0);
        var jour = new DateTime(2026, 12, 14);
        Assert.False(Recouvrement.AlerteAMontrer(huit, jour.AddHours(7.9), null));
        Assert.True(Recouvrement.AlerteAMontrer(huit, jour.AddHours(8), null));
        Assert.False(Recouvrement.AlerteAMontrer(huit, jour.AddHours(15), jour.AddHours(9)));
        Assert.True(Recouvrement.AlerteAMontrer(huit, jour.AddDays(1).AddHours(9), jour.AddHours(9)));
        Assert.False(Recouvrement.AlerteAMontrer(null, jour.AddHours(9), null));
    }

    [Fact]
    public void Etat_et_couleur_du_suivi()
    {
        var auj = new DateTime(2026, 12, 8);
        Assert.Equal("À échoir", RegleFacturation.Etat(false, 100, 100, auj, null, auj).Etat);
        Assert.Equal("Échue", RegleFacturation.Etat(false, 100, 100, auj.AddDays(-1), null, auj).Etat);
        Assert.Equal(("Relance 2", "#DC2626"), RegleFacturation.Etat(false, 100, 100, auj.AddDays(-20), "Relance 2", auj));
        Assert.Equal(("Huissier", "#7F1D1D"), RegleFacturation.Etat(false, 100, 100, auj.AddDays(-90), "Huissier", auj, etapeFinale: true));
        Assert.Equal("Partielle — Relance 1", RegleFacturation.Etat(false, 100, 40, auj, "Relance 1", auj).Etat);
        Assert.Equal("Réglée en partie", RegleFacturation.Etat(false, 100, 40, auj, null, auj).Etat);
        Assert.Equal("Réglée", RegleFacturation.Etat(false, 100, 0, auj, "Relance 3", auj).Etat);
        Assert.Equal("Avoir", RegleFacturation.Etat(true, -100, -100, auj, null, auj).Etat);
        Assert.Equal("Annulée par avoir", RegleFacturation.Etat(false, 100, 0, auj, null, auj, avoirs: -100).Etat);
        Assert.Equal("Avoir à rembourser", RegleFacturation.Etat(false, 100, -40, auj, null, auj, avoirs: -40).Etat);
        Assert.Equal("Échue", RegleFacturation.Etat(false, 100, 60, auj.AddDays(-1), null, auj, avoirs: -40).Etat);   // avoir partiel : pas un règlement
    }

    [Fact]
    public void Export_EBP_equilibre_facture_et_avoir()
    {
        var d = new DateTime(2026, 12, 8);
        var f = new FactureAExporter("26000001", false, d, d, "ATLAN33MER", "ATLANTIQUE FRET", "411ATLAN", [("706000", 300m), ("706100", 50m)], 70m, 420m);
        var a = new FactureAExporter("26000002", true, d, d, "ATLAN33MER", "ATLANTIQUE FRET", "411ATLAN", [("706000", -300m)], -60m, -360m);
        var e = ExportEbp.Ecritures([f, a], "VE", "411000", "445710");
        Assert.True(ExportEbp.Equilibre(e));
        var client = e.First(x => x.Piece == "26000001" && x.Compte == "411000");
        Assert.Equal(420m, client.Debit);
        Assert.Equal("411ATLAN", client.CompteAuxiliaire);
        Assert.Equal(70m, e.First(x => x.Piece == "26000001" && x.Compte == "445710").Credit);
        // Avoir : le client est crédité, la vente et la TVA débitées.
        Assert.Equal(360m, e.First(x => x.Piece == "26000002" && x.Compte == "411000").Credit);
        Assert.Equal(300m, e.First(x => x.Piece == "26000002" && x.Compte == "706000").Debit);
        var fichier = ExportEbp.Fichier(e);
        Assert.StartsWith("Journal;Date;Compte", fichier);
        Assert.Contains("VE;08122026;411000;411ATLAN;26000001;Facture 26000001 ATLANTIQUE FRET;420,00;;08122026", fichier);
    }

    private static SocieteDoc Societe() => new("TRANSPORTS MAZZARIOL", "SAS", "3 rue des Acacias", "33210", "Mazères", "FR", "05 00 00 00 00", "contact@exemple.fr",
        "110 000 €", "4941A", "FR94347574857", "34757485700046", null);

    private static FactureDoc Facture(string regime = "FRANCE", bool avoir = false)
    {
        var d = new DateTime(2026, 12, 8);
        var taux = regime == "FRANCE" ? 20m : 0m;
        var signe = avoir ? -1 : 1;
        var lignes = new List<LigneFactureDoc>
        {
            new("10600001", "08/12/2026 — Cestas → Lesquin", "301", "TRANSPORT", 1, 300, signe * 300m, taux),
            new("10600001", null, "999", "HAUSSE GASOIL", 1, 10.5m, signe * 10.5m, taux),
        };
        var ht = lignes.Sum(l => l.MontantHt);
        var tva = Math.Round(ht * taux / 100, 2);
        return new FactureDoc(avoir ? "26000002" : "26000001", avoir, d, d,
            new ClientFactureDoc("ATLAN33MER", new AdresseDoc("ATLANTIQUE FRET", ["12 avenue de l'Europe"], "33700", "Mérignac", "FR"), "732829320", "FR44732829320", null),
            lignes, [new TvaFactureDoc(taux, ht, tva)], ht, tva, ht + tva, regime, "TVA acquittée sur les encaissements.", "Paiement à réception de facture.",
            avoir ? "26000001" : null, avoir ? d : null, avoir ? "Erreur de tarif" : null, Societe(), "FR76 3000 4000 0500 0012 3456 789", "BNPAFRPP");
    }

    [Fact]
    public void FacturX_PDF_A3_avec_XML_embarque()
    {
        var pdf = FacturX.Produire(Facture());
        var texte = Encoding.Latin1.GetString(pdf);
        Assert.StartsWith("%PDF-1.7", texte);
        Assert.Contains("factur-x.xml", texte);
        Assert.Contains("/AFRelationship", texte);
        Assert.Contains("GTS_PDFA1", texte);
        Assert.Contains("pdfaid", texte);
        var dir = Environment.GetEnvironmentVariable("FG_DOCS_APERCU");
        if (dir is not null) File.WriteAllBytes(Path.Combine(dir, "facture.pdf"), pdf);
    }

    [Fact]
    public void FacturX_XML_EN16931()
    {
        var xml = Encoding.UTF8.GetString(FacturX.Xml(Facture()));
        Assert.Contains("urn:cen.eu:en16931:2017", xml);
        Assert.Contains("<ram:TypeCode>380</ram:TypeCode>", xml);
        Assert.Contains("<ram:GrandTotalAmount>372.60</ram:GrandTotalAmount>", xml);
        Assert.Contains("<ram:CategoryCode>S</ram:CategoryCode>", xml);
        var ue = Encoding.UTF8.GetString(FacturX.Xml(Facture("UE")));
        Assert.Contains("<ram:CategoryCode>AE</ram:CategoryCode>", ue);
        var avoir = Encoding.UTF8.GetString(FacturX.Xml(Facture(avoir: true)));
        Assert.Contains("<ram:TypeCode>381</ram:TypeCode>", avoir);
        Assert.Contains("<ram:GrandTotalAmount>372.60</ram:GrandTotalAmount>", avoir);  // montants positifs sur un avoir
    }

    [Fact]
    public void FacturX_une_remise_a_un_prix_positif_et_une_quantite_negative()
    {
        var f = Facture();
        var remise = new LigneFactureDoc("10600001", null, "990", "REMISE", 1, -10.5m, -10.5m, 20m);
        var xml = Encoding.UTF8.GetString(FacturX.Xml(f with { Lignes = [.. f.Lignes, remise] }));
        Assert.DoesNotContain("<ram:ChargeAmount>-", xml);                       // BR-27
        Assert.Contains("<ram:BilledQuantity unitCode=\"C62\">-1</ram:BilledQuantity>", xml);
        Assert.Contains("<ram:LineTotalAmount>-10.50</ram:LineTotalAmount>", xml);
    }

    [Fact]
    public void Lettre_de_relance_et_mise_en_demeure()
    {
        var c = new ClientFactureDoc("ATLAN33MER", new AdresseDoc("ATLANTIQUE FRET", ["12 avenue de l'Europe"], "33700", "Mérignac", "FR"), null, null, null);
        foreach (var (etape, objet) in new[] { ("Relance 1", "Relance n° 1 — factures impayées"), ("Mise en demeure", "MISE EN DEMEURE DE PAYER"), ("Huissier", null) })
        {
            var r = new RelanceDoc(etape, objet, c, new DateTime(2026, 12, 8), "Texte de relance", [new("26000001", new(2026, 10, 1), new(2026, 10, 1), 360, 360)],
                "Conditions", Societe(), null, null);
            Assert.True(PdfTraceur.Produire(new GabaritRelance(r)).Length > 1000);
        }
    }

    [Fact]
    public void Conditions_de_paiement_suivent_l_echeance()
    {
        var texte = "Paiement {echeance}. Pas d'escompte.";
        Assert.Equal("Paiement à réception de facture. Pas d'escompte.", RegleFacturation.Conditions(texte, new DateTime(2026, 12, 11), new DateTime(2026, 12, 11)));
        Assert.Equal("Paiement au plus tard le 31/01/2027. Pas d'escompte.", RegleFacturation.Conditions(texte, new DateTime(2026, 12, 11), new DateTime(2027, 1, 31)));
        Assert.Equal("Paiement à l'échéance indiquée. Pas d'escompte.", RegleFacturation.Conditions(texte, null, null));
        Assert.Equal("Texte libre", RegleFacturation.Conditions("Texte libre", new DateTime(2026, 12, 11), new DateTime(2027, 1, 31)));
        Assert.Null(RegleFacturation.Conditions(null, null, null));
    }

    [Fact]
    public void Facture_a_l_adresse_de_facturation_CMR_avec_ou_a_part_au_contact()
    {
        Assert.Equal(new PlanEnvoi("compta@x.fr", "compta@x.fr", false), PlanEnvoi.Calculer("compta@x.fr", "contact@x.fr", false));
        Assert.Equal(new PlanEnvoi("compta@x.fr", "contact@x.fr", true), PlanEnvoi.Calculer("compta@x.fr", "contact@x.fr", true));
        Assert.Equal(new PlanEnvoi("contact@x.fr", "contact@x.fr", false), PlanEnvoi.Calculer(" ", "contact@x.fr", false));   // pas d'adresse de facturation
        Assert.Equal(new PlanEnvoi("compta@x.fr", "compta@x.fr", true), PlanEnvoi.Calculer("compta@x.fr", null, true));      // pas de contact : même adresse
        Assert.Equal(new PlanEnvoi(null, null, false), PlanEnvoi.Calculer(null, "", false));
    }
}
