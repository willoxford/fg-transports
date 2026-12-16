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

public sealed record DoublonProbable(EmpreinteTiers Tiers, IReadOnlyList<RaisonDoublon> Raisons, double Ressemblance,
    bool CodesPostauxDifferents = false)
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
    internal static HashSet<string> TrigrammesDe(string texte) => Trigrammes(texte);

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

        var tvaA = Identifiants.TvaComparable(nouveau.Tva);
        var tvaB = Identifiants.TvaComparable(candidat.Tva);
        if (tvaA.Length >= 4 && tvaA == tvaB) raisons.Add(RaisonDoublon.MemeTva);

        var ressemblance = RessemblanceNoms(nouveau.RaisonSociale, candidat.RaisonSociale);
        var memeVille = Normalisation.Compacte(nouveau.Ville) == Normalisation.Compacte(candidat.Ville)
                        && Normalisation.Compacte(nouveau.Ville).Length > 0;
        // Deux villes homonymes dans deux départements différents ne sont pas la même ville.
        var cpA = Normalisation.Compacte(nouveau.CodePostal);
        var cpB = Normalisation.Compacte(candidat.CodePostal);
        var cpConnus = cpA.Length >= 2 && cpB.Length >= 2;
        var memeDepartement = !cpConnus || cpA[..2] == cpB[..2];
        if (memeVille && memeDepartement && ressemblance >= SeuilNomProche) raisons.Add(RaisonDoublon.NomProcheMemeVille);

        var adrA = AdresseComparable(nouveau.Adresse1, nouveau.CodePostal);
        if (adrA.Length > 0 && adrA == AdresseComparable(candidat.Adresse1, candidat.CodePostal))
            raisons.Add(RaisonDoublon.MemeAdresse);

        return raisons.Count == 0 ? null : new DoublonProbable(candidat, raisons, ressemblance, cpConnus && cpA != cpB);
    }

    private static string SirenEffectif(EmpreinteTiers t) => Identifiants.SirenComparable(t.Siren, t.Tva);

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
            var v = Identifiants.TvaComparable(t.Tva); if (v.Length >= 4) Ajouter("T" + v, i);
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

/// <summary>Activité d'un tiers (dossiers où il apparaît), pour choisir la fiche à garder.</summary>
public sealed record ActiviteTiers(int Dossiers, DateTime? DernierDossier)
{
    public static readonly ActiviteTiers Aucune = new(0, null);
}

/// <summary>Degré de certitude d'un groupe de doublons.</summary>
public enum CertitudeDoublon { AVerifier, Probable, TresProbable }

/// <summary>Groupe de doublons évalué : la fiche à garder en premier, puis les autres.</summary>
public sealed record GroupeDoublonsEvalue(
    IReadOnlyList<EmpreinteTiers> Tiers,
    EmpreinteTiers Garde,
    int Score,
    CertitudeDoublon Certitude,
    IReadOnlyList<RaisonDoublon> Raisons,
    IReadOnlyDictionary<long, ActiviteTiers> Activites)
{
    public string LibelleCertitude => Certitude switch
    {
        CertitudeDoublon.TresProbable => "Très probable",
        CertitudeDoublon.Probable => "Probable",
        _ => "À vérifier",
    };
}

/// <summary>Classe les groupes de doublons du plus sûr au moins sûr et propose la fiche à garder.</summary>
public static class ClassementDoublons
{
    /// <summary>Note de 0 à 100 : à quel point deux tiers sont sûrement la même entreprise.</summary>
    public static int Note(DoublonProbable? d)
    {
        if (d is null) return 30; // reliés seulement par un intermédiaire
        if (d.Raisons.Contains(RaisonDoublon.MemeSiren) || d.Raisons.Contains(RaisonDoublon.MemeTva)) return 100;
        var nomProche = d.Raisons.Contains(RaisonDoublon.NomProcheMemeVille);
        if (nomProche && d.Raisons.Contains(RaisonDoublon.MemeAdresse)) return 95;
        // Même nom, même ville mais codes postaux différents : peut-être deux établissements, à vérifier à la main.
        if (nomProche && d.CodesPostauxDifferents) return 60;
        if (nomProche) return 60 + (int)Math.Round(30 * Math.Clamp((d.Ressemblance - DetectionDoublons.SeuilNomProche) / (1 - DetectionDoublons.SeuilNomProche), 0, 1));
        return 50; // même adresse seulement : plusieurs entreprises peuvent partager une adresse
    }

