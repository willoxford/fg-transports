using System.ComponentModel;
using System.Windows;
using FgTransports.Client.Services;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>
/// Avoir sur une facture émise, avec motif obligatoire : facture entière, dossiers entiers ou seulement certaines lignes
/// (retour de debug n°31). Les lignes déjà créditées sont grisées.
/// </summary>
public partial class FenetreAvoir : Window
{
    /// <summary>Un dossier de la facture (ou les lignes sans dossier) et ses lignes.</summary>
    public sealed class GroupeAvoir : INotifyPropertyChanged
    {
        public required string Titre { get; init; }
        public required IReadOnlyList<LigneFacturePourAvoir> Lignes { get; init; }
        public decimal MontantHt => Lignes.Sum(l => l.MontantHt);
        public bool Cochable => Lignes.Any(l => l.Cochable);
        /// <summary>Coché quand toutes ses lignes encore créditables sont cochées.</summary>
        public bool Coche
        {
            get => Cochable && Lignes.Where(l => l.Cochable).All(l => l.Coche);
            set { foreach (var l in Lignes.Where(l => l.Cochable)) l.Coche = value; Changer(); }
        }
        public void Changer() => PropertyChanged?.Invoke(this, new(nameof(Coche)));
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private readonly Contexte? _ctx;
    private readonly LigneSuiviFacture? _facture;
    private List<GroupeAvoir> _groupes = [];

    public string NumeroAvoir { get; private set; } = "";

    private FenetreAvoir() { InitializeComponent(); }

    public FenetreAvoir(Contexte ctx, LigneSuiviFacture f) : this()
    {
        _ctx = ctx;
        _facture = f;
        Titre.Text = $"Avoir sur la facture {f.Numero} du {f.DateFacture:dd/MM/yyyy} — {f.TiersCode} {f.TiersNom} ({f.TotalTtc:N2} € TTC)";
        DateAvoir.SelectedDate = DateTime.Today;
        Loaded += async (_, _) => await Dialogues.EssayerAsync(async () =>
        {
            var lignes = await ctx.Facturation.LignesPourAvoirAsync(f.Id);
            foreach (var l in lignes) l.Coche = l.Cochable;   // par défaut : tout ce qui reste
            _groupes = lignes.GroupBy(l => l.Dossier)
                .Select(g => new GroupeAvoir { Titre = g.Key, Lignes = g.ToList() }).ToList();
            Dossiers.ItemsSource = _groupes;
            MettreAJourTotal();
            Motif.Focus();
        });
    }

    private IEnumerable<LigneFacturePourAvoir> Cochees => _groupes.SelectMany(g => g.Lignes).Where(l => l.Coche);

    private void MettreAJourTotal()
    {
        var c = Cochees.ToList();
        var reste = _groupes.SelectMany(g => g.Lignes).Count(l => l.Cochable);
        Total.Text = c.Count == 0 ? "Rien de coché."
            : c.Count == reste ? $"Avoir sur tout ce qui reste : {c.Sum(l => l.MontantHt):N2} € HT (TVA en plus selon la facture)"
            : $"Avoir partiel : {c.Count} ligne(s), {c.Sum(l => l.MontantHt):N2} € HT (TVA en plus selon la facture)";
    }

    private void CocheDossier_Click(object sender, RoutedEventArgs e) => MettreAJourTotal();

    private void CocheLigne_Click(object sender, RoutedEventArgs e)
    {
        foreach (var g in _groupes) g.Changer();
        MettreAJourTotal();
    }

    private void Cocher(bool valeur)
    {
        foreach (var g in _groupes) g.Coche = valeur;
        MettreAJourTotal();
    }

    private void ToutCocher_Click(object sender, RoutedEventArgs e) => Cocher(true);
    private void ToutDecocher_Click(object sender, RoutedEventArgs e) => Cocher(false);

    private async void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || _facture is null) return;
        var lignes = Cochees.ToList();
        if (lignes.Count == 0) { Dialogues.Info("Cochez au moins une ligne ou un dossier."); return; }
        if (string.IsNullOrWhiteSpace(Motif.Text)) { Dialogues.Info("Indiquez le motif de l'avoir."); return; }
        if (DateAvoir.SelectedDate is not { } date) { Dialogues.Info("Indiquez la date de l'avoir."); return; }
        // Dossiers qui resteront facturés en partie : on le dit avant d'émettre.
        var partiels = _groupes.Where(g => g.Lignes.Any(l => l.DossierId is not null)
                                           && g.Lignes.Any(l => l.Coche) && g.Lignes.Any(l => l.Cochable && !l.Coche))
                               .Select(g => g.Titre).ToList();
        var message = $"Émettre l'avoir sur la facture {_facture.Numero} ({lignes.Sum(l => l.MontantHt):N2} € HT) ?\n\nIl ne pourra plus être modifié.";
        if (partiels.Count > 0)
            message += $"\n\nCrédit partiel : {string.Join(", ", partiels)} reste(nt) facturé(s) (seules les lignes cochées sont annulées).";
        if (!Dialogues.Confirmer(message)) return;
        if (await Dialogues.EssayerAsync(async () =>
            {
                var id = await _ctx.Facturation.AvoirLignesAsync(_facture.Id, lignes.Select(l => l.Id).ToList(), date, Motif.Text.Trim());
                NumeroAvoir = (await _ctx.Facturation.DocumentAsync(id)).Numero;
            }))
            DialogResult = true;
    }
}
