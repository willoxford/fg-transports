using System.Windows;
using FgTransports.Client.Services;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>Avoir total ou partiel (par dossier) sur une facture émise, avec motif obligatoire.</summary>
public partial class FenetreAvoir : Window
{
    private readonly Contexte? _ctx;
    private readonly LigneSuiviFacture? _facture;
    private IReadOnlyList<DossierFacture> _dossiers = [];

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
            _dossiers = await ctx.Facturation.DossiersAsync(f.Id);
            Dossiers.ItemsSource = _dossiers;
            MettreAJourTotal();
            Motif.Focus();
        });
    }

    private void MettreAJourTotal()
    {
        var c = _dossiers.Where(d => d.Coche).ToList();
        Total.Text = c.Count == _dossiers.Count ? $"Avoir total : {c.Sum(d => d.MontantHt):N2} € HT (TVA en plus selon la facture)"
                                                : $"Avoir partiel : {c.Count} dossier(s), {c.Sum(d => d.MontantHt):N2} € HT";
    }

    private void Coche_Click(object sender, RoutedEventArgs e) => MettreAJourTotal();

    private async void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || _facture is null) return;
        var coches = _dossiers.Where(d => d.Coche).Select(d => d.DossierId).ToList();
        if (coches.Count == 0) { Dialogues.Info("Cochez au moins un dossier."); return; }
        if (string.IsNullOrWhiteSpace(Motif.Text)) { Dialogues.Info("Indiquez le motif de l'avoir."); return; }
        if (DateAvoir.SelectedDate is not { } date) { Dialogues.Info("Indiquez la date de l'avoir."); return; }
        if (!Dialogues.Confirmer($"Émettre l'avoir sur la facture {_facture.Numero} ?\n\nIl ne pourra plus être modifié.")) return;
        if (await Dialogues.EssayerAsync(async () =>
            {
                var tous = coches.Count == _dossiers.Count;
                var id = await _ctx.Facturation.AvoirAsync(_facture.Id, tous ? null : coches, date, Motif.Text.Trim());
                NumeroAvoir = (await _ctx.Facturation.DocumentAsync(id)).Numero;
            }))
            DialogResult = true;
    }
}
