namespace FgTransports.Domaine.Dossiers;

/// <summary>Un caractère trouvé dans une case Palettes Europe d'une CMR scannée.</summary>
/// <param name="X">Bord gauche, en mm depuis le bord gauche de la case.</param>
/// <param name="Droite">Bord droit, en mm depuis le bord gauche de la case.</param>
/// <param name="Haut">Haut, en mm sur la page (CMR remise à l'endroit).</param>
/// <param name="Hauteur">Hauteur en mm.</param>
/// <param name="Classe">Chiffre lu (0–9), <see cref="LecteurChiffres.PasUnChiffre"/> ou <see cref="LecteurChiffres.Croix"/>.</param>
/// <param name="Probabilite">Confiance du lecteur (0–1).</param>
/// <param name="ProbabiliteDirecte">Probabilité de la classe sur l'image telle quelle (sans les vues tournées ou inclinées) :
/// sert à reconnaître le nombre imprimé par FG, petit et net, que les vues déformées abîment.</param>
public sealed record CaracterePalette(double X, double Droite, double Haut, double Hauteur, int Classe, float Probabilite, float ProbabiliteDirecte = 0f);

/// <summary>Ce qui a été trouvé dans une case : les caractères, et ce qui empêche de lire sûrement.</summary>
public sealed record CasePaletteLue(IReadOnlyList<CaracterePalette> Caracteres, string? Gene);

/// <summary>Valeur retenue pour une case, ou doute (avec la meilleure proposition).</summary>
public sealed record ValeurPalette(int? Valeur, bool Sure, string? Doute);

/// <summary>Lecture des 4 cases et décision.</summary>
public sealed record LecturePalettes(ValeurPalette Chargees, ValeurPalette Rendues, ValeurPalette Livrees, ValeurPalette Recues)
{
    public IReadOnlyList<ValeurPalette> Cases => [Chargees, Rendues, Livrees, Recues];
    public bool Sure => Cases.All(c => c.Sure);
    /// <summary>Au moins une case porte une palette (sinon il n'y a rien à enregistrer).</summary>
    public bool APalettes => Cases.Any(c => c.Valeur is > 0);
    public string Doutes => string.Join(" ; ", Cases.Select((c, i) => c.Doute is null ? null : $"{PalettesCmr.Libelles[i]} : {c.Doute}").Where(t => t is not null));
}

/// <summary>
/// Retour de debug n°33 : lecture des palettes Europe sur une CMR imprimée par FG Transports et scannée signée.
/// Les 4 cases (Chargées, Rendues à l'expéditeur, Livrées, Reçues du destinataire) peuvent porter le nombre imprimé par
/// FG (prévu au dossier) et/ou un nombre écrit à la main par le chauffeur, parfois raturé. Tout ce qui n'est pas sûr
/// (rature, écriture sur le libellé, deux nombres, chiffre mal formé) est un doute : la CMR part dans la liste
/// « Palettes à vérifier », triée à la main lot par lot. Une case vide vaut 0.
/// </summary>
public static class PalettesCmr
{
    public static readonly string[] Libelles = ["Chargées", "Rendues", "Livrées", "Reçues"];

    // Positions sur la CMR imprimée (mm, A4 portrait) — voir GabaritCmr : bandeau gris y 146–150,5, cases y 150,5–158,
    // de 47,5 mm de large à partir de x = 10 ; libellé en gras 7,5 pt à gauche, nombre imprimé en gras 11 pt calé à droite.
    public const double HautBandeau = 146.0, HautCases = 150.5, BasCases = 158.0, LargeurCase = 47.5, GaucheCases = 10;
    /// <summary>Largeur imprimée de chaque libellé (mm, Liberation Sans gras 7,5 pt) commençant à 1,5 mm du bord de la case.</summary>
    private static readonly double[] LargeursLibelles = [12.1, 28.9, 9.3, 29.0];
    /// <summary>Texte du bandeau « PALETTES EUROPE (consignées) », centré.</summary>
    private const double BandeauX0 = 82, BandeauX1 = 128;

