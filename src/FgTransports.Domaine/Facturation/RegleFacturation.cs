using System.Globalization;
using System.Text;

namespace FgTransports.Domaine.Facturation;

/// <summary>Règles de facturation (§15). La base applique les mêmes (fg.regime_tva_tiers, fg.emettre_facture).</summary>
public static class RegleFacturation
{
    /// <summary>Régime de TVA déduit du client : celui de la fiche, sinon France / UE avec n° de TVA / hors UE.</summary>
    public static string RegimeTva(string? regimeFiche, string paysCode, bool paysUe, string? tvaIntra)
    {
        if (!string.IsNullOrWhiteSpace(regimeFiche)) return regimeFiche!;
        if (paysCode == "FR") return "FRANCE";
        if (paysUe) return string.IsNullOrWhiteSpace(tvaIntra) ? "FRANCE" : "UE";
        return "HORS_UE";
    }

    public static string LibelleRegime(string regime) => regime switch
    {
        "FRANCE" => "France (TVA)",
        "UE" => "UE — autoliquidation",
        "HORS_UE" => "Hors UE — sans TVA",
        _ => regime,
    };

    /// <summary>Échéance : date de facture + délai (0 = à réception), éventuellement fin de mois.</summary>
    public static DateTime Echeance(DateTime dateFacture, int delaiJours, bool finDeMois)
    {
        var e = dateFacture.Date.AddDays(delaiJours);
        return finDeMois ? new DateTime(e.Year, e.Month, 1).AddMonths(1).AddDays(-1) : e;
    }

    /// <summary>TVA d'une facture : arrondie au centime par taux, sur la somme des bases.</summary>
    /// <summary>
    /// Texte des conditions de paiement d'une facture : « {echeance} » devient « à réception de facture » ou
    /// « au plus tard le JJ/MM/AAAA », selon l'échéance de la facture. Sans échéance (lettre de relance) : « à l'échéance indiquée ».
    /// </summary>
    public static string? Conditions(string? texte, DateTime? dateFacture, DateTime? echeance)
    {
        if (string.IsNullOrWhiteSpace(texte) || !texte.Contains("{echeance}")) return texte;
        var quand = dateFacture is null || echeance is null ? "à l'échéance indiquée"
            : echeance.Value.Date <= dateFacture.Value.Date ? "à réception de facture"
            : "au plus tard le " + echeance.Value.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.GetCultureInfo("fr-FR"));
        return texte.Replace("{echeance}", quand);
    }

    public static IReadOnlyList<(decimal Taux, decimal Base, decimal Montant)> Tva(IEnumerable<(decimal MontantHt, decimal Taux)> lignes)
        => lignes.GroupBy(l => l.Taux).OrderByDescending(g => g.Key)
            .Select(g => (g.Key, g.Sum(x => x.MontantHt), Math.Round(g.Sum(x => x.MontantHt) * g.Key / 100m, 2, MidpointRounding.AwayFromZero)))
            .ToList();

    /// <summary>Délais des relances 1 à 4 après l'échéance (paramètre « 7;15;30;45 »).</summary>
    public static int[] DelaisRelances(string? parametre)
    {
        var d = (parametre ?? "").Split(';', ',', ' ').Select(x => int.TryParse(x.Trim(), out var n) ? n : -1).Where(n => n >= 0).Take(4).ToArray();
        return d.Length == 4 ? d : [7, 15, 30, 45];
    }

    /// <summary>
    /// Relance à faire aujourd'hui pour une facture (0 = aucune) : la suivante après la dernière faite,
    /// si son délai depuis l'échéance est atteint et qu'il reste quelque chose à payer.
    /// </summary>
    public static int RelanceDue(DateTime echeance, decimal reste, DateTime?[] relancesFaites, int[] delais, DateTime aujourdhui)
    {
        if (reste <= 0) return 0;
        var faites = relancesFaites.TakeWhile(r => r is not null).Count();
        if (faites >= 4) return 0;
        return aujourdhui.Date >= echeance.Date.AddDays(delais[faites]) ? faites + 1 : 0;
    }

    /// <summary>État d'une facture dans le suivi, et sa couleur.</summary>
    /// <param name="avoirs">Total (négatif) des avoirs faits sur la facture : ils viennent en déduction de ce qui est dû.</param>
    public static (string Etat, string Couleur) Etat(bool avoir, decimal ttc, decimal reste, DateTime echeance, int relances, DateTime aujourdhui,
        decimal avoirs = 0)
    {
        if (avoir) return ("Avoir", "#6B7280");
        if (reste < 0) return ("Avoir à rembourser", "#6B7280");
        if (reste == 0) return (avoirs != 0 && ttc + avoirs == 0 ? "Annulée par avoir" : "Réglée", "#16A34A");
        if (reste != ttc + avoirs) return (relances > 0 ? $"Partielle — relance {relances}" : "Réglée en partie", "#F59E0B");
        if (relances >= 4) return ("Mise en demeure", "#7F1D1D");
        if (relances > 0) return ($"Relance {relances}", "#DC2626");
        if (aujourdhui.Date > echeance.Date) return ("Échue", "#EA580C");
        return ("À échoir", "#3B82F6");
    }
}

