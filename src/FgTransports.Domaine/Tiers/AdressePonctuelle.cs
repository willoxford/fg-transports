namespace FgTransports.Domaine.Tiers;

/// <summary>
/// Adresse saisie avec « * » puis Entrée dans un champ expéditeur ou destinataire : enregistrée dans le dossier seulement,
/// sans fiche tiers. Sert pour les particuliers vus une seule fois. Jamais pour le donneur d'ordre.
/// </summary>
public sealed record AdressePonctuelle(
    string Nom,
    string? Adresse1,
    string? Adresse2,
    string? Adresse3,
    string CodePostal,
    string Ville,
    string PaysCode = "FR",
    string? Telephone = null,
    string? Contact = null)
{
    /// <summary>Ce qu'on tape dans un champ tiers pour ouvrir la saisie d'une adresse ponctuelle.</summary>
    public const string Declencheur = "*";

    public static bool EstDeclencheur(string? saisie) => saisie?.Trim() == Declencheur;

    /// <summary>Champs manquants (nom, CP et ville sont obligatoires). Liste vide = adresse complète.</summary>
    public IReadOnlyList<string> ChampsManquants()
    {
        var manquants = new List<string>();
        if (string.IsNullOrWhiteSpace(Nom)) manquants.Add("nom");
        if (string.IsNullOrWhiteSpace(CodePostal)) manquants.Add("code postal");
        if (string.IsNullOrWhiteSpace(Ville)) manquants.Add("ville");
        return manquants;
    }

    /// <summary>Lignes imprimées sur les documents.</summary>
    public IEnumerable<string> LignesImpression()
    {
        yield return Nom;
        foreach (var l in new[] { Adresse1, Adresse2, Adresse3 })
            if (!string.IsNullOrWhiteSpace(l)) yield return l!;
        yield return $"{CodePostal} {Ville}".Trim();
        if (PaysCode != "FR") yield return PaysCode;
    }
}
