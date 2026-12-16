namespace FgTransports.Domaine.Facturation;

/// <summary>
/// Factures des sous-traitants (§16). La base applique les mêmes règles (fg.etat_affiche_fournisseur, fg.changer_etat_facture_fournisseur).
/// </summary>
public static class RegleFournisseurs
{
    /// <summary>État affiché : ATTENDUE sans facture ; une facture reçue dont le HT diffère de l'attendu (au centime) est en ÉCART.</summary>
    public static string EtatAffiche(string? etatEnregistre, decimal montantHt, decimal attendu)
        => etatEnregistre is null ? "ATTENDUE"
         : etatEnregistre == "RECUE" && montantHt != attendu ? "ECART"
         : etatEnregistre;

    /// <summary>Changements d'état permis depuis l'état enregistré.</summary>
    public static IReadOnlyList<string> Suivants(string etatEnregistre) => etatEnregistre switch
    {
        "RECUE" => ["VALIDEE", "LITIGE"],
        "VALIDEE" => ["PAYEE", "RECUE", "LITIGE"],
        "PAYEE" => ["RECUE", "LITIGE"],
        "LITIGE" => ["RECUE"],
        _ => [],
    };

    /// <summary>Taux de TVA proposé quand le paramètre « fournisseurs.taux_tva » est absent ou illisible.</summary>
    public const decimal TauxTvaParDefaut = 20m;

    /// <summary>
    /// Lit le taux du paramètre « fournisseurs.taux_tva » (en %, virgule ou point, entre 0 et 100).
    /// Renvoie null si la valeur n'est pas un taux valable.
    /// </summary>
    public static decimal? LireTauxTva(string? valeur)
    {
        var t = (valeur ?? "").Trim().TrimEnd('%').Trim().Replace(',', '.');
        return decimal.TryParse(t, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var taux)
               && taux is >= 0m and <= 100m ? taux : null;
    }

    /// <summary>
    /// TVA proposée à la saisie : le taux paramétré (« fournisseurs.taux_tva », 20 % par défaut) pour un sous-traitant français,
    /// 0 en autoliquidation (UE) ou hors UE.
    /// </summary>
    public static decimal TvaProposee(string regime, decimal ht, decimal taux)
        => regime == "FRANCE" ? Math.Round(ht * taux / 100m, 2, MidpointRounding.AwayFromZero) : 0m;
}

/// <summary>Une facture de sous-traitant à exporter.</summary>
public sealed record FactureAchatAExporter(string Piece, string NumeroFournisseur, DateTime Date, DateTime? Echeance, string FournisseurNom,
    string CompteFournisseur, string CompteCharge, decimal Ht, decimal Tva, bool Autoliquidation);

public static partial class ExportEbpAchats
{
    /// <summary>
    /// Journal des achats : charge et TVA déductible au débit, fournisseur au crédit (TTC).
    /// Sous-traitant de l'UE en autoliquidation : TVA déductible et TVA due du même montant (taux paramétré).
    /// </summary>
    public static IReadOnlyList<EcritureComptable> Ecritures(IEnumerable<FactureAchatAExporter> factures, string journal, string compteCollectif,
        string compteTvaDeductible, string compteAutoliqDeductible, string compteAutoliqDue, decimal tauxAutoliquidation)
    {
        var l = new List<EcritureComptable>();
        foreach (var f in factures)
        {
            var lib = $"Fact. {f.NumeroFournisseur} {f.FournisseurNom}";
            lib = lib.Length > 60 ? lib[..60] : lib;
            void Ajouter(string compte, string? aux, decimal debit, decimal credit, DateTime? ech)
            {
                if (debit == 0 && credit == 0) return;
                // Montant négatif (avoir du sous-traitant) : on inverse le sens.
                if (debit < 0 || credit < 0) (debit, credit) = (-credit, -debit);
                l.Add(new EcritureComptable(journal, f.Date, compte, aux, f.Piece, lib, debit, credit, ech));
            }
            Ajouter(f.CompteCharge, null, f.Ht, 0, null);
            Ajouter(compteTvaDeductible, null, f.Tva, 0, null);
            Ajouter(compteCollectif, f.CompteFournisseur, 0, f.Ht + f.Tva, f.Echeance);
            if (f.Autoliquidation && f.Tva == 0)
            {
                var t = Math.Round(f.Ht * tauxAutoliquidation / 100m, 2, MidpointRounding.AwayFromZero);
                Ajouter(compteAutoliqDeductible, null, t, 0, null);
                Ajouter(compteAutoliqDue, null, 0, t, null);
            }
        }
        return l;
    }
}
