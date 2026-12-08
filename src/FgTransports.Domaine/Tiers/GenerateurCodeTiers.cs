using FgTransports.Domaine.Texte;

namespace FgTransports.Domaine.Tiers;

/// <summary>
/// Propose le code d'un tiers : 5 premières lettres de la raison sociale + département + 3 premières lettres de la ville.
/// Exemple : BEADE TRANSPORT, 47450 Colayrac-Saint-Cirq → BEADE47COL.
/// Règles validées par Ludovic (01/12/2026) :
/// - les formes juridiques en tête (SARL, SAS, STE…) sont ignorées, ainsi que les civilités (M., MME, MR, MLLE), validé le 08/12/2026 ;
/// - pour un tiers étranger, on prend aussi les 2 premiers caractères du code postal ;
/// - si le code existe déjà, on ajoute un chiffre : BEADE47COL1, BEADE47COL2…
/// La liste des formes juridiques ignorées est un paramètre (table parametres, clé code_tiers.mots_ignores).
/// </summary>
public sealed class GenerateurCodeTiers
{
    public const int LongueurNom = 5;
    public const int LongueurDepartement = 2;
    public const int LongueurVille = 3;
    public const int LongueurMax = 20;

    public static readonly IReadOnlyList<string> MotsIgnoresParDefaut =
        ["SARL", "SAS", "SASU", "SA", "EURL", "SNC", "SCI", "GIE", "EI", "STE", "SOCIETE", "ETS", "ETABLISSEMENTS",
         "M", "MR", "MME", "MLLE", "MM", "MMES"];

    private readonly HashSet<string> _motsIgnores;

    public GenerateurCodeTiers(IEnumerable<string>? motsIgnores = null)
    {
        _motsIgnores = new HashSet<string>(
            (motsIgnores ?? MotsIgnoresParDefaut).Select(Normalisation.Compacte).Where(m => m.Length > 0));
    }

    /// <summary>Lit la liste des mots ignorés depuis un texte séparé par des virgules ou des points-virgules.</summary>
    public static GenerateurCodeTiers DepuisParametre(string? liste)
        => string.IsNullOrWhiteSpace(liste)
            ? new GenerateurCodeTiers()
            : new GenerateurCodeTiers(liste.Split([',', ';', ' ', '\n'], StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Base du code, sans le chiffre ajouté en cas de doublon.</summary>
    public string Base(string? raisonSociale, string? codePostal, string? ville)
    {
        var mots = Normalisation.Mots(raisonSociale).ToList();
        // On saute les formes juridiques en tête, mais on garde au moins un mot.
        while (mots.Count > 1 && _motsIgnores.Contains(mots[0])) mots.RemoveAt(0);
        var nom = Tronquer(string.Concat(mots), LongueurNom);
        var departement = Tronquer(Normalisation.Compacte(codePostal), LongueurDepartement);
        var villeCode = Tronquer(Normalisation.Compacte(ville), LongueurVille);
        return nom + departement + villeCode;
    }

    /// <summary>
    /// Propose un code libre. <paramref name="existe"/> dit si un code est déjà pris (recherche en base).
    /// </summary>
    public string Proposer(string? raisonSociale, string? codePostal, string? ville, Func<string, bool> existe)
    {
        var baseCode = Base(raisonSociale, codePostal, ville);
        if (baseCode.Length == 0) return string.Empty;
        if (!existe(baseCode)) return baseCode;
        for (var i = 1; i < 10_000; i++)
        {
            var candidat = baseCode + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (!existe(candidat)) return candidat;
        }
        throw new InvalidOperationException($"Impossible de trouver un code libre pour {baseCode}.");
    }

    /// <summary>Version asynchrone, pour interroger la base.</summary>
    public async Task<string> ProposerAsync(string? raisonSociale, string? codePostal, string? ville,
        Func<string, Task<IReadOnlySet<string>>> codesCommencantPar)
    {
        var baseCode = Base(raisonSociale, codePostal, ville);
        if (baseCode.Length == 0) return string.Empty;
        var pris = await codesCommencantPar(baseCode).ConfigureAwait(false);
        return Proposer(raisonSociale, codePostal, ville, c => pris.Contains(c));
    }

    /// <summary>Un code saisi à la main est-il acceptable ? Retourne le message d'erreur, ou null.</summary>
    public static string? VerifierCodeSaisi(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return "Le code tiers est obligatoire.";
        var c = code.Trim();
        if (c.Length > LongueurMax) return $"Le code tiers ne doit pas dépasser {LongueurMax} caractères.";
        if (c.Any(ch => !(ch is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-')))
            return "Le code tiers ne contient que des lettres majuscules sans accent, des chiffres, « _ » ou « - ».";
        return null;
    }

    /// <summary>Met un code saisi en forme : majuscules, sans accents ni espaces.</summary>
    public static string MettreEnForme(string? code)
        => new(Normalisation.SansAccents(code).Where(ch => ch is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-').ToArray());

    private static string Tronquer(string s, int n) => s.Length <= n ? s : s[..n];
}
