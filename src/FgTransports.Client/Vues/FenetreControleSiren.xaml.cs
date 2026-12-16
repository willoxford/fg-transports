using System.Windows;
using System.Windows.Input;
using FgTransports.Client.Services;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>Nouveauté Winfret V.6 n°06 : liste des SIREN manquants ou faux, pour préparer la facture électronique.</summary>
public partial class FenetreControleSiren : Window
{
    private readonly Contexte? _ctx;

    private FenetreControleSiren() { InitializeComponent(); }

    public FenetreControleSiren(Contexte ctx) : this()
    {
        _ctx = ctx;
        Loaded += async (_, _) => await ChargerAsync();
    }

    private async Task ChargerAsync()
    {
        if (_ctx is null) return;
        await Dialogues.EssayerAsync(async () =>
        {
            var l = await _ctx.Tiers.AnomaliesSirenAsync();
            Grille.ItemsSource = l;
            Resume.Text = l.Count == 0 ? "Aucune anomalie : tous les clients et sous-traitants sont prêts." : $"{l.Count} tiers à corriger";
        });
    }

    private async void Actualiser_Click(object sender, RoutedEventArgs e) => await ChargerAsync();
    private async void Recharger() => await ChargerAsync();

    private void Grille_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_ctx is null || Grille.SelectedItem is not AnomalieSiren a) return;
        FenetreTiers.Ouvrir(_ctx, a.Id, this, _ => Recharger());
    }
}