    public static CertitudeDoublon Certitude(int note) => note >= 90 ? CertitudeDoublon.TresProbable
        : note >= 70 ? CertitudeDoublon.Probable : CertitudeDoublon.AVerifier;

    /// <summary>
    /// Fiche à garder : la plus complète (SIREN ou TVA, adresse), puis la plus utilisée, puis la plus récemment utilisée,
    /// puis le code le plus court.
    /// </summary>
    public static EmpreinteTiers ChoisirGarde(IReadOnlyList<EmpreinteTiers> groupe, Func<long, ActiviteTiers> activite)
        => groupe.OrderByDescending(t => (string.IsNullOrWhiteSpace(t.Siren) && string.IsNullOrWhiteSpace(t.Tva) ? 0 : 2)
                                         + (string.IsNullOrWhiteSpace(t.Adresse1) ? 0 : 1))
            .ThenByDescending(t => activite(t.Id).Dossiers)
            .ThenByDescending(t => activite(t.Id).DernierDossier ?? DateTime.MinValue)
            .ThenBy(t => t.Code.Length)
            .ThenBy(t => t.Code, StringComparer.Ordinal)
            .First();

    public static GroupeDoublonsEvalue Evaluer(IReadOnlyList<EmpreinteTiers> groupe, Func<long, ActiviteTiers> activite)
    {
        var garde = ChoisirGarde(groupe, activite);
        var autres = groupe.Where(t => t.Id != garde.Id)
            .OrderByDescending(t => activite(t.Id).Dossiers).ThenBy(t => t.Code, StringComparer.Ordinal).ToList();
        var comparaisons = autres.Select(t => DetectionDoublons.Comparer(garde, t)).ToList();
        // Le groupe est aussi sûr que son lien le plus faible avec la fiche gardée.
        var note = comparaisons.Count == 0 ? 0 : comparaisons.Min(Note);
        var raisons = comparaisons.Where(c => c is not null).SelectMany(c => c!.Raisons).Distinct().ToList();
        return new GroupeDoublonsEvalue([garde, .. autres], garde, note, Certitude(note), raisons,
            groupe.ToDictionary(t => t.Id, t => activite(t.Id)));
    }

    /// <summary>Les groupes du plus sûr au moins sûr (à note égale : les plus utilisés d'abord).</summary>
    public static IReadOnlyList<GroupeDoublonsEvalue> Classer(IEnumerable<IReadOnlyList<EmpreinteTiers>> groupes, Func<long, ActiviteTiers> activite)
        => groupes.Select(g => Evaluer(g, activite))
            .OrderByDescending(g => g.Score)
            .ThenByDescending(g => g.Tiers.Sum(t => activite(t.Id).Dossiers))
            .ThenBy(g => g.Garde.RaisonSociale, StringComparer.Ordinal)
            .ToList();
}

/// <summary>Deux tiers à proposer dans la recherche de doublons (retour de test n°41).</summary>
public sealed record PaireDoublon(EmpreinteTiers A, EmpreinteTiers B, IReadOnlyList<string> Criteres, bool Immediat)
{
    public string Explication => string.Join(", ", Criteres);
}

/// <summary>
/// Retour de test n°41 : bouton « Chercher les doublons » de la liste des tiers. Deux tiers sont proposés :
/// tout de suite s'ils ont le même n° de TVA ou le même SIREN (ce ne sont pas forcément des doublons : plusieurs
/// agences d'un même groupe partagent le même SIREN) ; sinon s'ils se ressemblent sur au moins 2 des 3 critères
/// raison sociale proche, même lieu (même ville ou même code postal), code proche.
/// Un tiers coché « Vérifié : pas un doublon » n'est plus proposé.
/// </summary>
public static class RechercheDoublonsTiers
{
    public const int CriteresMinimum = 2;

    /// <summary>Deux codes sont proches s'ils commencent par les mêmes 4 caractères (ou se ressemblent nettement).</summary>
    public static bool CodesProches(string? a, string? b)
    {
        var ca = Normalisation.Compacte(a);
        var cb = Normalisation.Compacte(b);
        if (ca.Length < 3 || cb.Length < 3) return false;
        var n = Math.Min(4, Math.Min(ca.Length, cb.Length));
        return ca[..n] == cb[..n];
    }

