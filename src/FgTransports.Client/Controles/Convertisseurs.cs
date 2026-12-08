using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace FgTransports.Client.Controles;

/// <summary>Infobulle d'une cellule : le texte complet, ou rien si la cellule est vide.</summary>
public sealed class TexteVersInfobulle : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is string s && s.Length > 0 ? s : null;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>Vrai → visible, faux → masqué (paramètre « inverse » pour l'inverse).</summary>
public sealed class BoolVersVisibilite : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var b = value is true;
        if (parameter as string == "inverse") b = !b;
        return b ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>Couleur de texte lisible (noir ou blanc) sur une couleur de fond « #RRVVBB ».</summary>
public sealed class CouleurVersTexte : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string s || s.Length != 7 || s[0] != '#') return System.Windows.Media.Brushes.Black;
        var r = System.Convert.ToInt32(s.Substring(1, 2), 16);
        var g = System.Convert.ToInt32(s.Substring(3, 2), 16);
        var b = System.Convert.ToInt32(s.Substring(5, 2), 16);
        return 0.299 * r + 0.587 * g + 0.114 * b > 150 ? System.Windows.Media.Brushes.Black : System.Windows.Media.Brushes.White;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>« #RRVVBB » → pinceau (transparent si vide).</summary>
public sealed class CouleurVersPinceau : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        try { return value is string s && s.Length > 0 ? new System.Windows.Media.BrushConverter().ConvertFromString(s)! : System.Windows.Media.Brushes.Transparent; }
        catch { return System.Windows.Media.Brushes.Transparent; }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}
