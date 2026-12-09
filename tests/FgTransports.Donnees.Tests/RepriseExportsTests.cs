using System.Text;
using ClosedXML.Excel;
using Dapper;
using FgTransports.Reprise;
using Npgsql;

namespace FgTransports.Donnees.Tests;

/// <summary>Exports Excel de Winfret (liste des dossiers) : données inventées, au format des vrais exports.</summary>
internal static class ExportFictif
{
    public const string Entete =
        "Dossier;Do_Code;Enlevement;Expe_Cp;Exp_Ville;Livraison;Dest_CP;Des_Ville;Qte;Poids;MetreL;CA;Terme;Type;Service;Cout;Correspondant;Poste;" +
        "Marge;Evenement;Transporteur;Date_C;Cod1;Assurance;Exp_Code;Exp_Pays;Des_Code;Des_Pays;Compagnie;Dossier_Nature;Dossier_Agence;etat;" +
        "Enl_Ref;Liv_Ref;EDIImp_Ref;Grp1;Grp2;Grp3;NOT_Code;Not_CP;NOT_Ville;Not_Pays;Quantite;DO_CP;Exp_CP;Des_CP;Do_Nom;Exp_Nom;Des_Nom;" +
        "Traite_Par;MarchNature;Enl_Imperatif;Liv_Imperatif;Type_Colis;Marge_Pourc;Volume;DO_Ville;DO_Pays";

    /// <summary>Une ligne d'export : dates en texte « mois/jour/année », codes complétés par des espaces, comme Winfret.</summary>
    public static string Ligne(string dossier, string donneur, DateTime enl, string exp, string des, decimal ca, string evenement,
                               decimal cout = 0, string type = "BORD_LIV", string service = "STANDARD", string terme = "PAY",
                               string doNom = "CLIENT FICTIF", string expNom = "EXPEDITEUR FICTIF", string desNom = "DESTINATAIRE FICTIF",
                               string expCp = "F 33210", string desCp = "F 59000", string colis = "PAL 80X120", int qte = 4, string transporteur = "")
    {
        string D(DateTime d) => d.ToString("MM/dd/yyyy", System.Globalization.CultureInfo.InvariantCulture);
        string N(decimal v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var c = new string[58];
        Array.Fill(c, "");
        c[0] = dossier; c[1] = donneur + "  "; c[2] = D(enl); c[3] = "F "; c[4] = "MAZERES"; c[5] = D(enl.AddDays(2)); c[6] = "F "; c[7] = "LILLE";
        c[8] = qte.ToString(); c[9] = "1200"; c[10] = "1.6"; c[11] = N(ca); c[12] = terme; c[13] = type; c[14] = service; c[15] = N(cout);
        c[17] = "LUDOVIC"; c[19] = evenement; c[20] = transporteur; c[21] = D(enl.AddDays(-1)); c[24] = exp; c[25] = "FRANCE (FR)";
        c[26] = des; c[27] = "FRANCE (FR)"; c[29] = "D-ROUTE"; c[30] = "MA0"; c[32] = "REF-" + dossier; c[35] = "11500001";
        c[42] = qte.ToString(); c[43] = "33000"; c[44] = expCp; c[45] = desCp; c[46] = doNom; c[47] = expNom; c[48] = desNom;
        c[50] = "MARCHANDISES GEN."; c[53] = colis; c[56] = "BORDEAUX"; c[57] = "FRANCE (FR)";
        return string.Join(';', c);
    }

    public static string Total(int dossiers, decimal ca)
    {
        var c = new string[58];
        Array.Fill(c, "");
        c[0] = dossiers.ToString(); c[11] = ca.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return string.Join(';', c);
    }

    public static string Fichier(string dossier, IEnumerable<string> lignes)
    {
        var chemin = Path.Combine(dossier, $"exporte-{Guid.NewGuid():N}.csv");
        File.WriteAllText(chemin, Entete + "\r\n" + string.Join("\r\n", lignes) + "\r\n", Encoding.UTF8);
        return chemin;
    }
}

public class AnalyseExportTests
{
    private static List<Dictionary<string, object?>> Csv(params string[] lignes)
        => SourceExportWinfret.LireCsv(Encoding.UTF8.GetBytes(ExportFictif.Entete + "\n" + string.Join("\n", lignes)));

