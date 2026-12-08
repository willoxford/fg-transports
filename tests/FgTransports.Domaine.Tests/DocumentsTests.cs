using FgTransports.Documents;

namespace FgTransports.Domaine.Tests;

public class DocumentsTests
{
    public static SocieteDoc Societe => new("TRANSPORTS MAZZARIOL", "SAS", "3 rue des Acacias", "33210", "MAZÈRES", "FR", "05 57 31 14 80",
        "logistique33@transportsmazzariol.fr", "110 000 €", "4941A", "FR94347574857", "34757485700046", null);

    public static AdresseDoc Adr(string nom, string cp, string ville) => new(nom, ["ZA du Champ Labarte"], cp, ville, "FR", "05 53 00 00 00", "8h-12h / 14h-17h");

    [Fact]
    public void Code128_jeu_C_pour_les_chiffres()
        => Assert.Equal([105, 12, 34, 82, 106], Code128.Symboles("1234"));

    [Fact]
    public void Code128_jeu_B_pour_les_lettres()
        => Assert.Equal([104, 33, 34, 102, 106], Code128.Symboles("AB"));

    [Fact]
    public void Code128_numero_de_dossier_et_code_destinataire()
    {
        var s = Code128.Symboles("10676341 / CDISC33CES");
        Assert.Equal(105, s[0]);                 // commence en jeu C (chiffres)
        Assert.Equal(106, s[^1]);
        Assert.Contains(100, s);                 // passe en jeu B pour le texte
        Assert.Equal(0, Code128.Largeurs("10676341 / CDISC33CES").Sum() % 11 - 2); // 11 modules par symbole + 2 pour la fin
    }

    [Fact]
    public void Les_quatre_documents_se_produisent_en_pdf()
    {
        var cmr = new CmrDoc("10676340", "BEADE TRANSPORT", Adr("BEADE TRANSPORT", "47450", "Colayrac-Saint-Cirq"), Adr("PB DEVELOPPEMENT", "62730", "Marck"),
            new DateTime(2026, 12, 1), new DateTime(2026, 12, 3), "261103849", "NR105107", [new LigneColisDoc(1, "PAL.", "Vins en cartons")], 1, 520, null, 1.2m,
            "03/12 - HAY", true, new PalettesEuropeDoc(1, null, 1, null), new AdrDoc("1203", "3", "II", "ESSENCE", "20 L"), Societe);
        var manifeste = new ManifesteDoc("11578069", "CHRIS33CAZ", "TRACTION", Adr("MAZZARIOL 59", "59810", "LESQUIN"), DateTime.Now, DateTime.Now.AddHours(9),
            28, 19487, 16.4m, "SR-001-AA",
            Enumerable.Range(0, 12).Select(i => new LigneManifesteDoc("BEADE TRANSPORT", $"1067634{i}", Adr("BEADE", "47450", "COLAYRAC"), Adr("PB DEV", "62730", "MARCK"),
                "1 PAL.\n520 kg / 0,00 m3 / 1,20 ml", "03/12 - HAY")).ToList(), Societe);
        var etiquette = new EtiquetteDoc("10676341", "CDISC33CES", "33", Adr("HEPPNER", "59116", "HOUPLINES"), "NR105107", Adr("CDISCOUNT C", "33610", "CESTAS"),
            "64020408", 1, 3, Societe);
        var conf = new ConfirmationDoc("10676341", ModeConfirmation.Complet, "LUDOVIC", "05.57.31.14.80", "logistique33@transportsmazzariol.fr",
            Adr("ROUTES DU PÉRIGORD", "24750", "BOULAZAC"), 1, Adr("HEPPNER", "59116", "HOUPLINES"), new DateTime(2026, 12, 2), "NR105107", "64020408",
            Adr("CDISCOUNT C", "33610", "CESTAS"), new DateTime(2026, 12, 8), null, "1 PAL CONS 80X120", 16.3m, 0.4m, "08/12 - 8H30", 450m,
            "Les instructions de ce document doivent être suivies dans le strict respect de la réglementation sociale…", "NOS AGENCES SONT DES ENTITÉS DISTINCTES…", Societe);
        IGabarit[] docs = [new GabaritCmr(cmr), new GabaritManifeste(manifeste), new GabaritEtiquette(etiquette, new FormatsDoc()), new GabaritConfirmation(conf)];
        var sortie = Environment.GetEnvironmentVariable("FG_DOCS_APERCU");
        foreach (var d in docs)
        {
            var pdf = PdfTraceur.Produire(d);
            Assert.True(pdf.Length > 1000);
            Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
            if (sortie is not null) File.WriteAllBytes(Path.Combine(sortie, string.Concat(d.Titre.Select(c => char.IsLetterOrDigit(c) ? c : '_')) + ".pdf"), pdf);
        }
        Assert.Equal(2, CompterPages(PdfTraceur.Produire(docs[1]))); // 12 lignes → 2 pages de manifeste
    }

    private static int CompterPages(byte[] pdf)
        => System.Text.RegularExpressions.Regex.Matches(System.Text.Encoding.Latin1.GetString(pdf), @"/Type\s*/Page[^s]").Count;
}
