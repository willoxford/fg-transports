using FgTransports.Domaine.Tiers;

namespace FgTransports.Domaine.Tests;

public class DoublonsTests
{
    private static EmpreinteTiers T(long id, string nom, string? adr = null, string cp = "33000", string ville = "Bordeaux",
        string? siren = null, string? tva = null)
        => new(id, "C" + id, nom, adr, cp, ville, "FR", siren, tva);

    [Fact]
    public void Meme_siren()
    {
        var d = DetectionDoublons.Comparer(T(0, "ALPHA", siren: "347574857"), T(1, "Tout autre nom", ville: "Lyon", siren: "347 574 857 00046"));
        Assert.NotNull(d);
        Assert.Contains(RaisonDoublon.MemeSiren, d!.Raisons);
    }

    [Fact]
    public void Siren_retrouve_dans_le_numero_de_tva()
    {
        var d = DetectionDoublons.Comparer(T(0, "ALPHA", siren: "347574857"), T(1, "BETA", ville: "Lyon", tva: "FR94347574857"));
        Assert.Contains(RaisonDoublon.MemeSiren, d!.Raisons);
    }

    [Fact]
    public void Meme_tva()
    {
        var d = DetectionDoublons.Comparer(T(0, "ALPHA", tva: "BE 0123.456.789"), T(1, "BETA", ville: "Lyon", tva: "be0123456789"));
        Assert.Contains(RaisonDoublon.MemeTva, d!.Raisons);
    }

    [Theory]
    [InlineData("TRANSPORTS BEADE", "BEADE TRANSPORT")]
    [InlineData("SARL Béade", "BEADE")]
    [InlineData("DUPONT LOGISTIQUE", "DUPOND LOGISTIQUE")]
    public void Nom_proche_dans_la_meme_ville(string a, string b)
    {
        var d = DetectionDoublons.Comparer(T(0, a), T(1, b));
        Assert.NotNull(d);
        Assert.Contains(RaisonDoublon.NomProcheMemeVille, d!.Raisons);
    }

    [Fact]
    public void Nom_proche_mais_autre_ville_n_est_pas_un_doublon()
        => Assert.Null(DetectionDoublons.Comparer(T(0, "BEADE TRANSPORT"), T(1, "BEADE TRANSPORT", ville: "Agen", cp: "47000")));

    [Fact]
    public void Noms_differents_meme_ville_ne_sont_pas_des_doublons()
        => Assert.Null(DetectionDoublons.Comparer(T(0, "ALPHA LOGISTIQUE"), T(1, "OMEGA FRET")));

    [Fact]
    public void Meme_adresse()
    {
        var d = DetectionDoublons.Comparer(T(0, "ALPHA", "3, rue des Acacias", "33210", "Mazères"),
                                           T(1, "OMEGA", "3 RUE DES ACACIAS", "33210", "MAZERES"));
        Assert.Contains(RaisonDoublon.MemeAdresse, d!.Raisons);
    }

    [Fact]
    public void Un_tiers_n_est_pas_son_propre_doublon()
        => Assert.Null(DetectionDoublons.Comparer(T(5, "ALPHA"), T(5, "ALPHA")));

    [Fact]
    public void Les_plus_surs_d_abord()
    {
        var nouveau = T(0, "BEADE TRANSPORT", "1 rue X", siren: "347574857");
        var res = DetectionDoublons.Rechercher(nouveau, [T(1, "BEADE TRANSPORTS"), T(2, "BEADE", "1 RUE X", siren: "347574857"), T(3, "ZZZ")]);
        Assert.Equal([2L, 1L], res.Select(r => r.Tiers.Id));
    }

    [Fact]
    public void Regroupe_les_doublons_en_chaine()
    {
        // 1 et 2 : même SIREN ; 2 et 3 : même adresse ; 4 seul.
        var tiers = new[]
        {
            T(1, "ALPHA", siren: "347574857", ville: "Lyon", cp: "69000"),
            T(2, "ALPHA SAS", "5 rue Y", siren: "347574857"),
            T(3, "GAMMA", "5 rue y"),
            T(4, "DELTA", "9 rue Z"),
        };
        var groupes = DetectionDoublons.Regrouper(tiers);
        Assert.Single(groupes);
        Assert.Equal([1L, 2L, 3L], groupes[0].Select(t => t.Id).Order());
    }
}
