using FgTransports.Domaine.Texte;

namespace FgTransports.Domaine.Dossiers;

/// <summary>Une ligne de marchandise : quantité + emballage (dont on connaît le métrage linéaire unitaire).</summary>
public sealed record LigneMarchandise(decimal Quantite, decimal MlUnitaire, decimal? PoidsKg = null);

/// <summary>Une ligne de préfacturation (prix de vente et d'achat hors taxes).</summary>
public sealed record LignePrix(decimal Quantite, decimal? PrixVente, decimal? PrixAchat, string? ArticleCode = null)
{
    public decimal Vente => Math.Round(Quantite * (PrixVente ?? 0m), 2, MidpointRounding.AwayFromZero);
    public decimal Achat => Math.Round(Quantite * (PrixAchat ?? 0m), 2, MidpointRounding.AwayFromZero);
}

public sealed record Marge(decimal Vente, decimal Achat)
{
    public decimal Montant => Vente - Achat;
    /// <summary>Marge en % du prix de vente ; null si pas de vente.</summary>
    public decimal? Pourcentage => Vente == 0 ? null : Math.Round(Montant / Vente * 100m, 1, MidpointRounding.AwayFromZero);
}

/// <summary>
/// Calculs d'un dossier : métrage linéaire, poids taxable (information), CO2, marge.
/// Tout est en décimal exact.
/// </summary>
public static class CalculsDossier
{
    /// <summary>ml du dossier = somme des quantités × ml unitaire de l'emballage, arrondi au centième. Ex. 3 palettes 80x120 (0,40) = 1,20 ml.</summary>
    public static decimal MetrageLineaire(IEnumerable<LigneMarchandise> lignes)
        => Math.Round(lignes.Sum(l => l.Quantite * l.MlUnitaire), 2, MidpointRounding.AwayFromZero);

    public static decimal Quantite(IEnumerable<LigneMarchandise> lignes) => lignes.Sum(l => l.Quantite);

    /// <summary>
    /// Métrage du dossier quand la quantité ou l'emballage d'une ligne change (retour de test n°30) : calculé une fois
    /// (quantité × ml de l'emballage) ; si les emballages n'en donnent pas, le métrage déjà là est gardé.
    /// Force = le métrage n'est pas celui du calcul : le serveur ne doit pas le recalculer.
    /// </summary>
    public static (decimal Ml, bool Force) MetrageApresLignes(IEnumerable<LigneMarchandise> lignes, decimal mlActuel)
    {
        var calcule = MetrageLineaire(lignes);
        var ml = calcule > 0 ? calcule : mlActuel;
        return (ml, ml != calcule);
    }

    /// <summary>Métrage tapé à la main : il reste tel quel tant que la quantité ou l'emballage ne changent pas (n°30).</summary>
    public static (decimal Ml, bool Force) MetrageTape(IEnumerable<LigneMarchandise> lignes, decimal mlTape)
        => (mlTape, mlTape != MetrageLineaire(lignes));

    /// <summary>Empreinte « quantité + emballage » des lignes : le métrage se recalcule seulement quand elle change.</summary>
    public static string EmpreinteLignes(IEnumerable<(decimal Quantite, long? EmballageId)> lignes)
        => string.Join(";", lignes.Select(l => $"{l.Quantite.ToString(System.Globalization.CultureInfo.InvariantCulture)}x{l.EmballageId}"));

    /// <summary>
    /// Poids taxable, pour information seulement (le prix est saisi d'après la commande) :
    /// le plus élevé entre le poids réel et le métrage × kg par ml (1 000 kg par ml par défaut, paramétrable).
    /// Ex. 1,20 ml → 1 200 kg.
    /// </summary>
    public static decimal PoidsTaxable(decimal? poidsReelKg, decimal ml, decimal kgParMl)
        => Math.Max(poidsReelKg ?? 0m, Math.Round(ml * kgParMl, 0, MidpointRounding.AwayFromZero));

    /// <summary>
    /// CO2 en kg = km × indice × poids en tonnes / 1 000.
    /// Exemple Winfret : 997 km, indice 86, lot de 520 kg → 44,5858 kg.
    /// </summary>
    public static decimal? Co2Kg(decimal? km, decimal? indice, decimal? poidsKg)
    {
        if (km is null or <= 0 || indice is null or <= 0 || poidsKg is null or <= 0) return null;
        return Math.Round(km.Value * indice.Value * (poidsKg.Value / 1000m) / 1000m, 4, MidpointRounding.AwayFromZero);
    }

    public static Marge MargeTotale(IEnumerable<LignePrix> lignes)
    {
        var l = lignes.ToList();
        return new Marge(l.Sum(x => x.Vente), l.Sum(x => x.Achat));
    }
}

/// <summary>Ce qu'on sait d'un dossier pour lui adresser des conseils (jamais bloquants).</summary>
public sealed record EtatDossierPourAlertes(
    bool Facturable,
    decimal ChiffreAffaires,
    bool AffreteEnlevement,
    bool AffreteLivraison,
    bool PrixAchatSaisi,
    bool ReferenceObligatoire,
    string? ReferenceEnlevement,
    bool PalettesConsignees,
    int? NombrePalettes,
    bool Adr,
    string? NumeroOnu,
    bool DonneurOrdreRenseigne,
    bool OnTruck,
    string? Commentaires);

