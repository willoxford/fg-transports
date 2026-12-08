using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using FgTransports.Client.Services;
using FgTransports.Domaine.Securite;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>Un planning : les étapes à faire, avec le clic droit pour grouper, affecter, changer le statut.</summary>
public partial class ListePlanning : UserControl
{
    private readonly Contexte? _ctx;
    private readonly TypePlanning? _type;
    private readonly ObservableCollection<LignePlanning> _lignes = [];
    private readonly ICollectionView _vue;
    private IReadOnlyList<StatutListe> _statuts = [];
    public Func<FiltrePlanning>? Filtre { get; set; }
    public Func<string?>? TexteRecherche { get; set; }

    private ListePlanning()
    {
        InitializeComponent();
        _vue = CollectionViewSource.GetDefaultView(_lignes);
        Grille.ItemsSource = _vue;
    }

    public ListePlanning(Contexte ctx, TypePlanning type) : this()
    {
        _ctx = ctx;
        _type = type;
        Titre.Text = type.ToString();
        Grille.Contexte = ctx;
        Grille.NomDisposition = "planning";
        Grille.TitreExport = "Planning " + type.Code;
        var modif = ctx.Droits.A(Droits.GroupagesModifier);
        MenuCreer.IsEnabled = ctx.Droits.A(Droits.GroupagesCreer);
        MenuInserer.IsEnabled = MenuRetirer.IsEnabled = modif;
        MenuAffecter.IsEnabled = MenuDesaffecter.IsEnabled = modif || ctx.Droits.A(Droits.DossiersModifier);
        MenuStatut.IsEnabled = ctx.Droits.A(Droits.DossiersStatut);
        Loaded += async (_, _) => { await Grille.ChargerDispositionAsync(); _statuts = await ctx.Dossiers.StatutsAsync(); };
    }

    public async Task ChargerAsync()
    {
        if (_ctx is null || _type is null || Filtre is null) return;
        try
        {
            var f = Filtre() with { Plannings = [_type.Id] };
            var selection = Grille.SelectedItems.OfType<LignePlanning>().Select(l => l.EtapeId).ToHashSet();
            var lignes = await _ctx.Plannings.LignesAsync(f);
            _lignes.Clear();
            foreach (var l in lignes) _lignes.Add(l);
            FiltrerTexte();
            foreach (var l in _lignes.Where(l => selection.Contains(l.EtapeId))) Grille.SelectedItems.Add(l);
        }
        catch (Exception ex) { Dialogues.Erreur(ex); }
    }

    public void FiltrerTexte()
    {
        var mots = Domaine.Texte.Normalisation.Mots(TexteRecherche?.Invoke());
        _vue.Filter = mots.Count == 0 ? null : o =>
        {
            if (o is not LignePlanning l) return false;
            var t = Domaine.Texte.Normalisation.Comparable($"{l.Numero} {l.DoCode} {l.ExpNom} {l.ExpCp} {l.ExpVille} {l.DesCp} {l.DesVille} {l.Chauffeur} {l.Groupage} {l.RefEnlevement} {l.StatutLibelle}");
            return mots.All(m => t.Contains(m, StringComparison.Ordinal));
        };
        var v = _vue.Cast<LignePlanning>().ToList();
        Totaux.Text = string.Create(CultureInfo.CurrentCulture,
            $"{v.Count} ligne(s)  ·  Poids {v.Sum(x => x.PoidsKg ?? 0):N0} kg  ·  {v.Sum(x => x.Ml):N2} ml  ·  CA {v.Sum(x => x.TotalVente):N2} €");
    }

    private List<LignePlanning> Selection => Grille.SelectedItems.OfType<LignePlanning>().ToList();

    private void Menu_Opened(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var sel = Selection;
        MenuRetirer.IsEnabled = sel.Any(l => l.GroupageId is not null) && _ctx.Droits.A(Droits.GroupagesModifier);
        MenuOuvrirGroupage.IsEnabled = sel.Count == 1 && sel[0].GroupageId is not null;
        MenuStatut.Items.Clear();
        foreach (var s in _statuts.Where(s => s.Manuel))
        {
            var statut = s;
            var m = new MenuItem { Header = s.Libelle };
            m.Click += async (_, _) => await StatutAsync(statut);
            MenuStatut.Items.Add(m);
        }
        _ = RemplirInsererAsync();
    }

    private async Task RemplirInsererAsync()
    {
        if (_ctx is null) return;
        MenuInserer.Items.Clear();
        try
        {
            foreach (var g in await _ctx.Groupages.DerniersOuvertsAsync())
            {
                var groupage = g;
                var m = new MenuItem { Header = g.ToString() };
                m.Click += async (_, _) => await InsererAsync(groupage);
                MenuInserer.Items.Add(m);
            }
            if (MenuInserer.Items.Count == 0) MenuInserer.Items.Add(new MenuItem { Header = "(aucun groupage ouvert)", IsEnabled = false });
        }
        catch { }
    }

