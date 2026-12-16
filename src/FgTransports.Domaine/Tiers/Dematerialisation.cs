using FgTransports.Domaine.Texte;

namespace FgTransports.Domaine.Tiers;

/// <summary>
/// Préparation à la facture électronique (nouveauté Winfret V.6 n°06, contrôle « DEMAT : ANOMALIE SIREN ») : un client ou
/// un sous-traitant français dans le périmètre de la réforme doit avoir un SIREN juste, ou à défaut une adresse électronique
/// de facturation. C'est une alerte, jamais un blocage.
/// </summary>
public static class Dematerialisation
{
    /// <summary>L'anomalie à corriger, ou null si la fiche est prête (ou hors réforme : étranger, case cochée).</summary>
    public static string? Anomalie(string? paysCode, string? siren, string? tvaIntra, bool horsReforme, string? adresseElectronique = null)
    {
        if (horsReforme) return null;
        if (!string.IsNullOrWhiteSpace(paysCode) && !string.Equals(paysCode.Trim(), "FR", StringComparison.OrdinalIgnoreCase)) return null;
        var sirenTva = Identifiants.TvaValide(tvaIntra) ? Identifiants.SirenDepuisTva(tvaIntra) : "";
        var chiffres = Normalisation.Chiffres(siren);
        if (chiffres.Length == 0)
        {
            if (!string.IsNullOrWhiteSpace(adresseElectronique)) return null;
            return sirenTva.Length == 9 ? $"SIREN manquant (celui du n° de TVA : {sirenTva})" : "SIREN manquant";
        }
        if (!Identifiants.SirenValide(siren)) return chiffres.Length is 9 or 14 ? "SIREN faux (clé de contrôle)" : "SIREN faux (il faut 9 chiffres)";
        var n = Identifiants.NormaliserSiren(siren);
        if (n.Distinct().Count() == 1) return "SIREN fictif";
        if (sirenTva.Length == 9 && sirenTva != n) return $"SIREN différent de celui du n° de TVA ({sirenTva})";
        return null;
    }
}
