namespace FgTransports.Domaine.Dossiers;

/// <summary>
/// Retour de debug n°19 (16/12/2026) : chaque donneur d'ordre a au plus 3 lignes de préfacturation par défaut
/// (fiche tiers), reprises dans ses nouveaux dossiers ; il ne reste qu'à taper le prix de vente.
/// </summary>
public static class PrefacturationDefaut
{
    public const int Maximum = 3;

    /// <summary>
    /// Vrai si la préfacturation d'un nouveau dossier peut être remplacée par celle d'un autre donneur d'ordre :
    /// aucune ligne n'a de prix tapé (vente ou achat) ni ne vient d'une hausse gasoil. Un prix tapé n'est jamais effacé.
    /// </summary>
    public static bool Remplacable(IEnumerable<PrefacturationDossier> lignes)
        => lignes.All(l => l.PrixVente is null or 0 && l.PrixAchat is null or 0 && !l.EstHausseGasoil);
}
