using System.Globalization;

namespace FgTransports.Domaine.Tarifs;

/// <summary>Une tranche de palettes d'une grille (bornes comprises).</summary>
public sealed record Tranche(int Min, int Max)
{
    /// <summary>« 1 », « 3-4 », « 7+ » n'existe pas : toute tranche a une borne haute.</summary>
    public string Libelle => Min == Max ? Min.ToString(CultureInfo.InvariantCulture) : $"{Min}-{Max}";
    public string LibelleLong => Min == Max ? $"{Min} palette{(Min > 1 ? "s" : "")}" : $"{Min} à {Max} palettes";
}

/// <summary>Ce que la fiche dossier fait du prix trouvé dans la grille.</summary>
public enum ActionPrix
{
    /// <summary>Rien à faire (pas de prix, ou la ligne a déjà ce prix).</summary>
    Rien,
    /// <summary>Ajouter une ligne Transport avec le prix de la grille.</summary>
    AjouterLigne,
    /// <summary>Mettre le prix de la grille dans la ligne Transport.</summary>
    Remplir,
    /// <summary>Le prix tapé diffère de la grille : on le garde, on le signale.</summary>
    Signaler,
}

/// <summary>
/// Règles du module « Grilles tarifaires » (lot 10) : département de livraison, nombre de palettes, tranches,
/// et décision de remplir ou non le prix de la ligne Transport. Le prix lui-même est cherché par la base
/// (grille du client d'abord, puis grille générale, valables à la date d'enlèvement).
/// </summary>
public static class GrilleTarifaire
{
    /// <summary>
    /// Département de livraison d'après le pays et le code postal. France seulement (avec Monaco exclu) :
    /// 2 chiffres, Corse 2A (200xx-201xx) / 2B (202xx-206xx), outre-mer 3 chiffres (971…). Vide sinon.
    /// </summary>
    public static string? Departement(string? pays, string? codePostal)
    {
        if (!string.Equals(pays?.Trim(), "FR", StringComparison.OrdinalIgnoreCase)) return null;
        var cp = new string((Tiers.CodesPostaux.Normaliser(pays, codePostal) ?? "").Where(char.IsDigit).ToArray());
        if (cp.Length != 5) return null;
        if (cp.StartsWith("20", StringComparison.Ordinal)) return string.CompareOrdinal(cp, "20200") < 0 ? "2A" : "2B";
        if (cp.StartsWith("97", StringComparison.Ordinal) || cp.StartsWith("98", StringComparison.Ordinal)) return cp[..3];
        return cp[..2];
    }

    /// <summary>
    /// Écrit un département comme dans les grilles : « 1 » → « 01 », « 2a » → « 2A », « 971 ». Vide si ce n'en est pas un.
    /// </summary>
    public static string? NormaliserDepartement(string? texte)
    {
        var t = (texte ?? "").Trim().ToUpperInvariant();
        if (t is "2A" or "2B") return t;
        if (!t.All(char.IsDigit) || t.Length is 0 or > 3) return null;
        if (t.Length == 3) return t.StartsWith("97", StringComparison.Ordinal) || t.StartsWith("98", StringComparison.Ordinal) ? t : null;
        var n = int.Parse(t, CultureInfo.InvariantCulture);
        if (n is < 1 or > 95 || n == 20) return null;
        return n.ToString("00", CultureInfo.InvariantCulture);
    }

    /// <summary>Les départements de métropole dans l'ordre (01 à 95, avec 2A et 2B à la place de 20).</summary>
    public static IReadOnlyList<string> DepartementsMetropole()
        => Enumerable.Range(1, 95).SelectMany(n => n == 20 ? new[] { "2A", "2B" } : [n.ToString("00", CultureInfo.InvariantCulture)]).ToList();

    /// <summary>
    /// Nombre de palettes de l'envoi : somme de (quantité × équivalent palettes de l'emballage), arrondie au-dessus.
    /// Une ligne sans emballage compte pour son équivalent par défaut (1). 0 si l'envoi n'a que des colis.
    /// </summary>
    public static int NombrePalettes(IEnumerable<(decimal Quantite, decimal EquivalentPalettes)> lignes)
    {
        var total = lignes.Where(l => l.Quantite > 0).Sum(l => l.Quantite * l.EquivalentPalettes);
        return (int)Math.Ceiling(total);
    }

