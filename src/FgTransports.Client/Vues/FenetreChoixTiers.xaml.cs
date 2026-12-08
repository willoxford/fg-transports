using System.Windows;
using FgTransports.Client.Services;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>Choisir un chauffeur ou un sous-traitant (code + Entrée, ou petite liste).</summary>
public partial class FenetreChoixTiers : Window
{
    private FenetreChoixTiers() { InitializeComponent(); }

    public static TiersLigne? Choisir(Contexte ctx, Window? proprietaire, string titre, string explication, RoleTiers role = RoleTiers.SousTraitantOuChauffeur)
    {
        var f = new FenetreChoixTiers { Owner = proprietaire, Title = titre };
        f.Explication.Text = explication;
        f.Selecteur.Contexte = ctx;
        f.Selecteur.Role = role;
        f.Loaded += (_, _) => f.Selecteur.Focus();
        return f.ShowDialog() == true ? f.Selecteur.TiersChoisi : null;
    }

    private void Valider_Click(object sender, RoutedEventArgs e)
    {
        if (Selecteur.TiersChoisi is null) { Dialogues.Info("Tapez un code puis Entrée pour choisir."); return; }
        DialogResult = true;
    }
}
