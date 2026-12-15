using FgTransports.Domaine.Tiers;

namespace FgTransports.Domaine.Tests;

/// <summary>1.33.0 — retour de test n°41 : recherche des doublons de tiers (données inventées).</summary>
public class RechercheDoublonsTiersTests
{
    private static EmpreinteTiers T(long id, string code, string nom, string cp, string ville, string? siren = null, string? tva = null)
        => new(id, code, nom, null, cp, ville, "FR", siren, tva);

    [Fact]
    public void Meme_siren_est_propose_tout_de_suite_meme_si_rien_d_autre_ne_ressemble()
    {
        var p = RechercheDoublonsTiers.Comparer(
            T(1, "LOGIBRU", "Logiplus Bruges", "33520", "BRUGES", siren: "123456789"),
            T(2, "LPMERI", "Logiplus Mérignac", "33700", "MERIGNAC", siren: "123456789"));
        Assert.NotNull(p);
        Assert.True(p!.Immediat);
        Assert.Contains("même SIREN", p.Criteres);
    }

    [Fact]
    public void Meme_tva_est_propose_tout_de_suite()
    {
        var p = RechercheDoublonsTiers.Comparer(
            T(1, "AAA", "Alpha", "33000", "BORDEAUX", tva: "FR12 123456789"),
            T(2, "ZZZ", "Zeta", "59000", "LILLE", tva: "fr12123456789"));
        Assert.True(p?.Immediat);
    }

    [Fact]
    public void Deux_criteres_suffisent_nom_proche_et_meme_ville()
    {
        var p = RechercheDoublonsTiers.Comparer(
            T(1, "DUPTRA", "Transports Dupuis", "33000", "BORDEAUX"),
            T(2, "TDUP33", "SARL Dupuis Transports", "33100", "BORDEAUX"));
        Assert.NotNull(p);
        Assert.False(p!.Immediat);
        Assert.Equal(["raison sociale proche", "même ville"], p.Criteres);
    }

    [Fact]
    public void Code_proche_et_meme_code_postal_suffisent()
    {
        var p = RechercheDoublonsTiers.Comparer(
            T(1, "MART01", "Martin Logistique", "47000", "AGEN"),
            T(2, "MART02", "Entrepôt du Sud", "47000", "AGEN"));
        Assert.NotNull(p);
        Assert.Contains("code proche", p!.Criteres);
    }

    [Fact]
    public void Un_seul_critere_ne_suffit_pas()
    {
        // Même ville seulement : deux entreprises différentes de la même ville ne sont pas proposées.
        Assert.Null(RechercheDoublonsTiers.Comparer(
            T(1, "ALPHA", "Alpha Emballages", "33000", "BORDEAUX"),
            T(2, "OMEGA", "Oméga Bois", "33000", "BORDEAUX")));
        // Ville et code postal ensemble comptent pour un seul critère (le lieu) : le cas ci-dessus a les deux.
        Assert.False(RechercheDoublonsTiers.CodesProches("ALPHA", "OMEGA"));
    }

    [Fact]
    public void La_recherche_trouve_les_paires_les_plus_sures_d_abord_sans_doublon_de_paire()
    {
        var tiers = new[]
        {
            T(1, "DUPTRA", "Transports Dupuis", "33000", "BORDEAUX"),
            T(2, "TDUP33", "Dupuis Transports", "33000", "BORDEAUX"),
            T(3, "LOGIBRU", "Logiplus Bruges", "33520", "BRUGES", siren: "123456789"),
            T(4, "LPMERI", "Logiplus Mérignac", "33700", "MERIGNAC", siren: "123456789"),
            T(5, "OMEGA", "Oméga Bois", "59000", "LILLE"),
        };
        var paires = RechercheDoublonsTiers.Chercher(tiers);
        Assert.Equal(2, paires.Count);
        Assert.True(paires[0].Immediat);
        Assert.Equal((3L, 4L), (paires[0].A.Id, paires[0].B.Id));
        Assert.Equal((1L, 2L), (paires[1].A.Id, paires[1].B.Id));
    }

    /// <summary>
    /// 1.42.0 — la recherche rapide (tiers préparés une seule fois, traitement en parallèle) doit trouver exactement
    /// les mêmes paires, avec les mêmes critères, que la règle d'origine appliquée à toutes les paires possibles.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void La_recherche_rapide_trouve_exactement_les_memes_paires_que_la_regle(int graine)
    {
        var r = new Random(graine);
        string[] syllabes = ["MAR", "TIN", "BER", "NARD", "DU", "BOIS", "LEC", "PE", "TIT", "FA", "BRE"];
        string[] formes = ["SARL", "SAS", "TRANSPORTS", "ETS", "", ""];
        string Nom() => string.Concat(Enumerable.Range(0, r.Next(1, 4)).Select(_ => syllabes[r.Next(syllabes.Length)]));
        var tiers = new List<EmpreinteTiers>();
        for (var i = 1; i <= 800; i++)
        {
            var nom = (formes[r.Next(formes.Length)] + " " + Nom() + (r.Next(3) == 0 ? " " + Nom() : "")).Trim();
            var v = r.Next(25);
            tiers.Add(new EmpreinteTiers(i, Nom() + i.ToString("000"), r.Next(15) == 0 ? "" : nom, null,
                r.Next(10) == 0 ? null : (33000 + v % 12).ToString(), r.Next(10) == 0 ? null : "VILLE " + v, "FR",
                r.Next(8) == 0 ? (100000000 + r.Next(30)).ToString() : null,
                r.Next(12) == 0 ? "FR12" + (100000000 + r.Next(30)) : null));
        }

        var attendu = new List<string>();
        for (var i = 0; i < tiers.Count; i++)
        for (var j = i + 1; j < tiers.Count; j++)
            if (RechercheDoublonsTiers.Comparer(tiers[i], tiers[j]) is { } p)
                attendu.Add($"{p.A.Id}-{p.B.Id}:{p.Explication}:{p.Immediat}");

        var obtenu = RechercheDoublonsTiers.Chercher(tiers).Select(p => $"{p.A.Id}-{p.B.Id}:{p.Explication}:{p.Immediat}").ToList();

        Assert.NotEmpty(attendu);
        Assert.Equal(attendu.Order(StringComparer.Ordinal), obtenu.Order(StringComparer.Ordinal));
    }
}

/// <summary>1.33.0 — retour de test n°48 : codes couleur tapés à la main.</summary>
public class CouleursTests
{
    [Theory]
    [InlineData("#F6D04D", "#F6D04D")]
    [InlineData("f6d04d", "#F6D04D")]
    [InlineData(" #5cb85c ", "#5CB85C")]
    [InlineData("#abc", "#AABBCC")]
    public void Un_code_couleur_est_mis_au_format(string saisi, string attendu)
        => Assert.Equal(attendu, Domaine.Systeme.Couleurs.Normaliser(saisi));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("rouge")]
    [InlineData("#12345G")]
    public void Ce_qui_n_est_pas_une_couleur_est_refuse(string? saisi) => Assert.Null(Domaine.Systeme.Couleurs.Normaliser(saisi));
}
