namespace FgTransports.Domaine.Dossiers;

/// <summary>
/// Lecture d'un chiffre isolé (écrit à la main ou imprimé) : petit réseau de neurones entraîné une fois pour toutes sur
/// des chiffres manuscrits publics (MNIST), des chiffres imprimés et des ratures (classe « pas un chiffre »). Les poids
/// sont dans le programme (Ressources/chiffres.bin) : rien ne sort du poste. Outil d'entraînement : outils/chiffres.
/// </summary>
public static class LecteurChiffres
{
    /// <summary>Classe « pas un chiffre » : rature, tiret, barre, croix, gribouillis.</summary>
    public const int PasUnChiffre = 10;

    private static readonly Lazy<(float[] W, int Entrees, int Sorties, float[] B)[]> Couches = new(Charger);

    private static (float[], int, int, float[])[] Charger()
    {
        using var s = typeof(LecteurChiffres).Assembly.GetManifestResourceStream("FgTransports.Domaine.Ressources.chiffres.bin")
                      ?? throw new InvalidOperationException("Poids de lecture des chiffres absents du programme.");
        using var r = new BinaryReader(s);
        if (new string(r.ReadChars(5)) != "FGCH1") throw new InvalidDataException("Poids de lecture des chiffres illisibles.");
        var couches = new List<(float[], int, int, float[])>();
        while (s.Position < s.Length)
        {
            int e = r.ReadInt32(), o = r.ReadInt32();
            var w = new float[e * o]; for (var i = 0; i < w.Length; i++) w[i] = r.ReadSingle();
            var b = new float[o]; for (var i = 0; i < o; i++) b[i] = r.ReadSingle();
            couches.Add((w, e, o, b));
        }
        return couches.ToArray();
    }

    /// <summary>Probabilités des 11 classes (0–9, puis « pas un chiffre ») pour une image 28×28 normalisée.</summary>
    public static float[] Probabilites(float[] image28)
    {
        var a = image28;
        var couches = Couches.Value;
        for (var k = 0; k < couches.Length; k++)
        {
            var (w, e, o, b) = couches[k];
            var z = (float[])b.Clone();
            for (var i = 0; i < e; i++)
            {
                var v = a[i];
                if (v == 0) continue;
                var ligne = i * o;
                for (var j = 0; j < o; j++) z[j] += v * w[ligne + j];
            }
            if (k < couches.Length - 1) for (var j = 0; j < o; j++) z[j] = Math.Max(0, z[j]);
            a = z;
        }
        var max = a.Max();
        var p = a.Select(v => MathF.Exp(v - max)).ToArray();
        var somme = p.Sum();
        for (var j = 0; j < p.Length; j++) p[j] /= somme;
        return p;
    }

    /// <summary>Classe la plus probable et sa probabilité.</summary>
    public static (int Classe, float Probabilite) Lire(float[,] encre)
    {
        var p = Probabilites(Normaliser(encre));
        var c = Array.IndexOf(p, p.Max());
        return (c, p[c]);
    }

    /// <summary>
    /// Recadre l'encre (0 blanc – 1 encre), ramène le grand côté à 20 px et centre par le barycentre dans 28×28 :
    /// exactement la préparation faite à l'entraînement (fonction Normaliser du script).
    /// </summary>
    public static float[] Normaliser(float[,] encre)
    {
        int h = encre.GetLength(0), w = encre.GetLength(1);
        int y0 = int.MaxValue, y1 = -1, x0 = int.MaxValue, x1 = -1;
        for (var y = 0; y < h; y++) for (var x = 0; x < w; x++)
            if (encre[y, x] > 0.1f) { y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); }
        var t = new float[28, 28];
        if (y1 < 0) return new float[784];
        int ch = y1 - y0 + 1, cw = x1 - x0 + 1;
        var e = 20.0 / Math.Max(ch, cw);
        int nh = Math.Max(1, (int)Math.Round(ch * e, MidpointRounding.ToEven)), nw = Math.Max(1, (int)Math.Round(cw * e, MidpointRounding.ToEven));
        int oy = (28 - nh) / 2, ox = (28 - nw) / 2;
        for (var i = 0; i < nh; i++)
        {
            double sy0 = (double)i * ch / nh, sy1 = (double)(i + 1) * ch / nh;
            int ya = (int)Math.Ceiling(sy0 - 0.5), yb = (int)Math.Ceiling(sy1 - 0.5);
            for (var j = 0; j < nw; j++)
            {
                double sx0 = (double)j * cw / nw, sx1 = (double)(j + 1) * cw / nw;
                int xa = (int)Math.Ceiling(sx0 - 0.5), xb = (int)Math.Ceiling(sx1 - 0.5);
                float v;
                if (yb > ya && xb > xa)
                {
                    double s = 0; for (var y = ya; y < yb; y++) for (var x = xa; x < xb; x++) s += encre[y0 + y, x0 + x];
                    v = (float)(s / ((yb - ya) * (xb - xa)));
                }
                else v = encre[y0 + Math.Min(ch - 1, (int)((sy0 + sy1) / 2)), x0 + Math.Min(cw - 1, (int)((sx0 + sx1) / 2))];
                t[oy + i, ox + j] = v;
            }
        }
        double somme = 0, my = 0, mx = 0;
        for (var y = 0; y < 28; y++) for (var x = 0; x < 28; x++) { somme += t[y, x]; my += y * t[y, x]; mx += x * t[y, x]; }
        var r = new float[784];
        if (somme <= 0) return r;
        int dy = (int)Math.Round(13.5 - my / somme, MidpointRounding.ToEven), dx = (int)Math.Round(13.5 - mx / somme, MidpointRounding.ToEven);
        for (var y = 0; y < 28; y++) for (var x = 0; x < 28; x++)
        {
            int sy = y - dy, sx = x - dx;
            if (sy is >= 0 and < 28 && sx is >= 0 and < 28) r[y * 28 + x] = Math.Clamp(t[sy, sx], 0, 1);
        }
        return r;
    }
}
