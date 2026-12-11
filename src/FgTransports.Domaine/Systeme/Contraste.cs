using System.Globalization;

namespace FgTransports.Domaine.Systeme;

/// <summary>
/// Contraste des couleurs (règle WCAG) : choisit le texte noir ou blanc le plus lisible sur une couleur de fond
/// choisie par l'administrateur (statuts, plannings…).
/// </summary>
public static class Contraste
{
    /// <summary>Luminance relative (0 = noir, 1 = blanc) d'une couleur « #RRVVBB ». Null si le texte n'est pas une couleur.</summary>
    public static double? Luminance(string? couleur)
    {
        if (couleur is null || couleur.Length != 7 || couleur[0] != '#') return null;
        if (!int.TryParse(couleur.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)) return null;
        static double Canal(int c)
        {
            var x = c / 255.0;
            return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Canal((v >> 16) & 0xFF) + 0.7152 * Canal((v >> 8) & 0xFF) + 0.0722 * Canal(v & 0xFF);
    }

    /// <summary>Rapport de contraste entre deux luminances (de 1 à 21).</summary>
    public static double Rapport(double l1, double l2) => (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);

    /// <summary>Vrai si un texte noir se lit mieux qu'un texte blanc sur ce fond (noir par défaut si la couleur est illisible).</summary>
    public static bool TexteNoir(string? fond)
    {
        if (Luminance(fond) is not { } l) return true;
        return Rapport(l, 0) >= Rapport(l, 1);
    }
}
