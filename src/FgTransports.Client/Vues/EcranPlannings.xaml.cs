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
        foreach (var t in new[] { "dossiers", "etapes", "groupages" })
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
                foreach (var t in await ctx.Plannings.TypesAsync())
                {
                    var liste = new ListePlanning(ctx, t) { Filtre = Filtre, TexteRecherche = () => Recherche.Text };
                    var coche = preferes.Count == 0
                        ? t.AgenceId == ctx.Session.AgenceId && !t.Libelle.StartsWith("Traction", StringComparison.OrdinalIgnoreCase)
                        : preferes.Contains(t.Code);
                    var c = new CheckBox { Content = t.ToString(), IsChecked = coche };
                    c.Click += async (_, _) => { Disposer(); await MemoriserAsync(); await ChargerAsync(); };
                    ChoixPlannings.Items.Add(c);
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
        (Sens.SelectedItem as ElementCode)?.Id is > 0 and var s ? s : null,
        AGrouper.IsChecked == true);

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
        }
    }

    private async Task MemoriserAsync()
    {
        if (_ctx is null) return;
        try { await _ctx.Systeme.EcrirePreferenceAsync("plannings.affiches", string.Join(",", _plannings.Where(p => p.Case.IsChecked == true).Select(p => p.Type.Code))); }
        catch { }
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
