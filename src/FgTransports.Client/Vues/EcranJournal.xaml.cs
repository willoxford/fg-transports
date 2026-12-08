using System.Text.Json;
using System.Windows.Controls;
using System.Windows.Threading;
using FgTransports.Client.Services;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>Journal d'audit : qui a créé, modifié ou supprimé quoi, et quand. Consultation seule.</summary>
public partial class EcranJournal : UserControl
{
    private readonly Contexte? _ctx;
    private readonly DispatcherTimer _attente = new() { Interval = TimeSpan.FromMilliseconds(400) };

    private EcranJournal() { InitializeComponent(); }

    public EcranJournal(Contexte ctx) : this()
    {
        _ctx = ctx;
        Grille.Contexte = ctx;
        Du.SelectedDate = DateTime.Today.AddDays(-7);
        _attente.Tick += async (_, _) => { _attente.Stop(); await ChargerAsync(); };
        Loaded += async (_, _) => { await Grille.ChargerDispositionAsync(); await ChargerAsync(); };
    }

    private void Filtre_Changed(object? sender, EventArgs e)
    {
        if (_ctx is null) return;
        _attente.Stop();
        _attente.Start();
    }

    public Task ActualiserAsync() => ChargerAsync();

    public async void ExporterExcel() => await Dialogues.EssayerAsync(Grille.ExporterExcelAsync);

    private async Task ChargerAsync()
    {
        if (_ctx is null) return;
        await Dialogues.EssayerAsync(async () =>
        {
            var f = new FiltreJournal(
                Du.SelectedDate?.ToUniversalTime(),
                Au.SelectedDate?.AddDays(1).ToUniversalTime(),
                string.IsNullOrWhiteSpace(Utilisateur.Text) ? null : Utilisateur.Text.Trim() + "%",
                (Objet.SelectedItem as ComboBoxItem)?.Tag as string is { Length: > 0 } o ? o : null,
                null,
                string.IsNullOrWhiteSpace(Texte.Text) ? null : Texte.Text.Trim());
            var lignes = await _ctx.Systeme.JournalAsync(f);
            Grille.ItemsSource = lignes;
            Total.Text = lignes.Count >= f.Limite ? $"{lignes.Count} lignes (les plus récentes ; affinez les filtres)" : $"{lignes.Count} lignes";
        });
    }

    private void Grille_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Grille.SelectedItem is not LigneJournal l) { Detail.Text = ""; return; }
        var detail = l.Details;
        if (detail is not null)
        {
            try { detail = JsonSerializer.Serialize(JsonDocument.Parse(detail), new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }); }
            catch { }
        }
        Detail.Text = $"{l.HorodatageLocal:dd/MM/yyyy HH:mm:ss} — {l.UtilisateurLogin} — {l.Operation} {l.ObjetType} n° {l.ObjetId}\n{l.Resume}\n{detail}";
    }
}