    /// <summary>Confiance minimale pour accepter un chiffre lu.</summary>
    public const float ConfianceMin = 0.98f;
    /// <summary>Au-delà, ce n'est plus un nombre de palettes plausible pour un camion : doute.</summary>
    public const int Maximum = 66;

    /// <summary>Lit les 4 cases. Null si la CMR n'est pas repérée.</summary>
    public static CasePaletteLue[] LireCases(RepereCmr r)
        => Enumerable.Range(0, 4).Select(i => LireCase(r, i)).ToArray();

    /// <summary>
    /// Décide la valeur de chaque case. <paramref name="imprimees"/> : ce que FG a imprimé dans les cases (les palettes
    /// enregistrées au dossier), null si rien.
    /// </summary>
    public static LecturePalettes Decider(CasePaletteLue[] cases, int?[] imprimees)
    {
        var v = new ValeurPalette[4];
        for (var i = 0; i < 4; i++) v[i] = DeciderCase(cases[i], imprimees.Length > i ? imprimees[i] : null);
        return new LecturePalettes(v[0], v[1], v[2], v[3]);
    }

    internal static ValeurPalette DeciderCase(CasePaletteLue c, int? imprime)
    {
        if (c.Gene is not null) return new ValeurPalette(null, false, c.Gene);
        var restants = c.Caracteres.ToList();
        // 1. Le nombre imprimé par FG : chiffres alignés à droite de la case, de la taille du 11 pt gras.
        if (imprime is > 0)
        {
            var texte = imprime.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var candidats = restants.Where(x => x.Droite > 30 && x.Hauteur is > 2.0 and < 3.6 && x.Haut > HautCases + 0.8 && x.Haut < HautCases + 3.2)
                                    .OrderBy(x => x.X).ToList();
            var groupe = candidats.TakeLast(texte.Length).ToList();
            var lu = string.Concat(groupe.Select(x => x.Classe is >= 0 and <= 9 ? (char)('0' + x.Classe) : '?'));
            if (groupe.Count == texte.Length && lu == texte && groupe[^1].Droite > 43 && groupe.All(x => Math.Max(x.Probabilite, x.ProbabiliteDirecte) >= 0.6f))
                foreach (var x in groupe) restants.Remove(x);
            else
                return new ValeurPalette(imprime, false, restants.Count == 0 ? "nombre imprimé introuvable" : "nombre imprimé raturé ou recouvert");
        }
        // 2. Ce que le chauffeur a écrit.
        if (restants.Count == 0) return new ValeurPalette(imprime ?? 0, true, null);
        var nombres = Grouper(restants);
        if (nombres.Count > 1) return new ValeurPalette(Proposition(nombres[^1]), false, "plusieurs nombres écrits");
        var n = nombres[0];
        // Une croix seule, nette, dans une case sans nombre imprimé : 0 palette (réponse de Ludovic). Sur un nombre
        // imprimé, c'est une rature : doute.
        if (n.Count == 1 && n[0].Classe == LecteurChiffres.Croix && imprime is null or 0)
            return n[0].Probabilite >= ConfianceMin ? new ValeurPalette(0, true, null) : new ValeurPalette(0, false, "croix peu nette (0 proposé)");
        if (n.Any(x => x.Classe >= LecteurChiffres.PasUnChiffre)) return new ValeurPalette(imprime, false, "rature ou signe illisible");
        if (n.Count > 2) return new ValeurPalette(Proposition(n), false, "nombre trop long");
        if (n.Any(x => x.Probabilite < ConfianceMin)) return new ValeurPalette(Proposition(n), false, "chiffre mal formé");
        var valeur = Proposition(n)!.Value;
        if (valeur > Maximum) return new ValeurPalette(valeur, false, "nombre peu plausible");
        if (imprime is > 0 && valeur != imprime) return new ValeurPalette(valeur, false, $"écrit {valeur}, imprimé {imprime}");
        return new ValeurPalette(valeur, true, null);
    }

