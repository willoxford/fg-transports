using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using FgTransports.Client.Services;
using FgTransports.Domaine.Securite;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>Liste G-ROUTE : les groupages (voyages).</summary>
public partial class ListeGroupages : UserControl
{
    private readonly Contexte? _ctx;
    private readonly ObservableCollection<GroupageLigne> _lignes = [];
    private readonly ICollectionView _vue;
    private readonly DispatcherTimer _attente = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private bool _pret;

    private ListeGroupages()
    {
        InitializeComponent();
        _vue = CollectionViewSource.GetDefaultView(_lignes);
        Grille.ItemsSource = _vue;
    }

    public ListeGroupages(Contexte ctx) : this()
    {
        _ctx = ctx;
        Grille.Contexte = ctx;
        BoutonNouveau.IsEnabled = ctx.Droits.A(Droits.GroupagesCreer);
        BoutonExport.IsEnabled = ctx.Droits.A(Droits.ExportExcel);
        _attente.Tick += async (_, _) => { _attente.Stop(); await ChargerAsync(); };
        foreach (var t in new[] { "groupages", "etapes" }) ctx.AbonnerTable(t, ch => { if (_pret && IsVisible) { _attente.Stop(); _attente.Start(); } });
        IsVisibleChanged += (_, _) => { if (_pret && IsVisible) { _attente.Stop(); _attente.Start(); } };
        Loaded += async (_, _) => { if (_pret) return; await Grille.ChargerDispositionAsync(); _pret = true; await ChargerAsync(); };
    }

    public Task ActualiserAsync() => ChargerAsync();
    public async void ExporterExcel() => await Dialogues.EssayerAsync(Grille.ExporterExcelAsync);

    private async Task ChargerAsync()
    {
        if (_ctx is null || !_pret) return;
        var auj = DateTime.Today;
        var lundi = auj.AddDays(-(((int)auj.DayOfWeek + 6) % 7));
        (DateTime? du, DateTime? au) = Periode.SelectedIndex switch
        {
            0 => (auj, auj),
            1 => (auj.AddDays(-1), auj),
            2 => (lundi, lundi.AddDays(6)),
            3 => (new DateTime(auj.Year, auj.Month, 1), new DateTime(auj.Year, auj.Month, 1).AddMonths(1).AddDays(-1)),
            _ => ((DateTime?)null, (DateTime?)null),
        };
        var nature = (Nature.SelectedItem as ComboBoxItem)?.Tag as string;
        await Dialogues.EssayerAsync(async () =>
        {
            var l = await _ctx.Groupages.ListerAsync(new FiltreGroupages(du, au, string.IsNullOrEmpty(nature) ? null : nature));
            // Pas de DeferRefresh ici : une ListCollectionView refuse que sa source change pendant un report.
            {
                _lignes.Clear();
                foreach (var g in l) _lignes.Add(g);
            }
            Filtrer();
        });
    }

    private void Filtrer()
    {
        var mots = Domaine.Texte.Normalisation.Mots(Recherche.Text);
        _vue.Filter = mots.Count == 0 ? null : o => o is GroupageLigne g &&
            mots.All(m => Domaine.Texte.Normalisation.Comparable($"{g.Numero} {g.Chauffeur} {g.ChauffeurNom} {g.Remorque} {g.Tracteur} {g.Reference} {g.Destinataire} {g.Expediteur}").Contains(m, StringComparison.Ordinal));
        var v = _vue.Cast<GroupageLigne>().ToList();
        Totaux.Text = string.Create(CultureInfo.CurrentCulture,
            $"{v.Count} groupage(s)  ·  {v.Sum(x => x.Lots)} lots  ·  {v.Sum(x => x.Poids):N0} kg  ·  {v.Sum(x => x.Ml):N2} ml  ·  CA {v.Sum(x => x.Ca):N2} €");
    }

    private void Recherche_TextChanged(object sender, TextChangedEventArgs e) => Filtrer();
    private void Filtre_Changed(object? sender, EventArgs e) { if (_pret) _ = ChargerAsync(); }

    private void Nouveau_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is not null) FenetreGroupage.Nouveau(_ctx, Window.GetWindow(this), (Nature.SelectedItem as ComboBoxItem)?.Tag as string is { Length: > 0 } n ? n : "RAMASSE");
    }

    private void Ouvrir_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is not null && Grille.SelectedItem is GroupageLigne g) FenetreGroupage.Ouvrir(_ctx, g.Id, Window.GetWindow(this));
    }

    private async void Export_Click(object sender, RoutedEventArgs e) => await Dialogues.EssayerAsync(Grille.ExporterExcelAsync);

    private void Grille_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement { DataContext: GroupageLigne }) Ouvrir_Click(sender, e);
    }

    private void Grille_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.F2) { e.Handled = true; Ouvrir_Click(sender, e); }
    }
}
