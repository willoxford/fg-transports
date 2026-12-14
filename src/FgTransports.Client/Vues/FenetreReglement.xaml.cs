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
    public sealed class LignePointage(LigneSuiviFacture f, bool remboursement) : INotifyPropertyChanged
    {
        public LigneSuiviFacture Facture { get; } = f;
        public string Numero => Facture.Numero;
        public DateTime DateFacture => Facture.DateFacture;
        public string Echeance => Facture.EcheanceTexte;
        public decimal Ttc => Facture.TotalTtc;
        /// <summary>Reste dû, ou (remboursement) ce qui est à rendre au client, en positif.</summary>
        public decimal Reste => remboursement ? -Facture.Reste : Facture.Reste;
        private decimal _affecte;
        public decimal Affecte { get => _affecte; set { _affecte = value; PropertyChanged?.Invoke(this, new(nameof(Affecte))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public sealed record ClientOuvert(long Id, string Affichage)
    {
        public override string ToString() => Affichage;
    }

    private readonly Contexte? _ctx;
    private readonly bool _remboursement;
    private IReadOnlyList<LigneSuiviFacture> _ouvertes = [];
    private List<LignePointage> _lignes = [];
    private readonly AbandonSaisie _abandon;

    private FenetreReglement()
    {
        InitializeComponent();
        _abandon = new AbandonSaisie(this, () => string.Join("|", Client.Text, DateReglement.SelectedDate, (Mode.SelectedItem as ElementCode)?.Id, Montant.Text,
            Reference.Text, Commentaire.Text, string.Join(",", _lignes.Select(l => $"{l.Facture.Id}:{l.Affecte}"))));
    }

    /// <param name="remboursement">Vrai : remboursement au client du trop-payé laissé par un avoir (argent qui sort).</param>
    public FenetreReglement(Contexte ctx, bool remboursement = false) : this()
    {
        _ctx = ctx;
        _remboursement = remboursement;
        DateReglement.SelectedDate = DateTime.Today;
        if (remboursement)
        {
            Title = "Rembourser un avoir au client";
            LibelleMontant.Text = "Montant remboursé";
            TitrePointage.Text = "Factures dont l'avoir est remboursé (colonne « Affecté » modifiable)";
            ColonneReste.Header = "À rembourser";
            BoutonRepartir.Content = "Répartir";
        }
        Loaded += async (_, _) =>
        {
            await ChargerAsync(ctx, remboursement);
            _abandon.Memoriser();
        };
    }

    private async Task ChargerAsync(Contexte ctx, bool remboursement) => await Dialogues.EssayerAsync(async () =>
    {
        _ouvertes = (await ctx.Facturation.SuiviAsync(seulementNonReglees: true)).Where(f => remboursement ? f.Reste < 0 : f.Reste != 0).ToList();
        if (remboursement && _ouvertes.Count == 0)
            Dialogues.Info("Aucune facture n'a d'avoir à rembourser : rien à saisir.");
        Client.ItemsSource = _ouvertes.GroupBy(f => f.TiersId)
            .Select(g => new ClientOuvert(g.Key, remboursement
                ? $"{g.First().TiersCode} — {g.First().TiersNom}   ({-g.Sum(f => f.Reste):N2} € à rembourser)"
                : $"{g.First().TiersCode} — {g.First().TiersNom}   ({g.Sum(f => f.Reste):N2} € dus)"))
            .OrderBy(c => c.Affichage).ToList();
        var modes = await ctx.Listes.ModesReglementAsync();
        Mode.ItemsSource = modes;
        Mode.SelectedItem = modes.FirstOrDefault(m => m.Code.Contains("VIR", StringComparison.OrdinalIgnoreCase)) ?? modes.FirstOrDefault();
        Client.Focus();
    });

    private decimal? LireMontant()
        => decimal.TryParse(Montant.Text.Trim().Replace('.', ',').Replace(" ", ""), NumberStyles.Number, CultureInfo.GetCultureInfo("fr-FR"), out var m) ? Math.Round(m, 2, MidpointRounding.AwayFromZero) : null;

    private void Client_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Client.SelectedItem is not ClientOuvert c) { Pointage.ItemsSource = null; return; }
        _lignes = _ouvertes.Where(f => f.TiersId == c.Id).OrderBy(f => f.DateFacture).ThenBy(f => f.Numero).Select(f => new LignePointage(f, _remboursement)).ToList();
        Pointage.ItemsSource = _lignes;
        Repartir();
    }

    private void Repartir()
    {
        foreach (var l in _lignes) l.Affecte = 0;
        if (_remboursement && LireMontant() is { } r)
        {
            foreach (var l in _lignes)
            {
                if (r <= 0) break;
                l.Affecte = Math.Min(r, l.Reste);
                r -= l.Affecte;
            }
        }
        else if (LireMontant() is { } m)
            foreach (var (id, montant) in DepotFacturation.RepartirSurLesPlusAnciennes(m, _lignes.Select(l => l.Facture)))
                _lignes.First(l => l.Facture.Id == id).Affecte = montant;
        MettreAJourEcart();
    }

    private void MettreAJourEcart()
    {
        var m = LireMontant() ?? 0;
        var affecte = _lignes.Sum(l => l.Affecte);
        Ecart.Text = m == affecte ? $"Montant entièrement affecté ({affecte:N2} €)."
                   : _remboursement ? $"Le remboursement doit être entièrement pointé : écart de {m - affecte:N2} €."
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
        if (LireMontant() is not { } m || m <= 0) { Dialogues.Info(_remboursement ? "Indiquez le montant remboursé." : "Indiquez le montant reçu."); return; }
        if (DateReglement.SelectedDate is not { } date) { Dialogues.Info("Indiquez la date du règlement."); return; }
        var aff = _lignes.Where(l => l.Affecte != 0).Select(l => (l.Facture.Id, l.Affecte)).ToList();
        var trop = _lignes.FirstOrDefault(l => l.Affecte > l.Reste);
        if (trop is not null) { Dialogues.Info($"La facture {trop.Numero} reçoit plus que son reste ({trop.Reste:N2} €)."); return; }
        if (_remboursement)
        {
            if (aff.Sum(a => a.Affecte) != m) { Dialogues.Info("Pointez tout le remboursement sur les factures concernées."); return; }
            if (await Dialogues.EssayerAsync(() => _ctx.Facturation.EnregistrerRemboursementAsync(c.Id, date, (Mode.SelectedItem as ElementCode)?.Id, m,
                    NullSiVide(Reference.Text), NullSiVide(Commentaire.Text), aff)))
                DialogResult = true;
            return;
        }
        if (aff.Sum(a => a.Affecte) > m) { Dialogues.Info("Le total affecté dépasse le montant reçu."); return; }
        if (await Dialogues.EssayerAsync(() => _ctx.Facturation.EnregistrerReglementAsync(c.Id, date, (Mode.SelectedItem as ElementCode)?.Id, m,
                NullSiVide(Reference.Text), NullSiVide(Commentaire.Text), aff)))
            DialogResult = true;
    }

    private static string? NullSiVide(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
