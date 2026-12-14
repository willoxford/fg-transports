using System.Windows;
using System.Windows.Threading;
using FgTransports.Domaine.Securite;
using FgTransports.Donnees;
using FgTransports.Donnees.Depots;
using FgTransports.Donnees.Parametrage;

namespace FgTransports.Client.Services;

/// <summary>
/// Tout ce dont les écrans ont besoin : la connexion de l'utilisateur, les dépôts, les signaux temps réel.
/// </summary>
public sealed class Contexte : IAsyncDisposable
{
    public Base Base { get; }
    public SessionUtilisateur Session => Base.Session;
    public Autorisations Droits => Session.Droits;
    public DepotTiers Tiers { get; }
    public DepotSysteme Systeme { get; }
    public DepotParametrage Parametrage { get; }
    public DepotSauvegardes Sauvegardes { get; }
    public DepotDocuments Documents { get; }
    public DepotListes Listes { get; }
    public DepotDossiers Dossiers { get; }
    public DepotPlannings Plannings { get; }
    public DepotGroupages Groupages { get; }
    public DepotPalettes Palettes { get; }
    public DepotGasoil Gasoil { get; }
    public DepotFacturation Facturation { get; }
    public DepotFournisseurs Fournisseurs { get; }
    public DepotStatistiques Statistiques { get; }
    public DepotTarifs Tarifs { get; }
    public static string VersionLogiciel => typeof(Contexte).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    private readonly EcouteurChangements _ecouteur;
    private readonly DispatcherTimer _presence;
    private readonly Dictionary<string, List<AbonnementTable>> _abonnements = new();

    /// <summary>La liaison temps réel est perdue (false) ou rétablie (true).</summary>
    public event Action<bool>? LiaisonTempsReel;

    /// <summary>Un changement quelconque (sur le fil de l'écran).</summary>
    public event Action<Changement>? Changement;

    /// <summary>La session n'est plus valable : poste à mettre à jour, compte désactivé…</summary>
    public event Action? SessionInvalide;

    private Contexte(Base b)
    {
        Base = b;
        Tiers = new DepotTiers(b);
        Systeme = new DepotSysteme(b);
        Parametrage = new DepotParametrage(b);
        Sauvegardes = new DepotSauvegardes(b);
        Documents = new DepotDocuments(b);
        Listes = new DepotListes(b);
        Dossiers = new DepotDossiers(b);
        Plannings = new DepotPlannings(b);
        Groupages = new DepotGroupages(b);
        Palettes = new DepotPalettes(b);
        Gasoil = new DepotGasoil(b);
        Facturation = new DepotFacturation(b);
        Fournisseurs = new DepotFournisseurs(b);
        Statistiques = new DepotStatistiques(b);
        Tarifs = new DepotTarifs(b);
        _ecouteur = new EcouteurChangements(b);
        _ecouteur.ChangementRecu += c => Application.Current?.Dispatcher.BeginInvoke(() => Distribuer(c));
        // Après une coupure (VPN, réseau), chaque écran ouvert relit ses données : les changements faits entre-temps ailleurs apparaissent.
        _ecouteur.Rattrapage += () => Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            foreach (var table in _abonnements.Keys.ToList()) Distribuer(new Changement(table, null, 'U', null));
        });
        _ecouteur.EtatLiaison += ok => Application.Current?.Dispatcher.BeginInvoke(() => LiaisonTempsReel?.Invoke(ok));
        _presence = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
        _presence.Tick += async (_, _) => await VerifierPresenceAsync();
    }

    public static async Task<Contexte> DemarrerAsync(Base b)
    {
        var c = new Contexte(b);
        c._ecouteur.Demarrer();
        c._presence.Start();
        try
        {
            if (double.TryParse(await c.Systeme.LirePreferenceAsync("affichage.taille_police"), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var taille))
                AppliquerTaillePolice(taille);
        }
        catch { /* préférence illisible : taille par défaut */ }
        return c;
    }

    public static void AppliquerTaillePolice(double taille)
        => Application.Current.Resources["TaillePolice"] = Math.Clamp(taille, 10, 22);

    public static double TaillePolice => Application.Current.Resources["TaillePolice"] is double d ? d : 13;

    private async Task VerifierPresenceAsync()
    {
        try
        {
            if (!await Base.SignalerPresenceAsync())
            {
                _presence.Stop();
                SessionInvalide?.Invoke();
                return;
            }
            await GarderFichesAsync();
        }
        catch { /* réseau coupé : on réessaiera à la prochaine minute */ }
    }

    // ------------------------------------------------------------------ fiches ouvertes (cadenas)

    private readonly Dictionary<(string Type, long Id), List<Func<EtatVerrou, Task>>> _fiches = new();

    /// <summary>
    /// Une fiche (dossier, groupage, tiers) ouverte sur ce poste. À chaque signe de vie, la base confirme qui en a
    /// la main : la fenêtre est prévenue si elle l'a perdue (coupure de réseau) ou retrouvée.
    /// </summary>
    public IDisposable SuivreFiche(string type, long id, Func<EtatVerrou, Task> etat)
    {
        var cle = (type, id);
        if (!_fiches.TryGetValue(cle, out var liste)) _fiches[cle] = liste = [];
        liste.Add(etat);
        return new Desabonnement(() =>
        {
            if (_fiches.TryGetValue(cle, out var l) && l.Remove(etat) && l.Count == 0) _fiches.Remove(cle);
        });
    }

    private async Task GarderFichesAsync()
    {
        var resultats = await Systeme.GarderFichesAsync(_fiches.Keys.ToList());
        foreach (var (type, id, etat) in resultats)
            if (_fiches.TryGetValue((type, id), out var l))
                foreach (var f in l.ToList())
                    try { await f(etat); } catch { /* une fenêtre fermée entre-temps */ }
    }


    /// <summary>
    /// Demande à être prévenu quand une table change (chez soi ou chez un collègue).
    /// Les rafales de changements sont regroupées : un seul rafraîchissement après 300 ms de calme.
    /// </summary>
    public IDisposable AbonnerTable(string table, Action<IReadOnlyList<Changement>> rafraichir)
    {
        var a = new AbonnementTable(rafraichir);
        if (!_abonnements.TryGetValue(table, out var l)) _abonnements[table] = l = [];
        l.Add(a);
        return new Desabonnement(() => { l.Remove(a); a.Arreter(); });
    }

    private void Distribuer(Changement c)
    {
        Changement?.Invoke(c);
        if (_abonnements.TryGetValue(c.Table, out var l))
            foreach (var a in l.ToList()) a.Ajouter(c);
    }

    public async ValueTask DisposeAsync()
    {
        _presence.Stop();
        await _ecouteur.DisposeAsync();
        await Base.DisposeAsync();
    }

    private sealed class AbonnementTable
    {
        private readonly Action<IReadOnlyList<Changement>> _action;
        private readonly DispatcherTimer _attente = new() { Interval = TimeSpan.FromMilliseconds(300) };
        private readonly List<Changement> _recus = [];

        public AbonnementTable(Action<IReadOnlyList<Changement>> action)
        {
            _action = action;
            _attente.Tick += (_, _) =>
            {
                _attente.Stop();
                var lot = _recus.ToList();
                _recus.Clear();
                _action(lot);
            };
        }

        public void Ajouter(Changement c)
        {
            _recus.Add(c);
            _attente.Stop();
            _attente.Start();
        }

        public void Arreter() => _attente.Stop();
    }

    private sealed class Desabonnement(Action action) : IDisposable
    {
        public void Dispose() => action();
    }
}
