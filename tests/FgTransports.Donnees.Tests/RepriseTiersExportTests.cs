using System.Text;
using Dapper;
using FgTransports.Reprise;
using Npgsql;

namespace FgTransports.Donnees.Tests;

/// <summary>Export Excel des tiers de Winfret (feuille TmpExportXLSTiers) : données inventées, au format du vrai export.</summary>
public static class ExportTiersFictif
{
    // Les 60 colonnes de l'export Winfret, dans son ordre.
    public static readonly string[] Colonnes =
    [
        "Tiers", "Nom", "Etat_Tiers", "Tel", "Fax", "Adresse1", "CP", "Ville", "Pays", "Marchandises_Pdf", "Lieu", "Fiche_Bloque", "DO",
        "Correspondant", "Fournisseur", "Compagnie", "Chauffeur", "Prospect", "Siren", "NTVA", "Http", "Email", "Mode_ReglC", "Mode_ReglF",
        "Afficher_Memo", "Memo_Interne", "Service_Pdf", "Term_Pdf", "Tiers_Assure", "Tiers_Cod", "Client_Cpt", "Fournisseur_cpt",
        "Article_Facturation1", "Article_Facturation2", "Article_Facturation3", "Remorque", "Tracteur", "Marchandises_ADR", "Ref_Sur_Facture",
        "Facto_C", "Facto_F", "RibBanque_Nom", "RibBanque_Domiciliation", "Devise_Vente", "Devise_Achat", "Fond", "Fonte", "Transfert_Compta",
        "Adresse2", "Adresse3", "Portable", "cpt_Cauxil", "cpt_Fauxil", "NREF_C", "Info4", "Solde_C", "Tiers_Hayon", "Tiers_PalEur",
        "Tiers_Agence", "Memo_BL",
    ];

    public static string Ligne(params (string Col, string Val)[] valeurs)
    {
        var c = Colonnes.Select(_ => "").ToArray();
        // Valeurs « par défaut » d'une fiche Winfret : cases à False, euro, agence, articles.
        foreach (var col in new[] { "Fiche_Bloque", "DO", "Correspondant", "Fournisseur", "Compagnie", "Chauffeur", "Prospect", "Tiers_Assure",
                                    "Tiers_Cod", "Client_Cpt", "Fournisseur_cpt", "Marchandises_ADR", "Tiers_Hayon", "Tiers_PalEur" })
            c[Array.IndexOf(Colonnes, col)] = "False";
        foreach (var (col, v) in new[] { ("Lieu", "FRANCE"), ("Pays", "FRANCE (FR)"), ("Devise_Vente", "EUR"), ("Devise_Achat", "EUR"),
                                         ("Tiers_Agence", "MA0"), ("Term_Pdf", "PAY"), ("Service_Pdf", "STANDARD"), ("Mode_ReglC", "C030F00T"),
                                         ("Mode_ReglF", "C030000T"), ("Article_Facturation1", "301") })
            c[Array.IndexOf(Colonnes, col)] = v;
        foreach (var (col, v) in valeurs) c[Array.IndexOf(Colonnes, col)] = v;
        return string.Join(';', c.Select(x => x.Contains(';') || x.Contains('\n') ? "\"" + x.Replace("\"", "\"\"") + "\"" : x));
    }

    /// <summary>Dernière ligne de l'export : le nombre de tiers, seul dans la colonne « Tiers ».</summary>
    public static string Total(int n) => n + new string(';', Colonnes.Length - 1);

    public static string Fichier(string dossier, IEnumerable<string> lignes)
    {
        var chemin = Path.Combine(dossier, $"export-tiers-{Guid.NewGuid():N}.csv");
        File.WriteAllText(chemin, string.Join(';', Colonnes) + "\r\n" + string.Join("\r\n", lignes) + "\r\n", Encoding.UTF8);
        return chemin;
    }
}

