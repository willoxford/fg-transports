using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using FgTransports.Client.Services;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>
/// Saisie d'un règlement client : montant, mode, et pointage sur les factures ouvertes du client
/// (proposé automatiquement sur les plus anciennes, modifiable ligne par ligne).
/// </summary>
public partial class FenetreReglement : Window
{
    public sealed class LignePointage(LigneSuiviFacture f) : INotifyPropertyChanged
    {
        public LigneSuiviFacture Facture { get; } = f;
        public string Numero => Facture.Numero;
        public DateTime DateFacture => Facture.DateFacture;
        public string Echeance => Facture.EcheanceTexte;
        public decimal Ttc => Facture.TotalTtc;
        public decimal Reste => Facture.Reste;
        private decimal _affecte;
        public decimal Affecte { get => _affecte; set { _affecte = value; PropertyChanged?.Invoke(this, new(nameof(Affecte))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public sealed record ClientOuvert(long Id, string Affichage)
    {
        public override string ToString() => Affichage;
    }

    private readonly Contexte? _ctx;
    private IReadOnlyList<LigneSuiviFacture> _ouvertes = [];
    private List<LignePointage> _lignes = [];

    private FenetreReglement() { InitializeComponent(); }

    public FenetreReglement(Contexte ctx) : this()
    {
        _ctx = ctx;
        DateReglement.SelectedDate = DateTime.Today;
        Loaded += async (_, _) => await Dialogues.EssayerAsync(async () =>
        {
            _ouvertes = (await ctx.Facturation.SuiviAsync(seulementNonReglees: true)).Where(f => f.Reste != 0).ToList();
            Client.ItemsSource = _ouvertes.GroupBy(f => f.TiersId)
                .Select(g => new ClientOuvert(g.Key, $"{g.First().TiersCode} — {g.First().TiersNom}   ({g.Sum(f => f.Reste):N2} € dus)"))
                .OrderBy(c => c.Affichage).ToList();
            var modes = await ctx.Listes.ModesReglementAsync();
            Mode.ItemsSource = modes;
            Mode.SelectedItem = modes.FirstOrDefault(m => m.Code.Contains("VIR", StringComparison.OrdinalIgnoreCase)) ?? modes.FirstOrDefault();
            Client.Focus();
        });
    }

    private decimal? LireMontant()
        => decimal.TryParse(Montant.Text.Trim().Replace('.', ',').Replace(" ", ""), NumberStyles.Number, CultureInfo.GetCultureInfo("fr-FR"), out var m) ? Math.Round(m, 2) : null;

    private void Client_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Client.SelectedItem is not ClientOuvert c) { Pointage.ItemsSource = null; return; }
        _lignes = _ouvertes.Where(f => f.TiersId == c.Id).OrderBy(f => f.DateFacture).ThenBy(f => f.Numero).Select(f => new LignePointage(f)).ToList();
        Pointage.ItemsSource = _lignes;
        Repartir();
    }

    private void Repartir()
    {
        foreach (var l in _lignes) l.Affecte = 0;
        if (LireMontant() is { } m)
            foreach (var (id, montant) in DepotFacturation.RepartirSurLesPlusAnciennes(m, _lignes.Select(l => l.Facture)))
                _lignes.First(l => l.Facture.Id == id).Affecte = montant;
        MettreAJourEcart();
    }

    private void MettreAJourEcart()
    {
        var m = LireMontant() ?? 0;
        var affecte = _lignes.Sum(l => l.Affecte);
        Ecart.Text = m == affecte ? $"Montant entièrement affecté ({affecte:N2} €)."
                   : affecte < m ? $"Reste non affecté : {m - affecte:N2} € (il restera disponible sur le règlement : avance ou trop-perçu)."
                   : $"Attention : {affecte - m:N2} € affectés en trop.";
        Ecart.Foreground = (System.Windows.Media.Brush)FindResource(affecte > m ? "Danger" : "Primaire");
    }

    private void Montant_Changed(object sender, TextChangedEventArgs e) { if (IsLoaded) Repartir(); }
    private void Repartir_Click(object sender, RoutedEventArgs e) => Repartir();

    private void Pointage_CellEditEnding(object? sender, DataGridCellEditEndingEventArgs e)
        => Dispatcher.BeginInvoke(MettreAJourEcart);

    private async void Enregistrer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        Pointage.CommitEdit(DataGridEditingUnit.Row, true);
        if (Client.SelectedItem is not ClientOuvert c) { Dialogues.Info("Choisissez le client."); return; }
        if (LireMontant() is not { } m || m <= 0) { Dialogues.Info("Indiquez le montant reçu."); return; }
        if (DateReglement.SelectedDate is not { } date) { Dialogues.Info("Indiquez la date du règlement."); return; }
        var aff = _lignes.Where(l => l.Affecte != 0).Select(l => (l.Facture.Id, l.Affecte)).ToList();
        if (aff.Sum(a => a.Affecte) > m) { Dialogues.Info("Le total affecté dépasse le montant reçu."); return; }
        var trop = _lignes.FirstOrDefault(l => l.Affecte > l.Reste);
        if (trop is not null) { Dialogues.Info($"La facture {trop.Numero} reçoit plus que son reste dû ({trop.Reste:N2} €)."); return; }
        if (await Dialogues.EssayerAsync(() => _ctx.Facturation.EnregistrerReglementAsync(c.Id, date, (Mode.SelectedItem as ElementCode)?.Id, m,
                NullSiVide(Reference.Text), NullSiVide(Commentaire.Text), aff)))
            DialogResult = true;
    }

    private static string? NullSiVide(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
