using System.Windows;
using FgTransports.Client.Services;
using FgTransports.Domaine.Securite;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>Factures émises pas encore envoyées : préparer les mails (facture + CMR selon la fiche du client) ou les marquer envoyées.</summary>
public partial class FenetreFacturesAEnvoyer : Window
{
    private readonly Contexte? _ctx;

    private FenetreFacturesAEnvoyer() { InitializeComponent(); }

    public FenetreFacturesAEnvoyer(Contexte ctx) : this()
    {
        _ctx = ctx;
        Grille.Contexte = ctx;
        BoutonMail.IsEnabled = BoutonEnvoyee.IsEnabled = ctx.Droits.A(Droits.FacturesSuivre);
        Loaded += async (_, _) => { await Grille.ChargerDispositionAsync(); await ChargerAsync(); };
    }

    private async Task ChargerAsync() => await Dialogues.EssayerAsync(async () =>
    {
        if (_ctx is null) return;
        Grille.ItemsSource = await _ctx.Facturation.AEnvoyerAsync();
    });

    private List<LigneSuiviFacture> Selection()
    {
        var s = Grille.SelectedItems.OfType<LigneSuiviFacture>().ToList();
        if (s.Count == 0) Dialogues.Info("Choisissez une ou plusieurs factures dans la liste.");
        return s;
    }

    private async void Visualiser_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || Grille.SelectedItem is not LigneSuiviFacture f) { Dialogues.Info("Choisissez une facture dans la liste."); return; }
        await Dialogues.EssayerAsync(() => EnvoiFactures.VisualiserAsync(_ctx, f));
    }

    private async void Mail_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var sel = Selection();
        if (sel.Count == 0) return;
        var sansAdresse = sel.Where(f => f.Envoi.AdresseFacture is null).Select(f => f.TiersCode).Distinct().ToList();
        if (sansAdresse.Count > 0 && !Dialogues.Confirmer($"Pas d'e-mail sur la fiche de : {string.Join(", ", sansAdresse)}.\n\nPréparer quand même les mails (adresse à saisir dans Outlook) ?")) return;
        await Dialogues.EssayerAsync(async () =>
        {
            var n = await EnvoiFactures.PreparerMailsAsync(_ctx, sel);
            Notifications.Afficher($"{n} brouillon(s) préparé(s) dans Outlook.");
            await ChargerAsync();
        });
    }

    private async void MarquerEnvoyee_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var sel = Selection();
        if (sel.Count == 0 || !Dialogues.Confirmer($"Marquer {sel.Count} facture(s) comme envoyée(s) autrement (courrier, plateforme…) ?")) return;
        if (await Dialogues.EssayerAsync(() => _ctx.Facturation.NoterSuiviAsync(sel.Select(f => f.Id).ToList(), "ENVOI")))
        {
            Notifications.Afficher($"{sel.Count} facture(s) marquée(s) envoyée(s).");
            await ChargerAsync();
        }
    }
}
