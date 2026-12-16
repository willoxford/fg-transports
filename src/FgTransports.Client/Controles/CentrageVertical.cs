using System.Windows;
using System.Windows.Controls;

namespace FgTransports.Client.Controles;

/// <summary>
/// Barres de filtres (retour de test, 16/12/2026) : dans une rangée, champs et libellés de hauteurs différentes
/// (liste déroulante, zone de texte, choix d'un tiers…) sont tous centrés en hauteur, sur la même ligne.
/// Posé sur tous les <see cref="WrapPanel"/> par le style commun ; un élément qui choisit lui-même son alignement le garde.
/// </summary>
public static class CentrageVertical
{
    public static readonly DependencyProperty ActifProperty = DependencyProperty.RegisterAttached(
        "Actif", typeof(bool), typeof(CentrageVertical), new PropertyMetadata(false, Changer));

    public static bool GetActif(DependencyObject o) => (bool)o.GetValue(ActifProperty);
    public static void SetActif(DependencyObject o, bool v) => o.SetValue(ActifProperty, v);

    private static void Changer(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        if (o is not Panel p) return;
        if ((bool)e.NewValue) p.LayoutUpdated += (_, _) => Centrer(p);
    }

    private static void Centrer(Panel p)
    {
        if (!GetActif(p)) return;
        foreach (UIElement u in p.Children)
        {
            if (u is not FrameworkElement f || f.VerticalAlignment == VerticalAlignment.Center) continue;
            // Seulement l'alignement par défaut (« étiré ») : un alignement voulu dans l'écran est respecté.
            var source = DependencyPropertyHelper.GetValueSource(f, FrameworkElement.VerticalAlignmentProperty).BaseValueSource;
            if (source is BaseValueSource.Default or BaseValueSource.DefaultStyle or BaseValueSource.DefaultStyleTrigger)
                f.VerticalAlignment = VerticalAlignment.Center;
        }
    }
}
