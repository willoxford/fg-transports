using FgTransports.Domaine.Texte;

namespace FgTransports.Domaine.Tiers;

/// <summary>Ce qu'on sait d'un tiers pour le comparer aux autres.</summary>
public sealed record EmpreinteTiers(
    long Id,
    string Code,
    string RaisonSociale,
    string? Adresse1,
    string? CodePostal,
    string? Ville,
    string? PaysCode,
    string? Siren,
    string? Tva);

/// <summary>Raison pour laquelle deux tiers se ressemblent.</summary>
public enum RaisonDoublon
{
    MemeSiren,
    MemeTva,
    NomProcheMemeVille,
    MemeAdresse,
}

public sealed record DoublonProbable(EmpreinteTiers Tiers, IReadOnlyList<RaisonDoublon> Raisons, double Ressemblance)
{
    public string Explication => string.Join(", ", Raisons.Select(DetectionDoublons.Libelle));
}

/// <summary>
/// Repère les tiers qui ressemblent à un autre : même SIREN ou n° de TVA, nom proche avec la même ville, même adresse.
/// Sert à la création d'un tiers (alerte) et à la reprise Winfret (groupes à valider par Ludovic).
/// </summary>
public static class DetectionDoublons
{
    /// <summary>Seuil de ressemblance des noms (0 à 1) au-dessus duquel deux noms sont « proches ».</summary>
    public const double SeuilNomProche = 0.6;

    private static readonly HashSet<string> MotsVides =
        ["SARL", "SAS", "SASU", "SA", "EURL", "SNC", "STE", "SOCIETE", "ETS", "ETABLISSEMENTS", "TRANSPORTS", "TRANSPORT",
         "LE", "LA", "LES", "DE", "DES", "DU", "ET", "L", "D", "GROUPE", "FRANCE"];

    public static string Libelle(RaisonDoublon r) => r switch
    {
        RaisonDoublon.MemeSiren => "même SIREN",
        RaisonDoublon.MemeTva => "même n° de TVA",
        RaisonDoublon.NomProcheMemeVille => "nom proche dans la même ville",
        RaisonDoublon.MemeAdresse => "même adresse",
        _ => r.ToString(),
    };

    /// <summary>Nom réduit à ses mots significatifs : « SARL Transports Béade » → « BEADE ».</summary>
    public static string NomSignificatif(string? nom)
    {
        var mots = Normalisation.Mots(nom).Where(m => !MotsVides.Contains(m)).ToList();
        return mots.Count == 0 ? Normalisation.Comparable(nom) : string.Join(' ', mots);
    }

    /// <summary>Ressemblance entre deux noms, de 0 (rien à voir) à 1 (identiques), par trigrammes.</summary>
    public static double RessemblanceNoms(string? a, string? b)
    {
        var na = NomSignificatif(a);
        var nb = NomSignificatif(b);
        if (na.Length == 0 || nb.Length == 0) return 0;
        if (na == nb) return 1;
        var ta = Trigrammes(na);
        var tb = Trigrammes(nb);
        var communs = ta.Intersect(tb).Count();
        return (double)communs / (ta.Count + tb.Count - communs);
    }

    /// <summary>Trigrammes à la manière de PostgreSQL pg_trgm (chaque mot est encadré d'espaces).</summary>
    private static HashSet<string> Trigrammes(string texte)
    {
        var set = new HashSet<string>();
        foreach (var mot in texte.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var m = "  " + mot + " ";
            for (var i = 0; i + 3 <= m.Length; i++) set.Add(m.Substring(i, 3));
        }
        return set;
    }

    public static string AdresseComparable(string? adresse1, string? codePostal)
    {
        var a = Normalisation.Comparable(adresse1);
        return a.Length == 0 ? string.Empty : a + "|" + Normalisation.Compacte(codePostal);
    }