    private static int? Proposition(IReadOnlyList<CaracterePalette> n)
    {
        if (n.Count is 0 or > 3 || n.Any(x => x.Classe > 9)) return null;
        return n.Aggregate(0, (a, x) => a * 10 + x.Classe);
    }

    /// <summary>Caractères voisins (écart de moins de 3 mm) : un même nombre.</summary>
    private static List<List<CaracterePalette>> Grouper(List<CaracterePalette> l)
    {
        var r = new List<List<CaracterePalette>>();
        foreach (var x in l.OrderBy(x => x.X))
        {
            if (r.Count > 0 && x.X - r[^1].Max(y => y.Droite) < 3.0) r[^1].Add(x);
            else r.Add([x]);
        }
        return r;
    }

    // ------------------------------------------------------------------ lecture de l'image

    private sealed class Composante
    {
        public int X0 = int.MaxValue, Y0 = int.MaxValue, X1 = -1, Y1 = -1;
        public readonly List<int> Pixels = [];
        public int Largeur => X1 - X0 + 1;
        public int Hauteur => Y1 - Y0 + 1;
    }

    internal static CasePaletteLue LireCase(RepereCmr r, int i)
    {
        var gauche = GaucheCases + i * LargeurCase;
        // Zone lue : la case et le bandeau gris au-dessus (les chiffres débordent souvent vers le haut),
        // sans les traits verticaux qui séparent les cases.
        const double marge = 0.7;
        // À droite, la zone va jusqu'au trait (effacé ensuite) : le nombre imprimé par FG est collé au bord droit.
        double zx = gauche + marge, zy = HautBandeau + 0.6, zl = LargeurCase - marge - 0.2, zh = BasCases + 0.8 - zy;
        // Calage sur les traits de la case elle-même : l'imprimante réduit souvent la page (« ajuster à la page »), ce
        // qui décale le bas de la CMR de plusieurs millimètres par rapport au code-barres.
        if (Caler(r, i) is not { } cal) return new CasePaletteLue([], "cases palettes non repérées sur le scan");
        var g = r.Extraire(cal.Gauche + (zx - gauche) * cal.Echelle, cal.Haut + (zy - HautBandeau) * cal.Echelle, zl * cal.Echelle, zh * cal.Echelle);
        int h = g.GetLength(0), w = g.GetLength(1);
        if (h < 5 || w < 5) return new CasePaletteLue([], "case illisible");
        var pxMm = r.PxMm * cal.Echelle;   // pixels par millimètre de la CMR telle qu'elle a été dessinée
        var encre = new bool[h, w];
        for (var y = 0; y < h; y++) for (var x = 0; x < w; x++) encre[y, x] = g[y, x] < RepereCmr.Fonce;

        // Les traits du cadre (haut et bas de la case) sont effacés : longues suites horizontales de pixels foncés.
        EffacerTraits(encre, (int)(8 * pxMm), (int)(9 * pxMm));
        // Bords verticaux de la case (7,5 mm de haut seulement) : effacés près des bords gauche et droit de la zone.
        EffacerBords(encre, (int)(2.0 * pxMm), (int)(4.5 * pxMm));

        var composantes = Composantes(encre, (int)Math.Max(1, 0.15 * pxMm));
        double Mm(int px) => px / pxMm;
        var caracteres = new List<Composante>();
        foreach (var c in composantes)
        {
            double cx0 = Mm(c.X0) + marge, cx1 = Mm(c.X1 + 1) + marge;          // mm depuis le bord gauche de la case
            double cy0 = Mm(c.Y0) + zy, cy1 = Mm(c.Y1 + 1) + zy;                 // mm sur la page
            // Écriture qui descend sous la case (queue d'un 4, d'un 9…) : le chiffre est coupé, on ne le devine pas.
            if (c.Y1 >= h - 1 && c.Hauteur >= 0.25 * pxMm && c.Largeur <= 2.0 * pxMm && cx1 > marge + 1.3 && cx0 < LargeurCase - 0.9)
                return new CasePaletteLue([], "écriture qui dépasse sous la case");
            if (c.Hauteur < 1.2 * pxMm && c.Largeur < 1.2 * pxMm) continue;      // poussière, reste de trait
            if (cy1 <= HautCases + 0.4) continue;                                 // dans le bandeau gris seulement : pas un nombre de la case
            if (c.Hauteur < 0.5 * pxMm) continue;                                // reste d'un trait du cadre (pas un chiffre)
            if (cx1 < marge + 1.3 || cx0 > LargeurCase - 0.9) continue;          // reste du bord vertical de la case
            if (c.Largeur < 0.5 * pxMm && (cx0 < marge + 2.5 || cx1 > LargeurCase - 1.5)) continue;
            // Texte du bandeau « PALETTES EUROPE » (petit, dans le bandeau, au centre de la page).
            var px0 = gauche + cx0; var px1 = gauche + cx1;
            if (cy1 <= HautCases + 0.3 && px0 >= BandeauX0 && px1 <= BandeauX1 && cy1 - cy0 < 3.1) continue;
            // Libellé imprimé de la case (petites lettres grasses, à gauche).
            var finLibelle = 1.5 + LargeursLibelles[i] + 2.0;   // l'encre bave un peu à l'impression et au scan
            // Dernière lettre du libellé un peu plus large au scan (page réduite, encre qui bave) : centre dans le libellé.
            var dansLibelle = cx0 >= 0.8 && (cx1 <= finLibelle || ((cx0 + cx1) / 2 < finLibelle && cx1 <= finLibelle + 1.0))
                              && cy0 >= HautCases + 0.6 && cy1 <= HautCases + 6.2;
            if (dansLibelle && cy1 - cy0 <= 2.9) continue;
            // Encre qui touche le libellé sans y être contenue : on écrit dessus, on ne peut pas séparer.
            if (cx0 < finLibelle && cx1 > 0.8 && cy1 > HautCases + 1.6 && cy0 < HautCases + 5.0 && !dansLibelle)
                return new CasePaletteLue([], "écriture sur le libellé de la case");
            if (dansLibelle) return new CasePaletteLue([], "écriture sur le libellé de la case");
            caracteres.Add(c);
        }
        // Morceaux d'un même chiffre (trait coupé par le cadre effacé, 5 en deux traits) : recouvrement horizontal.
        caracteres = Fusionner(caracteres);
        var lus = new List<CaracterePalette>();
        foreach (var c in caracteres.OrderBy(c => c.X0))
        {
            double hauteurMm = Mm(c.Hauteur), largeurMm = Mm(c.Largeur);
            if (hauteurMm > 11 || largeurMm > 14) return new CasePaletteLue([], "trait ou rature dans la case");
            var img = new float[c.Hauteur, c.Largeur];
            foreach (var p in c.Pixels)
            {
                int y = p / w, x = p % w;
                img[y - c.Y0, x - c.X0] = (255 - g[y, x]) / 255f;
            }
            var (classe, proba, directe) = LecteurChiffres.Lire(img);
            lus.Add(new CaracterePalette(Mm(c.X0) + marge, Mm(c.X1 + 1) + marge, Mm(c.Y0) + zy, hauteurMm, classe, proba, directe));
        }
        return new CasePaletteLue(lus, null);
    }

