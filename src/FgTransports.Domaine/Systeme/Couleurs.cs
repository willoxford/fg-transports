using System.Globalization;

namespace FgTransports.Domaine.Systeme;

/// <summary>Codes couleur « #RRVVBB » (retour de test n°48 : couleurs choisies dans une palette ou tapées).</summary>
public static class Couleurs
{
    /// <summary>« f6d04d », « #F6D04D », « #f6d04d » → « #F6D04D » ; null si ce n'est pas une couleur.</summary>
    public static string? Normaliser(string? texte)
    {
        var t = (texte ?? "").Trim().TrimStart('#');
        if (t.Length == 3) t = string.Concat(t.Select(c => $"{c}{c}"));
        if (t.Length != 6 || !int.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _)) return null;
        return "#" + t.ToUpperInvariant();
    }
}
