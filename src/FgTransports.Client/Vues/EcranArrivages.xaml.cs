using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using FgTransports.Client.Services;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>Arrivages du matin : les tractions arrivées à une agence, regroupées par semi.</summary>
public partial class EcranArrivages : UserControl
{
    private readonly Contexte? _ctx;
    private bool _pret;

    private EcranArrivages() { InitializeComponent(); }

    public EcranArrivages(Contexte ctx) : this()
    {
        _ctx = ctx;
        Grille.Contexte = ctx;
        Jour.SelectedDate = DateTime.Today;
        Loaded += async (_, _) =>
        {
            if (_pret) return;
            var agences = await ctx.Dossiers.AgencesAsync();
            Agence.ItemsSource = agences;
            Agence.SelectedItem = agences.FirstOrDefault(a => a.Id == ctx.Session.AgenceId) ?? agences.FirstOrDefault();
            _pret = true;
            await ChargerAsync();
        };
    }

    public async Task ChargerAsync()
    {
        if (_ctx is null || !_pret || Jour.SelectedDate is not { } jour) return;
        await Dialogues.EssayerAsync(async () =>
        {
            var lignes = await _ctx.Groupages.ArrivagesAsync((Agence.SelectedItem as ElementCode)?.Id, jour.AddHours(-12), jour.AddDays(1));
            var vue = new ListCollectionView(lignes.ToList());
            vue.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LigneArrivage.Semi)));
            Grille.ItemsSource = vue;
            if (Grille.GroupStyle.Count == 0) Grille.Regrouper(Grille.Columns[0]);
            Totaux.Text = string.Create(CultureInfo.CurrentCulture,
                $"{lignes.Select(l => l.Semi).Distinct().Count()} semi(s)  ·  {lignes.Count} lot(s)  ·  {lignes.Sum(l => l.PoidsKg ?? 0):N0} kg  ·  {lignes.Sum(l => l.Ml):N2} ml");
        });
    }

    private void Filtre_Changed(object? sender, EventArgs e) { if (_pret) _ = ChargerAsync(); }
    private async void Actualiser_Click(object sender, RoutedEventArgs e) => await ChargerAsync();
    private async void Export_Click(object sender, RoutedEventArgs e) => await Dialogues.EssayerAsync(Grille.ExporterExcelAsync);
}
