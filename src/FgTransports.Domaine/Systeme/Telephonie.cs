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
        // Audit n°7 : une case qui porte deux numéros (« 05… / 06… ») : on appelle le premier.
        var fin = t.IndexOfAny(['/', ';', ',']);
        if (fin > 0) t = t[..fin].Trim();
        // « +33 (0)5 56… » : le 0 entre parenthèses ne se compose pas après l'indicatif.
        if (t.StartsWith('+') || t.StartsWith("00", StringComparison.Ordinal)) t = t.Replace("(0)", "", StringComparison.Ordinal);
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
        var m = string.IsNullOrWhiteSpace(modele) || !modele.Contains("{numero}", StringComparison.Ordinal) || !ModeleSur(modele.Trim())
            ? ModeleDefaut : modele.Trim();
        return m.Replace("{numero}", n, StringComparison.Ordinal);
    }

    /// <summary>
    /// Audit n°7 : le lien est lancé par Windows sur chaque poste. On n'accepte qu'un lien d'appel connu (tel, callto, sip, Webex, Teams…) ou https,
    /// jamais un fichier, un chemin réseau ni un protocole système de Windows (ms-…, search-ms…), qui lanceraient un programme.
    /// </summary>
    private static readonly HashSet<string> SchemasAppel = ["tel", "callto", "sip", "sips", "ciscotel", "msteams", "skype", "https"];

    public static bool ModeleSur(string modele)
    {
        var deuxPoints = modele.IndexOf(':');
        if (deuxPoints < 2 || modele.Contains('\\')) return false;
        var schema = modele[..deuxPoints].ToLowerInvariant();
        if (!char.IsAsciiLetter(schema[0]) || !schema.All(c => char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.')) return false;
        // Audit complet : liste blanche (seuls les liens d'appel connus et le web sécurisé) plutôt que liste noire.
        return SchemasAppel.Contains(schema) || schema.StartsWith("webex", StringComparison.Ordinal);
    }
}