/// <summary>Une écriture de l'export comptable.</summary>
public sealed record EcritureComptable(string Journal, DateTime Date, string Compte, string? CompteAuxiliaire, string Piece, string Libelle,
    decimal Debit, decimal Credit, DateTime? Echeance);

/// <summary>Une facture à exporter, avec ses montants HT par compte de vente et sa TVA.</summary>
public sealed record FactureAExporter(string Numero, bool Avoir, DateTime Date, DateTime Echeance, string ClientCode, string ClientNom,
    string CompteClient, IReadOnlyList<(string Compte, decimal Ht)> Ventes, decimal Tva, decimal Ttc);

/// <summary>
/// Export vers EBP Compta : écritures du journal des ventes (client au débit, ventes et TVA au crédit ; inversé pour un avoir),
/// au format texte délimité d'import d'EBP. Le format exact du fichier Winfret pourra être repris quand la comptable l'aura fourni.
/// </summary>
public static class ExportEbp
{
    public static IReadOnlyList<EcritureComptable> Ecritures(IEnumerable<FactureAExporter> factures, string journal, string compteCollectif, string compteTva)
    {
        var l = new List<EcritureComptable>();
        foreach (var f in factures)
        {
            var lib = $"{(f.Avoir ? "Avoir" : "Facture")} {f.Numero} {f.ClientNom}";
            lib = lib.Length > 60 ? lib[..60] : lib;
            void Ajouter(string compte, string? aux, decimal montant, DateTime? ech)
            {
                if (montant == 0) return;
                var debitNormal = compte == compteCollectif;   // client au débit pour une facture
                var positif = montant > 0;
                var auDebit = debitNormal == positif;
                l.Add(new EcritureComptable(journal, f.Date, compte, aux, f.Numero, lib, auDebit ? Math.Abs(montant) : 0, auDebit ? 0 : Math.Abs(montant), ech));
            }
            Ajouter(compteCollectif, f.CompteClient, f.Ttc, f.Echeance);
            foreach (var v in f.Ventes.GroupBy(v => v.Compte)) Ajouter(v.Key, null, v.Sum(x => x.Ht), null);
            Ajouter(compteTva, null, f.Tva, null);
        }
        return l;
    }

    public static bool Equilibre(IEnumerable<EcritureComptable> e) => e.GroupBy(x => x.Piece).All(g => g.Sum(x => x.Debit) == g.Sum(x => x.Credit));

    /// <summary>Fichier texte : une ligne par écriture, séparateur « ; », dates JJMMAAAA, montants avec virgule (Windows-1252).</summary>
    public static string Fichier(IEnumerable<EcritureComptable> ecritures)
    {
        var fr = CultureInfo.GetCultureInfo("fr-FR");
        var sb = new StringBuilder();
        sb.AppendLine("Journal;Date;Compte;Compte auxiliaire;Pièce;Libellé;Débit;Crédit;Échéance");
        static string Nettoyer(string? s) => (s ?? "").Replace(";", ",").Replace("\r", " ").Replace("\n", " ");
        foreach (var e in ecritures)
            sb.Append(Nettoyer(e.Journal)).Append(';').Append(e.Date.ToString("ddMMyyyy")).Append(';').Append(Nettoyer(e.Compte)).Append(';')
              .Append(Nettoyer(e.CompteAuxiliaire)).Append(';').Append(Nettoyer(e.Piece)).Append(';').Append(Nettoyer(e.Libelle)).Append(';')
              .Append(e.Debit == 0 ? "" : e.Debit.ToString("0.00", fr)).Append(';').Append(e.Credit == 0 ? "" : e.Credit.ToString("0.00", fr)).Append(';')
              .Append(e.Echeance?.ToString("ddMMyyyy") ?? "").AppendLine();
        return sb.ToString();
    }
}
