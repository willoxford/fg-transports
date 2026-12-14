using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using FgTransports.Client.Services;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>Plannings : un ou plusieurs côte à côte. Chaque ligne est une étape d'un dossier.</summary>
public partial class EcranPlannings : UserControl
{
    private readonly Contexte? _ctx;
    private readonly List<(TypePlanning Type, CheckBox Case, ListePlanning Liste)> _plannings = [];
    private readonly DispatcherTimer _attente = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly DispatcherTimer _frappe = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private bool _pret;

    private EcranPlannings() { InitializeComponent(); }

    public EcranPlannings(Contexte ctx) : this()
    {
        _ctx = ctx;
        DateFiltre.SelectedDate = DateTime.Today.AddDays(1);
        _attente.Tick += async (_, _) => { _attente.Stop(); await ChargerAsync(); };
        _frappe.Tick += (_, _) => { _frappe.Stop(); foreach (var p in _plannings) p.Liste.FiltrerTexte(); };
        foreach (var t in new[] { "dossiers", "etapes", "groupages", "dossiers_archives" })
            ctx.AbonnerTable(t, ch => { if (IsVisible) Relancer(); });
        IsVisibleChanged += (_, _) => { if (IsVisible && _pret) Relancer(); };
        Loaded += async (_, _) =>
        {
            if (_pret) return;
            await Dialogues.EssayerAsync(async () =>
            {
                Sens.ItemsSource = (await ctx.Dossiers.SensAsync()).Prepend(new ElementCode { Id = 0, Libelle = "Tous" }).ToList();
                Sens.SelectedIndex = 0;
                var preferes = (await ctx.Systeme.LirePreferenceAsync("plannings.affiches"))?.Split(',').ToHashSet() ?? [];
                var ordre = (await ctx.Systeme.LirePreferenceAsync("plannings.ordre"))?.Split(',').ToList() ?? [];
                var types = (await ctx.Plannings.TypesAsync()).ToList();
                foreach (var t in FgTransports.Domaine.Systeme.OrdreAffichage.Trier(types, x => x.Code, ordre))
                {
                    var liste = new ListePlanning(ctx, t) { Filtre = Filtre, TexteRecherche = () => Recherche.Text };
                    var coche = preferes.Count == 0
                        ? t.AgenceId == ctx.Session.AgenceId && !t.Libelle.StartsWith("Traction", StringComparison.OrdinalIgnoreCase)
                        : preferes.Contains(t.Code);
                    var c = new CheckBox { Content = t.ToString(), IsChecked = coche };
                    c.Click += async (_, _) => { Disposer(); await MemoriserAsync(); await ChargerAsync(); };
                    ChoixPlannings.Items.Add(c);
                    BrancherGlisser(liste);
                    _plannings.Add((t, c, liste));
                }
                if (!_plannings.Any(p => p.Case.IsChecked == true) && _plannings.Count > 0) _plannings[0].Case.IsChecked = true;
            });
            _pret = true;
            Disposer();
            await ChargerAsync();
        };
    }

    private FiltrePlanning Filtre() => new(
        [],
        DateFiltre.SelectedDate,
        DateExacte.IsChecked == true,
        string.IsNullOrWhiteSpace(CpVille.Text) ? null : CpVille.Text.Trim(),
        string.IsNullOrWhiteSpace(Pays.Text) ? null : Pays.Text.Trim(),
        (Sens.SelectedItem as ElementCode)?.Id is > 0 and var s ? s : null);

    /// <summary>Les plannings cochés, côte à côte, chacun avec sa liste et ses totaux.</summary>
    private void Disposer()
    {
        Panneaux.Children.Clear();
        Panneaux.ColumnDefinitions.Clear();
        var affiches = _plannings.Where(p => p.Case.IsChecked == true).ToList();
        for (var i = 0; i < affiches.Count; i++)
        {
            Panneaux.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(affiches[i].Liste, i);
            Panneaux.Children.Add(affiches[i].Liste);
            affiches[i].Liste.BoutonGauche.IsEnabled = i > 0;
            affiches[i].Liste.BoutonDroite.IsEnabled = i < affiches.Count - 1;
        }
    }

    // ---- Glisser-déposer : changer la place d'un planning à l'écran ----

    private Point _depart;
    private bool _appui;

