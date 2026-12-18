using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using FgTransports.Domaine.Systeme;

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

    /// <summary>
    /// Ctrl+S partout (cahier des charges §5) : dans une fenêtre qui n'a pas son propre Ctrl+S (petites fenêtres de saisie
    /// comme un règlement, une facture fournisseur, un mot de passe), Ctrl+S actionne le bouton principal (« Enregistrer »,
    /// « Valider »), comme un clic. Utile surtout là où Entrée passe au champ suivant.
    /// </summary>
    public static void InstallerCtrlS()
        => EventManager.RegisterClassHandler(typeof(Window), UIElement.KeyDownEvent, new KeyEventHandler(CtrlS));

    private static void CtrlS(object sender, KeyEventArgs e)
    {
        if (e.Handled || e.IsRepeat || e.Key != Key.S || Keyboard.Modifiers != ModifierKeys.Control || sender is not Window w) return;
        if (w.InputBindings.OfType<KeyBinding>().Any(b => b.Key == Key.S && b.Modifiers == ModifierKeys.Control)) return;
        if (w.CommandBindings.OfType<CommandBinding>().Any(b => b.Command == ApplicationCommands.Save)) return;
        if (BoutonParDefaut(w) is not { } bouton) return;
        e.Handled = true;
        bouton.Focus();   // la saisie en cours est validée avant l'enregistrement
        // Comme un vrai clic : lance aussi bien le Click que la Command du bouton.
        if (new ButtonAutomationPeer(bouton).GetPattern(PatternInterface.Invoke) is IInvokeProvider clic) clic.Invoke();
    }

    private static Button? BoutonParDefaut(DependencyObject o)
    {
        if (o is Button { IsDefault: true, IsVisible: true, IsEnabled: true } b && Raccourcis.EstBoutonEnregistrer(b.Content as string)) return b;
        var n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(o);
        for (var i = 0; i < n; i++)
            if (BoutonParDefaut(System.Windows.Media.VisualTreeHelper.GetChild(o, i)) is { } trouve) return trouve;
        return null;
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
