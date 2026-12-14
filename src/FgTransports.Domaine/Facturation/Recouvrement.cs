namespace FgTransports.Domaine.Facturation;

/// <summary>Une étape de la procédure de recouvrement (relance 1, mise en demeure, huissier…), réglée par l'administrateur.</summary>
/// <param name="Jours">Délai après l'échéance ; vide = étape notée à la main, jamais proposée toute seule.</param>
public sealed record EtapeRecouvrement(long Id, string Code, string Libelle, int Ordre, int? Jours, string? ObjetLettre, string? Texte, bool Actif)
{
    public bool AvecLettre => !string.IsNullOrWhiteSpace(Texte);
}

/// <summary>Règles de la procédure de recouvrement : quelle étape faire, où en est une facture.</summary>
public static class Recouvrement
{
    /// <summary>Étapes actives dans l'ordre réglé.</summary>
    public static IReadOnlyList<EtapeRecouvrement> Ordonner(IEnumerable<EtapeRecouvrement> etapes)
        => etapes.Where(e => e.Actif).OrderBy(e => e.Ordre).ThenBy(e => e.Id).ToList();

    /// <summary>Dernière étape faite (la plus avancée dans l'ordre), ou rien.</summary>
    public static EtapeRecouvrement? Derniere(IReadOnlyList<EtapeRecouvrement> ordonnees, IReadOnlyDictionary<long, DateTime> faites)
        => ordonnees.LastOrDefault(e => faites.ContainsKey(e.Id));

    /// <summary>
    /// Étape à faire aujourd'hui pour une facture (rien si aucune) : celle qui suit la dernière faite,
    /// si elle a un délai, que ce délai depuis l'échéance est atteint et qu'il reste quelque chose à payer.
    /// </summary>
    public static EtapeRecouvrement? Due(DateTime echeance, decimal reste, IReadOnlyList<EtapeRecouvrement> ordonnees,
                                         IReadOnlyDictionary<long, DateTime> faites, DateTime aujourdhui)
    {
        if (reste <= 0) return null;
        var derniere = Derniere(ordonnees, faites);
        var suivante = derniere is null ? ordonnees.FirstOrDefault() : ordonnees.SkipWhile(e => e != derniere).Skip(1).FirstOrDefault();
        if (suivante?.Jours is not int jours) return null;
        return aujourdhui.Date >= echeance.Date.AddDays(jours) ? suivante : null;
    }

    /// <summary>Heure de l'alerte du matin (« 08:00 ») ; rien si le paramètre est vide ou illisible.</summary>
    public static TimeSpan? HeureAlerte(string? parametre)
        => TimeSpan.TryParseExact((parametre ?? "").Trim(), ["h\\:mm", "hh\\:mm", "h\\hmm", "hh\\hmm", "h\\h", "hh\\h"], null, out var h)
           && h < TimeSpan.FromDays(1) ? h : null;

    /// <summary>L'alerte se montre une fois par jour, dès que l'heure réglée est passée.</summary>
    public static bool AlerteAMontrer(TimeSpan? heure, DateTime maintenant, DateTime? derniereFois)
        => heure is { } h && maintenant.TimeOfDay >= h && (derniereFois is null || derniereFois.Value.Date < maintenant.Date);
}

/// <summary>À quelles adresses partent la facture et les CMR d'un client.</summary>
public sealed record PlanEnvoi(string? AdresseFacture, string? AdresseCmr, bool CmrAPart)
{
    /// <summary>
    /// La facture part à l'e-mail de facturation (à défaut celui du contact). Les CMR partent avec elle,
    /// sauf si la fiche demande un mail à part : alors à l'e-mail du contact (à défaut celui de facturation).
    /// </summary>
    public static PlanEnvoi Calculer(string? emailFacturation, string? emailContact, bool cmrMailSepare)
    {
        static string? Net(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        var facture = Net(emailFacturation) ?? Net(emailContact);
        if (!cmrMailSepare) return new(facture, facture, false);
        return new(facture, Net(emailContact) ?? facture, true);
    }
}