    /// <summary>Compare deux tiers ; null s'ils ne sont pas à proposer.</summary>
    public static PaireDoublon? Comparer(EmpreinteTiers a, EmpreinteTiers b)
    {
        if (a.Id == b.Id) return null;
        var criteres = new List<string>();
        var sa = Siren(a);
        if (sa.Length == 9 && sa == Siren(b)) criteres.Add("même SIREN");
        var ta = Identifiants.TvaComparable(a.Tva);
        if (ta.Length >= 4 && ta == Identifiants.TvaComparable(b.Tva)) criteres.Add("même n° de TVA");
        var immediat = criteres.Count > 0;

        var similaires = 0;
        if (DetectionDoublons.RessemblanceNoms(a.RaisonSociale, b.RaisonSociale) >= DetectionDoublons.SeuilNomProche)
        { similaires++; criteres.Add("raison sociale proche"); }
        var villeA = Normalisation.Compacte(a.Ville);
        var cpA = Normalisation.Compacte(a.CodePostal);
        var memeVille = villeA.Length > 0 && villeA == Normalisation.Compacte(b.Ville);
        var memeCp = cpA.Length > 0 && cpA == Normalisation.Compacte(b.CodePostal);
        if (memeVille || memeCp)
        {
            similaires++;
            criteres.Add(memeVille && memeCp ? "même ville et code postal" : memeVille ? "même ville" : "même code postal");
        }
        if (CodesProches(a.Code, b.Code)) { similaires++; criteres.Add("code proche"); }

        return immediat || similaires >= CriteresMinimum ? new PaireDoublon(a, b, criteres, immediat) : null;
    }

    /// <summary>
    /// Toutes les paires à proposer, les plus sûres d'abord (TVA/SIREN, puis le plus de critères).
    /// Donne exactement le même résultat qu'avant la version 1.42.0 (règle <see cref="Comparer"/>), mais en préparant
    /// chaque tiers une seule fois (noms découpés en trigrammes numérotés) et en écartant d'avance les noms trop
    /// différents en longueur pour atteindre le seuil : quelques secondes au lieu de plusieurs minutes sur 60 000 tiers.
    /// </summary>
    public static IReadOnlyList<PaireDoublon> Chercher(IReadOnlyList<EmpreinteTiers> tiers)
    {
        var numeros = new Dictionary<string, int>(StringComparer.Ordinal);
        var prep = new TiersPrepare[tiers.Count];
        for (var i = 0; i < tiers.Count; i++) prep[i] = TiersPrepare.Creer(tiers[i], numeros);

        // On ne compare que les tiers qui partagent une clé (sinon des millions de comparaisons).
        var cles = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        for (var i = 0; i < tiers.Count; i++)
            foreach (var cle in prep[i].Cles)
            {
                if (!cles.TryGetValue(cle, out var l)) cles[cle] = l = [];
                l.Add(i);
            }

        // Chaque paire n'est examinée que dans le groupe de sa première clé commune : pas de doublon de paire,
        // et les groupes peuvent être examinés en parallèle.
        var paires = new System.Collections.Concurrent.ConcurrentBag<PaireDoublon>();
        Parallel.ForEach(cles.Where(g => g.Value.Count > 1), groupe =>
        {
            var membres = groupe.Value;
            for (var x = 0; x < membres.Count; x++)
                for (var y = x + 1; y < membres.Count; y++)
                {
                    var (i, j) = membres[x] < membres[y] ? (membres[x], membres[y]) : (membres[y], membres[x]);
                    if (PremiereCleCommune(prep[i], prep[j]) != groupe.Key) continue;
                    if (Comparer(tiers[i], prep[i], tiers[j], prep[j]) is { } p) paires.Add(p);
                }
        });
        return paires.OrderByDescending(p => p.Immediat).ThenByDescending(p => p.Criteres.Count)
            .ThenBy(p => p.A.Code, StringComparer.Ordinal).ThenBy(p => p.B.Code, StringComparer.Ordinal)
            .ThenBy(p => p.A.Id).ThenBy(p => p.B.Id).ToList();
    }

    private static string? PremiereCleCommune(TiersPrepare a, TiersPrepare b)
    {
        foreach (var cle in a.Cles)
            foreach (var autre in b.Cles)
                if (string.Equals(cle, autre, StringComparison.Ordinal)) return cle;
        return null;
    }

