using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using FgTransports.Client.Controles;
using FgTransports.Client.Services;
using FgTransports.Domaine.Facturation;
using FgTransports.Donnees.Depots;
using Microsoft.Win32;

namespace FgTransports.Client.Vues;

/// <summary>
/// Facture reçue d'un sous-traitant : numéro, date, montants, PDF, et les dossiers qu'elle couvre.
/// L'écart avec les prix d'achat (HT, au centime) s'affiche en direct.
/// </summary>
public partial class FenetreFactureFournisseur : Window
{
    public sealed class LigneCochee(LigneAchat l, bool coche) : INotifyPropertyChanged
    {
        public LigneAchat Ligne { get; } = l;
        public string Numero => Ligne.Numero;
        public DateTime? DateEnlevement => Ligne.DateEnlevement;
        public string Trajet => Ligne.Trajet;
        public decimal MontantAttendu => Ligne.MontantAttendu;
        private bool _coche = coche;
        public bool Coche { get => _coche; set { _coche = value; PropertyChanged?.Invoke(this, new(nameof(Coche))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private readonly Contexte? _ctx;
    private readonly long _tiersId;
    private readonly FactureFournisseur? _facture;
    private readonly HashSet<long> _preselection = [];
    private List<LigneCochee> _lignes = [];
    private string? _pdf;
    private string _regime = "FRANCE";
    private decimal? _tauxTva;
    private bool _tvaSaisie;
    private readonly AbandonSaisie _abandon;

    public long FactureId { get; private set; }

    private FenetreFactureFournisseur()
    {
        InitializeComponent();
        _abandon = new AbandonSaisie(this, () => string.Join("|", Numero.Text, DateFacture.SelectedDate, Echeance.SelectedDate, MontantHt.Text, MontantTva.Text,
            Commentaire.Text, _pdf, string.Join(",", _lignes.Where(l => l.Coche).Select(l => l.Ligne.DossierId))));
    }

    /// <summary>Nouvelle facture (PDF glissé éventuel, dossiers présélectionnés) ou modification d'une facture existante.</summary>
    public FenetreFactureFournisseur(Contexte ctx, long tiersId, string tiersLibelle, IEnumerable<long> dossiers, string? pdf, FactureFournisseur? facture = null) : this()
    {
        _ctx = ctx;
        _tiersId = tiersId;
        _facture = facture;
        _pdf = pdf;
        foreach (var d in dossiers) _preselection.Add(d);
        Titre.Text = (facture is null ? "Nouvelle facture de " : $"Facture {facture.Numero} de ") + tiersLibelle;
        if (facture is not null)
        {
            Numero.Text = facture.Numero;
            DateFacture.SelectedDate = facture.DateFacture;
            Echeance.SelectedDate = facture.DateEcheance;
            MontantHt.Text = facture.MontantHt.ToString("0.00", CultureInfo.CurrentCulture);
            MontantTva.Text = facture.MontantTva.ToString("0.00", CultureInfo.CurrentCulture);
            Commentaire.Text = facture.Commentaire ?? "";
            _tvaSaisie = true;
        }
        else DateFacture.SelectedDate = DateTime.Today;
        AfficherPdf();
        Loaded += async (_, _) =>
        {
            await ChargerAsync(ctx, tiersId, facture);
            _abandon.Memoriser();
        };
    }

    private async Task ChargerAsync(Contexte ctx, long tiersId, FactureFournisseur? facture) => await Dialogues.EssayerAsync(async () =>
    {
        _regime = await ctx.Fournisseurs.RegimeAsync(tiersId);
        _tauxTva = await ctx.Fournisseurs.TauxTvaAsync();
        TexteRegime.Text = RegleFacturation.LibelleRegime(_regime);
        var lignes = await ctx.Fournisseurs.LignesRattachablesAsync(tiersId, facture?.Id);
        _lignes = lignes.Select(l => new LigneCochee(l, _preselection.Contains(l.DossierId) || (facture is not null && l.FactureFournisseurId == facture.Id))).ToList();
        Lignes.ItemsSource = _lignes.OrderByDescending(l => l.Coche).ThenBy(l => l.DateEnlevement).ToList();
        if (facture is null)
        {
            Echeance.SelectedDate = DateTime.Today.AddDays(await ctx.Fournisseurs.DelaiJoursAsync());
            var attendu = _lignes.Where(l => l.Coche).Sum(l => l.MontantAttendu);
            if (attendu != 0) MontantHt.Text = attendu.ToString("0.00", CultureInfo.CurrentCulture);
            MontantHt.SelectAll();
        }
        if (facture is not null && facture.DocumentId is not null) TextePdf.Text = "PDF déjà joint (glissez-en un autre pour le remplacer)";
        MettreAJour();
        Numero.Focus();
    });

    private static decimal? Lire(string t)
        => decimal.TryParse(t.Trim().Replace('.', ',').Replace(" ", ""), NumberStyles.Number, CultureInfo.GetCultureInfo("fr-FR"), out var m) ? Math.Round(m, 2, MidpointRounding.AwayFromZero) : null;

    private void AfficherPdf()
    {
        TextePdf.Text = _pdf is null ? "Aucun : glissez le PDF de la facture sur cette fenêtre" : Path.GetFileName(_pdf);
        BoutonVoirPdf.IsEnabled = _pdf is not null || _facture?.DocumentId is not null;
    }

    private void MettreAJour()
    {
        var ht = Lire(MontantHt.Text);
        var tva = Lire(MontantTva.Text) ?? 0;
        Ttc.Text = ht is null ? "" : $"{ht + tva:N2} €";
        var attendu = _lignes.Where(l => l.Coche).Sum(l => l.MontantAttendu);
        if (ht is null) { Ecart.Text = $"Attendu : {attendu:N2} € HT"; return; }
        var ecart = ht.Value - attendu;
        Ecart.Text = ecart == 0 ? $"Conforme : {ht:N2} € HT = prix d'achat des dossiers cochés."
                                : $"Écart de {ecart:+0.00;-0.00} € : facture {ht:N2} € HT, prix d'achat {attendu:N2} € HT. La ligne sera signalée en « Écart ».";
        Ecart.Foreground = (System.Windows.Media.Brush)FindResource(ecart == 0 ? "Succes" : "Danger");
    }

    private void Montants_Changed(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded) return;
        if (sender == MontantTva) _tvaSaisie = MontantTva.IsKeyboardFocusWithin || _tvaSaisie;
        else if (!_tvaSaisie && Lire(MontantHt.Text) is { } ht)
            MontantTva.Text = RegleFournisseurs.TvaProposee(_regime, ht, _tauxTva)?.ToString("0.00", CultureInfo.CurrentCulture) ?? "";
        MettreAJour();
    }

    private void Coche_Click(object sender, RoutedEventArgs e) => MettreAJour();

    private async void DateFacture_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (_ctx is null || _facture is not null || !IsLoaded || DateFacture.SelectedDate is not { } d) return;
        Echeance.SelectedDate = d.AddDays(await _ctx.Fournisseurs.DelaiJoursAsync());
    }

    private void Fenetre_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = GlisserDeposer.ContientDesFichiers(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Fenetre_Drop(object sender, DragEventArgs e)
    {
        var f = GlisserDeposer.Fichiers(e.Data).FirstOrDefault();
        if (f is null) return;
        _pdf = f;
        AfficherPdf();
    }

    private void ChoisirPdf_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "PDF de la facture", Filter = "PDF (*.pdf)|*.pdf|Tous les fichiers|*.*" };
        if (dlg.ShowDialog(this) == true) { _pdf = dlg.FileName; AfficherPdf(); }
    }

