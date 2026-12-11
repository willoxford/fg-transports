namespace FgTransports.Domaine.Systeme;

/// <summary>Remet des éléments dans l'ordre choisi par l'utilisateur (glisser-déposer), mémorisé par leurs codes.</summary>
public static class OrdreAffichage
{
    /// <summary>
    /// Les éléments dont le code figure dans <paramref name="ordre"/> viennent d'abord, dans cet ordre ;
    /// les autres (nouveaux plannings, par exemple) suivent dans leur ordre d'origine. Les codes inconnus sont ignorés.
    /// </summary>
    public static List<T> Trier<T>(IEnumerable<T> elements, Func<T, string> code, IReadOnlyList<string> ordre)
    {
        var rang = new Dictionary<string, int>();
        for (var i = 0; i < ordre.Count; i++) rang.TryAdd(ordre[i], i);
        return elements.Select((e, i) => (e, i))
            .OrderBy(x => rang.TryGetValue(code(x.e), out var r) ? r : int.MaxValue)
            .ThenBy(x => x.i)
            .Select(x => x.e)
            .ToList();
    }
}
