namespace FgTransports.Domaine.Modules;

/// <summary>
/// Un module optionnel (Fairfret, saisie IA, EDI, SMS de prévenance, indice gasoil CNR…).
/// Chaque module a un code unique, s'active dans les Paramètres (table modules) et s'abonne aux points d'entrée
/// dont il a besoin. Le socle fonctionne sans aucun module.
/// </summary>
public interface IModule
{
    /// <summary>Code unique, par exemple « fairfret ».</summary>
    string Code { get; }

    string Libelle { get; }

    /// <summary>Appelé au démarrage si le module est activé. Le module s'abonne aux points d'entrée ici.</summary>
    void Brancher(PointsEntree points, IReadOnlyDictionary<string, string> parametres);
}

/// <summary>Événement transmis aux modules. <c>ObjetId</c> est l'identifiant de la fiche concernée.</summary>
public sealed record EvenementMetier(string Type, long ObjetId, IReadOnlyDictionary<string, object?> Donnees);

/// <summary>Demande de prix faite aux modules de tarification (ex. Fairfret).</summary>
public sealed record DemandePrix(long DossierId, string? DonneurOrdreCode, IReadOnlyDictionary<string, object?> Donnees);

public sealed record PropositionPrix(string Module, decimal PrixVente, string? Explication);

/// <summary>
/// Les points d'entrée prévus dès le départ : création d'un dossier, calcul d'un prix,
/// changement de statut, génération d'un document. D'autres pourront s'ajouter.
/// </summary>
public sealed class PointsEntree
{
    public const string DossierCree = "dossier.cree";
    public const string StatutChange = "dossier.statut_change";
    public const string DocumentGenere = "document.genere";

    private readonly Dictionary<string, List<Func<EvenementMetier, Task>>> _abonnes = new();
    private readonly List<Func<DemandePrix, Task<PropositionPrix?>>> _tarificateurs = [];

    public void SAbonner(string typeEvenement, Func<EvenementMetier, Task> action)
    {
        if (!_abonnes.TryGetValue(typeEvenement, out var l)) _abonnes[typeEvenement] = l = [];
        l.Add(action);
    }

    public void AjouterTarificateur(Func<DemandePrix, Task<PropositionPrix?>> calcul) => _tarificateurs.Add(calcul);

    /// <summary>
    /// Prévient les modules. L'erreur d'un module ne bloque jamais le socle : elle est rendue à l'appelant
    /// pour être affichée discrètement et notée.
    /// </summary>
    public async Task<IReadOnlyList<Exception>> PublierAsync(EvenementMetier evenement)
    {
        var erreurs = new List<Exception>();
        if (!_abonnes.TryGetValue(evenement.Type, out var liste)) return erreurs;
        foreach (var action in liste)
        {
            try { await action(evenement).ConfigureAwait(false); }
            catch (Exception ex) { erreurs.Add(ex); }
        }
        return erreurs;
    }

    /// <summary>Prix proposés par les modules de tarification. Aucun module = aucune proposition.</summary>
    public async Task<IReadOnlyList<PropositionPrix>> ProposerPrixAsync(DemandePrix demande)
    {
        var propositions = new List<PropositionPrix>();
        foreach (var calcul in _tarificateurs)
        {
            try
            {
                var p = await calcul(demande).ConfigureAwait(false);
                if (p is not null) propositions.Add(p);
            }
            catch { /* un module en panne ne bloque pas la saisie */ }
        }
        return propositions;
    }
}

/// <summary>Liste des modules disponibles dans le programme, et branchement de ceux qui sont activés.</summary>
public sealed class CatalogueModules
{
    private readonly List<IModule> _disponibles = [];

    public IReadOnlyList<IModule> Disponibles => _disponibles;

    public void Declarer(IModule module)
    {
        if (_disponibles.Any(m => m.Code == module.Code))
            throw new InvalidOperationException($"Module déjà déclaré : {module.Code}");
        _disponibles.Add(module);
    }

    /// <summary>Branche les modules activés. <paramref name="activations"/> : code du module → paramètres.</summary>
    public IReadOnlyList<IModule> Brancher(PointsEntree points, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> activations)
    {
        var branches = new List<IModule>();
        foreach (var m in _disponibles)
        {
            if (!activations.TryGetValue(m.Code, out var p)) continue;
            m.Brancher(points, p);
            branches.Add(m);
        }
        return branches;
    }
}
