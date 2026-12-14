using System.Windows;
using FgTransports.Client.Services;
using FgTransports.Domaine.Facturation;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>Noter à la main (ou retirer) une étape de recouvrement sur des factures : appel, huissier…</summary>
public partial class FenetreEtapeRecouvrement : Window
{
    private readonly Contexte? _ctx;
    private readonly IReadOnlyList<LigneSuiviFacture> _factures = [];

    private FenetreEtapeRecouvrement() { InitializeComponent(); }

    public FenetreEtapeRecouvrement(Contexte ctx, IReadOnlyList<LigneSuiviFacture> factures) : this()
    {
        _ctx = ctx;
        _factures = factures;
        Titre.Text = factures.Count == 1 ? $"Facture {factures[0].Numero} — {factures[0].TiersNom}" : $"{factures.Count} factures";
        Le.SelectedDate = DateTime.Today;
        Loaded += async (_, _) => await Dialogues.EssayerAsync(async () =>
        {
            var etapes = Recouvrement.Ordonner(await ctx.Facturation.EtapesRecouvrementAsync());
            Etapes.ItemsSource = etapes;
            // Par défaut : l'étape qui suit la plus avancée des factures choisies.
            var rang = factures.Select(f => f.DerniereEtape is { } d ? etapes.ToList().IndexOf(d) : -1).DefaultIfEmpty(-1).Max();
            Etapes.SelectedIndex = Math.Min(rang + 1, etapes.Count - 1);
        });
    }

    private EtapeRecouvrement? Choisie()
    {
        if (Etapes.SelectedItem is EtapeRecouvrement e) return e;
        Dialogues.Info("Choisissez l'étape.");
        return null;
    }

    private async void Noter_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || Choisie() is not { } etape) return;
        var le = Le.SelectedDate ?? DateTime.Today;
        if (le.Date > DateTime.Today) { Dialogues.Info("La date ne peut pas être dans le futur."); return; }
        if (await Dialogues.EssayerAsync(() => _ctx.Facturation.NoterRecouvrementAsync(_factures.Select(f => f.Id).ToList(), etape.Id, le)))
        {
            Notifications.Afficher($"« {etape.Libelle} » notée sur {_factures.Count} facture(s).");
            DialogResult = true;
        }
    }

    private async void Retirer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || Choisie() is not { } etape) return;
        if (!Dialogues.Confirmer($"Retirer l'étape « {etape.Libelle} » de {_factures.Count} facture(s) ?")) return;
        if (await Dialogues.EssayerAsync(() => _ctx.Facturation.RetirerRecouvrementAsync(_factures.Select(f => f.Id).ToList(), etape.Id)))
        {
            Notifications.Afficher($"« {etape.Libelle} » retirée.");
            DialogResult = true;
        }
    }
}