    /// <summary>Compare un tiers à un candidat. Retourne null s'ils ne se ressemblent pas.</summary>
    public static DoublonProbable? Comparer(EmpreinteTiers nouveau, EmpreinteTiers candidat)
    {
        if (nouveau.Id != 0 && nouveau.Id == candidat.Id) return null;
        var raisons = new List<RaisonDoublon>();

        var sirenA = SirenEffectif(nouveau);
        var sirenB = SirenEffectif(candidat);
        if (sirenA.Length == 9 && sirenA == sirenB) raisons.Add(RaisonDoublon.MemeSiren);

        var tvaA = Identifiants.NormaliserTva(nouveau.Tva);
        var tvaB = Identifiants.NormaliserTva(candidat.Tva);
        if (tvaA.Length >= 4 && tvaA == tvaB) raisons.Add(RaisonDoublon.MemeTva);

        var ressemblance = RessemblanceNoms(nouveau.RaisonSociale, candidat.RaisonSociale);
        var memeVille = Normalisation.Compacte(nouveau.Ville) == Normalisation.Compacte(candidat.Ville)
                        && Normalisation.Compacte(nouveau.Ville).Length > 0;
        if (memeVille && ressemblance >= SeuilNomProche) raisons.Add(RaisonDoublon.NomProcheMemeVille);

        var adrA = AdresseComparable(nouveau.Adresse1, nouveau.CodePostal);
        if (adrA.Length > 0 && adrA == AdresseComparable(candidat.Adresse1, candidat.CodePostal))
            raisons.Add(RaisonDoublon.MemeAdresse);

        return raisons.Count == 0 ? null : new DoublonProbable(candidat, raisons, ressemblance);
    }

    private static string SirenEffectif(EmpreinteTiers t)
    {
        var s = Identifiants.NormaliserSiren(t.Siren);
        return s.Length == 9 ? s : Identifiants.SirenDepuisTva(t.Tva);
    }

    /// <summary>Doublons probables d'un tiers parmi des candidats, les plus sûrs d'abord.</summary>
    public static IReadOnlyList<DoublonProbable> Rechercher(EmpreinteTiers nouveau, IEnumerable<EmpreinteTiers> candidats)
        => candidats.Select(c => Comparer(nouveau, c))
            .Where(d => d is not null)
            .Select(d => d!)
            .OrderByDescending(d => d.Raisons.Count)
            .ThenByDescending(d => d.Ressemblance)
            .ToList();

    /// <summary>
    /// Regroupe une liste de tiers en groupes de doublons probables (pour la reprise Winfret).
    /// Deux tiers liés directement ou par un intermédiaire sont dans le même groupe.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<EmpreinteTiers>> Regrouper(IReadOnlyList<EmpreinteTiers> tiers)
    {
        var parent = Enumerable.Range(0, tiers.Count).ToArray();
        int Racine(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }

        // Pour rester rapide sur des milliers de tiers, on ne compare que les tiers qui partagent une clé.
        var cles = new Dictionary<string, List<int>>();
        void Ajouter(string cle, int i) { if (!cles.TryGetValue(cle, out var l)) cles[cle] = l = []; l.Add(i); }
        for (var i = 0; i < tiers.Count; i++)
        {
            var t = tiers[i];
            var s = SirenEffectif(t); if (s.Length == 9) Ajouter("S" + s, i);
            var v = Identifiants.NormaliserTva(t.Tva); if (v.Length >= 4) Ajouter("T" + v, i);
            var a = AdresseComparable(t.Adresse1, t.CodePostal); if (a.Length > 0) Ajouter("A" + a, i);
            var ville = Normalisation.Compacte(t.Ville); if (ville.Length > 0) Ajouter("V" + ville, i);
        }
        foreach (var groupe in cles.Values.Where(g => g.Count > 1))
            for (var x = 0; x < groupe.Count; x++)
            for (var y = x + 1; y < groupe.Count; y++)
                if (Comparer(tiers[groupe[x]], tiers[groupe[y]]) is not null)
                    parent[Racine(groupe[x])] = Racine(groupe[y]);

        return Enumerable.Range(0, tiers.Count)
            .GroupBy(Racine)
            .Where(g => g.Count() > 1)
            .Select(g => (IReadOnlyList<EmpreinteTiers>)g.Select(i => tiers[i]).ToList())
            .ToList();
    }
}
