namespace FgTransports.Domaine.Dossiers;

/// <summary>
/// Position d'une CMR imprimée par FG Transports sur l'image de sa page scannée, repérée par son code-barres (en haut à
/// droite) : décalage du scan en millimètres et page retournée (scannée tête en bas). Sert au contrôle des signatures
/// (cases 22 et 24) et à la lecture des palettes Europe.
/// </summary>
public sealed class RepereCmr
{
    /// <summary>Niveau de gris (0 noir – 255 blanc) en dessous duquel un pixel compte comme de l'encre.</summary>
    public const byte Fonce = 140;

    /// <summary>Centre du code-barres imprimé (x 155–200, y 7–14), en mm.</summary>
    public static readonly (double X, double Y) CentreCodeBarres = (177.5, 10.5);

    public byte[] Gris { get; }
    public int Largeur { get; }
    public int Hauteur { get; }
    public double PxMm { get; }
    public double HauteurMm => Hauteur / PxMm;
    public bool Retournee { get; }
    public double Dx { get; }
    public double Dy { get; }

    private RepereCmr(byte[] gris, int largeur, int hauteur, double pxMm, bool retournee, double dx, double dy)
        => (Gris, Largeur, Hauteur, PxMm, Retournee, Dx, Dy) = (gris, largeur, hauteur, pxMm, retournee, dx, dy);

    /// <summary>
    /// Repère la CMR. <paramref name="codeBarres"/> : centre du code-barres trouvé sur l'image, en pixels. Null si le
    /// code-barres n'est pas là où une CMR de FG l'imprime (page d'un autre modèle).
    /// </summary>
    public static RepereCmr? Trouver(byte[] gris, int largeur, int hauteur, (double X, double Y) codeBarres)
    {
        if (largeur <= 0 || hauteur <= 0 || gris.Length < largeur * hauteur) return null;
        var pxMm = largeur / 210.0;
        var hauteurMm = hauteur / pxMm;
        double Densite(double x, double y, double l, double h)
        {
            int x0 = Math.Clamp((int)(x * pxMm), 0, largeur), x1 = Math.Clamp((int)((x + l) * pxMm), 0, largeur);
            int y0 = Math.Clamp((int)(y * pxMm), 0, hauteur), y1 = Math.Clamp((int)((y + h) * pxMm), 0, hauteur);
            long n = 0, t = (long)(x1 - x0) * (y1 - y0);
            for (var yy = y0; yy < y1; yy++) for (var xx = x0; xx < x1; xx++) if (gris[yy * largeur + xx] < Fonce) n++;
            return t == 0 ? 0 : (double)n / t;
        }
        // Le lecteur de codes-barres peut donner la position dans l'image remise à l'endroit : le sens de la page se
        // décide donc sur l'image elle-même (bande du code-barres en haut à droite, ou en bas à gauche si retournée).
        var basGauche = Densite(5, hauteurMm - 22, 60, 19);
        var hautDroite = Densite(145, 3, 60, 19);
        if (basGauche > hautDroite && Proche(codeBarres.X / pxMm, codeBarres.Y / pxMm, CentreCodeBarres))
            codeBarres = (largeur - codeBarres.X, hauteur - codeBarres.Y);
        codeBarres = Recentrer(gris, largeur, hauteur, codeBarres, pxMm);
        var cx = codeBarres.X / pxMm; var cy = codeBarres.Y / pxMm;
        if (Proche(cx, cy, CentreCodeBarres))
            return new RepereCmr(gris, largeur, hauteur, pxMm, false, cx - CentreCodeBarres.X, cy - CentreCodeBarres.Y);
        if (Proche(210 - cx, hauteurMm - cy, CentreCodeBarres))
            return new RepereCmr(gris, largeur, hauteur, pxMm, true, 210 - cx - CentreCodeBarres.X, hauteurMm - cy - CentreCodeBarres.Y);
        return null;
    }

