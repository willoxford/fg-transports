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
