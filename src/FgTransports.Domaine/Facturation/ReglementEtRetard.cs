using System.Globalization;
using System.Text.RegularExpressions;

namespace FgTransports.Domaine.Facturation;

/// <summary>Mode de règlement d'une facture, tel que gardé à l'émission (fiche du client à ce moment-là).</summary>
public sealed record ModeReglementFacture(string? Code, string? Libelle, string? Mention, string? CodeFacturX);

/// <summary>
/// Phrase de règlement imprimée sur la facture et code Factur-X du moyen de paiement. Chaque mode de règlement
/// (Paramètres &gt; Modes de règlement) porte sa phrase, avec {IBAN}, {BIC} et {SOCIETE} remplacés à l'impression.
/// </summary>
public static partial class ReglementFacture
{
    /// <summary>Phrase d'avant la 1.45.0 : une facture sans mode de règlement (ancienne, ou client sans mode) la garde.</summary>
    public const string MentionVirement = "Règlement par virement — IBAN : {IBAN}   BIC : {BIC}";

    public static string? Mention(ModeReglementFacture? mode, string? iban, string? bic, string? societe)
    {
        var modele = mode is null ? (string.IsNullOrWhiteSpace(iban) ? null : MentionVirement)
            : !string.IsNullOrWhiteSpace(mode.Mention) ? mode.Mention
            : string.IsNullOrWhiteSpace(mode.Libelle) ? null
            : "Règlement par " + EnMinuscule(mode.Libelle.Trim());
        if (modele is null) return null;
        // Coordonnées inconnues : la partie qui les cite disparaît (jamais « IBAN : » vide sur une facture).
        if (string.IsNullOrWhiteSpace(bic)) modele = PartieBic().Replace(modele, "");
        if (string.IsNullOrWhiteSpace(iban)) modele = PartieIban().Replace(modele, "");
        var texte = modele.Replace("{IBAN}", iban?.Trim() ?? "").Replace("{BIC}", bic?.Trim() ?? "").Replace("{SOCIETE}", societe?.Trim() ?? "").Trim();
        return texte.Length == 0 ? null : texte;
    }

    /// <summary>« Virement » → « virement » ; un sigle (« LCR ») reste en capitales.</summary>
    private static string EnMinuscule(string libelle)
        => libelle.Length > 1 && char.IsUpper(libelle[0]) && char.IsLower(libelle[1])
            ? char.ToLower(libelle[0], CultureInfo.GetCultureInfo("fr-FR")) + libelle[1..] : libelle;

    /// <summary>Code UNTDID 4461 du moyen de paiement (58 virement SEPA, 20 chèque…), ou rien.</summary>
    public static string? CodeFacturX(ModeReglementFacture? mode, string? iban)
        => !string.IsNullOrWhiteSpace(mode?.CodeFacturX) ? mode!.CodeFacturX!.Trim()
           : mode is null && !string.IsNullOrWhiteSpace(iban) ? "58" : null;

    /// <summary>Virement : le compte du bénéficiaire (notre IBAN) accompagne le code dans le Factur-X.</summary>
    public static bool AvecCompte(string code) => code is "30" or "42" or "58";

    [GeneratedRegex(@"\s*BIC\s*:\s*\{BIC\}")] private static partial Regex PartieBic();
    [GeneratedRegex(@"\s*[—–-]?\s*IBAN\s*:\s*\{IBAN\}")] private static partial Regex PartieIban();
}

/// <summary>Une tranche de retard : à partir de tant de jours après l'échéance, telle couleur.</summary>
public sealed record TrancheRetard(int Jours, string Couleur);

/// <summary>
/// Retard des factures dans le suivi : nombre de jours après l'échéance et couleur de la ligne, d'après le paramètre
/// « suivi.tranches_retard » (« 1:#F59E0B;15:#EA580C;30:#DC2626;45:#7F1D1D »).
/// </summary>
public static partial class RetardFactures
{
    public const string Defaut = "1:#F59E0B;15:#EA580C;30:#DC2626;45:#7F1D1D";

    /// <summary>Tranches lues dans le réglage (paramètre absent ou vide : celles de départ ; « aucune » : pas de couleur).
    /// Une tranche mal écrite est ignorée.</summary>
    public static IReadOnlyList<TrancheRetard> Lire(string? reglage)
    {
        var texte = string.IsNullOrWhiteSpace(reglage) ? Defaut : reglage;
        var tranches = new Dictionary<int, string>();
        foreach (var morceau in texte.Split([';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var p = morceau.Split(':', 2, StringSplitOptions.TrimEntries);
            if (p.Length == 2 && int.TryParse(p[0], NumberStyles.None, CultureInfo.InvariantCulture, out var j) && j >= 1
                && Hexa().IsMatch(p[1]))
                tranches[j] = p[1].ToUpperInvariant();
        }
        return tranches.OrderBy(t => t.Key).Select(t => new TrancheRetard(t.Key, t.Value)).ToList();
    }

    /// <summary>Jours de retard d'une facture : 0 si elle est réglée, si c'est un avoir ou si l'échéance n'est pas passée.</summary>
    public static int Jours(bool avoir, decimal reste, DateTime echeance, DateTime aujourdhui)
        => avoir || reste <= 0 ? 0 : Math.Max(0, (aujourdhui.Date - echeance.Date).Days);

    /// <summary>Couleur de la plus haute tranche atteinte, ou rien (pas en retard, ou avant la première tranche).</summary>
    public static string? Couleur(int jours, IReadOnlyList<TrancheRetard> tranches)
        => jours <= 0 ? null : tranches.Where(t => t.Jours <= jours).OrderByDescending(t => t.Jours).FirstOrDefault()?.Couleur;

    /// <summary>Teinte claire d'une couleur (mélange avec du blanc) pour le fond d'une ligne : le texte reste lisible.</summary>
    public static string Teinte(string couleur, double part = 0.22)
    {
        if (!Hexa().IsMatch(couleur)) return "#FFFFFF";
        int C(int i) => (int)Math.Round(255 - (255 - Convert.ToInt32(couleur.Substring(i, 2), 16)) * part);
        return $"#{C(1):X2}{C(3):X2}{C(5):X2}";
    }

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")] private static partial Regex Hexa();
}