    private async void VoirPdf_Click(object sender, RoutedEventArgs e)
    {
        if (_pdf is not null)
        {
            if (FgTransports.Domaine.Securite.FichiersJoints.EstExecutable(_pdf))
            { Dialogues.Info($"« {Path.GetFileName(_pdf)} » est un programme : par sécurité, il ne sera pas ouvert."); return; }
            Impression.Ouvrir(_pdf);
            return;
        }
        if (_ctx is null || _facture is null) return;
        await Dialogues.EssayerAsync(async () =>
        {
            if (await _ctx.Fournisseurs.DocumentAsync(_facture.Id) is { } doc) Impression.Ouvrir(await _ctx.Documents.CopieAOuvrirAsync(doc));
        });
    }

    private async void Enregistrer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var coches = _lignes.Where(l => l.Coche).Select(l => l.Ligne.DossierId).ToList();
        if (string.IsNullOrWhiteSpace(Numero.Text)) { Dialogues.Info("Indiquez le numéro de la facture."); return; }
        if (DateFacture.SelectedDate is not { } date) { Dialogues.Info("Indiquez la date de la facture."); return; }
        if (Lire(MontantHt.Text) is not { } ht) { Dialogues.Info("Indiquez le montant HT."); return; }
        if (coches.Count == 0) { Dialogues.Info("Cochez au moins un dossier."); return; }
        if (_regime == "FRANCE" && string.IsNullOrWhiteSpace(MontantTva.Text)) { Dialogues.Info("Indiquez le montant de TVA (0 s'il n'y en a pas)."); return; }
        var tva = Lire(MontantTva.Text) ?? 0;
        if (_pdf is null && _facture?.DocumentId is null && !Dialogues.Confirmer("Aucun PDF n'est joint. Enregistrer quand même ?")) return;
        if (await Dialogues.EssayerAsync(async () => FactureId = await _ctx.Fournisseurs.EnregistrerAsync(_facture?.Id, _facture?.Version, _tiersId,
                Numero.Text.Trim(), date, Echeance.SelectedDate, ht, tva, Commentaire.Text, coches, _pdf)))
            DialogResult = true;
    }
}
