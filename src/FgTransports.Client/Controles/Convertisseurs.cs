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
        // Noir ou blanc : celui qui contraste le plus avec la couleur choisie (règle WCAG).
        return FgTransports.Domaine.Systeme.Contraste.TexteNoir(value as string)
            ? System.Windows.Media.Brushes.Black : System.Windows.Media.Brushes.White;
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
