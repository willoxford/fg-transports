using System.Windows;
using System.Windows.Controls;
using FgTransports.Client.Services;
using FgTransports.Domaine.Securite;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>Règlements clients (§15) : liste, et saisie avec pointage sur les factures (proposé sur les plus anciennes).</summary>
public partial class EcranReglements : UserControl
{
    private readonly Contexte? _ctx;
    private bool _pret;
    private readonly ListeEnDirect<LigneReglement> _liste;

    private EcranReglements()
    {
        InitializeComponent();
        _liste = new ListeEnDirect<LigneReglement>(Grille, r => r.Id, LireAsync, Filtrer) { Actif = () => _pret && IsVisible };
    }

    public EcranReglements(Contexte ctx) : this()
    {
        _ctx = ctx;
        Grille.Contexte = ctx;
        Du.SelectedDate = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-3);
        BoutonNouveau.IsEnabled = BoutonRembourser.IsEnabled = ctx.Droits.A(Droits.ReglementsSaisir);
        _liste.Abonner(ctx, "reglements");
        IsVisibleChanged += (_, _) => { if (_pret && IsVisible) _liste.Planifier(); };
        Loaded += async (_, _) => { if (_pret) return; await ActualiserAsync(); _pret = true; };
    }

    /// <summary>Rechargement demandé (bouton, filtre, retour d'une fenêtre) : une erreur s'affiche en fenêtre.</summary>
    public Task ActualiserAsync() => _liste.ChargerAsync();

    private async Task<IReadOnlyList<LigneReglement>> LireAsync()
        => _ctx is null ? [] : await _ctx.Facturation.ReglementsAsync(Du.SelectedDate);

    private void Filtrer()
    {
        var f = Filtre.Text.Trim();
        // Filtre sur la vue (et non nouvelle liste) : le tri choisi et la sélection restent.
        _liste.Vue.Filter = f == "" ? null : o => o is LigneReglement r && $"{r.TiersCode} {r.TiersNom} {r.Reference} {r.Factures}".Contains(f, StringComparison.OrdinalIgnoreCase);
        var liste = _liste.Vue.Cast<LigneReglement>().ToList();
        Resume.Text = $"{liste.Count} règlement(s), {liste.Sum(r => r.Montant):N2} €"
            + (liste.Any(r => r.Montant < 0) ? $" (dont remboursements : {liste.Where(r => r.Montant < 0).Sum(r => r.Montant):N2} €)" : "") + (liste.Any(r => r.NonAffecte != 0) ? $"   ·   Non affecté : {liste.Sum(r => r.NonAffecte):N2} €" : "");
    }

    private void Du_Changed(object sender, SelectionChangedEventArgs e) { if (_pret) _ = ActualiserAsync(); }
    private void Filtre_Changed(object sender, TextChangedEventArgs e) { if (_pret) Filtrer(); }

    private async void Rembourser_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        if (new FenetreReglement(_ctx, remboursement: true) { Owner = Window.GetWindow(this) }.ShowDialog() == true)
        {
            await ActualiserAsync();
            Notifications.Afficher("Remboursement enregistré.");
        }
    }

    private async void Nouveau_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        if (new FenetreReglement(_ctx) { Owner = Window.GetWindow(this) }.ShowDialog() == true)
        {
            await ActualiserAsync();
            Notifications.Afficher("Règlement enregistré.");
        }
    }

    private async void Actualiser_Click(object sender, RoutedEventArgs e) => await ActualiserAsync();
    private async void Export_Click(object sender, RoutedEventArgs e) => await Dialogues.EssayerAsync(Grille.ExporterExcelAsync);
}
