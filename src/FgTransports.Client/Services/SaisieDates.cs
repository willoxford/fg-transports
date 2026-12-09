using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using FgTransports.Domaine.Texte;

namespace FgTransports.Client.Services;

/// <summary>
/// Confort de saisie pour tous les champs date du logiciel (installé une fois au démarrage) :
/// <list type="bullet">
/// <item>saisie rapide (« 10 », « 1012 », « a », « d », « +3 »… voir <see cref="SaisieDate"/>), comprise en quittant le champ ou avec Entrée ;</item>
/// <item>flèches haut / bas : un jour de plus / de moins ;</item>
/// <item>boutons « Aujourd'hui » et « Effacer » sous le calendrier.</item>
/// </list>
/// </summary>
public static class SaisieDates
{
    private static bool _installe;

    public static void Installer()
    {
        if (_installe) return;
        _installe = true;
        EventManager.RegisterClassHandler(typeof(DatePicker), UIElement.PreviewKeyDownEvent, new KeyEventHandler(Touche), true);
        EventManager.RegisterClassHandler(typeof(DatePicker), UIElement.PreviewLostKeyboardFocusEvent,
            new KeyboardFocusChangedEventHandler((s, e) => { if (e.OriginalSource is DatePickerTextBox) Interpreter((DatePicker)s); }));
        EventManager.RegisterClassHandler(typeof(Calendar), ButtonBase.ClickEvent, new RoutedEventHandler(BoutonCalendrier));
    }

    private static DatePickerTextBox? Texte(DatePicker dp) => dp.Template?.FindName("PART_TextBox", dp) as DatePickerTextBox;

    /// <summary>Remplace la saisie rapide par la vraie date, avant que le champ ne lise lui-même le texte.</summary>
    private static void Interpreter(DatePicker dp)
    {
        if (Texte(dp) is not { } tb || string.IsNullOrWhiteSpace(tb.Text)) return;
        if (SaisieDate.Interpreter(tb.Text, DateTime.Today) is not { } d) return; // le champ affichera lui-même son erreur
        if (d != dp.SelectedDate) Poser(dp, d);
        else tb.Text = d.ToString("dd/MM/yyyy"); // même date tapée autrement : on remet le texte au propre
    }

    private static void Touche(object sender, KeyEventArgs e)
    {
        if (sender is not DatePicker dp || e.OriginalSource is not DatePickerTextBox tb || dp.IsDropDownOpen) return;
        switch (e.Key)
        {
            case Key.Enter:
                Interpreter(dp);
                break;
            case Key.Up or Key.Down when Keyboard.Modifiers == ModifierKeys.None:
                var base_ = SaisieDate.Interpreter(tb.Text, DateTime.Today) ?? dp.SelectedDate ?? DateTime.Today;
                Poser(dp, base_.AddDays(e.Key == Key.Up ? 1 : -1));
                tb.Dispatcher.BeginInvoke(() => tb.CaretIndex = tb.Text.Length);
                e.Handled = true;
                break;
        }
    }

    private static void BoutonCalendrier(object sender, RoutedEventArgs e)
    {
        if (sender is not Calendar cal || e.OriginalSource is not Button { Name: "BoutonAujourdhui" or "BoutonEffacer" } b) return;
        e.Handled = true;
        var date = b.Name == "BoutonAujourdhui" ? DateTime.Today : (DateTime?)null;
        if ((cal.Parent as Popup)?.TemplatedParent is DatePicker dp)
        {
            Poser(dp, date);
            dp.IsDropDownOpen = false;
            Texte(dp)?.Focus();
        }
        else
        {
            cal.SelectedDate = date;
            if (date is { } d) cal.DisplayDate = d;
        }
    }

    private static void Poser(DatePicker dp, DateTime? date)
    {
        try
        {
            dp.SelectedDate = date;
            if (date is { } d) dp.DisplayDate = d;
        }
        catch (ArgumentOutOfRangeException) { /* date en dehors des bornes du champ : on laisse le champ la refuser */ }
    }

    /// <summary>
    /// Essai automatique (Windows) : la case texte, la saisie rapide (« d » = demain), le calendrier et son bouton
    /// « Aujourd'hui » fonctionnent. Remet la date d'origine. Renvoie le problème trouvé, ou null.
    /// </summary>
    public static async Task<string?> EssayerAsync(DatePicker dp)
    {
        var origine = dp.SelectedDate;
        try
        {
            dp.ApplyTemplate();
            if (Texte(dp) is not { } tb) return "case texte du champ date introuvable";
            tb.Text = "d";
            Interpreter(dp);
            if (dp.SelectedDate != DateTime.Today.AddDays(1)) return $"« d » a donné {dp.SelectedDate:dd/MM/yyyy} au lieu de demain";
            dp.IsDropDownOpen = true;
            await Task.Delay(600);
            var popup = dp.Template.FindName("PART_Popup", dp) as Popup;
            if (popup?.Child is not Calendar cal) return "calendrier introuvable";
            cal.ApplyTemplate();
            cal.UpdateLayout();
            var auj = cal.Template?.FindName("BoutonAujourdhui", cal) as Button
                      ?? Descendants(cal).OfType<Button>().FirstOrDefault(x => x.Name == "BoutonAujourdhui");
            if (auj is null)
            {
                var styleFg = Application.Current.TryFindResource("CalendrierFg") as Style;
                var boutons = string.Join(", ", Descendants(cal).OfType<Button>().Select(x => string.IsNullOrEmpty(x.Name) ? "(sans nom)" : x.Name));
                return $"bouton « Aujourd'hui » introuvable (calendrier ouvert : {popup.IsOpen}, style : "
                       + (cal.Style is null ? "aucun" : cal.Style == styleFg ? "CalendrierFg" : "autre")
                       + $", style demandé par le champ : {(dp.CalendarStyle == styleFg ? "CalendrierFg" : dp.CalendarStyle is null ? "aucun" : "autre")}"
                       + $", boutons vus : {boutons})";
            }
            auj.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, auj));
            await Task.Delay(300);
            if (dp.SelectedDate != DateTime.Today) return "le bouton « Aujourd'hui » n'a pas mis la date du jour";
            if (dp.IsDropDownOpen) return "le calendrier ne s'est pas refermé";
            return null;
        }
        finally
        {
            dp.IsDropDownOpen = false;
            Poser(dp, origine);
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var enfant = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            yield return enfant;
            foreach (var d in Descendants(enfant)) yield return d;
        }
    }
}
