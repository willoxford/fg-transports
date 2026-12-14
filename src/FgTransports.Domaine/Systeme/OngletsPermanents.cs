namespace FgTransports.Domaine.Systeme;

/// <summary>
/// Onglets affichés en permanence dans la fenêtre principale : un droit « onglet.xxx » par écran, coché par type de compte
/// dans « Droits par type de compte ». L'administrateur a tous les droits, donc tous les onglets. L'accueil est toujours là.
/// </summary>
public static class OngletsPermanents
{
    public const string Accueil = "ACCUEIL";

    /// <summary>Code du droit d'un onglet (« A_FACTURER » → « onglet.a_facturer »).</summary>
    public static string Droit(string codeOnglet) => "onglet." + codeOnglet.Trim().ToLowerInvariant().Replace('-', '_');

    /// <summary>Vrai si l'onglet reste affiché pour un compte qui a ces droits.</summary>
    public static bool Affiche(string codeOnglet, Func<string, bool> aLeDroit)
        => codeOnglet.Equals(Accueil, StringComparison.OrdinalIgnoreCase) || aLeDroit(Droit(codeOnglet));
}
