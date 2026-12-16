namespace FgTransports.Domaine.Securite;

/// <summary>
/// Codes des droits connus du logiciel. La liste des droits suit les écrans et les actions du programme :
/// elle est enregistrée en base (table droits) avec un libellé. Quels types de compte ont quels droits,
/// c'est l'administrateur qui le règle dans les Paramètres.
/// </summary>
public static class Droits
{
    public const string TiersConsulter = "tiers.consulter";
    public const string TiersCreer = "tiers.creer";
    public const string TiersModifier = "tiers.modifier";
    public const string TiersSupprimer = "tiers.supprimer";
    public const string TiersFusionner = "tiers.fusionner";
    public const string TiersRib = "tiers.rib";
    public const string TiersBloquer = "tiers.bloquer";
    public const string TiersCompta = "tiers.compta";
    public const string DocumentsExporter = "documents.exporter";
    public const string ParametresModifier = "parametres.modifier";
    public const string UtilisateursGerer = "utilisateurs.gerer";
    public const string JournalConsulter = "journal.consulter";
    public const string SauvegardesGerer = "sauvegardes.gerer";
    public const string ExportExcel = "export.excel";
    public const string DossiersConsulter = "dossiers.consulter";
    public const string DossiersCreer = "dossiers.creer";
    public const string DossiersModifier = "dossiers.modifier";
    public const string DossiersSupprimer = "dossiers.supprimer";
    public const string DossiersArchiver = "dossiers.archiver";
    public const string DossiersStatut = "dossiers.statut";
    public const string DossiersFactures = "dossiers.factures";
    public const string PlanningsConsulter = "plannings.consulter";
    public const string GroupagesCreer = "groupages.creer";
    public const string GroupagesModifier = "groupages.modifier";
    public const string GroupagesSupprimer = "groupages.supprimer";
    public const string PalettesConsulter = "palettes.consulter";
    public const string PalettesSaisir = "palettes.saisir";
    public const string GasoilConsulter = "gasoil.consulter";
    public const string GasoilAppliquer = "gasoil.appliquer";
    public const string FacturesConsulter = "factures.consulter";
    public const string FacturesEmettre = "factures.emettre";
    public const string FacturesAvoir = "factures.avoir";
    public const string FacturesSuivre = "factures.suivre";
    public const string FacturesExporter = "factures.exporter";
    public const string FournisseursConsulter = "fournisseurs.consulter";
    public const string FournisseursSaisir = "fournisseurs.saisir";
    public const string FournisseursValider = "fournisseurs.valider";
    public const string FournisseursPayer = "fournisseurs.payer";
    public const string FournisseursExporter = "fournisseurs.exporter";
    public const string RepriseExecuter = "reprise.executer";
    public const string ReglementsSaisir = "reglements.saisir";
    public const string StatistiquesConsulter = "statistiques.consulter";
    public const string StatistiquesMarges = "statistiques.marges";
    /// <summary>Rapport des dossiers ADR (retour de test n°16) : ouvert aux exploitants.</summary>
    public const string StatistiquesAdr = "statistiques.adr";
    public const string TarifsGerer = "tarifs.gerer";
}

/// <summary>Les droits d'un utilisateur connecté.</summary>
public sealed class Autorisations
{
    private readonly HashSet<string> _droits;

    public Autorisations(bool estAdministrateur, IEnumerable<string> droits)
    {
        EstAdministrateur = estAdministrateur;
        _droits = new HashSet<string>(droits, StringComparer.Ordinal);
    }

    public bool EstAdministrateur { get; }

    /// <summary>L'administrateur a tous les droits.</summary>
    public bool A(string droit) => EstAdministrateur || _droits.Contains(droit);

    public IReadOnlyCollection<string> Liste => _droits;
}
