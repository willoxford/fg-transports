namespace FgTransports.Documents;

/// <summary>
/// Code-barres Code 128 (jeu B, et jeu C pour les longues suites de chiffres) : liste des largeurs de barres et d'espaces.
/// </summary>
public static class Code128
{
    // Motifs des 107 symboles (largeurs barre/espace, en modules).
    private static readonly string[] Motifs =
    [
        "212222", "222122", "222221", "121223", "121322", "131222", "122213", "122312", "132212", "221213",
        "221312", "231212", "112232", "122132", "122231", "113222", "123122", "123221", "223211", "221132",
        "221231", "213212", "223112", "312131", "311222", "321122", "321221", "312212", "322112", "322211",
        "212123", "212321", "232121", "111323", "131123", "131321", "112313", "132113", "132311", "211313",
        "231113", "231311", "112133", "112331", "132131", "113123", "113321", "133121", "313121", "211331",
        "231131", "213113", "213311", "213131", "311123", "311321", "331121", "312113", "312311", "332111",
        "314111", "221411", "431111", "111224", "111422", "121124", "121421", "141122", "141221", "112214",
        "112412", "122114", "122411", "142112", "142211", "241211", "221114", "413111", "241112", "134111",
        "111242", "121142", "121241", "114212", "124112", "124211", "411212", "421112", "421211", "212141",
        "214121", "412121", "111143", "111341", "131141", "114113", "114311", "411113", "411311", "113141",
        "114131", "311141", "411131", "211412", "211214", "211232", "2331112",
    ];

    private const int DebutB = 104, DebutC = 105, VersB = 100, VersC = 99, Fin = 106;

    /// <summary>Symboles (valeurs 0 à 106) avec la clé de contrôle et le symbole de fin.</summary>
    public static IReadOnlyList<int> Symboles(string valeur)
    {
        if (valeur.Any(c => c < 32 || c > 126)) throw new ArgumentException("Caractère non permis dans un code-barres : " + valeur);
        var s = new List<int>();
        var i = 0;
        var jeuC = ChiffresConsecutifs(valeur, 0) >= 4;
        s.Add(jeuC ? DebutC : DebutB);
        while (i < valeur.Length)
        {
            if (jeuC)
            {
                if (ChiffresConsecutifs(valeur, i) >= 2)
                {
                    s.Add((valeur[i] - '0') * 10 + (valeur[i + 1] - '0'));
                    i += 2;
                    continue;
                }
                s.Add(VersB);
                jeuC = false;
            }
            else
            {
                var n = ChiffresConsecutifs(valeur, i);
                if (n >= 6 || (n >= 4 && i + n == valeur.Length))
                {
                    if (n % 2 == 1) { s.Add(valeur[i] - 32); i++; } // un chiffre en jeu B pour garder un nombre pair
                    s.Add(VersC);
                    jeuC = true;
                    continue;
                }
                s.Add(valeur[i] - 32);
                i++;
            }
        }
        var somme = s[0];
        for (var k = 1; k < s.Count; k++) somme += s[k] * k;
        s.Add(somme % 103);
        s.Add(Fin);
        return s;
    }

    private static int ChiffresConsecutifs(string v, int depuis)
    {
        var n = 0;
        while (depuis + n < v.Length && char.IsAsciiDigit(v[depuis + n])) n++;
        return n;
    }

    /// <summary>Largeurs successives (barre, espace, barre…) en modules, sans les zones blanches.</summary>
    public static IReadOnlyList<int> Largeurs(string valeur)
        => Symboles(valeur).SelectMany(sym => Motifs[sym].Select(c => c - '0')).ToList();
}
