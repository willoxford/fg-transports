namespace FgTransports.Domaine.Systeme;

/// <summary>Règles des raccourcis clavier qui ne dépendent pas de l'écran.</summary>
public static class Raccourcis
{
    /// <summary>Ctrl+S n'actionne qu'un bouton qui enregistre : jamais « Émettre », « Supprimer » ou « Exporter ».</summary>
    public static bool EstBoutonEnregistrer(string? texte)
        => texte is not null && (texte.StartsWith("Enregistrer", StringComparison.Ordinal)
            || texte.StartsWith("Valider", StringComparison.Ordinal) || texte == "OK");
}
