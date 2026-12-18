namespace FgTransports.Domaine.Systeme;

/// <summary>
/// Alerte « pas de sauvegarde » (audit du 16-17/12/2026, question 5, validée le 18/12/2026) : un échec déclaré se voyait
/// déjà, mais si le service ou le PC des sauvegardes s'arrête, rien n'arrive et rien ne s'affichait. On alerte donc aussi
/// quand aucune sauvegarde n'a réussi depuis un nombre d'heures réglable (26 h par défaut : une par jour, plus une marge).
/// </summary>
public static class AlerteSauvegarde
{
    public const int HeuresParDefaut = 26;

    /// <summary>
    /// Texte de l'alerte, ou null s'il n'y a rien à signaler.
    /// <paramref name="depuisUtc"/> : depuis quand on attend une sauvegarde quand il n'y en a encore aucune (installation).
    /// </summary>
    public static string? Message(int heures, DateTime maintenantUtc, DateTime? derniereReussieUtc, DateTime depuisUtc)
    {
        if (heures <= 0) return null;
        var reference = derniereReussieUtc ?? depuisUtc;
        var ecart = maintenantUtc - reference;
        if (ecart < TimeSpan.FromHours(heures)) return null;
        var duree = ecart.TotalHours < 48 ? $"{Math.Floor(ecart.TotalHours):0} heures" : $"{Math.Floor(ecart.TotalDays):0} jours";
        var derniere = derniereReussieUtc is { } d
            ? $"dernière réussie le {d.ToLocalTime():dd/MM/yyyy à HH:mm}"
            : "aucune depuis l'installation";
        return $"⚠ Aucune sauvegarde réussie depuis {duree} ({derniere}). Vérifiez que le PC ou le serveur des sauvegardes est allumé, " +
               "puis faites « Sauvegarder maintenant ».";
    }
}
