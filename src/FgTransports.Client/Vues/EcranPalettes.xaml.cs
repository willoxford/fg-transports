using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FgTransports.Client.Controles;
using FgTransports.Client.Services;
using FgTransports.Domaine.Securite;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>Palettes Europe : soldes par donneur d'ordre, historique, non apurées, saisie et récapitulatif.</summary>
public partial class EcranPalettes : UserControl
{
    private readonly Contexte? _ctx;
    private bool _pret;
    private readonly System.Windows.Threading.DispatcherTimer _attente = new() { Interval = TimeSpan.FromMilliseconds(600) };

    private EcranPalettes() { InitializeComponent(); }

    public EcranPalettes(Contexte ctx) : this()
    {
        _ctx = ctx;
        GrilleSoldes.Contexte = GrilleHistorique.Contexte = GrilleNonApurees.Contexte = ctx;
        BoutonSaisir.IsEnabled = BoutonRegul.IsEnabled = ctx.Droits.A(Droits.PalettesSaisir);
        _attente.Tick += async (_, _) => { _attente.Stop(); await ActualiserAsync(); };
        foreach (var t in new[] { "palettes_mouvements", "dossiers", "palettes_a_verifier" })
            ctx.AbonnerTable(t, _ => { if (_pret && IsVisible) { _attente.Stop(); _attente.Start(); } });
        Loaded += async (_, _) => { if (_pret) return; _pret = true; await ActualiserAsync(); };
    }

    private SoldePalettes? Selection => GrilleSoldes.SelectedItem as SoldePalettes;

    public async Task ActualiserAsync()
    {
        if (_ctx is null || !_pret) return;
        await Dialogues.EssayerAsync(async () =>
        {
            var garde = Selection?.TiersId;
            var soldes = await _ctx.Palettes.SoldesAsync();
            GrilleSoldes.ItemsSource = soldes;
            GrilleSoldes.SelectedItem = soldes.FirstOrDefault(s => s.TiersId == garde) ?? soldes.FirstOrDefault();
            GrilleNonApurees.ItemsSource = await _ctx.Palettes.NonApureesAsync();
            var aVerifier = await _ctx.Palettes.NombreAVerifierAsync();
            BoutonAVerifier.Content = $"À vérifier (CMR scannées) : {aVerifier}…";
            BoutonAVerifier.FontWeight = aVerifier > 0 ? FontWeights.Bold : FontWeights.Normal;
            ((TabItem)Vues.Items[1]).Header = $"Palettes non apurées ({((IReadOnlyCollection<PaletteNonApuree>)GrilleNonApurees.ItemsSource).Count})";
            await ChargerHistoriqueAsync();
        });
    }

    private async Task ChargerHistoriqueAsync()
    {
        if (_ctx is null) return;
        if (Selection is not { } s) { GrilleHistorique.ItemsSource = null; TitreHistorique.Text = "Historique des mouvements"; return; }
        TitreHistorique.Text = $"Historique de {s.Code} — solde : {s.Solde} ({s.SoldeTexte.ToLowerInvariant()})";
        GrilleHistorique.ItemsSource = (await _ctx.Palettes.HistoriqueAsync(s.TiersId)).Reverse().ToList();
    }

    private async void Soldes_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.OriginalSource != GrilleSoldes) return;
        await Dialogues.EssayerAsync(ChargerHistoriqueAsync);
    }

    private void Vues_SelectionChanged(object sender, SelectionChangedEventArgs e) { }

    private async void SaisirDossier_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var numero = FenetreSaisie.Demander(Window.GetWindow(this), "Palettes Europe", "Numéro du dossier dont vous avez la CMR signée :");
        if (string.IsNullOrWhiteSpace(numero)) return;
        long? id = null;
        await Dialogues.EssayerAsync(async () => id = await _ctx.Dossiers.IdParNumeroAsync(numero.Trim()));
        if (id is null) { Dialogues.Info($"Aucun dossier n° {numero.Trim()}."); return; }
        if (await FenetrePalettes.DossierAsync(_ctx, id.Value, numero.Trim(), Window.GetWindow(this))) await ActualiserAsync();
    }

    private async void Regularisation_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        if (await FenetrePalettes.RegularisationAsync(_ctx, Window.GetWindow(this), Selection?.TiersId)) await ActualiserAsync();
    }

    private async void Historique_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_ctx is null || GrilleHistorique.SelectedItem is not MouvementPalettes m) return;
        var ok = m.DossierId is { } d
            ? await FenetrePalettes.DossierAsync(_ctx, d, m.DossierNumero ?? "", Window.GetWindow(this))
            : await FenetrePalettes.RegularisationAsync(_ctx, Window.GetWindow(this), m.TiersId, m);
        if (ok) await ActualiserAsync();
    }

    private async void NonApurees_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_ctx is null || GrilleNonApurees.SelectedItem is not PaletteNonApuree p) return;
        if (await FenetrePalettes.DossierAsync(_ctx, p.DossierId, p.Numero, Window.GetWindow(this))) await ActualiserAsync();
    }

    /// <summary>Retour de debug n°33 : les palettes lues avec un doute sur les CMR scannées.</summary>
    private void AVerifier_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is not null) FenetrePalettesAVerifier.Ouvrir(_ctx, Window.GetWindow(this));
    }

    private void Recap_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        new FenetreRecapPalettes(_ctx, Selection?.TiersId) { Owner = Window.GetWindow(this) }.ShowDialog();
    }

    private async void Actualiser_Click(object sender, RoutedEventArgs e) => await ActualiserAsync();

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        var grille = Vues.SelectedIndex == 1 ? GrilleNonApurees : GrilleSoldes;
        await Dialogues.EssayerAsync(grille.ExporterExcelAsync);
    }
}
