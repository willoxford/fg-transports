namespace FgTransports.Domaine.Dossiers;

/// <summary>Résultat du contrôle des signatures d'une CMR scannée (retour de debug n°32).</summary>
/// <param name="Case22">Encre trouvée dans la case 22 (signature et timbre de l'expéditeur).</param>
/// <param name="Case24">Encre trouvée dans la case 24 (marchandises reçues : signature du destinataire).</param>
/// <param name="Encre22">Part d'encre de la zone contrôlée de la case 22, en pour mille.</param>
/// <param name="Encre24">Part d'encre de la zone contrôlée de la case 24, en pour mille.</param>
public sealed record ControleSignatures(bool Case22, bool Case24, double Encre22, double Encre24)
{
    public bool Complet => Case22 && Case24;

    /// <summary>Texte de l'anomalie, vide si les deux cases sont signées.</summary>
    public string Anomalie => (Case22, Case24) switch
    {
        (true, true) => "",
        (false, false) => "signatures absentes en cases 22 (expéditeur) et 24 (destinataire)",
        (false, true) => "signature absente en case 22 (expéditeur)",
        _ => "signature absente en case 24 (destinataire)",
    };
}

/// <summary>
/// Contrôle des cases 22 et 24 d'une CMR imprimée par FG Transports, sur l'image de la page scannée.
/// Les cases sont repérées par rapport au code-barres de la CMR (en haut à droite) : un scan décalé ou retourné reste lu.
/// Une case est jugée signée quand la part de pixels foncés de sa zone vide (sous les libellés imprimés) dépasse un seuil
/// réglable (paramètre « cmr.seuil_signature », en pour mille).
/// </summary>
public static class SignaturesCmr
{
    /// <summary>Seuil par défaut : 3 ‰ de la zone (une signature au stylo en couvre nettement plus, une poussière beaucoup moins).</summary>
    public const double SeuilDefaut = 3;

    /// <summary>Niveau de gris (0 noir – 255 blanc) en dessous duquel un pixel compte comme de l'encre.</summary>
    public const byte Foncé = 140;

    // Positions sur la CMR imprimée (millimètres, page A4 portrait, origine en haut à gauche) — voir GabaritCmr.
    /// <summary>Centre du code-barres imprimé (x 155–200, y 7–14).</summary>
    public static readonly (double X, double Y) CentreCodeBarres = (177.5, 10.5);
    /// <summary>Zone libre de la case 22 (cadre x 10–73, y 216–266 ; libellé jusqu'à y 223,5).</summary>
    public static readonly Zone Case22 = new(13, 226, 57, 37);
    /// <summary>Zone libre de la case 24 (cadre x 137–200 ; libellés imprimés jusqu'à y 241).</summary>
    public static readonly Zone Case24 = new(140, 243, 57, 20);

    public readonly record struct Zone(double X, double Y, double Largeur, double Hauteur);

    /// <summary>Lit le seuil réglé (texte du paramètre) ; valeur par défaut si vide ou illisible.</summary>
    public static double LireSeuil(string? valeur)
        => double.TryParse(valeur?.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s) && s > 0
            ? s : SeuilDefaut;

    /// <summary>
    /// Contrôle sur une image en niveaux de gris (un octet par pixel, ligne par ligne).
    /// <paramref name="codeBarres"/> : centre du code-barres trouvé sur l'image, en pixels.
    /// Renvoie null si le code-barres n'est pas là où une CMR de FG l'imprime (page d'un autre modèle : on ne sait pas où
    /// sont ses cases).
    /// </summary>
    public static ControleSignatures? Controler(byte[] gris, int largeur, int hauteur, (double X, double Y) codeBarres, double seuilPourMille)
    {
        if (largeur <= 0 || hauteur <= 0 || gris.Length < largeur * hauteur) return null;
        var pxMm = largeur / 210.0;
        // Page à l'endroit ou retournée (scannée tête en bas) : le code-barres est en haut à droite ou en bas à gauche.
        var hauteurMm = hauteur / pxMm;
        // Le lecteur de codes-barres peut donner la position dans l'image remise à l'endroit : le sens de la page se
        // décide donc sur l'image elle-même (bande du code-barres en haut à droite, ou en bas à gauche si retournée).
        double Densite(double x, double y, double l, double h)
        {
            int x0 = Math.Clamp((int)(x * pxMm), 0, largeur), x1 = Math.Clamp((int)((x + l) * pxMm), 0, largeur);
            int y0 = Math.Clamp((int)(y * pxMm), 0, hauteur), y1 = Math.Clamp((int)((y + h) * pxMm), 0, hauteur);
            long n = 0, t = (long)(x1 - x0) * (y1 - y0);
            for (var yy = y0; yy < y1; yy++) for (var xx = x0; xx < x1; xx++) if (gris[yy * largeur + xx] < Foncé) n++;
            return t == 0 ? 0 : (double)n / t;
        }
        var basGauche = Densite(5, hauteurMm - 22, 60, 19);
        var hautDroite = Densite(145, 3, 60, 19);
        if (basGauche > hautDroite && Proche(codeBarres.X / pxMm, codeBarres.Y / pxMm, CentreCodeBarres))
            codeBarres = (largeur - codeBarres.X, hauteur - codeBarres.Y);
        codeBarres = Recentrer(gris, largeur, hauteur, codeBarres, pxMm);
        var cx = codeBarres.X / pxMm; var cy = codeBarres.Y / pxMm;
        bool retournee;
        double dx, dy;
        if (Proche(cx, cy, CentreCodeBarres)) { retournee = false; dx = cx - CentreCodeBarres.X; dy = cy - CentreCodeBarres.Y; }
        else if (Proche(210 - cx, hauteurMm - cy, CentreCodeBarres)) { retournee = true; dx = 210 - cx - CentreCodeBarres.X; dy = hauteurMm - cy - CentreCodeBarres.Y; }
        else return null;

        double Encre(Zone z)
        {
            var x0 = z.X + dx; var y0 = z.Y + dy;
            if (retournee) { x0 = 210 - (x0 + z.Largeur); y0 = hauteurMm - (y0 + z.Hauteur); }
            var px0 = Math.Clamp((int)Math.Round(x0 * pxMm), 0, largeur); var px1 = Math.Clamp((int)Math.Round((x0 + z.Largeur) * pxMm), 0, largeur);
            var py0 = Math.Clamp((int)Math.Round(y0 * pxMm), 0, hauteur); var py1 = Math.Clamp((int)Math.Round((y0 + z.Hauteur) * pxMm), 0, hauteur);
            long total = (long)(px1 - px0) * (py1 - py0);
            if (total <= 0) return 0;
            long fonces = 0;
            for (var y = py0; y < py1; y++)
            {
                var ligne = y * largeur;
                for (var x = px0; x < px1; x++) if (gris[ligne + x] < Foncé) fonces++;
            }
            return 1000.0 * fonces / total;
        }

        var e22 = Encre(Case22); var e24 = Encre(Case24);
        return new ControleSignatures(e22 >= seuilPourMille, e24 >= seuilPourMille, Math.Round(e22, 1), Math.Round(e24, 1));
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
            int n = 0; for (var x = xa; x < xb; x++) if (gris[y * largeur + x] < Foncé) n++;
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
