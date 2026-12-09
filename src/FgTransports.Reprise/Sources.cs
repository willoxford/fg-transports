namespace FgTransports.Reprise;

/// <summary>Une ligne lue : nom de colonne → valeur.</summary>
public sealed class LigneSource : Dictionary<string, object?>
{
    public LigneSource() : base(StringComparer.OrdinalIgnoreCase) { }
}

/// <summary>Résultat du contrôle du compte de connexion.</summary>
public sealed record VerificationSource(bool LectureSeule, string Login, string Base, IReadOnlyList<string> Refus);

/// <summary>D'où viennent les données à reprendre : la base Winfret, ou un jeu de démonstration.</summary>
public interface ISourceReprise
{
    /// <summary>Nom affiché (« Winfret », « Démonstration ») : jamais d'adresse ni d'identifiant.</summary>
    string Nom { get; }
    Task<VerificationSource> VerifierAsync(CancellationToken ct = default);
    IAsyncEnumerable<LigneSource> LireAsync(Entite entite, string requete, CancellationToken ct = default);
    /// <summary>Colonnes que renverrait la requête, sans lire de données (pour contrôler une requête).</summary>
    Task<IReadOnlyList<string>> ColonnesAsync(Entite entite, string requete, CancellationToken ct = default);
    /// <summary>Sortes de données que cette source fournit, dans l'ordre de lecture.</summary>
    IReadOnlyList<Entite> EntitesLues => Entites.Toutes;
    /// <summary>Étapes d'intégration, dans l'ordre.</summary>
    IReadOnlyList<string> EtapesIntegration => Entites.Integration;
    /// <summary>Les requêtes adaptées (Paramètres) ne s'appliquent qu'à la lecture de la base Winfret.</summary>
    bool UtiliseRequetes => true;
}
