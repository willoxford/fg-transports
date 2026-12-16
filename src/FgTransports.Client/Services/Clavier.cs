using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace FgTransports.Client.Services;

/// <summary>
/// Saisie au clavier : Entrée passe au champ suivant, comme Tab (sauf dans les zones de texte sur plusieurs lignes,
/// les boutons et les listes).
/// </summary>
public static class Clavier
{
    public static readonly DependencyProperty EntreeCommeTabProperty = DependencyProperty.RegisterAttached(
        "EntreeCommeTab", typeof(bool), typeof(Clavier), new PropertyMetadata(false, Change));

    public static bool GetEntreeCommeTab(DependencyObject o) => (bool)o.GetValue(EntreeCommeTabProperty);
    public static void SetEntreeCommeTab(DependencyObject o, bool v) => o.SetValue(EntreeCommeTabProperty, v);

    private static void Change(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement el) return;
        if ((bool)e.NewValue) el.PreviewKeyDown += SurTouche;
        else el.PreviewKeyDown -= SurTouche;
    }

    private static void SurTouche(object sender, KeyEventArgs e) => Traiter(e);

    /// <summary>Entrée comme Tab, pour une fenêtre qui fait d'abord ses propres sauts (fiche dossier).</summary>
    public static void Traiter(KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None) return;
        if (e.OriginalSource is not FrameworkElement source) return;
        switch (source)
        {
            case TextBox { AcceptsReturn: true }:
            case ButtonBase:
            case DataGrid:
            case DataGridCell:
            case ListBoxItem:
                return;
        }
        if (source is ComboBox { IsDropDownOpen: true }) return;
        if (FindParent<DataGrid>(source) is not null) return;
        if (source.Tag as string == "entree-libre") return;
        e.Handled = true;
        source.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
    }

    private static T? FindParent<T>(DependencyObject? o) where T : DependencyObject
    {
        while (o is not null)
        {
            if (o is T t) return t;
            o = o is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D
                ? System.Windows.Media.VisualTreeHelper.GetParent(o)
                : LogicalTreeHelper.GetParent(o);
        }
        return null;
    }
}
