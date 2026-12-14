using System.Globalization;

namespace FgTransports.Domaine.Dossiers;

/// <summary>Case à cocher qui préremplit les instructions d'un dossier (paramétrable).</summary>
public sealed record InstructionRapide(string Code, string Libelle, string Modele, bool CocheDefaut);

/// <summary>
/// Les instructions d'un dossier (retour de test n°18) : les cases cochées sont enregistrées à part et n'écrivent plus
/// dans le texte libre. Texte complet (imprimé, plannings) = une ligne par case cochée, dans l'ordre des cases, puis le
/// texte libre. « {date_livraison} » dans un modèle est remplacé par la date de livraison. Même règle en base :
/// fonction fg.texte_instructions.
/// </summary>
public static class InstructionsRapides
{
    public const string JetonDate = "{date_livraison}";

    /// <summary>Ligne produite par une case, ou null (date de livraison pas encore connue).</summary>
    public static string? Ligne(InstructionRapide i, DateTime? dateLivraison)
    {
        if (!i.Modele.Contains(JetonDate, StringComparison.OrdinalIgnoreCase)) return i.Modele.Trim();
        if (dateLivraison is not { } d) return null;
        return i.Modele.Replace(JetonDate, d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase).Trim();
    }

    /// <summary>Lignes des cases cochées, dans l'ordre des cases (celle de la date attend que la date soit connue).</summary>
    public static IReadOnlyList<string> LignesAuto(IEnumerable<InstructionRapide> cases, IEnumerable<string> cochees, DateTime? dateLivraison)
    {
        var c = cochees.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return cases.Where(i => c.Contains(i.Code)).Select(i => Ligne(i, dateLivraison)).OfType<string>().Where(l => l.Length > 0).ToList();
    }

    /// <summary>Texte complet : le texte tapé à la main d'abord, puis les lignes des cases cochées (retour n°43) ; null si tout est vide.</summary>
    public static string? TexteComplet(IEnumerable<InstructionRapide> cases, IEnumerable<string> cochees, DateTime? dateLivraison, string? libre)
    {
        var lignes = new List<string>();
        if (!string.IsNullOrWhiteSpace(libre)) lignes.Add(libre.Trim());
        lignes.AddRange(LignesAuto(cases, cochees, dateLivraison));
        return lignes.Count == 0 ? null : string.Join("\n", lignes);
    }

    /// <summary>Vrai si une ligne des instructions vient de cette case (pour la date : quelle que soit la date).</summary>
    public static bool Correspond(InstructionRapide i, string ligne)
    {
        var l = ligne.Trim();
        var k = i.Modele.IndexOf(JetonDate, StringComparison.OrdinalIgnoreCase);
        if (k < 0) return string.Equals(l, i.Modele.Trim(), StringComparison.OrdinalIgnoreCase);
        var avant = i.Modele[..k].Trim();
        var apres = i.Modele[(k + JetonDate.Length)..].Trim();
        // Un modèle sans texte fixe reconnaîtrait n'importe quelle date tapée seule : on ne le reconnaît jamais.
        if (avant.Length + apres.Length == 0) return false;
        if (l.Length <= avant.Length + apres.Length
            || !l.StartsWith(avant, StringComparison.OrdinalIgnoreCase) || !l.EndsWith(apres, StringComparison.OrdinalIgnoreCase)) return false;
        // La partie variable doit être une date : « LIVRAISON LE MATIN » tapé à la main reste du texte libre.
        var milieu = l[avant.Length..^apres.Length].Trim();
        return DateTime.TryParseExact(milieu, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    }

    /// <summary>
    /// Dossier enregistré avant la version 1.32.0 (lignes des cases écrites dans le texte) : retrouve les cases cochées
    /// et le texte libre sans ces lignes. Les autres lignes, et les lignes vides intérieures, sont gardées telles quelles.
    /// </summary>
    public static (HashSet<string> Cochees, string? Libre) Separer(string? texte, IEnumerable<InstructionRapide> cases)
    {
        var liste = cases.ToList();
        var lignes = (texte ?? "").Replace("\r\n", "\n").Split('\n').Select(x => x.TrimEnd()).ToList();
        var cochees = liste.Where(c => lignes.Any(l => Correspond(c, l))).Select(c => c.Code).ToHashSet();
        var libres = lignes.Where(l => !liste.Any(c => Correspond(c, l))).ToList();
        while (libres.Count > 0 && libres[0].Length == 0) libres.RemoveAt(0);
        while (libres.Count > 0 && libres[^1].Length == 0) libres.RemoveAt(libres.Count - 1);
        return (cochees, libres.Count == 0 ? null : string.Join(Environment.NewLine, libres));
    }
}