    /// <summary>Position réelle (repère du code-barres) d'une case : bord gauche, haut du bandeau gris et échelle d'impression.</summary>
    public readonly record struct Calage(double Gauche, double Haut, double Echelle);

    /// <summary>
    /// Retrouve la case <paramref name="i"/> par ses traits : haut du bandeau (146), haut et bas de la case (150,5 et 158),
    /// puis ses deux bords verticaux. Null si les traits ne sont pas trouvés (on ne lit pas au hasard).
    /// </summary>
    public static Calage? Caler(RepereCmr r, int i)
    {
        var gauche = GaucheCases + i * LargeurCase;
        const double x0 = -9, y0 = 126, hauteur = 52;      // fenêtre de recherche autour de la case (mm, autour de gauche)
        var g = r.Extraire(gauche + x0, y0, LargeurCase - 2 * x0, hauteur);
        int h = g.GetLength(0), w = g.GetLength(1);
        if (h < 20 || w < 20) return null;
        var pxMm = r.PxMm;
        // Lignes horizontales : rangées très foncées sur la partie centrale de la case.
        int cx0 = (int)((-x0 + 6) * pxMm), cx1 = Math.Min(w, (int)((-x0 + LargeurCase - 6) * pxMm));
        var lignes = Traits(Enumerable.Range(0, h).Select(y => Part(g, y, y + 1, cx0, cx1)).ToArray()).Select(v => y0 + v / pxMm).ToList();
        Calage? meilleur = null; var ecart = double.MaxValue;
        foreach (var t in lignes)
            foreach (var a in lignes.Where(a => a - t is > 3.6 and < 5.2))
                foreach (var b in lignes.Where(b => b - a is > 6.3 and < 8.1 && b - t is > 10.5 and < 12.8))
                {
                    var e = (b - t) / (BasCases - HautBandeau);
                    if (Math.Abs((a - t) / e - (HautCases - HautBandeau)) > 0.6) continue;
                    // Bords verticaux de la case, entre le haut et le bas de la case.
                    int ry0 = (int)((a - y0 + 1) * pxMm), ry1 = (int)((b - y0 - 1) * pxMm);
                    if (ry1 - ry0 < 3) continue;
                    var colonnes = Traits(Enumerable.Range(0, w).Select(x => PartColonne(g, x, ry0, ry1)).ToArray()).Select(v => gauche + x0 + v / pxMm).ToList();
                    var bords = (from l in colonnes
                                 from d in colonnes
                                 where Math.Abs((d - l) / e - LargeurCase) < 1.2
                                 select (l, d)).OrderBy(p => Math.Abs((p.d - p.l) / e - LargeurCase)).FirstOrDefault();
                    if (bords == default) continue;
                    var dist = Math.Abs(t - HautBandeau) + Math.Abs(bords.l - gauche);
                    if (dist < ecart) { ecart = dist; meilleur = new Calage(bords.l, t, e); }
                }
        return meilleur;
    }

