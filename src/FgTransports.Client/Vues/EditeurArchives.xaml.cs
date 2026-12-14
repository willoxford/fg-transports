using System.Windows;
using System.Windows.Controls;
using FgTransports.Client.Services;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>Paramètres > Dossiers archivés : désarchiver (retour de test n°9).</summary>
public partial class EditeurArchives : UserControl
{
    private readonly Contexte? _ctx;
    private readonly System.Windows.Threading.DispatcherTimer _frappe = new() { Interval = TimeSpan.FromMilliseconds(350) };

    private EditeurArchives() { InitializeComponent(); }

    public EditeurArchives(Contexte ctx) : this()
    {
        _ctx = ctx;
        _frappe.Tick += async (_, _) => { _frappe.Stop(); await ChargerAsync(); };
        Loaded += async (_, _) => await ChargerAsync();
    }

    private async Task ChargerAsync()
    {
        if (_ctx is null) return;
        await Dialogues.EssayerAsync(async () =>
        {
            var lignes = await _ctx.Dossiers.ArchivesAsync(Recherche.Text);
            Grille.ItemsSource = lignes;
            Compteur.Text = lignes.Count == 0 ? "Aucun dossier archivé." : $"{lignes.Count} dossier(s) archivé(s)" + (lignes.Count >= 2000 ? " (les 2 000 derniers : affinez la recherche)" : "");
        });
    }

    private void Recherche_TextChanged(object sender, TextChangedEventArgs e) { _frappe.Stop(); _frappe.Start(); }

    private async void Desarchiver_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var sel = Grille.SelectedItems.OfType<DossierLigne>().ToList();
        if (sel.Count == 0) { Dialogues.Info("Sélectionnez les dossiers à remettre dans les plannings."); return; }
        var quoi = sel.Count == 1 ? $"le dossier {sel[0].Numero}" : $"les {sel.Count} dossiers sélectionnés";
        if (!Dialogues.Confirmer($"Désarchiver {quoi} ?\n\nIls reviendront dans les plannings.", "Désarchiver des dossiers")) return;
        var n = 0;
        if (!await Dialogues.EssayerAsync(async () => n = await _ctx.Dossiers.DesarchiverAsync(sel.Select(d => d.Id)))) return;
        Notifications.Afficher($"{n} dossier(s) désarchivé(s) : de retour dans les plannings.");
        await ChargerAsync();
    }
}