    [Fact]
    public void Lignes_totaux_doublons_et_conversions()
    {
        var a = new AnalyseExport();
        var j = new DateTime(2021, 5, 13);
        a.AjouterFichier(Csv(
            ExportFictif.Ligne("00455203", "WEXPO1", j, "NON_AFFECTE", "NON_AFFECTE", -1350m, "Z99-IMPORTE", desCp: "D 63450", desNom: "KUNDE GMBH",
                               doNom: "WEXPO1"),
            ExportFictif.Ligne("10400001", "WEXPO1", j.AddDays(1), "WEXPO2", "WEXPO3", 420.5m, "LIVRE", cout: 210m, transporteur: "WCHAUF1",
                               doNom: "EXPO UN SAS"),
            ExportFictif.Total(2, -929.5m)));
        a.AjouterFichier(Csv(
            ExportFictif.Ligne("10400001", "WEXPO1", j.AddDays(1), "WEXPO2", "WEXPO3", 420.5m, "LIVRE"),
            ExportFictif.Ligne("10400002", "WEXPO2", new DateTime(2022, 1, 20), "WEXPO2", "WEXPO1", 99.99m, "Z1-ANNULE", terme: "FOC"),
            ExportFictif.Total(2, 520.49m)));
        var (d, r) = a.Terminer();

        Assert.Equal(2, r.Fichiers);
        Assert.Equal(4, r.Lignes);
        Assert.Equal(3, r.Dossiers);
        Assert.Equal(1, r.EnDouble);
        Assert.Equal(-829.51m, r.ChiffreAffaires);
        Assert.Equal(4, r.TotalDossiersWinfret);
        Assert.True(r.TotauxConformes);
        Assert.Equal(new DateTime(2021, 5, 13), r.PremiereDate);
        Assert.Equal(new DateTime(2022, 1, 20), r.DerniereDate);

        var dossiers = d["dossiers"].ToDictionary(x => (string)x["cle"]!);
        var importe = dossiers["00455203"];
        Assert.Equal("00455203", importe["numero"]);                   // zéros de tête gardés
        Assert.Equal(new DateTime(2021, 5, 13), importe["date_enlevement"]); // mois/jour/année
        Assert.Equal("WEXPO1", importe["donneur_code"]);               // espaces retirés
        Assert.Equal("63450", importe["des_cp"]);
        Assert.Equal("DE", importe["des_pays"]);                       // « D 63450 » : Allemagne, malgré « FRANCE (FR) »
        Assert.Equal("KUNDE GMBH", importe["des_nom"]);
        Assert.Contains("Saisi par LUDOVIC", (string)dossiers["10400001"]["commentaires"]!);
        Assert.Contains("Transporteur : WCHAUF1", (string)dossiers["10400001"]["commentaires"]!);

        // Le donneur d'ordre WEXPO1 : son vrai nom (pas son code), sa ville complète.
        var tiers = d["tiers_partiels"].ToDictionary(x => (string)x["cle"]!);
        Assert.Equal("EXPO UN SAS", tiers["WEXPO1"]["raison_sociale"]);
        Assert.Equal("BORDEAUX", tiers["WEXPO1"]["ville"]);
        Assert.Equal(true, tiers["WEXPO1"]["est_donneur_ordre"]);
        Assert.Equal(true, tiers["WEXPO2"]["est_donneur_ordre"]);
        Assert.Equal(false, tiers["WEXPO3"]["est_donneur_ordre"]);

        var taxe = d["dossiers_prefacturation"].Single(x => (string)x["dossier_cle"]! == "10400001");
        Assert.Equal(420.5m, taxe["prix_vente"]);
        Assert.Equal(210m, taxe["prix_achat"]);
        Assert.Equal("WCHAUF1", taxe["sous_traitant_code"]);
        var marchandise = d["dossiers_marchandises"].Single(x => (string)x["dossier_cle"]! == "10400002");
        Assert.Equal("PAL 80X120", marchandise["emballage"]);
        Assert.Equal(4m, marchandise["quantite"]);

        var ca = d["controles"].Where(x => (string)x["indicateur"]! == "CA_DOSSIERS").ToDictionary(x => (string)x["cle"]!, x => (decimal)x["valeur"]!);
        Assert.Equal(-929.5m, ca["2021"]);
        Assert.Equal(99.99m, ca["2022"]);
    }