public class AnalyseExportTiersTests
{
    [Theory]
    [InlineData("C030F00T", "C", 30, true)]
    [InlineData("V030000T", "V", 30, false)]
    [InlineData("V060F00T", "V", 60, true)]
    [InlineData("L030000F", "L", 30, false)]
    [InlineData("T015F00T", "T", 15, true)]
    public void Code_de_reglement_Winfret(string code, string mode, int jours, bool finDeMois)
        => Assert.Equal((mode, (int?)jours, (bool?)finDeMois), AnalyseExport.Reglement(code));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("CHEQUE")]
    public void Code_de_reglement_illisible_laisse_la_fiche_comme_elle_est(string? code)
        => Assert.Equal((null, null, null), AnalyseExport.Reglement(code));

    [Theory]
    [InlineData("552 100 554", "552100554")]
    [InlineData("55210055400013", "552100554")]
    [InlineData("552 100 554 00013", "552100554")]
    [InlineData("EN COURS", "EN COURS")]
    public void Siren_ou_siret(string brut, string attendu) => Assert.Equal(attendu, AnalyseExport.Siren(brut));

    [Fact]
    public void Le_fichier_des_tiers_est_reconnu_et_compte()
    {
        var octets = Encoding.UTF8.GetBytes(string.Join(';', ExportTiersFictif.Colonnes) + "\n" + string.Join("\n",
            ExportTiersFictif.Ligne(("Tiers", "TFA1"), ("Nom", "ALPHA"), ("CP", "33000"), ("Ville", "BORDEAUX")),
            ExportTiersFictif.Ligne(("Tiers", "TFA1"), ("Nom", "ALPHA BIS"), ("CP", "33000"), ("Ville", "BORDEAUX")),
            ExportTiersFictif.Ligne(("Tiers", "TFA2"), ("Nom", "BETA"), ("CP", "1000"), ("Ville", "BRUXELLES"), ("Pays", "BELGIUM (BE)")),
            ExportTiersFictif.Total(3)));
        var lignes = SourceExportWinfret.LireCsv(octets);
        var a = new AnalyseExport();
        a.AjouterFichier(lignes);
        var (donnees, resume) = a.Terminer();
        Assert.Equal(2, resume.Tiers);
        Assert.Equal(1, resume.TiersEnDouble);
        Assert.True(resume.TiersConformes);
        Assert.Equal("BE", donnees["tiers"].Single(t => (string)t["cle"]! == "TFA2")["pays"]);
        Assert.Equal(0, resume.Lignes);
        Assert.Contains(donnees["controles"], c => (string)c["indicateur"]! == "NB_TIERS");
        Assert.DoesNotContain(donnees["controles"], c => (string)c["indicateur"]! == "NB_DOSSIERS");
    }
}