    /// <summary>Même règle que <see cref="Comparer(EmpreinteTiers, EmpreinteTiers)"/>, sur des tiers déjà préparés.</summary>
    private static PaireDoublon? Comparer(EmpreinteTiers a, TiersPrepare pa, EmpreinteTiers b, TiersPrepare pb)
    {
        if (a.Id == b.Id) return null;
        var criteres = new List<string>();
        if (pa.Siren.Length == 9 && pa.Siren == pb.Siren) criteres.Add("même SIREN");
        if (pa.Tva.Length >= 4 && pa.Tva == pb.Tva) criteres.Add("même n° de TVA");
        var immediat = criteres.Count > 0;

        var memeVille = pa.Ville.Length > 0 && pa.Ville == pb.Ville;
        var memeCp = pa.CodePostal.Length > 0 && pa.CodePostal == pb.CodePostal;
        var codesProches = CodesProchesPrepares(pa.Code, pb.Code);
        // Sans TVA ni SIREN, il faut 2 critères sur 3 : inutile de comparer les noms si les deux autres manquent.
        var autres = (memeVille || memeCp ? 1 : 0) + (codesProches ? 1 : 0);
        if (!immediat && autres == 0) return null;

        var similaires = 0;
        if (NomsProches(pa, pb)) { similaires++; criteres.Add("raison sociale proche"); }
        if (memeVille || memeCp)
        {
            similaires++;
            criteres.Add(memeVille && memeCp ? "même ville et code postal" : memeVille ? "même ville" : "même code postal");
        }
        if (codesProches) { similaires++; criteres.Add("code proche"); }

        return immediat || similaires >= CriteresMinimum ? new PaireDoublon(a, b, criteres, immediat) : null;
    }

    private static bool CodesProchesPrepares(string ca, string cb)
    {
        if (ca.Length < 3 || cb.Length < 3) return false;
        var n = Math.Min(4, Math.Min(ca.Length, cb.Length));
        return string.CompareOrdinal(ca, 0, cb, 0, n) == 0;
    }

    /// <summary>Ressemblance des noms ≥ seuil, calculée comme <see cref="DetectionDoublons.RessemblanceNoms"/>.</summary>
    private static bool NomsProches(TiersPrepare a, TiersPrepare b)
    {
        if (a.Nom.Length == 0 || b.Nom.Length == 0) return false;
        if (a.Nom == b.Nom) return true;
        var ta = a.Trigrammes;
        var tb = b.Trigrammes;
        // Jaccard ≤ petit / grand : si même ce maximum n'atteint pas le seuil, inutile de compter.
        if ((double)Math.Min(ta.Length, tb.Length) / Math.Max(ta.Length, tb.Length) < DetectionDoublons.SeuilNomProche) return false;
        int x = 0, y = 0, communs = 0;
        while (x < ta.Length && y < tb.Length)
        {
            if (ta[x] == tb[y]) { communs++; x++; y++; }
            else if (ta[x] < tb[y]) x++;
            else y++;
        }
        return (double)communs / (ta.Length + tb.Length - communs) >= DetectionDoublons.SeuilNomProche;
    }

    /// <summary>Ce qu'il faut d'un tiers pour la recherche, calculé une seule fois.</summary>
    private sealed record TiersPrepare(string Siren, string Tva, string Ville, string CodePostal, string Code, string Nom,
        int[] Trigrammes, string[] Cles)
    {
        public static TiersPrepare Creer(EmpreinteTiers t, Dictionary<string, int> numeros)
        {
            var siren = RechercheDoublonsTiers.Siren(t);
            var tva = Identifiants.TvaComparable(t.Tva);
            var ville = Normalisation.Compacte(t.Ville);
            var cp = Normalisation.Compacte(t.CodePostal);
            var code = Normalisation.Compacte(t.Code);
            var nom = DetectionDoublons.NomSignificatif(t.RaisonSociale);
            var trigrammes = DetectionDoublons.TrigrammesDe(nom)
                .Select(g => numeros.TryGetValue(g, out var n) ? n : numeros[g] = numeros.Count)
                .Order().ToArray();
            var cles = new List<string>(5);
            if (siren.Length == 9) cles.Add("S" + siren);
            if (tva.Length >= 4) cles.Add("T" + tva);
            if (ville.Length > 0) cles.Add("V" + ville);
            if (cp.Length > 0) cles.Add("P" + cp);
            // Deux codes sont « proches » dès 3 caractères communs (« DUP » et « DUPUIS33 ») : la clé ne prend donc que les
            // 3 premiers, le contrôle exact se fait ensuite.
            if (code.Length >= 3) cles.Add("C" + code[..3]);
            return new TiersPrepare(siren, tva, ville, cp, code, nom, trigrammes, [.. cles]);
        }
    }

    internal static string Siren(EmpreinteTiers t) => Identifiants.SirenComparable(t.Siren, t.Tva);
}
