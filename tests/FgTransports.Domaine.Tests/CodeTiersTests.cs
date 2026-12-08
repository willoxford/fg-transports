using FgTransports.Domaine.Tiers;

namespace FgTransports.Domaine.Tests;

public class CodeTiersTests
{
    private readonly GenerateurCodeTiers _g = new();
    private static readonly Func<string, bool> AucunPris = _ => false;

    [Theory]
    [InlineData("BEADE TRANSPORT", "47450", "Colayrac-Saint-Cirq", "BEADE47COL")] // exemple du cahier des charges
    [InlineData("Transports Mazzariol", "33210", "Mazères", "TRANS33MAZ")]
    [InlineData("SARL DUPONT", "33000", "Bordeaux", "DUPON33BOR")]                // forme juridique ignorée
    [InlineData("S.A.S. Martin et fils", "59000", "Lille", "MARTI59LIL")]
    [InlineData("STE LEROY", "59810", "Lesquin", "LEROY59LES")]
    [InlineData("Ets Éèàç Ölçü", "31000", "Évreux", "EEACO31EVR")]               // accents retirés
    [InlineData("LE BON TRANSPORT", "75001", "Paris", "LEBON75PAR")]              // les mots sont collés
    [InlineData("SNCF", "75001", "Paris", "SNCF75PAR")]                           // nom court
    [InlineData("SAS", "75001", "Paris", "SAS75PAR")]                             // on garde au moins un mot
    [InlineData("L'Épi d'or", "45000", "Orléans", "LEPID45ORL")]
    [InlineData("DUPONT", "7000", "Mons", "DUPON70MON")]                          // étranger : 2 premiers chiffres du CP
    [InlineData("GARCIA LOGISTICA", "08001", "Barcelona", "GARCI08BAR")]
    [InlineData("SMITH LTD", "SW1A 1AA", "London", "SMITHSWLON")]                 // CP avec lettres
    [InlineData("AB", "33000", "Y", "AB33Y")]
    [InlineData("M. MARTIN", "47000", "Agen", "MARTI47AGE")]                     // civilités ignorées
    [InlineData("Mme Dubois", "33000", "Bordeaux", "DUBOI33BOR")]
    [InlineData("MLLE Petit", "59000", "Lille", "PETIT59LIL")]
    public void Propose_le_code_selon_la_regle(string nom, string cp, string ville, string attendu)
        => Assert.Equal(attendu, _g.Proposer(nom, cp, ville, AucunPris));

    [Fact]
    public void Ajoute_un_chiffre_si_le_code_existe_deja()
    {
        var pris = new HashSet<string> { "BEADE47COL", "BEADE47COL1" };
        Assert.Equal("BEADE47COL2", _g.Proposer("BEADE TRANSPORT", "47450", "Colayrac", pris.Contains));
    }

    [Fact]
    public void Un_seul_code_pris_donne_le_suffixe_1()
        => Assert.Equal("BEADE47COL1", _g.Proposer("BEADE", "47450", "Colayrac", c => c == "BEADE47COL"));

    [Fact]
    public async Task Version_asynchrone_interroge_la_base_une_fois()
    {
        var appels = 0;
        var code = await _g.ProposerAsync("BEADE", "47450", "Colayrac", prefixe =>
        {
            appels++;
            Assert.Equal("BEADE47COL", prefixe);
            return Task.FromResult<IReadOnlySet<string>>(new HashSet<string> { "BEADE47COL" });
        });
        Assert.Equal("BEADE47COL1", code);
        Assert.Equal(1, appels);
    }

    [Fact]
    public void Liste_des_mots_ignores_parametrable()
    {
        var g = GenerateurCodeTiers.DepuisParametre("GROUPE; SARL");
        Assert.Equal("ALPHA33BOR", g.Proposer("Groupe Alpha", "33000", "Bordeaux", AucunPris));
        Assert.Equal("SASAL33BOR", g.Proposer("SAS Alpha", "33000", "Bordeaux", AucunPris)); // SAS n'est plus dans la liste
    }

    [Fact]
    public void Rien_a_proposer_sans_donnees()
        => Assert.Equal("", _g.Proposer("", "", "", AucunPris));

    [Theory]
    [InlineData("BEADE47COL", null)]
    [InlineData("NON_AFFECTE", null)]
    [InlineData("", "Le code tiers est obligatoire.")]
    [InlineData("beade47col", "Le code tiers ne contient que des lettres majuscules sans accent, des chiffres, « _ » ou « - ».")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTU", "Le code tiers ne doit pas dépasser 20 caractères.")]
    public void Verifie_un_code_saisi(string code, string? erreur)
        => Assert.Equal(erreur, GenerateurCodeTiers.VerifierCodeSaisi(code));

    [Fact]
    public void Met_en_forme_un_code_saisi()
        => Assert.Equal("BEADE47COL", GenerateurCodeTiers.MettreEnForme(" beadé 47 col "));
}