    private async void CreerGroupage_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var sel = Selection.Where(l => l.GroupageId is null).ToList();
        if (sel.Count == 0) { Dialogues.Info("Sélectionnez des lignes qui ne sont pas encore groupées (Ctrl+clic pour en prendre plusieurs)."); return; }
        var natures = sel.Select(l => l.Nature).Distinct().ToList();
        if (natures.Contains("TRACTION") && natures.Count > 1) { Dialogues.Erreur("Une traction ne se groupe pas avec des ramasses ou des livraisons."); return; }
        var nature = natures.Count == 1 ? natures[0] : "DISTRIBUTION";
        if (nature == "AFFRETEMENT") { Dialogues.Erreur("L'affrètement ne passe jamais par un groupage : affectez un sous-traitant (clic droit > Affecter)."); return; }
        var g = new FicheGroupage
        {
            Nature = nature,
            ChauffeurId = DepotPlannings.ChauffeurCommun(sel),   // pré-planning : chauffeur commun repris
            AgenceId = _type?.AgenceId ?? _ctx.Session.AgenceId,
            DateDepart = (sel.Min(l => l.DateEtape) ?? DateTime.Today).Date.AddHours(nature == "TRACTION" ? 20 : 7),
        };
        await Dialogues.EssayerAsync(async () =>
        {
            var cree = await _ctx.Groupages.CreerAsync(g, sel.Select(l => l.EtapeId).ToList());
            Notifications.Afficher($"Groupage {cree.Numero} créé avec {sel.Count} ligne(s).");
            FenetreGroupage.Ouvrir(_ctx, cree.Id, Window.GetWindow(this));
        });
    }

    private async Task InsererAsync(GroupageLigne g)
    {
        if (_ctx is null) return;
        var sel = Selection.Where(l => l.GroupageId is null).Select(l => l.EtapeId).ToList();
        if (sel.Count == 0) return;
        if (await Dialogues.EssayerAsync(() => _ctx.Groupages.InsererAsync(g.Id, sel)))
            Notifications.Afficher($"{sel.Count} ligne(s) ajoutée(s) au groupage {g.Numero}.");
    }

    private async void Retirer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var sel = Selection.Where(l => l.GroupageId is not null).Select(l => l.EtapeId).ToList();
        if (sel.Count == 0 || !Dialogues.Confirmer($"Retirer {sel.Count} ligne(s) de leur groupage ?")) return;
        await Dialogues.EssayerAsync(() => _ctx.Groupages.RetirerAsync(sel));
    }

    private async void Affecter_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || Selection.Count == 0) return;
        var tiers = FenetreChoixTiers.Choisir(_ctx, Window.GetWindow(this), "Affecter un chauffeur ou un sous-traitant",
            "Pré-planning : le chauffeur ou le sous-traitant s'inscrit dans « Enlèvement par » (ramasse) ou « Livraison par » (livraison).");
        if (tiers is null) return;
        if (await Dialogues.EssayerAsync(() => _ctx.Plannings.AffecterAsync(Selection, tiers.Id)))
            Notifications.Afficher($"{Selection.Count} ligne(s) affectée(s) à {tiers.Code}.");
    }

    private async void Desaffecter_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || Selection.Count == 0) return;
        await Dialogues.EssayerAsync(() => _ctx.Plannings.AffecterAsync(Selection, null));
    }

    private async Task StatutAsync(StatutListe s)
    {
        if (_ctx is null) return;
        var ids = Selection.Select(l => l.EtapeId).ToList();
        if (ids.Count == 0) return;
        if (await Dialogues.EssayerAsync(() => _ctx.Plannings.PoserStatutAsync(ids, s.Id)))
            Notifications.Afficher($"{ids.Count} ligne(s) en {s.Libelle}.");
    }

    private void OuvrirDossier_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is not null && Grille.SelectedItem is LignePlanning l) FenetreDossier.Ouvrir(_ctx, l.DossierId, Window.GetWindow(this));
    }

    private void OuvrirGroupage_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is not null && Grille.SelectedItem is LignePlanning { GroupageId: { } g }) FenetreGroupage.Ouvrir(_ctx, g, Window.GetWindow(this));
    }

    private async void Modele_Click(object sender, RoutedEventArgs e) => await Grille.EnregistrerDispositionAsync();

    private async void Export_Click(object sender, RoutedEventArgs e) => await Dialogues.EssayerAsync(Grille.ExporterExcelAsync);

    public async Task ExporterAsync() => await Dialogues.EssayerAsync(Grille.ExporterExcelAsync);

    private void Grille_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement { DataContext: LignePlanning }) OuvrirDossier_Click(sender, e);
    }

    private void Grille_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.F2 && Keyboard.Modifiers == ModifierKeys.None) { e.Handled = true; OuvrirDossier_Click(sender, e); }
    }
}
