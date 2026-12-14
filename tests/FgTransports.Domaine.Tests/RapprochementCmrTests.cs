using FgTransports.Domaine.Dossiers;

namespace FgTransports.Domaine.Tests;

public class RapprochementCmrTests
{
    private static readonly HashSet<string> Dossiers = ["10612345", "10654321", "10700001"];
    private static IReadOnlySet<string> Existants(IReadOnlyCollection<string> c) => c.Where(Dossiers.Contains).ToHashSet();

    [Fact]
    public void Le_code_barres_passe_avant_le_texte()
    {
        var r = RapprochementCmr.Rapprocher(new LecturePage(["10612345"], "Dossier 10654321"), Existants);
        Assert.Equal((EtatRapprochement.Trouve, "10612345", "code-barres"), (r.Etat, r.Numero, r.Methode));
    }

    [Fact]
    public void Sans_code_barres_le_numero_en_haut_de_page_suffit()
    {
        var r = RapprochementCmr.Rapprocher(new LecturePage([], "LETTRE DE VOITURE  N° 10654321  du 12/12/2026"), Existants);
        Assert.Equal(("10654321", "numéro en haut de page"), (r.Numero, r.Methode));
    }

    [Fact]
    public void Un_numero_qui_n_est_pas_un_dossier_est_ignore()
    {
        var r = RapprochementCmr.Rapprocher(new LecturePage(["99999999"], "SIRET 34757485700012 tél 0556000000", "N° 10700001"), Existants);
        Assert.Equal(("10700001", "lecture de l'image"), (r.Numero, r.Methode));
    }

    [Fact]
    public void Deux_dossiers_sur_la_meme_page_reste_a_ranger_a_la_main()
    {
        var r = RapprochementCmr.Rapprocher(new LecturePage([], "10612345 et 10654321"), Existants);
        Assert.Equal(EtatRapprochement.Ambigu, r.Etat);
        Assert.Null(r.Numero);
        Assert.Equal(2, r.Possibles.Count);
    }

    [Fact]
    public void Page_blanche_inconnue()
        => Assert.Equal(EtatRapprochement.Inconnu, RapprochementCmr.Rapprocher(new LecturePage([], "", null), Existants).Etat);

    [Fact]
    public void Un_numero_colle_a_d_autres_chiffres_n_est_pas_pris()
        => Assert.Empty(RapprochementCmr.Candidats("1061234567890123"));
}
