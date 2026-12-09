using System.IO;
using System.Windows;
using System.Windows.Input;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>
/// Demande le type d'une pièce jointe (commande, CMR signée, BL…) au moment où on la joint au dossier.
/// La liste vient de Paramètres > Documents ; le statut que le type pose est affiché sous chaque type.
/// </summary>
public partial class FenetreTypeDocument : Window
{
    private FenetreTypeDocument() { InitializeComponent(); }

    /// <returns>Le type choisi, ou null si l'utilisateur ne veut pas joindre ce fichier.</returns>
    public static TypeDocument? Choisir(Window? proprietaire, string fichier, IReadOnlyList<TypeDocument> types, long? parDefaut,
        int numero = 1, int total = 1)
    {
        var f = new FenetreTypeDocument { Owner = proprietaire };
        f.NomFichier.Text = (total > 1 ? $"Fichier {numero} sur {total} : " : "Fichier : ") + Path.GetFileName(fichier);
        f.Liste.ItemsSource = types;
        f.Liste.SelectedItem = types.FirstOrDefault(t => t.Id == parDefaut) ?? types.FirstOrDefault();
        f.Loaded += (_, _) =>
        {
            if (f.Liste.ItemContainerGenerator.ContainerFromItem(f.Liste.SelectedItem) is UIElement el) el.Focus();
            else f.Liste.Focus();
        };
        return f.ShowDialog() == true ? f.Liste.SelectedItem as TypeDocument : null;
    }

    private void Valider_Click(object sender, RoutedEventArgs e)
    {
        if (Liste.SelectedItem is null) return;
        DialogResult = true;
    }

    private void Liste_MouseDoubleClick(object sender, MouseButtonEventArgs e) => Valider_Click(sender, e);
}
