namespace FgTransports.Domaine.Dossiers;

/// <summary>
/// Dates d'un groupage (retour de test n°12) : des jours, sans heure.
/// À la création : départ aujourd'hui, arrivée demain (modifiables).
/// </summary>
public static class DatesGroupage
{
    public static (DateTime Depart, DateTime Arrivee) ParDefaut(DateTime aujourdhui)
        => (aujourdhui.Date, aujourdhui.Date.AddDays(1));

    /// <summary>Jour choisi (heure locale) → instant enregistré : minuit, heure locale, en UTC.</summary>
    public static DateTime? VersStockage(DateTime? jour)
        => jour is { } j ? DateTime.SpecifyKind(j.Date, DateTimeKind.Local).ToUniversalTime() : null;

    /// <summary>Instant enregistré (UTC) → jour affiché (heure locale).</summary>
    public static DateTime? VersJour(DateTime? instant)
        => instant is { } i ? (i.Kind == DateTimeKind.Local ? i : DateTime.SpecifyKind(i, DateTimeKind.Utc).ToLocalTime()).Date : null;
}
