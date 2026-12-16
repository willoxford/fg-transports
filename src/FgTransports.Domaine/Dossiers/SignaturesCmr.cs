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
    public const byte Foncé = RepereCmr.Fonce;

    // Positions sur la CMR imprimée (millimètres, page A4 portrait, origine en haut à gauche) — voir GabaritCmr.
    /// <summary>Centre du code-barres imprimé (x 155–200, y 7–14).</summary>
    public static readonly (double X, double Y) CentreCodeBarres = RepereCmr.CentreCodeBarres;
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
        => RepereCmr.Trouver(gris, largeur, hauteur, codeBarres) is { } r ? Controler(r, seuilPourMille) : null;

    public static ControleSignatures Controler(RepereCmr r, double seuilPourMille)
    {
        // Audit n°7 : une page réduite par l'imprimante (« ajuster à la page ») décale les cases du bas de plusieurs mm ;
        // le trait de fin de case entrait alors dans la zone et une CMR vierge passait pour signée. On se cale sur les
        // traits des cases palettes (comme la lecture des palettes) pour connaître l'échelle et la position réelles.
        var cal = Enumerable.Range(0, 4).Select(i => (I: i, C: PalettesCmr.Caler(r, i))).FirstOrDefault(x => x.C is not null);
        Zone Reelle(Zone z) => cal.C is not { } c ? z : new Zone(
            c.Gauche + (z.X - (PalettesCmr.GaucheCases + cal.I * PalettesCmr.LargeurCase)) * c.Echelle,
            c.Haut + (z.Y - PalettesCmr.HautBandeau) * c.Echelle, z.Largeur * c.Echelle, z.Hauteur * c.Echelle);
        double Encre(Zone zone)
        {
            var z = Reelle(zone);
            var (px0, py0, px1, py1) = r.Pixels(z.X, z.Y, z.Largeur, z.Hauteur);
            long total = (long)(px1 - px0) * (py1 - py0);
            if (total <= 0) return 0;
            long fonces = 0;
            for (var y = py0; y < py1; y++)
            {
                var ligne = y * r.Largeur;
                for (var x = px0; x < px1; x++) if (r.Gris[ligne + x] < Foncé) fonces++;
            }
            return 1000.0 * fonces / total;
        }
        var e22 = Encre(Case22); var e24 = Encre(Case24);
        return new ControleSignatures(e22 >= seuilPourMille, e24 >= seuilPourMille, Math.Round(e22, 1), Math.Round(e24, 1));
    }
}
