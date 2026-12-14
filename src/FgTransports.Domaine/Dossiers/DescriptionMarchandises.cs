namespace FgTransports.Domaine.Dossiers;

/// <summary>
/// Description des marchandises par défaut de l'expéditeur (retour de test n°4) :
/// elle remplit chaque nouvelle ligne, et jamais un texte tapé à la main.
/// </summary>
public static class DescriptionMarchandises
{
    /// <summary>
    /// L'expéditeur change : les lignes vides, ou qui portent encore la description de l'ancien expéditeur,
    /// prennent celle du nouveau. Renvoie le nombre de lignes changées.
    /// </summary>
    public static int Appliquer(IEnumerable<MarchandiseDossier> lignes, string? ancienne, string? nouvelle)
    {
        var n = 0;
        foreach (var l in lignes)
        {
            var actuelle = l.Description?.Trim() ?? "";
            var remplacable = actuelle.Length == 0 || (!string.IsNullOrWhiteSpace(ancienne) && actuelle == ancienne.Trim());
            var valeur = string.IsNullOrWhiteSpace(nouvelle) ? null : nouvelle.Trim();
            if (!remplacable || l.Description == valeur || (actuelle.Length == 0 && valeur is null)) continue;
            l.Description = valeur;
            n++;
        }
        return n;
    }

    /// <summary>Nouvelle ligne de marchandise, avec la description par défaut de l'expéditeur.</summary>
    public static MarchandiseDossier NouvelleLigne(string? parDefaut)
        => new() { Description = string.IsNullOrWhiteSpace(parDefaut) ? null : parDefaut.Trim() };
}