    /// <summary>
    /// Lit les tranches tapées par l'utilisateur : « 1; 2; 3-4; 5-6 » (séparateurs ; , ou espace, tiret ou « à »).
    /// Renvoie les tranches triées, ou les problèmes trouvés.
    /// </summary>
    public static (IReadOnlyList<Tranche> Tranches, IReadOnlyList<string> Problemes) LireTranches(string? texte)
    {
        var problemes = new List<string>();
        var tranches = new List<Tranche>();
        var morceaux = (texte ?? "").Replace(" à ", "-", StringComparison.OrdinalIgnoreCase)
            .Split([';', ',', ' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var m in morceaux)
        {
            var bornes = m.Split('-', StringSplitOptions.TrimEntries);
            if (bornes.Length is < 1 or > 2 || !bornes.All(b => int.TryParse(b, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
            {
                problemes.Add($"« {m} » n'est pas une tranche (écrivez par exemple 1 ou 3-4).");
                continue;
            }
            var min = int.Parse(bornes[0], CultureInfo.InvariantCulture);
            var max = int.Parse(bornes[^1], CultureInfo.InvariantCulture);
            if (min < 1) { problemes.Add($"« {m} » : une tranche commence à 1 palette au moins."); continue; }
            if (max < min) { problemes.Add($"« {m} » : le deuxième nombre doit être plus grand que le premier."); continue; }
            tranches.Add(new Tranche(min, max));
        }
        if (tranches.Count == 0 && problemes.Count == 0) problemes.Add("Indiquez au moins une tranche de palettes (par exemple : 1; 2; 3-4; 5-6).");
        tranches = tranches.OrderBy(t => t.Min).ThenBy(t => t.Max).ToList();
        for (var i = 1; i < tranches.Count; i++)
            if (tranches[i].Min <= tranches[i - 1].Max)
                problemes.Add($"Les tranches {tranches[i - 1].Libelle} et {tranches[i].Libelle} se chevauchent.");
        return (tranches, problemes);
    }

    public static string EcrireTranches(IEnumerable<Tranche> tranches) => string.Join("; ", tranches.Select(t => t.Libelle));

    /// <summary>
    /// Décide quoi faire du prix trouvé dans la grille.
    /// </summary>
    /// <param name="prixGrille">Prix trouvé (vide = hors grille).</param>
    /// <param name="ligneTransportExiste">Le dossier a-t-il déjà une ligne Transport ?</param>
    /// <param name="prixLigne">Prix de vente actuel de cette ligne.</param>
    /// <param name="dernierPropose">Dernier prix de grille mis par le logiciel dans cette ligne, pendant cette saisie.</param>
    /// <param name="modifiable">Le dossier peut-il être modifié (pas verrouillé, droit de modifier) ?</param>
    /// <remarks>
    /// On ne remplace jamais un prix tapé à la main : seuls une ligne vide, ou un prix que le logiciel vient lui-même
    /// de proposer (le département ou les palettes ont changé), sont mis à jour.
    /// </remarks>
    public static ActionPrix Decider(decimal? prixGrille, bool ligneTransportExiste, decimal? prixLigne, decimal? dernierPropose, bool modifiable)
    {
        if (prixGrille is not { } p) return ActionPrix.Rien;
        if (!ligneTransportExiste) return modifiable ? ActionPrix.AjouterLigne : ActionPrix.Rien;
        if (prixLigne == p) return ActionPrix.Rien;
        if (modifiable && (prixLigne is null || (dernierPropose is not null && prixLigne == dernierPropose))) return ActionPrix.Remplir;
        return ActionPrix.Signaler;
    }

    /// <summary>
    /// Lit une grille présentée en tableau (copier-coller ou fichier Excel) : première ligne = « Département » puis une
    /// tranche par colonne (1, 2, 3-4…) ; ensuite une ligne par département avec les prix (vide = pas de prix).
    /// </summary>
    public static MatriceGrille LireMatrice(IReadOnlyList<IReadOnlyList<string?>> lignes)
    {
        var problemes = new List<string>();
        var prix = new Dictionary<(string Departement, int Tranche), decimal>();
        if (lignes.Count == 0 || lignes[0].Count < 2)
            return new MatriceGrille([], prix, ["Le tableau doit avoir une ligne de titres : « Département », puis les tranches (1, 2, 3-4…)."]);
        var titres = lignes[0].Skip(1).Select(x => (x ?? "").Trim()).ToList();
        while (titres.Count > 0 && titres[^1] == "") titres.RemoveAt(titres.Count - 1);
        var (tranches, pbTranches) = LireTranches(string.Join(";", titres.Select(t => t == "" ? "?" : t)));
        if (pbTranches.Count > 0) return new MatriceGrille([], prix, pbTranches.Select(p => "Ligne de titres : " + p).ToList());
        // Les colonnes gardent l'ordre du fichier ; on les rattache aux tranches triées.
        var colonnes = titres.Select(t => LireTranches(t).Tranches[0]).Select(t => tranches.ToList().IndexOf(t)).ToList();
        var vus = new HashSet<string>();
        for (var i = 1; i < lignes.Count; i++)
        {
            var l = lignes[i];
            if (l.All(string.IsNullOrWhiteSpace)) continue;
            var dep = NormaliserDepartement(l.Count > 0 ? l[0] : null);
            if (dep is null) { problemes.Add($"Ligne {i + 1} : « {l.FirstOrDefault()} » n'est pas un département."); continue; }
            if (!vus.Add(dep)) { problemes.Add($"Ligne {i + 1} : le département {dep} est déjà plus haut."); continue; }
            for (var c = 0; c < colonnes.Count; c++)
            {
                var texte = c + 1 < l.Count ? l[c + 1] : null;
                if (string.IsNullOrWhiteSpace(texte)) continue;
                if (LirePrix(texte) is { } p) prix[(dep, colonnes[c])] = p;
                else problemes.Add($"Ligne {i + 1} ({dep}), tranche {titres[c]} : « {texte} » n'est pas un prix.");
            }
        }
        return new MatriceGrille(tranches, prix, problemes);
    }

    /// <summary>Lit un prix écrit à la française ou non (« 78,50 », « 78.5 », « 1 250,00 € »). Vide si ce n'est pas un prix positif.</summary>
    public static decimal? LirePrix(string? texte)
    {
        var t = (texte ?? "").Replace("€", "").Replace("\u00A0", "").Replace("\u202F", "").Replace(" ", "").Trim();
        if (t.Contains(',') && t.Contains('.')) t = t.Replace(".", "");
        t = t.Replace(',', '.');
        return decimal.TryParse(t, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var p) && p >= 0
            ? Math.Round(p, 2, MidpointRounding.AwayFromZero) : null;
    }
}

/// <summary>Une grille lue depuis un tableau : tranches triées, prix par (département, index de tranche), problèmes.</summary>
public sealed record MatriceGrille(IReadOnlyList<Tranche> Tranches, IReadOnlyDictionary<(string Departement, int Tranche), decimal> Prix, IReadOnlyList<string> Problemes);
