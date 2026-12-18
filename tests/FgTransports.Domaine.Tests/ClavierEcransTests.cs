using System.Text.RegularExpressions;
using Xunit;

namespace FgTransports.Domaine.Tests;

/// <summary>
/// Saisie au clavier (cahier des charges §5, chantier du 18/12/2026) vérifiée sur les fichiers des écrans : Échap ferme
/// chaque fenêtre, Ctrl+S enregistre partout où l'on enregistre. Une fenêtre ajoutée sans ces raccourcis fait échouer le test.
/// </summary>
public class ClavierEcransTests
{
    private static readonly string Vues = Path.Combine(TrouverRacine(), "src", "FgTransports.Client", "Vues");

    private static string TrouverRacine()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "FgTransports.sln"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("Racine du dépôt introuvable.");
    }

    /// <summary>Les fenêtres (pas les onglets), avec le texte de leur écran et de leur code.</summary>
    private static IEnumerable<(string Nom, string Xaml, string Code)> Fenetres() =>
        Directory.EnumerateFiles(Vues, "*.xaml")
            .Select(f => (Nom: Path.GetFileNameWithoutExtension(f), Xaml: File.ReadAllText(f),
                          Code: File.Exists(f + ".cs") ? File.ReadAllText(f + ".cs") : ""))
            .Where(x => Regex.IsMatch(x.Xaml, @"^\s*(<\?xml[^>]*>\s*)?<Window\b"));

    [Fact]
    public void Echap_ferme_chaque_fenetre()
    {
        // La fenêtre principale se ferme par le logiciel lui-même (Échap n'y quitte pas tout).
        var sansEchap = Fenetres()
            .Where(x => x.Nom != "FenetrePrincipale")
            .Where(x => !x.Xaml.Contains("IsCancel=\"True\"") && !x.Code.Contains("Key.Escape"))
            .Select(x => x.Nom).ToList();
        Assert.True(sansEchap.Count == 0, "Fenêtre sans Échap : " + string.Join(", ", sansEchap));
    }

    // Bouton principal (IsDefault) dont le texte est Enregistrer / Valider / OK : le seul que Ctrl+S actionne.
    private static readonly Regex BoutonDefautEnregistre = new(
        "<Button(?=[^>]*IsDefault=\"True\")(?=[^>]*Content=\"(Enregistrer|Valider|OK\"))[^>]*>");

    [Fact]
    public void Ctrl_S_n_actionne_que_les_boutons_qui_enregistrent()
    {
        Assert.True(FgTransports.Domaine.Systeme.Raccourcis.EstBoutonEnregistrer("Enregistrer"));
        Assert.True(FgTransports.Domaine.Systeme.Raccourcis.EstBoutonEnregistrer("Valider le règlement"));
        Assert.True(FgTransports.Domaine.Systeme.Raccourcis.EstBoutonEnregistrer("OK"));
        foreach (var t in new[] { "Émettre l'avoir", "Supprimer", "Exporter…", "Joindre", "OK pour supprimer", null })
            Assert.False(FgTransports.Domaine.Systeme.Raccourcis.EstBoutonEnregistrer(t));
    }

    [Fact]
    public void Ctrl_S_enregistre_partout_ou_l_on_enregistre()
    {
        // Ctrl+S : raccourci propre à la fenêtre, ou bouton principal (IsDefault) actionné par Clavier.InstallerCtrlS.
        var enregistrer = new Regex("Content=\"(Enregistrer|Valider|OK)[^\"]*\"");
        var sansCtrlS = Fenetres()
            .Where(x => enregistrer.IsMatch(x.Xaml))
            .Where(x => !x.Code.Contains("Key.S, ModifierKeys.Control") && !BoutonDefautEnregistre.IsMatch(x.Xaml)
                        && !Regex.IsMatch(x.Xaml, "Key=\"S\" Modifiers=\"Control\""))
            .Select(x => x.Nom).ToList();
        Assert.True(sansCtrlS.Count == 0, "Fenêtre où l'on enregistre sans Ctrl+S : " + string.Join(", ", sansCtrlS));
        Assert.Contains("Clavier.InstallerCtrlS()", File.ReadAllText(Path.Combine(Vues, "..", "App.xaml.cs")));
    }

    [Fact]
    public void Les_raccourcis_du_cahier_des_charges_sont_branches()
    {
        string Code(string nom) => File.ReadAllText(Path.Combine(Vues, nom + ".xaml.cs")) + File.ReadAllText(Path.Combine(Vues, nom + ".xaml"));
        var principale = Code("FenetrePrincipale");
        Assert.Matches(@"Key\.A|Key=""A""", principale);      // Alt+A : nouveau dossier
        Assert.Matches(@"Key\.K|Key=""K""", principale);      // Ctrl+K : recherche globale
        Assert.Contains("Key.F2", Code("ListeDossiers"));     // F2 : modifier
        Assert.Contains("Key.D", Code("ListeDossiers"));      // Ctrl+D : dupliquer
        Assert.Contains("Key.S, ModifierKeys.Control", Code("FenetreDossier"));
        Assert.Contains("Clavier.Traiter", Code("FenetreDossier"));   // Entrée passe au champ suivant
    }
}
