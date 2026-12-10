namespace FgTransports.Domaine.Tiers;

/// <summary>Codes postaux français : le zéro de tête perdu (souvent par Excel) est remis (1000 → 01000). Décision de Ludovic.</summary>
public static class CodesPostaux
{
    /// <summary>
    /// En France (ou pays non renseigné), un code postal de 4 chiffres reçoit un 0 devant. Tout autre code est rendu tel quel
    /// (espaces de début et de fin retirés).
    /// </summary>
    public static string? Normaliser(string? pays, string? codePostal)
    {
        if (codePostal is null) return null;
        var cp = codePostal.Trim();
        var france = string.IsNullOrWhiteSpace(pays) || string.Equals(pays.Trim(), "FR", StringComparison.OrdinalIgnoreCase);
        return france && cp.Length == 4 && cp.All(char.IsAsciiDigit) ? "0" + cp : cp;
    }
}