/// <summary>Alertes discrètes du dossier : elles conseillent, elles ne bloquent rien.</summary>
public static class AlertesDossier
{
    public static IReadOnlyList<string> Calculer(EtatDossierPourAlertes d)
    {
        var a = new List<string>();
        if (!d.DonneurOrdreRenseigne) a.Add("Donneur d'ordre non renseigné.");
        if (d.Facturable && d.ChiffreAffaires == 0) a.Add("CA à 0 : aucun prix de vente saisi.");
        if ((d.AffreteEnlevement || d.AffreteLivraison) && !d.PrixAchatSaisi) a.Add("Dossier affrété sans prix d'achat.");
        if (d.ReferenceObligatoire && string.IsNullOrWhiteSpace(d.ReferenceEnlevement)) a.Add("Ce client exige une référence sur la facture : référence d'enlèvement vide.");
        if (d.PalettesConsignees && d.NombrePalettes is null or <= 0) a.Add("Palettes consignées : nombre de palettes non indiqué.");
        if (d.Adr && string.IsNullOrWhiteSpace(d.NumeroOnu)) a.Add("Matières dangereuses : n° ONU non indiqué.");
        if (d.OnTruck && string.IsNullOrWhiteSpace(d.Commentaires)) a.Add("« Enlevé / Livré sur la route » coché : précisez la raison en commentaire (ex. « annulé, à facturer »).");
        return a;
    }
}

/// <summary>Ce qui a été saisi dans un dossier, pour savoir s'il est assez complet (« Enregistrer et nouveau »).</summary>
public sealed record SaisieDossier(
    bool DonneurOrdre,
    bool Expediteur,
    bool Destinataire,
    DateTime? DateEnlevement,
    IReadOnlyList<MarchandiseDossier> Marchandises,
    bool Facturable,
    decimal ChiffreAffaires)
{
    public bool Sens { get; init; }
    public bool Service { get; init; }
    public decimal? PoidsKg { get; init; }
    public decimal Ml { get; init; }
    public DateTime? DateLivraison { get; init; }
}

/// <summary>
/// Informations d'un dossier. Retour de test n°32 : sens, service, donneur d'ordre, expéditeur, destinataire,
/// marchandise (au moins une ligne avec quantité + emballage), poids, métrage, dates d'enlèvement et de livraison sont
/// obligatoires : sans eux, le dossier ne s'enregistre pas. Le prix de vente reste seulement signalé.
/// </summary>
public static class DossierIncomplet
{
    /// <summary>Ce qui empêche d'enregistrer.</summary>
    public static IReadOnlyList<string> Obligatoires(SaisieDossier d)
    {
        var m = new List<string>();
        if (!d.Sens) m.Add("le sens");
        if (!d.Service) m.Add("le service");
        if (!d.DonneurOrdre) m.Add("le donneur d'ordre");
        if (!d.Expediteur) m.Add("l'expéditeur");
        if (!d.Destinataire) m.Add("le destinataire");
        if (!d.Marchandises.Any(l => l.Quantite > 0 && l.EmballageId is not null)) m.Add("la marchandise (quantité et emballage)");
        if (d.PoidsKg is null or <= 0) m.Add("le poids");
        if (d.Ml <= 0) m.Add("le métrage");
        if (d.DateEnlevement is null) m.Add("la date d'enlèvement");
        if (d.DateLivraison is null) m.Add("la date de livraison");
        return m;
    }

    /// <summary>Ce qui est seulement signalé (on peut enregistrer quand même).</summary>
    public static IReadOnlyList<string> AVerifier(SaisieDossier d)
        => d.Facturable && d.ChiffreAffaires <= 0 ? ["le prix de vente"] : [];

    public static IReadOnlyList<string> Manquants(SaisieDossier d) => [.. Obligatoires(d), .. AVerifier(d)];
}

/// <summary>Clé d'un trajet mémorisé : on ne calcule (ou ne demande) jamais deux fois les km du même trajet.</summary>
public sealed record CleTrajet(string PaysDepart, string CpDepart, string VilleDepart, string PaysArrivee, string CpArrivee, string VilleArrivee)
{
    public static CleTrajet Creer(string? paysDep, string? cpDep, string? villeDep, string? paysArr, string? cpArr, string? villeArr)
        => new(Pays(paysDep), Normalisation.Compacte(cpDep), Normalisation.Compacte(villeDep),
               Pays(paysArr), Normalisation.Compacte(cpArr), Normalisation.Compacte(villeArr));

    private static string Pays(string? p) => string.IsNullOrWhiteSpace(p) ? "FR" : p.Trim().ToUpperInvariant();

    public bool Complete => CpDepart.Length > 0 && VilleDepart.Length > 0 && CpArrivee.Length > 0 && VilleArrivee.Length > 0;

    /// <summary>Le trajet retour a les mêmes km (on ne le redemande pas non plus).</summary>
    public CleTrajet Inverse() => new(PaysArrivee, CpArrivee, VilleArrivee, PaysDepart, CpDepart, VilleDepart);
}