    private static double Part(byte[,] g, int y0, int y1, int x0, int x1)
    {
        long n = 0, t = 0;
        for (var y = y0; y < y1; y++) for (var x = x0; x < x1; x++) { t++; if (g[y, x] < RepereCmr.Fonce) n++; }
        return t == 0 ? 0 : (double)n / t;
    }

    private static double PartColonne(byte[,] g, int x, int y0, int y1)
    {
        long n = 0;
        for (var y = y0; y < y1; y++) if (g[y, x] < RepereCmr.Fonce) n++;
        return y1 <= y0 ? 0 : (double)n / (y1 - y0);
    }

    /// <summary>Centres (en px) des suites de positions dont la part d'encre dépasse 60 % : les traits.</summary>
    private static List<double> Traits(double[] profil)
    {
        var r = new List<double>();
        for (var k = 0; k < profil.Length; k++)
        {
            if (profil[k] < 0.6) continue;
            var debut = k; while (k < profil.Length && profil[k] >= 0.6) k++;
            if (k - debut <= 12) r.Add((debut + k - 1) / 2.0 + 0.5);
        }
        return r;
    }

    private static void EffacerBords(bool[,] e, int bande, int longueur)
    {
        int h = e.GetLength(0), w = e.GetLength(1);
        foreach (var x in Enumerable.Range(0, Math.Min(bande, w)).Concat(Enumerable.Range(Math.Max(0, w - bande), Math.Min(bande, w))))
        {
            var y = 0;
            while (y < h)
            {
                if (!e[y, x]) { y++; continue; }
                var debut = y; while (y < h && e[y, x]) y++;
                if (y - debut >= longueur) for (var k = debut; k < y; k++) e[k, x] = false;
            }
        }
    }

