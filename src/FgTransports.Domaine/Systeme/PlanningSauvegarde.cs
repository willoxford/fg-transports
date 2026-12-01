using System.Globalization;

namespace FgTransports.Domaine.Systeme;

/// <summary>
/// Horaires des sauvegardes choisis par l'administrateur, par exemple « 12:30 ; 18:00 ; 02:00 ».
/// </summary>
public sealed class PlanningSauvegarde
{
    public IReadOnlyList<TimeOnly> Horaires { get; }

    public PlanningSauvegarde(IEnumerable<TimeOnly> horaires)
        => Horaires = horaires.Distinct().Order().ToList();

    /// <summary>Lit « 12:30 ; 18h00, 2h » (séparateurs ; , ou espace, « h » accepté).</summary>
    public static PlanningSauvegarde Lire(string? texte, out IReadOnlyList<string> erreurs)
    {
        var liste = new List<TimeOnly>();
        var err = new List<string>();
        foreach (var brut in (texte ?? "").Split([';', ',', ' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            var s = brut.Trim().ToLowerInvariant().Replace('h', ':');
            if (s.EndsWith(':')) s += "00";
            if (TimeOnly.TryParseExact(s, ["H:mm", "HH:mm", "H:m"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t))
                liste.Add(t);
            else err.Add($"Horaire non compris : « {brut} » (exemple attendu : 12:30).");
        }
        erreurs = err;
        return new PlanningSauvegarde(liste);
    }

    public override string ToString() => string.Join(" ; ", Horaires.Select(h => h.ToString("HH:mm", CultureInfo.InvariantCulture)));

    /// <summary>Prochaine sauvegarde strictement après <paramref name="apres"/> (heure locale du serveur).</summary>
    public DateTime? Prochaine(DateTime apres)
    {
        if (Horaires.Count == 0) return null;
        for (var jour = 0; jour <= 1; jour++)
        {
            var date = apres.Date.AddDays(jour);
            foreach (var h in Horaires)
            {
                var candidat = date.Add(h.ToTimeSpan());
                if (candidat > apres) return candidat;
            }
        }
        return null;
    }

    /// <summary>
    /// Une sauvegarde est-elle due ? Oui si un horaire est passé depuis la dernière sauvegarde réussie ou tentée,
    /// sans remonter plus loin que <paramref name="rattrapageMax"/> (pour ne pas lancer une vieille sauvegarde
    /// au redémarrage du serveur après plusieurs jours).
    /// </summary>
    public bool EstDue(DateTime maintenant, DateTime? derniereTentative, TimeSpan rattrapageMax)
    {
        var depuis = derniereTentative ?? maintenant - rattrapageMax;
        if (maintenant - depuis > rattrapageMax) depuis = maintenant - rattrapageMax;
        var prochaine = Prochaine(depuis);
        return prochaine is not null && prochaine <= maintenant;
    }
}