    [Fact]
    public void Totaux_non_conformes_si_un_fichier_est_coupe()
    {
        var a = new AnalyseExport();
        a.AjouterFichier(Csv(ExportFictif.Ligne("10400010", "WEXPO1", new DateTime(2024, 2, 1), "WEXPO2", "WEXPO3", 100m, "LIVRE"),
                             ExportFictif.Total(2, 200m)));
        Assert.False(a.Terminer().Resume.TotauxConformes);
    }

    [Theory]
    [InlineData("F 40160", "FRANCE (FR)", "40160", "FR")]
    [InlineData("B 7700", "FRANCE (FR)", "7700", "BE")]
    [InlineData("59273", "FRANCE (FR)", "59273", "FR")]
    [InlineData("SE28480", "SUEDE (SE)", "SE28480", "SE")]
    [InlineData("", "", null, null)]
    public void Codes_postaux_et_pays(string cp, string pays, string? cpAttendu, string? paysAttendu)
    {
        Assert.Equal(cpAttendu, AnalyseExport.CodePostal(cp == "" ? null : cp));
        Assert.Equal(paysAttendu, AnalyseExport.Pays(cp == "" ? null : cp, pays == "" ? null : pays));
    }

    [Fact]
    public void Dates_jour_mois_reconnues_quand_le_fichier_les_ecrit_ainsi()
    {
        var lignes = new List<Dictionary<string, object?>>
        {
            new(StringComparer.OrdinalIgnoreCase) { ["Enlevement"] = "25/03/2024" },
            new(StringComparer.OrdinalIgnoreCase) { ["Enlevement"] = "02/04/2024" },
        };
        Assert.False(AnalyseExport.MoisDabord(lignes));
        Assert.Equal(new DateTime(2024, 4, 2), AnalyseExport.Date(lignes[1], "Enlevement", false));
        Assert.Equal(new DateTime(2024, 2, 4), AnalyseExport.Date(lignes[1], "Enlevement", true));
    }

    [Fact]
    public async Task Classeur_Excel_lu_comme_le_csv()
    {
        var dossier = Directory.CreateTempSubdirectory("fg-export-").FullName;
        try
        {
            var chemin = Path.Combine(dossier, "exporte.xlsx");
            using (var wb = new XLWorkbook())
            {
                var ws = wb.AddWorksheet("TmpExportXLSDossier");
                var entetes = ExportFictif.Entete.Split(';');
                for (var i = 0; i < entetes.Length; i++) ws.Cell(1, i + 1).Value = entetes[i];
                var l = ExportFictif.Ligne("10400020", "WEXPO1", new DateTime(2023, 7, 14), "WEXPO2", "WEXPO3", 250m, "LIVRE").Split(';');
                for (var i = 0; i < l.Length; i++) ws.Cell(2, i + 1).Value = l[i];
                ws.Cell(2, 1).Value = "10400020";                    // numéro en texte
                ws.Cell(2, 3).Value = new DateTime(2023, 7, 14);    // date en vraie cellule de date
                ws.Cell(2, 12).Value = 250.0;                        // CA en nombre
                wb.SaveAs(chemin);
            }
            var src = new SourceExportWinfret([chemin]);
            var r = await src.AnalyserAsync();
            Assert.Equal(1, r.Dossiers);
            Assert.Equal(250m, r.ChiffreAffaires);
            var d = new List<LigneSource>();
            await foreach (var x in src.LireAsync(Entites.Par("dossiers"), "")) d.Add(x);
            Assert.Equal(new DateTime(2023, 7, 14), d[0]["date_enlevement"]);
        }
        finally { Directory.Delete(dossier, true); }
    }

    [Fact]
    public async Task Fichier_qui_n_est_pas_un_export_refuse()
    {
        var dossier = Directory.CreateTempSubdirectory("fg-export-").FullName;
        try
        {
            var chemin = Path.Combine(dossier, "autre.csv");
            File.WriteAllText(chemin, "Nom;Prenom\nDupont;Jean\n");
            var e = await Assert.ThrowsAsync<ErreurMetier>(() => new SourceExportWinfret([chemin]).AnalyserAsync());
            Assert.Contains("export de la liste des dossiers", e.Message);
        }
        finally { Directory.Delete(dossier, true); }
    }
}

[Collection("base")]
public class RepriseExportsTests(BaseDeTest bdd)
{
    private T Valeur<T>(string sql, object? p = null)
    {
        using var c = new NpgsqlConnection(bdd.ChaineAdmin);
        return c.ExecuteScalar<T>(sql, p)!;
    }

