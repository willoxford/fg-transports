using System.Globalization;

namespace FgTransports.Domaine.Dossiers;

/// <summary>Case à cocher qui préremplit les instructions d'un dossier (paramétrable).</summary>
public sealed record InstructionRapide(string Code, string Libelle, string Modele, bool CocheDefaut);

/// <summary>
/// Les instructions d'un dossier : les lignes des cases cochées d'abord (dans l'ordre des cases), puis le texte libre.
/// « {date_livraison} » dans un modèle est remplacé par la date de livraison.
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

    private static string[] Lignes(string? texte)
        => (texte ?? "").Replace("\r\n", "\n").Split('\n').Select(l => l.TrimEnd()).Where(l => l.Trim().Length > 0).ToArray();

    /// <summary>Lignes du texte en gardant les lignes vides intérieures (mise en page de l'exploitant), sans celles des bords.</summary>
    private static IEnumerable<string> LignesAvecVides(string? texte)
    {
        var l = (texte ?? "").Replace("\r\n", "\n").Split('\n').Select(x => x.TrimEnd()).ToList();
        while (l.Count > 0 && l[0].Length == 0) l.RemoveAt(0);
        while (l.Count > 0 && l[^1].Length == 0) l.RemoveAt(l.Count - 1);
        return l;
    }

    /// <summary>Cases cochées d'après le texte des instructions (dossier existant).</summary>
    public static HashSet<string> Cochees(string? texte, IEnumerable<InstructionRapide> cases)
    {
        var lignes = Lignes(texte);
        return cases.Where(c => lignes.Any(l => Correspond(c, l))).Select(c => c.Code).ToHashSet();
    }

    /// <summary>
    /// Cases cochées après une saisie à la main : d'après le texte, mais une case cochée qui ne produit pas encore de ligne
    /// (date de livraison pas encore saisie) reste cochée — sinon « LIVRAISON LE … » se perdrait sur un nouveau dossier.
    /// </summary>
    public static HashSet<string> CocheesApresSaisie(string? texte, IEnumerable<InstructionRapide> cases, IReadOnlySet<string> dejaCochees, DateTime? dateLivraison)
    {
        var liste = cases.ToList();
        var r = Cochees(texte, liste);
        foreach (var c in liste.Where(c => dejaCochees.Contains(c.Code) && Ligne(c, dateLivraison) is null)) r.Add(c.Code);
        return r;
    }

    /// <summary>Réécrit les instructions : lignes des cases cochées (dans l'ordre des cases), puis le texte libre inchangé.</summary>
    public static string Reconstruire(string? texte, IReadOnlyList<InstructionRapide> cases, IReadOnlySet<string> cochees, DateTime? dateLivraison)
    {
        var libres = LignesAvecVides(LignesSansCases(texte, cases));
        var auto = cases.Where(c => cochees.Contains(c.Code)).Select(c => Ligne(c, dateLivraison)).OfType<string>();
        return string.Join(Environment.NewLine, auto.Concat(libres));
    }

    private static string LignesSansCases(string? texte, IReadOnlyList<InstructionRapide> cases)
        => string.Join("\n", (texte ?? "").Replace("\r\n", "\n").Split('\n').Where(l => !cases.Any(c => Correspond(c, l))));
}
