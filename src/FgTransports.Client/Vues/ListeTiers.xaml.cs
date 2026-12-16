using Dapper;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using FgTransports.Client.Controles;
using FgTransports.Client.Services;
using FgTransports.Domaine.Securite;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>Liste des tiers : recherche instantanée, rôles, fiche, fusion, export.</summary>
public partial class ListeTiers : UserControl
{
    private readonly Contexte? _ctx;
    private readonly ObservableCollection<TiersLigne> _lignes = [];
    private readonly ICollectionView _vue;
    private readonly DispatcherTimer _frappe = new() { Interval = TimeSpan.FromMilliseconds(150) };

    private ListeTiers()
    {
        InitializeComponent();
        _vue = CollectionViewSource.GetDefaultView(_lignes);
        Grille.ItemsSource = _vue;
        _frappe.Tick += (_, _) => { _frappe.Stop(); Filtrer(); };
    }

    public ListeTiers(Contexte ctx) : this()
    {
        _ctx = ctx;
        Grille.Contexte = ctx;
        BoutonAjouter.IsEnabled = ctx.Droits.A(Droits.TiersCreer);
        BoutonDupliquer.IsEnabled = ctx.Droits.A(Droits.TiersCreer);
        BoutonNouveauDossier.Visibility = ctx.Droits.A(Droits.DossiersCreer) ? Visibility.Visible : Visibility.Collapsed;
        BoutonExport.IsEnabled = ctx.Droits.A(Droits.ExportExcel);
        BoutonFusionner.Visibility = ctx.Droits.A(Droits.TiersFusionner) ? Visibility.Visible : Visibility.Collapsed;
        MenuFusion.Visibility = BoutonDoublons.Visibility = BoutonFusionner.Visibility;
        BoutonSupprimer.Visibility = ctx.Droits.A(Droits.TiersSupprimer) ? Visibility.Visible : Visibility.Collapsed;
        MenuSupprimer.Visibility = BoutonSupprimer.Visibility;

        ctx.AbonnerTable("tiers", async changements => await AppliquerChangementsAsync(changements));
        Loaded += async (_, _) =>
        {
            if (_lignes.Count == 0)
            {
                await Grille.ChargerDispositionAsync();
                await ChargerAsync();
            }
        };
        InputBindings.Add(new KeyBinding(new CommandeSimple(() => Ajouter_Click(this, new RoutedEventArgs())), Key.Insert, ModifierKeys.None));
        InputBindings.Add(new KeyBinding(new CommandeSimple(() => Dupliquer_Click(this, new RoutedEventArgs())), Key.D, ModifierKeys.Control));
    }

    public void PlacerDansRecherche()
    {
        Recherche.Focus();
        Recherche.SelectAll();
    }

    public Task ActualiserAsync() => ChargerAsync();

    public void ExporterExcel() => Export_Click(this, new RoutedEventArgs());

    private async Task ChargerAsync()
    {
        if (_ctx is null) return;
        await Dialogues.EssayerAsync(async () =>
        {
            var selection = (Grille.SelectedItem as TiersLigne)?.Id;
            var liste = await _ctx.Tiers.ListerAsync(AfficherInactifs.IsChecked == true);
            _lignes.Clear();
            foreach (var l in liste) _lignes.Add(l);
            // Fiches non montées dans la liste (inactives, fusionnées) : dites en bas, pour ne jamais croire des tiers perdus.
            var (inactifs, fusionnes, dossiers) = await _ctx.Base.AvecConnexionAsync(c => c.QuerySingleAsync<(int, int, int)>(
                """
                select (count(*) filter (where not actif and fusionne_dans_id is null))::int,
                       (count(*) filter (where fusionne_dans_id is not null))::int,
                       (select count(*) from fg.dossiers)::int
                  from fg.tiers
                """));
            _horsListe = string.Join(" · ", new[]
            {
                AfficherInactifs.IsChecked == true || inactifs == 0 ? null : $"{inactifs:N0} inactif(s) non affiché(s)",
                fusionnes == 0 ? null : $"{fusionnes:N0} fusionné(s)",
                $"{dossiers:N0} dossier(s) dans la base",
            }.Where(x => x is not null));
            Filtrer();
            if (selection is not null) Selectionner(selection.Value);
        });
    }

    /// <summary>Un collègue (ou soi-même) a modifié des tiers : on met à jour seulement les lignes concernées.</summary>
    private async Task AppliquerChangementsAsync(IReadOnlyList<Donnees.Changement> changements)
    {
        if (_ctx is null) return;
        if (changements.Count > 30) { await ChargerAsync(); return; }
        try
        {
            foreach (var id in changements.Select(c => c.Id).OfType<long>().Distinct())
            {
                var existante = _lignes.FirstOrDefault(l => l.Id == id);
                var ligne = await _ctx.Tiers.LireLigneAsync(id);
                var visible = ligne is not null && (AfficherInactifs.IsChecked == true || (ligne.Actif && ligne.FusionneDansCode is null));
                if (existante is not null)
                {
                    var i = _lignes.IndexOf(existante);
                    if (visible) _lignes[i] = ligne!;
                    else _lignes.RemoveAt(i);
                }
                else if (visible) _lignes.Add(ligne!);
            }
            MettreAJourTotal();
        }
        catch { /* au pire, la liste sera à jour au prochain chargement */ }
    }

    private void Recherche_TextChanged(object sender, TextChangedEventArgs e)
    {
        _frappe.Stop();
        _frappe.Start();
    }

