namespace FgTransports.Domaine.Systeme;

/// <summary>
/// Appel en un clic (nouveauté Winfret V.6 n°13) : FG fabrique un lien (« tel:0556… » par défaut) que Windows passe au
/// logiciel de téléphone du poste (Webex chez Mazzariol). Le modèle du lien se règle dans Paramètres
/// (« telephonie.lien », avec {numero}) : rien n'est écrit en dur pour un logiciel donné.
/// </summary>
public static class Telephonie
{
    public const string ModeleDefaut = "tel:{numero}";

    /// <summary>Numéro réduit aux chiffres (et au « + » de tête) : « 05 56 12.34-56 » → « 0556123456 ». Vide si rien d'appelable.</summary>
    public static string Numero(string? saisie)
    {
        if (string.IsNullOrWhiteSpace(saisie)) return "";
        var t = saisie.Trim();
        var plus = t.StartsWith('+');
        var chiffres = new string(t.Where(char.IsAsciiDigit).ToArray());
        if (t.StartsWith("00", StringComparison.Ordinal) && chiffres.Length > 2) { plus = true; chiffres = chiffres[2..]; }
        if (chiffres.Length < 3) return "";
        return plus ? "+" + chiffres : chiffres;
    }

    /// <summary>Lien à ouvrir, ou null si le numéro est vide. Un modèle vide ou sans {numero} reprend le modèle par défaut.</summary>
    public static string? Lien(string? modele, string? saisie)
    {
        var n = Numero(saisie);
        if (n.Length == 0) return null;
        var m = string.IsNullOrWhiteSpace(modele) || !modele.Contains("{numero}", StringComparison.Ordinal) ? ModeleDefaut : modele.Trim();
        return m.Replace("{numero}", n, StringComparison.Ordinal);
    }
}
