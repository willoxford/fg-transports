using System.Numerics;
using FgTransports.Domaine.Texte;

namespace FgTransports.Domaine.Tiers;

/// <summary>
/// Contrôles des identifiants (SIREN, TVA intracommunautaire, IBAN).
/// Ce sont des conseils : un identifiant incorrect déclenche une alerte, jamais un blocage.
/// </summary>
public static class Identifiants
{
    /// <summary>SIREN normalisé (9 chiffres). Un SIRET (14 chiffres) donne son SIREN.</summary>
    public static string NormaliserSiren(string? saisie)
    {
        var c = Normalisation.Chiffres(saisie);
        return c.Length == 14 ? c[..9] : c;
    }

    /// <summary>Contrôle de la clé de Luhn d'un SIREN ou d'un SIRET.</summary>
    public static bool SirenValide(string? saisie)
    {
        var c = Normalisation.Chiffres(saisie);
        if (c.Length is not (9 or 14)) return false;
        return Luhn(c);
    }

    private static bool Luhn(string chiffres)
    {
        var somme = 0;
        for (var i = 0; i < chiffres.Length; i++)
        {
            var d = chiffres[chiffres.Length - 1 - i] - '0';
            if (i % 2 == 1) { d *= 2; if (d > 9) d -= 9; }
            somme += d;
        }
        return somme % 10 == 0;
    }

    /// <summary>N° de TVA normalisé : « fr 94 347 574 857 » → « FR94347574857 ».</summary>
    public static string NormaliserTva(string? saisie) => Normalisation.Compacte(saisie);

    /// <summary>
    /// Contrôle d'un n° de TVA. Pour la France, la clé est vérifiée : clé = (12 + 3 × (SIREN mod 97)) mod 97.
    /// Pour les autres pays, on vérifie seulement la forme (2 lettres de pays puis des caractères).
    /// </summary>
    public static bool TvaValide(string? saisie)
    {
        var t = NormaliserTva(saisie);
        if (t.Length < 4 || !char.IsAsciiLetter(t[0]) || !char.IsAsciiLetter(t[1])) return false;
        if (!t.StartsWith("FR", StringComparison.Ordinal)) return t.Length is >= 4 and <= 16;
        if (t.Length != 13) return false;
        var cle = t.Substring(2, 2);
        var siren = t[4..];
        if (!siren.All(char.IsAsciiDigit) || !cle.All(char.IsAsciiDigit)) return false;
        var attendu = (12 + 3 * (long.Parse(siren) % 97)) % 97;
        return int.Parse(cle) == attendu;
    }

    /// <summary>SIREN contenu dans un n° de TVA français, sinon chaîne vide.</summary>
    public static string SirenDepuisTva(string? tva)
    {
        var t = NormaliserTva(tva);
        return t.Length == 13 && t.StartsWith("FR", StringComparison.Ordinal) ? t[4..] : string.Empty;
    }

    /// <summary>
    /// N° de TVA utilisable pour reconnaître un doublon : valide, avec des chiffres, et pas fait d'un seul chiffre répété.
    /// Les valeurs « bidon » reprises de Winfret (« NEANT », « EN COURS », « FR00000000000 ») donnent une chaîne vide :
    /// sinon toutes les fiches qui les portent seraient proposées comme un seul et même tiers.
    /// </summary>
    public static string TvaComparable(string? tva)
    {
        var t = NormaliserTva(tva);
        if (!TvaValide(t)) return string.Empty;
        var chiffres = Normalisation.Chiffres(t[2..]);
        return chiffres.Length == 0 || UnSeulChiffre(chiffres) ? string.Empty : t;
    }

    /// <summary>
    /// SIREN utilisable pour reconnaître un doublon : le SIREN (ou SIRET) s'il est valide et pas fait d'un seul chiffre
    /// répété (« 000000000 » passe la clé de Luhn), sinon celui d'un n° de TVA français utilisable, sinon chaîne vide.
    /// </summary>
    public static string SirenComparable(string? siren, string? tva)
    {
        var s = NormaliserSiren(siren);
        if (s.Length == 9 && SirenValide(s) && !UnSeulChiffre(s)) return s;
        return SirenDepuisTva(TvaComparable(tva));
    }

    private static bool UnSeulChiffre(string chiffres) => chiffres.All(c => c == chiffres[0]);

    /// <summary>IBAN normalisé, sans espaces.</summary>
    public static string NormaliserIban(string? saisie) => Normalisation.Compacte(saisie);

    /// <summary>Contrôle de la clé d'un IBAN (modulo 97).</summary>
    public static bool IbanValide(string? saisie)
    {
        var iban = NormaliserIban(saisie);
        if (iban.Length is < 15 or > 34 || !char.IsAsciiLetter(iban[0]) || !char.IsAsciiLetter(iban[1])) return false;
        var reordonne = iban[4..] + iban[..4];
        var chiffres = new System.Text.StringBuilder();
        foreach (var ch in reordonne)
        {
            if (char.IsAsciiDigit(ch)) chiffres.Append(ch);
            else if (char.IsAsciiLetter(ch)) chiffres.Append(ch - 'A' + 10);
            else return false;
        }
        return BigInteger.Parse(chiffres.ToString()) % 97 == 1;
    }

    /// <summary>IBAN présenté par blocs de 4 : FR76 3000 6000 0112 3456 7890 189.</summary>
    public static string FormaterIban(string? saisie)
    {
        var iban = NormaliserIban(saisie);
        return string.Join(' ', Enumerable.Range(0, (iban.Length + 3) / 4)
            .Select(i => iban.Substring(i * 4, Math.Min(4, iban.Length - i * 4))));
    }
}