    [Fact]
    public async Task Historique_repris_sans_ecraser_ni_encombrer_a_facturer()
    {
        var dossier = Directory.CreateTempSubdirectory("fg-export-").FullName;
        try
        {
            // Avant : un tiers saisi dans FG Transports (adresse complète) et un dossier d'essai qui porte un numéro Winfret.
            using (var c = new NpgsqlConnection(bdd.ChaineAdmin))
            {
                c.Execute("""
                    insert into fg.tiers (code, raison_sociale, adresse1, code_postal, ville, pays_code, telephone)
                    values ('WEXPO9', 'EXPO NEUF (saisi dans FG)', '1 rue du Test', '33000', 'Bordeaux', 'FR', '0556000000');
                    insert into fg.dossiers (numero, commentaires) values ('10500204', 'Dossier d''essai saisi dans FG');
                    """);
            }
            var j = DateTime.Today;
            var ancien = new DateTime(j.Year - 2, 3, 10);
            var f1 = ExportFictif.Fichier(dossier,
            [
                ExportFictif.Ligne("10500201", "WEXPO7", ancien, "WEXPO8", "WEXPO9", 350m, "LIVRE", cout: 200m, doNom: "EXPO SEPT"),
                ExportFictif.Ligne("10500202", "WEXPO7", ancien.AddDays(1), "NON_AFFECTE", "NON_AFFECTE", 120.4m, "06.05 BL EMARGE",
                                   expNom: "PARTICULIER", desCp: "B 7700", desNom: "CLIENT BELGE"),
                ExportFictif.Ligne("10500203", "WEXPO7", ancien.AddDays(2), "WEXPO8", "WEXPO9", 80m, "Z1-ANNULE"),
                ExportFictif.Total(3, 470.4m + 80m),
            ]);
            var f2 = ExportFictif.Fichier(dossier,
            [
                ExportFictif.Ligne("10500204", "WEXPO7", ancien.AddDays(5), "WEXPO8", "WEXPO9", 500m, "LIVRE"),
                ExportFictif.Ligne("10500205", "WEXPO9", j.AddDays(-2), "WEXPO8", "WEXPO7", 60m, "LIVRE", doNom: "AUTRE NOM DANS WINFRET"),
                ExportFictif.Ligne("10500206", "WEXPO7", j.AddDays(-1), "WEXPO8", "WEXPO9", 75m, "A CHARGER"),
                ExportFictif.Total(3, 635m),
            ]);

            await using var a = await bdd.ConnecterAsync("admin");
            var src = new SourceExportWinfret([f1, f2]);
            var r = await new ImportWinfret(a).ExecuterAsync(src);
            Assert.True(r.Reussie, r.Erreur);
            Assert.Empty(r.RequetesEnEchec);
            Assert.True(src.Resume!.TotauxConformes);
            Assert.Equal(6, r.Lues["dossiers"]);

            // Le dossier d'essai n'est pas écrasé ; le conflit est signalé.
            Assert.Equal("Dossier d'essai saisi dans FG", Valeur<string>("select commentaires from fg.dossiers where numero = '10500204'"));
            var anomalies = await new DepotReprise(a).AnomaliesAsync(r.ExecutionId);
            Assert.Contains(anomalies, x => x.Gravite == "ERREUR" && x.Cle == "10500204" && x.Message.Contains("existe déjà"));

            // Le tiers saisi dans FG garde tout ; il devient donneur d'ordre. Les nouveaux tiers sont créés.
            Assert.Equal("EXPO NEUF (saisi dans FG)", Valeur<string>("select raison_sociale from fg.tiers where code = 'WEXPO9'"));
            Assert.Equal("0556000000", Valeur<string>("select telephone from fg.tiers where code = 'WEXPO9'"));
            Assert.True(Valeur<bool>("select est_donneur_ordre from fg.tiers where code = 'WEXPO9'"));
            Assert.Equal("EXPO SEPT", Valeur<string>("select raison_sociale from fg.tiers where code = 'WEXPO7'"));
            Assert.Equal("BORDEAUX", Valeur<string>("select ville from fg.tiers where code = 'WEXPO7'"));

            // Adresse ponctuelle : le pays vient de la lettre devant le code postal.
            Assert.Equal("BE", Valeur<string>("select destinataire_ponctuel->>'PaysCode' from fg.dossiers where numero = '10500202'"));
            Assert.Equal("CLIENT BELGE", Valeur<string>("select destinataire_ponctuel->>'Nom' from fg.dossiers where numero = '10500202'"));
            Assert.Equal("7700", Valeur<string>("select destinataire_ponctuel->>'CodePostal' from fg.dossiers where numero = '10500202'"));

            // Livré, statut, prix, emballage converti.
            Assert.NotNull(Valeur<DateTime?>("select livre_le from fg.dossiers where numero = '10500202'"));   // BL émargé = livré
            Assert.Equal("LIVRE", Valeur<string>("select s.code from fg.dossiers d join fg.statuts s on s.id = d.statut_id where d.numero = '10500202'"));
            Assert.Equal("A_CHARGER", Valeur<string>("select s.code from fg.dossiers d join fg.statuts s on s.id = d.statut_id where d.numero = '10500206'"));
            Assert.Equal(350m, Valeur<decimal>("select total_vente from fg.dossiers where numero = '10500201'"));
            Assert.Equal(200m, Valeur<decimal>("select total_achat from fg.dossiers where numero = '10500201'"));
            Assert.Equal("301", Valeur<string>("""
                select a.code from fg.dossiers_prefacturation p join fg.articles a on a.id = p.article_id
                join fg.dossiers d on d.id = p.dossier_id where d.numero = '10500201'
                """));
            Assert.Equal("PAL80120", Valeur<string>("""
                select e.code from fg.dossiers_marchandises m join fg.emballages e on e.id = m.emballage_id
                join fg.dossiers d on d.id = m.dossier_id where d.numero = '10500201'
                """));

            // L'historique est déjà facturé dans Winfret : verrouillé, jamais « à facturer ». Le récent, lui, l'est.
            Assert.True(Valeur<bool>("select verrouille and facture_le is not null and facture_id is null from fg.dossiers where numero = '10500201'"));
            Assert.Equal(0L, Valeur<long>("select count(*) from fg.v_a_facturer where numero in ('10500201', '10500202')"));
            Assert.Equal(1L, Valeur<long>("select count(*) from fg.v_a_facturer where numero = '10500205'"));
            // Historique : pas dans les plannings ; le dossier en cours (à charger, d'hier), oui.
            Assert.Equal(0L, Valeur<long>("select count(*) from fg.etapes e join fg.dossiers d on d.id = e.dossier_id where d.numero = '10500201'"));
            Assert.True(Valeur<long>("select count(*) from fg.etapes e join fg.dossiers d on d.id = e.dossier_id where d.numero = '10500206'") > 0);

            // La numérotation continue après le dernier numéro D-ROUTE repris (jamais en arrière).
            Assert.True(Valeur<long>("select prochain from fg.numerotations where code = 'DOSSIER'") > 10500206);

            // Rapport de contrôle : nombre et CA des dossiers par année, sans écart (hors dossier en conflit, signalé).
            var controle = await new DepotReprise(a).ControleAsync(r.ExecutionId);
            Assert.Contains(controle, x => x.Rubrique == "CA des dossiers HT" && x.Libelle == $"Année {ancien.Year}" && x.Winfret == 470.4m + 80m + 500m && x.Ecart == -500m);
            Assert.Contains(controle, x => x.Rubrique == "CA des dossiers HT" && x.Libelle == $"Année {j.AddDays(-1).Year}" && x.Ecart == 0);
            Assert.Contains(controle, x => x.Libelle == "dossiers lus dans Winfret / repris" && x.Winfret == 5 && x.Ecart == 0);

            // Rejouable : rien n'est doublé, rien n'est bloqué par le verrou de l'historique.
            var r2 = await new ImportWinfret(a).ExecuterAsync(new SourceExportWinfret([f1, f2]));
            Assert.True(r2.Reussie, r2.Erreur);
            Assert.Equal(1L, Valeur<long>("select count(*) from fg.dossiers where numero = '10500201'"));
            Assert.Equal(1L, Valeur<long>("select count(*) from fg.dossiers_prefacturation p join fg.dossiers d on d.id = p.dossier_id where d.numero = '10500201'"));
            Assert.Equal(1L, Valeur<long>("select count(*) from fg.tiers where code like 'WEXPO7%'"));
        }
        finally { Directory.Delete(dossier, true); }
    }
}
