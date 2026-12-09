using System.Globalization;
using System.Text.RegularExpressions;

namespace FgTransports.Domaine.Texte;

/// <summary>
/// Saisie rapide d'une date au clavier (champs date de tout le logiciel) :
/// « 10 » = le 10 du mois en cours, « 1012 » ou « 10/12 » = le 10 décembre de l'année en cours,
/// « 101226 » ou « 10/12/26 » = 10/12/2026, « a » = aujourd'hui, « d » = demain, « h » = hier, « +3 » / « -2 » = dans 3 jours / il y a 2 jours.
/// </summary>
public static partial class SaisieDate
{
    public static DateTime? Interpreter(string? texte, DateTime aujourdhui)
    {
        var t = (texte ?? "").Trim().ToLowerInvariant();
        aujourdhui = aujourdhui.Date;
        if (t.Length == 0) return null;

        switch (t)
        {
            case "a" or "auj" or "aujourd'hui" or "aujourdhui": return aujourdhui;
            case "d" or "dem" or "demain": return aujourdhui.AddDays(1);
            case "h" or "hier": return aujourdhui.AddDays(-1);
        }

        if (Decalage().Match(t) is { Success: true } m && int.TryParse(m.Groups[2].Value, out var n) && n <= 3660)
            return aujourdhui.AddDays(m.Groups[1].Value == "-" ? -n : n);

        if (Chiffres().IsMatch(t))
            return t.Length switch
            {
                1 or 2 => Date(aujourdhui.Year, aujourdhui.Month, int.Parse(t)),
                3 => Date(aujourdhui.Year, int.Parse(t[1..]), int.Parse(t[..1])),
                4 => Date(aujourdhui.Year, int.Parse(t[2..]), int.Parse(t[..2])),
                6 => Date(2000 + int.Parse(t[4..]), int.Parse(t[2..4]), int.Parse(t[..2])),
                8 => Date(int.Parse(t[4..]), int.Parse(t[2..4]), int.Parse(t[..2])),
                _ => null,
            };

        var p = Separateurs().Split(t);
        if (p.Length is 2 or 3 && p.All(x => x.Length > 0 && Chiffres().IsMatch(x)))
        {
            var annee = aujourdhui.Year;
            if (p.Length == 3)
            {
                if (p[2].Length is not (2 or 4)) return null;
                annee = int.Parse(p[2]) + (p[2].Length == 2 ? 2000 : 0);
            }
            return Date(annee, int.Parse(p[1]), int.Parse(p[0]));
        }

        return DateTime.TryParseExact(t, ["d MMMM yyyy", "d MMM yyyy", "dddd d MMMM yyyy"], CultureInfo.GetCultureInfo("fr-FR"),
            DateTimeStyles.AllowWhiteSpaces, out var d) ? d.Date : null;
    }

    private static DateTime? Date(int annee, int mois, int jour)
        => annee is >= 1900 and <= 2200 && mois is >= 1 and <= 12 && jour >= 1 && jour <= DateTime.DaysInMonth(annee, mois)
            ? new DateTime(annee, mois, jour) : null;

    [GeneratedRegex(@"^([+-])\s*(\d{1,4})$")] private static partial Regex Decalage();
    [GeneratedRegex(@"^\d+$")] private static partial Regex Chiffres();
    [GeneratedRegex(@"[/.\- ]+")] private static partial Regex Separateurs();
}