    private void BrancherGlisser(ListePlanning liste)
    {
        foreach (var poignee in new FrameworkElement[] { liste.Poignee, liste.Titre })
        {
            poignee.PreviewMouseLeftButtonDown += (_, e) => { _appui = true; _depart = e.GetPosition(this); };
            poignee.PreviewMouseLeftButtonUp += (_, _) => _appui = false;
            // Bouton relâché ailleurs, ou souris sortie en gardant le bouton : pas de glisser fantôme au passage suivant.
            poignee.MouseLeave += (_, e) => { if (e.LeftButton != MouseButtonState.Pressed) _appui = false; };
            poignee.PreviewMouseMove += (_, e) => { if (e.LeftButton != MouseButtonState.Pressed) _appui = false; };
            poignee.MouseMove += (_, e) =>
            {
                if (!_appui || e.LeftButton != MouseButtonState.Pressed) return;
                var v = e.GetPosition(this) - _depart;
                if (Math.Abs(v.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(v.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                _appui = false;
                liste.Opacity = 0.5;
                try { DragDrop.DoDragDrop(liste, new DataObject(typeof(ListePlanning), liste), DragDropEffects.Move); }
                finally { liste.Opacity = 1; foreach (var p in _plannings) p.Liste.Tag = null; Surligner(); }
            };
        }
        liste.AllowDrop = true;
        liste.DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetData(typeof(ListePlanning)) is ListePlanning l && l != liste ? DragDropEffects.Move : DragDropEffects.None;
            foreach (var p in _plannings) p.Liste.Tag = p.Liste == liste && e.Effects != DragDropEffects.None ? (object)true : null;
            Surligner();
            e.Handled = true;
        };
        liste.Drop += async (_, e) =>
        {
            if (e.Data.GetData(typeof(ListePlanning)) is not ListePlanning glisse || glisse == liste) return;
            await PlacerAsync(glisse, liste, e.GetPosition(liste).X > liste.ActualWidth / 2);
        };
        // Plus simple que le glisser-déposer : les flèches du titre décalent le planning d'un cran.
        liste.BoutonGauche.Click += async (_, _) => await DecalerAsync(liste, -1);
        liste.BoutonDroite.Click += async (_, _) => await DecalerAsync(liste, +1);
    }

    /// <summary>Décale un planning d'un cran parmi ceux affichés.</summary>
    private async Task DecalerAsync(ListePlanning liste, int sens)
    {
        var affiches = _plannings.Where(p => p.Case.IsChecked == true).Select(p => p.Liste).ToList();
        var i = affiches.IndexOf(liste);
        var j = i + sens;
        if (i < 0 || j < 0 || j >= affiches.Count) return;
        await PlacerAsync(liste, affiches[j], sens > 0);
    }

    /// <summary>Met <paramref name="deplace"/> juste avant (ou après) <paramref name="repere"/>, puis mémorise l'ordre.</summary>
    private async Task PlacerAsync(ListePlanning deplace, ListePlanning repere, bool apres)
    {
        var source = _plannings.FindIndex(p => p.Liste == deplace);
        var element = _plannings[source];
        _plannings.RemoveAt(source);
        var cible = _plannings.FindIndex(p => p.Liste == repere) + (apres ? 1 : 0);
        _plannings.Insert(cible, element);
        ChoixPlannings.Items.Clear();
        foreach (var p in _plannings) ChoixPlannings.Items.Add(p.Case);
        Disposer();
        await MemoriserAsync();
    }

    private void Surligner()
    {
        foreach (var p in _plannings)
            if (p.Liste.Content is Border b)
            {
                if (p.Liste.Tag is true) { b.BorderBrush = (System.Windows.Media.Brush)FindResource("Primaire"); b.BorderThickness = new Thickness(2); }
                else { b.ClearValue(Border.BorderBrushProperty); b.ClearValue(Border.BorderThicknessProperty); }
            }
    }

    private async Task MemoriserAsync()
    {
        if (_ctx is null) return;
        try { await _ctx.Systeme.EcrirePreferenceAsync("plannings.affiches", string.Join(",", _plannings.Where(p => p.Case.IsChecked == true).Select(p => p.Type.Code))); }
        catch { }
        try { await _ctx.Systeme.EcrirePreferenceAsync("plannings.ordre", string.Join(",", _plannings.Select(p => p.Type.Code))); }
        catch { }
    }

    /// <summary>Après « Paramétrer mon compte » : relit les plannings choisis et les affiche.</summary>
    public async Task RelireChoixAsync()
    {
        if (_ctx is null || !_pret) return;   // pas encore ouvert : il lira les choix à sa première ouverture
        try
        {
            var preferes = (await _ctx.Systeme.LirePreferenceAsync("plannings.affiches"))?.Split(',').ToHashSet() ?? [];
            if (preferes.Count == 0) return;
            foreach (var p in _plannings) p.Case.IsChecked = preferes.Contains(p.Type.Code);
            Disposer();
            await ChargerAsync();
        }
        catch { /* l'écran garde les choix affichés */ }
    }

    public async Task ChargerAsync()
    {
        if (!_pret) return;
        foreach (var p in _plannings.Where(p => p.Case.IsChecked == true)) await p.Liste.ChargerAsync();
    }

    private void Relancer() { _attente.Stop(); _attente.Start(); }

    private void Filtre_Changed(object? sender, EventArgs e) { if (_pret) Relancer(); }

    private void Champ_KeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) Relancer(); }

    private void Recherche_TextChanged(object sender, TextChangedEventArgs e) { _frappe.Stop(); _frappe.Start(); }

    private async void Actualiser_Click(object sender, RoutedEventArgs e) => await ChargerAsync();

    public async Task ExporterAsync()
    {
        var premier = _plannings.FirstOrDefault(p => p.Case.IsChecked == true);
        if (premier.Liste is not null) await premier.Liste.ExporterAsync();
    }
}
