using System.Text.RegularExpressions;

namespace FgTransports.Domaine.Dossiers;

/// <summary>Ce qu'on a lu sur une page scannée : codes-barres, texte du haut de page, texte lu à l'image (OCR).</summary>
public sealed record LecturePage(IReadOnlyList<string> CodesBarres, string? TexteHaut, string? TexteOcr = null);

public enum EtatRapprochement { Trouve, Ambigu, Inconnu }

/// <summary>Résultat pour une page : le numéro de dossier retenu, ou la raison pour laquelle elle reste à ranger à la main.</summary>
public sealed record Rapprochement(EtatRapprochement Etat, string? Numero, string Methode, IReadOnlyList<string> Possibles)
{
    public string Explication => Etat switch
    {
        EtatRapprochement.Trouve => $"lu par {Methode}",
        EtatRapprochement.Ambigu => $"plusieurs dossiers possibles ({string.Join(", ", Possibles)}) : choisissez",
        _ => "aucun numéro de dossier reconnu : à ranger à la main",
    };
}

/// <summary>
/// Range une page de CMR scannée dans le bon dossier. Le code-barres (imprimé sur nos CMR) passe d'abord ; à défaut, le
/// numéro écrit en haut de la page (texte du PDF, puis lecture de l'image). On ne garde que des numéros de dossiers qui
/// existent, et seulement s'il n'y en a qu'un : en cas de doute, la page reste à ranger à la main.
/// </summary>
public static class RapprochementCmr
{
    private static readonly Regex Nombres = new(@"(?<!\d)\d{6,12}(?!\d)", RegexOptions.Compiled);

    /// <summary>Suites de 6 à 12 chiffres d'un texte, dans l'ordre (les espaces dans un numéro ne sont pas recollés).</summary>
    public static IReadOnlyList<string> Candidats(string? texte)
        => texte is null ? [] : Nombres.Matches(texte).Select(m => m.Value).Distinct().ToList();

    public static Rapprochement Rapprocher(LecturePage page, Func<IReadOnlyCollection<string>, IReadOnlySet<string>> existants)
    {
        var sources = new (string Methode, IReadOnlyList<string> Candidats)[]
        {
            ("code-barres", page.CodesBarres.SelectMany(Candidats).Distinct().ToList()),
            ("numéro en haut de page", Candidats(page.TexteHaut)),
            ("lecture de l'image", Candidats(page.TexteOcr)),
        };
        var tous = sources.SelectMany(s => s.Candidats).Distinct().ToList();
        var connus = tous.Count == 0 ? new HashSet<string>() : existants(tous);
        foreach (var (methode, candidats) in sources)
        {
            var trouves = candidats.Where(connus.Contains).Distinct().ToList();
            if (trouves.Count == 1) return new(EtatRapprochement.Trouve, trouves[0], methode, trouves);
            if (trouves.Count > 1) return new(EtatRapprochement.Ambigu, null, methode, trouves);
        }
        return new(EtatRapprochement.Inconnu, null, "", []);
    }
}
