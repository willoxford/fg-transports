using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FgTransports.Client.Services;
using FgTransports.Domaine.Systeme;

namespace FgTransports.Client.Vues;

/// <summary>
/// Retour de test n°48 : choisir une couleur dans une palette avec aperçu (pastille comme dans les listes),
/// le code « #RRVVBB » restant possible.
/// </summary>
public partial class FenetreCouleur : Window
{
    /// <summary>Palette proposée : 5 nuances claires à foncées de 10 teintes (choix d'affichage, pas une liste métier).</summary>
    private static readonly string[] Teintes =
    [
        "#FEE2E2", "#FFEDD5", "#FEF3C7", "#FEF9C3", "#DCFCE7", "#D1FAE5", "#CFFAFE", "#DBEAFE", "#EDE9FE", "#F3F4F6",
        "#FCA5A5", "#FDBA74", "#FCD34D", "#FDE047", "#86EFAC", "#6EE7B7", "#67E8F9", "#93C5FD", "#C4B5FD", "#D1D5DB",
        "#EF4444", "#F97316", "#F59E0B", "#EAB308", "#22C55E", "#10B981", "#06B6D4", "#3B82F6", "#8B5CF6", "#9CA3AF",
        "#DC2626", "#EA580C", "#D97706", "#CA8A04", "#16A34A", "#059669", "#0891B2", "#2563EB", "#7C3AED", "#6B7280",
        "#991B1B", "#9A3412", "#92400E", "#854D0E", "#166534", "#065F46", "#155E75", "#1E40AF", "#5B21B6", "#111827",
    ];

    private FenetreCouleur() : this(null) { }

    private FenetreCouleur(string? actuelle)
    {
        InitializeComponent();
        Palette.ItemsSource = Teintes;
        Code.Text = Couleurs.Normaliser(actuelle) ?? "";
        Loaded += (_, _) => { Code.Focus(); Code.SelectAll(); };
    }

    /// <summary>La couleur choisie (« #RRVVBB »), ou null si on annule.</summary>
    public static string? Choisir(Window? proprietaire, string? actuelle)
    {
        var f = new FenetreCouleur(actuelle) { Owner = proprietaire };
        return f.ShowDialog() == true ? Couleurs.Normaliser(f.Code.Text) : null;
    }

    private void Teinte_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string c }) Code.Text = c;
    }

    private void Code_TextChanged(object sender, TextChangedEventArgs e)
    {
        var c = Couleurs.Normaliser(Code.Text);
        if (c is null)
        {
            Apercu.Background = Brushes.Transparent;
            ApercuTexte.Foreground = (Brush)FindResource("TexteDiscret");
            ApercuTexte.Text = Code.Text.Length == 0 ? "APERÇU" : "CODE INCORRECT";
            return;
        }
        Apercu.Background = (Brush)new BrushConverter().ConvertFromString(c)!;
        ApercuTexte.Foreground = Contraste.TexteNoir(c) ? Brushes.Black : Brushes.White;
        ApercuTexte.Text = "APERÇU";
    }

    private void Valider_Click(object sender, RoutedEventArgs e)
    {
        if (Couleurs.Normaliser(Code.Text) is null) { Dialogues.Info("Choisissez une couleur ou tapez un code comme #F6D04D."); return; }
        DialogResult = true;
    }
}
