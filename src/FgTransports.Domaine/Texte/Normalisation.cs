using System.Globalization;
using System.Text;

namespace FgTransports.Domaine.Texte;

/// <summary>
/// Mise en forme des textes pour les comparer : majuscules, sans accents, sans ponctuation.
/// </summary>
public static class Normalisation
{
    /// <summary>Retire les accents et met en majuscules. « Colayrac-Saint-Cirq » → « COLAYRAC-SAINT-CIRQ ».</summary>
    public static string SansAccents(string? texte)
    {
        if (string.IsNullOrEmpty(texte)) return string.Empty;
        var decompose = texte.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decompose.Length);
        foreach (var c in decompose)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(c switch { 'Œ' or 'œ' => "OE", 'Æ' or 'æ' => "AE", 'ß' => "SS", _ => c.ToString() });
        }
        return sb.ToString().Normalize(NormalizationForm.FormC).ToUpperInvariant();
    }

    /// <summary>Découpe en mots alphanumériques, sans accents, en majuscules.</summary>
    public static IReadOnlyList<string> Mots(string? texte)
    {
        var propre = SansAccents(texte);
        var mots = new List<string>();
        var courant = new StringBuilder();
        foreach (var c in propre)
        {
            if (c is >= 'A' and <= 'Z' or >= '0' and <= '9') courant.Append(c);
            else if (c is '\'' or '’' or '.') { /* « L'EPI » → « LEPI », « S.A.S. » → « SAS » : ne coupent pas le mot */ }
            else if (courant.Length > 0) { mots.Add(courant.ToString()); courant.Clear(); }
        }
        if (courant.Length > 0) mots.Add(courant.ToString());
        return mots;
    }

    /// <summary>Texte réduit à ses lettres et chiffres : « S.A.R.L. Dupont & Fils » → « SARLDUPONTFILS ».</summary>
    public static string Compacte(string? texte) => string.Concat(Mots(texte));

    /// <summary>Texte comparable : mots séparés par une espace. Sert à repérer les doublons.</summary>
    public static string Comparable(string? texte) => string.Join(' ', Mots(texte));

    /// <summary>Ne garde que les chiffres (SIREN, téléphone…).</summary>
    public static string Chiffres(string? texte)
        => texte is null ? string.Empty : new string(texte.Where(char.IsAsciiDigit).ToArray());
}
