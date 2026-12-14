using System.Collections.ObjectModel;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using FgTransports.Client.Controles;

namespace FgTransports.Client.Services;

/// <summary>
/// Liste d'un écran rafraîchie en temps réel (À facturer, Suivi des factures, Règlements…) :
/// <list type="bullet">
/// <item>un seul minuteur pour toutes les tables suivies : plusieurs notifications rapprochées = un seul rechargement ;</item>
/// <item>une réponse plus ancienne qu'une autre déjà demandée est ignorée ;</item>
/// <item>la même collection et la même vue sont gardées : le tri choisi par l'utilisateur reste ;</item>
/// <item>la sélection et la position de défilement sont remises après rechargement ;</item>
/// <item>pas de rechargement pendant qu'on tire une colonne : il attend la fin du geste ;</item>
/// <item>en automatique, une coupure réseau n'ouvre pas de fenêtre (un message discret, une fois) ;
/// le bouton « Actualiser » garde la fenêtre d'erreur.</item>
/// </list>
/// </summary>
public sealed class ListeEnDirect<T> where T : class
{
    private readonly GrilleTableur _grille;
    private readonly Func<T, object> _cle;
    private readonly Func<Task<IReadOnlyList<T>>> _lire;
    private readonly Action? _apres;
    private readonly DispatcherTimer _minuteur = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private int _derniereRequete;
    private bool _apresManipulation;
    private bool _erreurSignalee;

    public ObservableCollection<T> Lignes { get; } = [];
    public ListCollectionView Vue { get; }

    /// <summary>Vrai quand l'écran doit suivre les notifications (affiché et déjà chargé une première fois).</summary>
    public Func<bool> Actif { get; set; } = () => true;

    /// <param name="grille">La grille de l'écran : sa source devient <see cref="Vue"/>.</param>
    /// <param name="cle">Identifiant d'une ligne (pour remettre la sélection).</param>
    /// <param name="lire">Lecture des lignes en base.</param>
    /// <param name="apres">Mise à jour du résumé, des boutons… après chaque rechargement.</param>
    public ListeEnDirect(GrilleTableur grille, Func<T, object> cle, Func<Task<IReadOnlyList<T>>> lire, Action? apres = null)
    {
        _grille = grille;
        _cle = cle;
        _lire = lire;
        _apres = apres;
        Vue = new ListCollectionView(Lignes);
        grille.ItemsSource = Vue;
        _minuteur.Tick += (_, _) => { _minuteur.Stop(); _ = ChargerAsync(manuel: false); };
        grille.ManipulationColonnesTerminee += (_, _) =>
        {
            if (!_apresManipulation) return;
            _apresManipulation = false;
            Planifier();
        };
    }

    /// <summary>Suit ces tables : chaque changement (re)lance le minuteur commun.</summary>
    public void Abonner(Contexte ctx, params string[] tables)
    {
        foreach (var t in tables)
            ctx.AbonnerTable(t, ch => { if (Actif()) Planifier(); });
    }

    /// <summary>Demande un rechargement automatique (regroupé avec les autres demandes proches).</summary>
    public void Planifier()
    {
        _minuteur.Stop();
        _minuteur.Start();
    }

    /// <summary>Recharge la liste. <paramref name="manuel"/> : demandé par l'utilisateur (erreur affichée en fenêtre).</summary>
    public async Task ChargerAsync(bool manuel = true)
    {
        if (!manuel && _grille.ColonneEnManipulation) { _apresManipulation = true; return; }
        _minuteur.Stop();
        var requete = ++_derniereRequete;
        IReadOnlyList<T> liste;
        try
        {
            liste = await _lire();
        }
        catch (Exception ex)
        {
            if (requete != _derniereRequete) return;
            if (manuel) Dialogues.Erreur(ex);
            else if (!_erreurSignalee)
            {
                _erreurSignalee = true;
                Notifications.Afficher("Mise à jour automatique de la liste impossible pour l'instant (réseau ?). Cliquez sur « Actualiser » pour réessayer.", true);
            }
            return;
        }
        // Une lecture plus récente a été lancée pendant celle-ci : on garde la plus récente.
        if (requete != _derniereRequete) return;
        _erreurSignalee = false;
        if (!manuel && _grille.ColonneEnManipulation) { _apresManipulation = true; return; }
        Remplacer(liste);
        _apres?.Invoke();
    }

    /// <summary>Remplace les lignes en gardant la vue (tri, regroupement), la sélection et le défilement.</summary>
    private void Remplacer(IReadOnlyList<T> liste)
    {
        var selection = _grille.SelectedItems.OfType<T>().Select(_cle).ToHashSet();
        var defilement = Defilement(_grille);
        var (haut, gauche) = defilement is null ? (0d, 0d) : (defilement.VerticalOffset, defilement.HorizontalOffset);
        // Pas de DeferRefresh ici : une ListCollectionView refuse que sa source change pendant un report.
        {
            Lignes.Clear();
            foreach (var l in liste) Lignes.Add(l);
        }
        if (selection.Count > 0)
        {
            var aRemettre = Lignes.Where(l => selection.Contains(_cle(l))).ToList();
            if (_grille.SelectionMode == DataGridSelectionMode.Single || aRemettre.Count == 1)
                _grille.SelectedItem = aRemettre.FirstOrDefault();
            else
                foreach (var l in aRemettre) _grille.SelectedItems.Add(l);
        }
        if (defilement is not null)
            _grille.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                defilement.ScrollToVerticalOffset(haut);
                defilement.ScrollToHorizontalOffset(gauche);
            });
    }

    private static ScrollViewer? Defilement(System.Windows.DependencyObject d)
    {
        if (d is ScrollViewer s) return s;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            if (Defilement(VisualTreeHelper.GetChild(d, i)) is { } trouve) return trouve;
        return null;
    }
}
