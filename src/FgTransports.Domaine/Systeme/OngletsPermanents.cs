namespace FgTransports.Domaine.Systeme;

/// <summary>Lecture du paramètre « onglets toujours visibles » de la fenêtre principale.</summary>
public static class OngletsPermanents
{
    public const string ParDefaut = "ACCUEIL,DOSSIERS,PLANNINGS,TIERS,A_FACTURER";

    /// <summary>Codes en majuscules, sans espaces ni doublons. Valeur vide ou absente : la liste par défaut.
    /// L'accueil est toujours gardé (c'est l'écran d'arrivée).</summary>
    public static IReadOnlySet<string> Lire(string? valeur)
    {
        var codes = (string.IsNullOrWhiteSpace(valeur) ? ParDefaut : valeur)
            .Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Select(c => c.Trim().ToUpperInvariant().Replace('-', '_'))
            .ToHashSet(StringComparer.Ordinal);
        codes.Add("ACCUEIL");
        return codes;
    }
}