    private void Filtre_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded) Filtrer();
    }

    private async void Inactifs_Click(object sender, RoutedEventArgs e) => await ChargerAsync();

    private void Filtrer()
    {
        var role = FiltreRole.SelectedIndex;
        var mots = Domaine.Texte.Normalisation.Mots(Recherche.Text);
        _vue.Filter = o =>
        {
            if (o is not TiersLigne t) return false;
            var okRole = role switch
            {
                1 => t.EstDonneurOrdre, 2 => t.EstSousTraitant, 3 => t.EstChauffeur, 4 => t.EstCorrespondant, 5 => t.EstAgence, _ => true,
            };
            if (!okRole) return false;
            if (mots.Count == 0) return true;
            var texte = Domaine.Texte.Normalisation.Comparable(
                $"{t.Code} {t.RaisonSociale} {t.Adresse1} {t.CodePostal} {t.Ville} {t.PaysCode} {t.Telephone} {t.Email} {t.Siren} {t.TvaIntra}");
            return mots.All(m => texte.Contains(m, StringComparison.Ordinal));
        };
        MettreAJourTotal();
    }

    private string _horsListe = "";

    private void MettreAJourTotal()
    {
        var n = _vue.Cast<object>().Count();
        Total.Text = (n == _lignes.Count ? $"{n:N0} tiers" : $"{n:N0} tiers affichés sur {_lignes.Count:N0}")
                     + (_horsListe.Length == 0 ? "" : " — " + _horsListe);
    }

    private void Selectionner(long id)
    {
        var l = _lignes.FirstOrDefault(x => x.Id == id);
        if (l is null) return;
        Grille.SelectedItem = l;
        Grille.ScrollIntoView(l);
    }

    private TiersLigne? Courant => Grille.SelectedItem as TiersLigne;

    /// <summary>Retour de debug n°22 : créer un dossier depuis l'onglet Tiers (le donneur d'ordre sélectionné est repris).</summary>
    private void NouveauDossier_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || !_ctx.Droits.A(Droits.DossiersCreer)) return;
        FenetreDossier.Nouveau(_ctx, Window.GetWindow(this), donneurOrdreId: Courant is { EstDonneurOrdre: true, Bloque: false } t ? t.Id : null);
    }

    private void Grille_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement { DataContext: TiersLigne }) Modifier_Click(sender, e);
    }

    private void Grille_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.F2 or Key.Enter && Keyboard.Modifiers == ModifierKeys.None) { e.Handled = true; Modifier_Click(sender, e); }
        else if (e.Key == Key.Delete && BoutonSupprimer.Visibility == Visibility.Visible) { e.Handled = true; Supprimer_Click(sender, e); }
    }

    private void Ajouter_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || !_ctx.Droits.A(Droits.TiersCreer)) return;
        FenetreTiers.Ouvrir(_ctx, null, Window.GetWindow(this), id => Selectionner(id));
    }

    private void Modifier_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || Courant is null) return;
        FenetreTiers.Ouvrir(_ctx, Courant.Id, Window.GetWindow(this), id => Selectionner(id));
    }

    private void Dupliquer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || Courant is null || !_ctx.Droits.A(Droits.TiersCreer)) return;
        FenetreTiers.Dupliquer(_ctx, Courant.Id, Window.GetWindow(this), id => Selectionner(id));
    }

    private async void Export_Click(object sender, RoutedEventArgs e) => await Dialogues.EssayerAsync(Grille.ExporterExcelAsync);

    private void Fusionner_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || !_ctx.Droits.A(Droits.TiersFusionner)) return;
        var selection = Grille.SelectedItems.OfType<TiersLigne>().ToList();
        var f = new FenetreFusion(_ctx, selection.ElementAtOrDefault(0), selection.ElementAtOrDefault(1)) { Owner = Window.GetWindow(this) };
        if (f.ShowDialog() == true) _ = ChargerAsync();
    }

    private void Doublons_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || !_ctx.Droits.A(Droits.TiersFusionner)) return;
        new FenetreDoublonsTiers(_ctx) { Owner = Window.GetWindow(this) }.ShowDialog();
        _ = ChargerAsync();
    }

    private async void Supprimer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || Courant is not { } t || !_ctx.Droits.A(Droits.TiersSupprimer)) return;
        if (!Dialogues.Confirmer($"Supprimer définitivement le tiers {t.Code} — {t.RaisonSociale} ?\n\n" +
                                 "S'il est utilisé ailleurs, la suppression sera refusée : désactivez-le plutôt (case « Actif » de la fiche).",
                "Supprimer un tiers")) return;
        await Dialogues.EssayerAsync(async () =>
        {
            var fiche = await _ctx.Tiers.LireAsync(t.Id) ?? throw new Donnees.ErreurMetier("Ce tiers n'existe plus.");
            await _ctx.Tiers.SupprimerAsync(fiche.Id, fiche.Version);
            Notifications.Afficher($"Tiers {t.Code} supprimé.");
        });
    }

    private void Appeler_Click(object sender, RoutedEventArgs e) => _ = AppelerAsync(false);
    private void AppelerPortable_Click(object sender, RoutedEventArgs e) => _ = AppelerAsync(true);

    private async Task AppelerAsync(bool portable)
    {
        if (_ctx is null || Courant is not { } l) return;
        await Dialogues.EssayerAsync(async () =>
        {
            var t = await _ctx.Tiers.LireAsync(l.Id);
            await Services.Appel.AppelerAsync(_ctx, portable ? t?.Portable : t?.Telephone);
        });
    }
}

/// <summary>Commande qui exécute une action (pour les raccourcis clavier).</summary>
public sealed class CommandeSimple(Action action) : ICommand
{
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => action();

}
