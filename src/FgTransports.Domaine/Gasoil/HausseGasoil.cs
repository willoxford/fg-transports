namespace FgTransports.Domaine.Gasoil;

/// <summary>Règles de la hausse gasoil (§14 du cahier des charges). La base applique la même règle (fg.gasoil_montant).</summary>
public static class HausseGasoil
{
    /// <summary>Ligne de hausse = % × montant de l'article de base, arrondi au centime.</summary>
    public static decimal Montant(decimal montantBase, decimal pourcentage)
        => Math.Round(montantBase * pourcentage / 100m, 2, MidpointRounding.AwayFromZero);

    /// <summary>Période proposée par défaut : le mois précédent (le % du mois est connu une fois le mois terminé).</summary>
    public static (DateTime Debut, DateTime Fin) PeriodeParDefaut(DateTime aujourdhui)
    {
        var debut = new DateTime(aujourdhui.Year, aujourdhui.Month, 1).AddMonths(-1);
        return (debut, debut.AddMonths(1).AddDays(-1));
    }

    /// <summary>Contrôles de saisie de l'assistant. Renvoie la liste des problèmes (vide si tout va bien).</summary>
    public static IReadOnlyList<string> Controler(int nbTiers, DateTime? debut, DateTime? fin, decimal? pourcentage, long? articleBase, long? articleHausse)
    {
        var l = new List<string>();
        if (nbTiers == 0) l.Add("Choisissez au moins un client soumis à la hausse.");
        if (debut is null || fin is null) l.Add("Indiquez la date de début et la date de fin de la période.");
        else if (fin < debut) l.Add("La date de fin est avant la date de début.");
        if (pourcentage is null or <= 0 or >= 100) l.Add("Le pourcentage doit être compris entre 0 et 100.");
        if (articleBase is null) l.Add("Choisissez l'article de base.");
        if (articleHausse is null) l.Add("L'article de hausse gasoil est introuvable (Paramètres > Articles).");
        if (articleBase is not null && articleBase == articleHausse) l.Add("L'article de base et l'article de hausse doivent être différents.");
        return l;
    }
}