    /// <summary>Rectangle en pixels d'une zone donnée en mm sur la CMR imprimée (x0, y0 inclus ; x1, y1 exclus).</summary>
    public (int X0, int Y0, int X1, int Y1) Pixels(double x, double y, double largeur, double hauteur)
    {
        var x0 = x + Dx; var y0 = y + Dy;
        if (Retournee) { x0 = 210 - (x0 + largeur); y0 = HauteurMm - (y0 + hauteur); }
        return (Math.Clamp((int)Math.Round(x0 * PxMm), 0, Largeur), Math.Clamp((int)Math.Round(y0 * PxMm), 0, Hauteur),
                Math.Clamp((int)Math.Round((x0 + largeur) * PxMm), 0, Largeur), Math.Clamp((int)Math.Round((y0 + hauteur) * PxMm), 0, Hauteur));
    }

    /// <summary>
    /// Extrait une zone (mm) remise à l'endroit, en niveaux de gris : [ligne, colonne], ligne 0 en haut de la CMR.
    /// </summary>
    public byte[,] Extraire(double x, double y, double largeur, double hauteur)
    {
        // Sans bornage : une zone qui déborde de l'image (page réduite à l'impression, scan décalé) garde sa taille et sa
        // position, le hors-image est blanc. Sinon tout ce qui est lu dedans serait décalé.
        var x0 = x + Dx; var y0 = y + Dy;
        if (Retournee) { x0 = 210 - (x0 + largeur); y0 = HauteurMm - (y0 + hauteur); }
        int px0 = (int)Math.Round(x0 * PxMm), py0 = (int)Math.Round(y0 * PxMm);
        int w = Math.Max(0, (int)Math.Round((x0 + largeur) * PxMm) - px0), h = Math.Max(0, (int)Math.Round((y0 + hauteur) * PxMm) - py0);
        var r = new byte[h, w];
        for (var j = 0; j < h; j++)
            for (var i = 0; i < w; i++)
            {
                // Page retournée : la ligne du haut de la CMR est en bas de l'image, et la gauche à droite.
                var sx = Retournee ? px0 + w - 1 - i : px0 + i;
                var sy = Retournee ? py0 + h - 1 - j : py0 + j;
                r[j, i] = sx < 0 || sy < 0 || sx >= Largeur || sy >= Hauteur ? (byte)255 : Gris[sy * Largeur + sx];
            }
        return r;
    }

    /// <summary>
    /// Le lecteur donne la largeur exacte du code-barres, mais seulement la ligne qu'il a lue, pas sa hauteur : on
    /// retrouve le haut et le bas du bloc de barres autour de ce point (lignes chargées d'encre) et on prend leur milieu.
    /// </summary>
    internal static (double X, double Y) Recentrer(byte[] gris, int largeur, int hauteur, (double X, double Y) p, double pxMm)
    {
        int cx = Math.Clamp((int)p.X, 0, largeur - 1), cy = Math.Clamp((int)p.Y, 0, hauteur - 1);
        int demi = (int)(15 * pxMm);   // ±15 mm : à l'intérieur du code-barres (45 mm de large)
        int xa = Math.Max(0, cx - demi), xb = Math.Min(largeur, cx + demi);
        bool LigneChargee(int y)
        {
            int n = 0; for (var x = xa; x < xb; x++) if (gris[y * largeur + x] < Fonce) n++;
            return n > (xb - xa) * 0.25;
        }
        if (!LigneChargee(cy)) return p;
        int haut = cy, bas = cy;
        while (haut > 0 && LigneChargee(haut - 1)) haut--;
        while (bas < hauteur - 1 && LigneChargee(bas + 1)) bas++;
        return (p.X, (haut + bas) / 2.0);
    }

    /// <summary>Le code-barres est à moins de 20 mm de sa place (scan décalé, marges du scanner).</summary>
    private static bool Proche(double x, double y, (double X, double Y) attendu)
        => Math.Abs(x - attendu.X) <= 20 && Math.Abs(y - attendu.Y) <= 20;
}