[Collection("base")]
public class RepriseTiersExportTests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    [Fact]
    public async Task Les_tiers_de_Winfret_arrivent_complets_bloques_compris_sans_rien_doubler()
    {
        var dossier = Directory.CreateTempSubdirectory("fg-export-tiers-").FullName;
        try
        {
            var p = "WT" + Hasard()[..5];
            var f = ExportTiersFictif.Fichier(dossier,
            [
                ExportTiersFictif.Ligne(("Tiers", p + "A"), ("Nom", "TRANSPORTS ALPHA"), ("Adresse1", "1 RUE DU PORT"), ("CP", "33000"),
                    ("Ville", "BORDEAUX"), ("DO", "True"), ("Client_Cpt", "True"), ("cpt_Cauxil", "411ALPHA"), ("Siren", "552 100 554"),
                    ("NTVA", "FR 40 552100554"), ("Tel", "05.56.00.00.00"), ("Email", "compta@alpha.example"), ("Ref_Sur_Facture", "True"),
                    ("Memo_Interne", "Appeler avant 10 h"), ("Memo_BL", "Quai n°3")),
                ExportTiersFictif.Ligne(("Tiers", p + "B"), ("Nom", "BLOQUE ET CIE"), ("CP", "59000"), ("Ville", "LILLE"), ("DO", "True"),
                    ("Fiche_Bloque", "True"), ("Etat_Tiers", "COMPTE BLOQUE"), ("Mode_ReglC", "V030000T")),
                ExportTiersFictif.Ligne(("Tiers", p + "C"), ("Nom", "CORRESP BELGE"), ("CP", "7700"), ("Ville", "MOUSCRON"), ("Pays", "BELGIQUE"),
                    ("Correspondant", "True"), ("Fournisseur", "True"), ("Fournisseur_cpt", "True"), ("cpt_Fauxil", "401CORR"),
                    ("Mode_ReglF", "V030F00T"), ("Etat_Tiers", "PAS D ECHANGE PALETTE"), ("Service_Pdf", "AFFT"), ("Tiers_Hayon", "True")),
                ExportTiersFictif.Total(3),
            ]);

            await using var a = await bdd.ConnecterAsync("admin");
            var src = new SourceExportWinfret([f]);
            var r = await new ImportWinfret(a).ExecuterAsync(src);
            Assert.True(r.Reussie, r.Erreur);
            Assert.Equal(3, r.Lues["tiers"]);
            Assert.True(src.Resume!.TiersConformes);
            Assert.DoesNotContain("fin", r.Integrees.Keys);          // seul, l'export des tiers ne rend aucun tiers inactif
            Assert.Contains("tiers_complements", r.Integrees.Keys);

            using var c = new NpgsqlConnection(bdd.ChaineAdmin);
            var alpha = c.QuerySingle("""
                select t.raison_sociale, t.adresse1, t.code_postal, t.ville, t.pays_code, t.est_donneur_ordre, t.compte_auxiliaire_client,
                       t.siren, t.tva_intra, t.telephone, t.ref_facture_obligatoire, t.memo_interne, t.info_documents, t.actif, t.bloque,
                       t.delai_paiement_jours, t.fin_de_mois, m.code as mode
                  from fg.tiers t left join fg.modes_reglement m on m.id = t.mode_reglement_id where t.code = @code
                """, new { code = p + "A" });
            Assert.Equal("TRANSPORTS ALPHA", (string)alpha.raison_sociale);
            Assert.Equal("411ALPHA", (string)alpha.compte_auxiliaire_client);
            Assert.Equal("552100554", (string)alpha.siren);
            Assert.Equal("FR40552100554", (string)alpha.tva_intra);
            Assert.True((bool)alpha.est_donneur_ordre);
            Assert.True((bool)alpha.ref_facture_obligatoire);
            Assert.True((bool)alpha.actif);
            Assert.False((bool)alpha.bloque);
            Assert.Equal(30, (int)alpha.delai_paiement_jours);     // 30 jours date de facture pour tous :
            Assert.False((bool)alpha.fin_de_mois);                // le délai Winfret (« fin de mois ») n'est pas repris
            Assert.Equal("CHQ", (string)alpha.mode);
            Assert.Equal("Quai n°3", (string)alpha.info_documents);

            var bloque = c.QuerySingle("""
                select t.bloque, t.motif_blocage, t.fin_de_mois, m.code as mode
                  from fg.tiers t left join fg.modes_reglement m on m.id = t.mode_reglement_id where t.code = @code
                """, new { code = p + "B" });
            Assert.True((bool)bloque.bloque);
            Assert.Equal("COMPTE BLOQUE", (string)bloque.motif_blocage);
            Assert.Equal("VIR", (string)bloque.mode);
            Assert.False((bool)bloque.fin_de_mois);

            var corr = c.QuerySingle("""
                select t.pays_code, t.est_correspondant, t.est_sous_traitant, t.compte_auxiliaire_fournisseur, t.bloque, t.memo_interne,
                       t.hayon_defaut, s.code as service, mf.code as mode_f, t.delai_paiement_fournisseur_jours as jours_f
                  from fg.tiers t left join fg.services s on s.id = t.service_defaut_id
                  left join fg.modes_reglement mf on mf.id = t.mode_reglement_fournisseur_id where t.code = @code
                """, new { code = p + "C" });
            Assert.Equal("BE", (string)corr.pays_code);
            Assert.True((bool)corr.est_correspondant);
            Assert.True((bool)corr.est_sous_traitant);
            Assert.Equal("401CORR", (string)corr.compte_auxiliaire_fournisseur);
            Assert.False((bool)corr.bloque);                                       // remarque sans case « bloquée » : au mémo
            Assert.Contains("PAS D ECHANGE PALETTE", (string)corr.memo_interne);
            Assert.True((bool)corr.hayon_defaut);
            Assert.Equal("AFFRETEMENT", (string)corr.service);
            Assert.Equal("VIR", (string)corr.mode_f);
            Assert.Equal(30, (int)corr.jours_f);

            // Le tiers bloqué ne peut pas être pris dans un dossier.
            await using var e = await bdd.ConnecterAsync("exploit");
            var idB = Valeur<long>("select id from fg.tiers where code = @code", new { code = p + "B" });
            var ex = await Assert.ThrowsAnyAsync<Exception>(() => Livre(e, idB, 50));
            Assert.Contains("COMPTE BLOQUE", ex.Message);

            // Rejouer : rien n'est doublé.
            var r2 = await new ImportWinfret(a).ExecuterAsync(new SourceExportWinfret([f]));
            Assert.True(r2.Reussie, r2.Erreur);
            Assert.Equal(3, Valeur<int>("select count(*)::int from fg.tiers where code like @p", new { p = p + "%" }));
            Assert.Equal(3, r2.Integrees["tiers"].Maj);
        }
        finally { Directory.Delete(dossier, true); }
    }

    [Fact]
    public async Task Fusionner_deux_doublons_ne_perd_ni_le_blocage_ni_le_compte_comptable()
    {
        await using var admin = await bdd.ConnecterAsync("admin");
        var garde = await Tiers(admin, "TFG" + Hasard());
        var absorbe = await Tiers(admin, "TFA" + Hasard());
        Executer("""
            update fg.tiers set compte_auxiliaire_client = '411GARDE' where id = @garde;
            update fg.tiers set bloque = true, motif_blocage = 'Impayés', compte_auxiliaire_client = '411ANCIEN',
                                compte_auxiliaire_fournisseur = '401ANCIEN', siren = '552100554' where id = @absorbe;
            """, new { garde, absorbe });
        await new FgTransports.Donnees.Depots.DepotTiers(admin).FusionnerAsync(garde, absorbe);

        using var c = new NpgsqlConnection(bdd.ChaineAdmin);
        var t = c.QuerySingle("select bloque, motif_blocage, compte_auxiliaire_client, compte_auxiliaire_fournisseur, siren, memo_interne from fg.tiers where id = @garde",
            new { garde });
        Assert.True((bool)t.bloque);
        Assert.Equal("Impayés", (string)t.motif_blocage);
        Assert.Equal("411GARDE", (string)t.compte_auxiliaire_client);
        Assert.Equal("401ANCIEN", (string)t.compte_auxiliaire_fournisseur);
        Assert.Equal("552100554", (string)t.siren);
        Assert.Contains("411ANCIEN", (string)t.memo_interne);
    }
}
