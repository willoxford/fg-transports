namespace FgTransports.Documents;

/// <summary>Informations de la société imprimées en en-tête et en pied de page.</summary>
public sealed record SocieteDoc(string RaisonSociale, string? Forme, string? Adresse1, string? CodePostal, string? Ville, string? Pays,
    string? Telephone, string? Email, string? Capital, string? Ape, string? Tva, string? Siret, byte[]? Logo)
{
    public string NomComplet => string.IsNullOrWhiteSpace(Forme) ? RaisonSociale : $"{RaisonSociale} {Forme}";

    public string PiedDePage =>
        $"{NomComplet} - {Adresse1} - {CodePostal} {Ville} - FRANCE (FR) - Capital : {Capital}\n" +
        $"Tél. : {Telephone} - E-mail : {Email} - APE : {Ape} - N° TVA : {Tva} - SIRET : {Siret}";
}

/// <summary>Une adresse telle qu'imprimée (tiers ou adresse ponctuelle).</summary>
public sealed record AdresseDoc(string? Nom, IReadOnlyList<string> Lignes, string? CodePostal, string? Ville, string? Pays, string? Telephone = null,
    string? Horaires = null, string? Info = null, string? Code = null)
{
    public string CpVille => $"{CodePostal} {Ville}".Trim();
    public string PaysLibelle => string.IsNullOrEmpty(Pays) || Pays == "FR" ? "FRANCE (FR)" : Pays!;
    public static AdresseDoc Vide => new(null, [], null, null, null);
}

public sealed record LigneColisDoc(decimal Quantite, string Emballage, string? Description);

public sealed record AdrDoc(string? Onu, string? Classe, string? Groupe, string? Designation, string? Quantite)
{
    public string Texte => $"ADR : UN {Onu} {Designation}, classe {Classe}, GE {Groupe}{(string.IsNullOrWhiteSpace(Quantite) ? "" : $", {Quantite}")}";
}

public sealed record PalettesEuropeDoc(int? Chargees, int? Rendues, int? Livrees, int? Recues);

public sealed record CmrDoc(
    string Numero, string? DonneurOrdre, AdresseDoc Expediteur, AdresseDoc Destinataire,
    DateTime? DateEnlevement, DateTime? DateLivraison, string? RefEnlevement, string? RefBl,
    IReadOnlyList<LigneColisDoc> Colis, decimal Quantite, decimal? PoidsKg, decimal? VolumeM3, decimal Ml,
    string? Instructions, bool PalettesConsignees, PalettesEuropeDoc? Palettes, AdrDoc? Adr, SocieteDoc Societe);

public sealed record LigneManifesteDoc(string Client, string Dossier, AdresseDoc Expediteur, AdresseDoc Destinataire,
    string Detail, string? Instructions);

public sealed record ManifesteDoc(string Numero, string? Chauffeur, string Nature, AdresseDoc Destinataire, DateTime? Etd, DateTime? Eta,
    decimal Colis, decimal Poids, decimal Ml, string? Semi, IReadOnlyList<LigneManifesteDoc> Lignes, SocieteDoc Societe);

public sealed record EtiquetteDoc(string Dossier, string? CodeDestinataire, string? Departement, AdresseDoc Expediteur, string? RefBl,
    AdresseDoc Destinataire, string? Commande, int Rang, int Total, SocieteDoc Societe);

public enum ModeConfirmation { Complet, Enlevement, Livraison }

public sealed record ConfirmationDoc(
    string Numero, ModeConfirmation Mode, string? ExploitantNom, string? ExploitantTel, string? ExploitantMail,
    AdresseDoc SousTraitant, int? PalettesEurope, AdresseDoc Expediteur, DateTime? DateEnlevement, string? RefBl, string? RefEnlevement,
    AdresseDoc Destinataire, DateTime? DateLivraison, string? RefLivraison, string Detail, decimal? PoidsKg, decimal Ml,
    string? Instructions, decimal? PrixAchat, string Conditions, string ConsignesFacturation, SocieteDoc Societe);

/// <summary>Formats réglables (Paramètres) : étiquettes notamment.</summary>
public sealed record FormatsDoc(double EtiquetteLargeurMm = 100, double EtiquetteHauteurMm = 150);

public sealed record LigneRecapPalettesDoc(DateTime Date, string Dossier, string? Libelle, string? Reference,
    int Chargees, int Rendues, int Livrees, int Recues)
{
    public int Solde => Chargees - Rendues;
}

/// <summary>Récapitulatif palettes Europe d'un donneur d'ordre sur une période. Solde = chargées − rendues à l'expéditeur.</summary>
public sealed record RecapPalettesDoc(AdresseDoc DonneurOrdre, string CodeTiers, DateTime Du, DateTime Au, int SoldeInitial,
    IReadOnlyList<LigneRecapPalettesDoc> Lignes, SocieteDoc Societe)
{
    public int SoldeFinal => SoldeInitial + Lignes.Sum(l => l.Solde);

    public static string Sens(int solde) => solde switch
    {
        > 0 => $"{solde} palette(s) Europe à vous rendre",
        < 0 => $"{-solde} palette(s) Europe à nous rendre",
        _ => "compte soldé",
    };
}
