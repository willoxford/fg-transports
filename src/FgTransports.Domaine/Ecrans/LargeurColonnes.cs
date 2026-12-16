namespace FgTransports.Domaine.Ecrans;

/// <summary>Calcul des largeurs de « Ajuster les colonnes » (sans écran, pour les tests).</summary>
public static class LargeurColonnes
{
    public const double Minimum = 40, Maximum = 360;

    /// <summary>Largeur mesurée du contenu, bornée : une adresse très longue ne prend pas toute la liste.</summary>
    public static double Contenu(double mesuree) => Math.Clamp(double.IsNaN(mesuree) ? Minimum : mesuree, Minimum, Maximum);

    /// <summary>
    /// S'il reste de la place, elle est répartie entre les colonnes au prorata de leur largeur ; sinon chaque colonne
    /// garde la largeur de son contenu (la liste défile alors horizontalement, comme avant).
    /// </summary>
    public static IReadOnlyList<double> Repartir(IReadOnlyList<double> contenus, double disponible)
    {
        var total = contenus.Sum();
        if (total <= 0) return contenus;
        var facteur = disponible > total ? disponible / total : 1;
        return contenus.Select(l => Math.Floor(l * facteur)).ToList();
    }
}