    private static void EffacerTraits(bool[,] e, int longueurH, int longueurV)
    {
        int h = e.GetLength(0), w = e.GetLength(1);
        for (var y = 0; y < h; y++)
        {
            var x = 0;
            while (x < w)
            {
                if (!e[y, x]) { x++; continue; }
                var debut = x; while (x < w && e[y, x]) x++;
                if (x - debut >= longueurH) for (var k = debut; k < x; k++) e[y, k] = false;
            }
        }
        for (var x = 0; x < w; x++)
        {
            var y = 0;
            while (y < h)
            {
                if (!e[y, x]) { y++; continue; }
                var debut = y; while (y < h && e[y, x]) y++;
                if (y - debut >= longueurV) for (var k = debut; k < y; k++) e[k, x] = false;
            }
        }
    }

    /// <summary>Groupes de pixels d'encre qui se touchent (8 voisins), avec une tolérance de <paramref name="pont"/> px.</summary>
    private static List<Composante> Composantes(bool[,] e, int pont)
    {
        int h = e.GetLength(0), w = e.GetLength(1);
        var vu = new bool[h, w];
        var r = new List<Composante>();
        var pile = new Stack<int>();
        for (var y0 = 0; y0 < h; y0++)
            for (var x0 = 0; x0 < w; x0++)
            {
                if (!e[y0, x0] || vu[y0, x0]) continue;
                var c = new Composante();
                vu[y0, x0] = true; pile.Push(y0 * w + x0);
                while (pile.Count > 0)
                {
                    var p = pile.Pop(); int y = p / w, x = p % w;
                    c.Pixels.Add(p);
                    c.X0 = Math.Min(c.X0, x); c.X1 = Math.Max(c.X1, x); c.Y0 = Math.Min(c.Y0, y); c.Y1 = Math.Max(c.Y1, y);
                    for (var dy = -pont; dy <= pont; dy++)
                        for (var dx = -pont; dx <= pont; dx++)
                        {
                            int ny = y + dy, nx = x + dx;
                            if (ny < 0 || ny >= h || nx < 0 || nx >= w || vu[ny, nx] || !e[ny, nx]) continue;
                            vu[ny, nx] = true; pile.Push(ny * w + nx);
                        }
                }
                r.Add(c);
            }
        return r;
    }

    private static List<Composante> Fusionner(List<Composante> l)
    {
        var r = l.OrderBy(c => c.X0).ToList();
        bool fusion;
        do
        {
            fusion = false;
            for (var a = 0; a < r.Count && !fusion; a++)
                for (var b = a + 1; b < r.Count && !fusion; b++)
                {
                    var recouvrement = Math.Min(r[a].X1, r[b].X1) - Math.Max(r[a].X0, r[b].X0) + 1;
                    if (recouvrement < 0.5 * Math.Min(r[a].Largeur, r[b].Largeur)) continue;
                    var c = new Composante { X0 = Math.Min(r[a].X0, r[b].X0), X1 = Math.Max(r[a].X1, r[b].X1), Y0 = Math.Min(r[a].Y0, r[b].Y0), Y1 = Math.Max(r[a].Y1, r[b].Y1) };
                    c.Pixels.AddRange(r[a].Pixels); c.Pixels.AddRange(r[b].Pixels);
                    r.RemoveAt(b); r[a] = c; fusion = true;
                }
        } while (fusion);
        return r;
    }
}
