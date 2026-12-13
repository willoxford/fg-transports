using FgTransports.Domaine.Tiers;

namespace FgTransports.Domaine.Tests;

public class ClassementDoublonsTests
{
    private static EmpreinteTiers T(long id, string nom, string? adr = null, string ville = "Bordeaux", string? siren = null, string? code = null)
        => new(id, code ?? "C" + id, nom, adr, "33000", ville, "FR", siren, null);

    private static Func<long, ActiviteTiers> Activite(params (long Id, int N, int Annee)[] a)
        => id => a.Where(x => x.Id == id).Select(x => new ActiviteTiers(x.N, new DateTime(x.Annee, 6, 1))).FirstOrDefault() ?? ActiviteTiers.Aucune;

    [Fact]
    public void Les_groupes_les_plus_surs_viennent_en_premier()
    {
        var memeAdresseSeulement = new[] { T(1, "ALPHA", "ZONE INDUSTRIELLE"), T(2, "OMEGA", "ZONE INDUSTRIELLE") };
        var nomProche = new[] { T(3, "DUPONT LOGISTIQUE"), T(4, "DUPOND LOGISTIQUE") };
        var nomIdentique = new[] { T(5, "TRANSPORTS BEADE"), T(6, "BEADE TRANSPORT") };
        var memeSiren = new[] { T(7, "GAMMA", siren: "347574857"), T(8, "GAMMA SAS", ville: "Lyon", siren: "347574857") };
        var classes = ClassementDoublons.Classer([memeAdresseSeulement, nomProche, nomIdentique, memeSiren], _ => ActiviteTiers.Aucune);
        Assert.Equal([7L, 5L, 3L, 1L], classes.Select(g => Math.Min(g.Tiers[0].Id, g.Tiers[1].Id)));
        Assert.Equal(CertitudeDoublon.TresProbable, classes[0].Certitude);
        Assert.Equal(CertitudeDoublon.TresProbable, classes[1].Certitude);
        Assert.Equal(CertitudeDoublon.AVerifier, classes[^1].Certitude);
    }

    [Fact]
    public void La_fiche_gardee_est_la_plus_utilisee_et_vient_en_tete()
    {
        var g = ClassementDoublons.Evaluer([T(1, "BEADE", code: "BEADE47COL1"), T(2, "BEADE", code: "BEADE47COL"), T(3, "BEADE", code: "BEADE47COL2")],
            Activite((1, 1200, 2026), (2, 15, 2021), (3, 1200, 2019)));
        Assert.Equal(1, g.Garde.Id);
        Assert.Equal(new long[] { 1, 2, 3 }, g.Tiers.Select(t => t.Id).Order());
        Assert.Equal(1, g.Tiers[0].Id);
    }

    [Fact]
    public void Une_fiche_complete_passe_avant_une_fiche_plus_utilisee()
    {
        var g = ClassementDoublons.Evaluer([T(1, "BEADE"), T(2, "BEADE", siren: "347574857")], Activite((1, 500, 2026)));
        Assert.Equal(2, g.Garde.Id);
    }

    [Fact]
    public void Un_groupe_est_aussi_sur_que_son_lien_le_plus_faible()
    {
        // 1 et 2 : même SIREN ; 3 seulement à la même adresse que 2.
        var g = ClassementDoublons.Evaluer(
            [T(1, "ALPHA", siren: "347574857"), T(2, "ALPHA BIS", "1 RUE X", "Lyon", siren: "347574857"), T(3, "ZETA", "1 RUE X", "Lyon")],
            _ => ActiviteTiers.Aucune);
        Assert.Equal(CertitudeDoublon.AVerifier, g.Certitude);
    }

    private static EmpreinteTiers TCp(long id, string nom, string cp, string ville)
        => new(id, "C" + id, nom, null, cp, ville, "FR", null, null);

    [Fact]
    public void Meme_nom_meme_ville_mais_autre_departement_n_est_pas_un_doublon()
        => Assert.Null(DetectionDoublons.Comparer(TCp(1, "DUPONT LOGISTIQUE", "33000", "SAINT DENIS"), TCp(2, "DUPONT LOGISTIQUE", "93200", "SAINT DENIS")));

    [Fact]
    public void Meme_nom_meme_ville_codes_postaux_differents_reste_a_verifier()
    {
        var g = ClassementDoublons.Evaluer([TCp(1, "BEADE", "33000", "BORDEAUX"), TCp(2, "BEADE", "33300", "BORDEAUX")], _ => ActiviteTiers.Aucune);
        Assert.Equal(CertitudeDoublon.AVerifier, g.Certitude);
    }

    [Fact]
    public void Meme_nom_meme_code_postal_est_tres_probable()
    {
        var g = ClassementDoublons.Evaluer([TCp(1, "BEADE", "33000", "BORDEAUX"), TCp(2, "BEADE", "33000", "BORDEAUX")], _ => ActiviteTiers.Aucune);
        Assert.Equal(CertitudeDoublon.TresProbable, g.Certitude);
    }
}
