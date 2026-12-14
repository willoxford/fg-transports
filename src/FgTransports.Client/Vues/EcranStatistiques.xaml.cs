using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FgTransports.Client.Controles;
using FgTransports.Client.Services;
using FgTransports.Domaine.Securite;
using FgTransports.Domaine.Statistiques;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>
/// Statistiques (lot 9) : CA et marge par client (avec le détail des dossiers), activité par jour, comparaison N / N-1.
/// Les achats et les marges ne s'affichent qu'avec le droit « statistiques.marges » : la base les masque de toute façon.
/// </summary>
public partial class EcranStatistiques : UserControl
{
    public sealed record Choix(long? Id, string Texte);
    private sealed record ChoixPeriode(PeriodeRapide? Periode, string Texte) { public override string ToString() => Texte; }

    public const int VueClients = 0, VueJours = 1, VueComparaison = 2, VueAdr = 3;

    private readonly Contexte? _ctx;
    private bool _pret, _voitMarges;
    private List<StatClient> _clients = [];
    private FiltreStatistiques? _filtreClients;
    private GrilleTableur? _derniereGrilleClients;

    private EcranStatistiques() { InitializeComponent(); }

    public EcranStatistiques(Contexte ctx) : this()
    {
        _ctx = ctx;
        GrilleClients.Contexte = GrilleDetail.Contexte = GrilleJours.Contexte = GrilleMois.Contexte = GrilleAdr.Contexte = ctx;
        // Un exploitant sans droit aux statistiques garde seulement le rapport ADR.
        if (!ctx.Droits.A(Droits.StatistiquesConsulter))
        {
            foreach (var o in Vues.Items.OfType<TabItem>().Where(o => o != OngletAdr)) o.Visibility = Visibility.Collapsed;
            Vues.SelectedItem = OngletAdr;
        }
        if (!ctx.Droits.A(Droits.StatistiquesAdr)) OngletAdr.Visibility = Visibility.Collapsed;
        GrilleClients.GotKeyboardFocus += (_, _) => _derniereGrilleClients = GrilleClients;
        GrilleDetail.GotKeyboardFocus += (_, _) => _derniereGrilleClients = GrilleDetail;
        var (du, au) = CalculsStatistiques.PeriodeParDefaut(DateTime.Today);
        Du.SelectedDate = du; Au.SelectedDate = au;
        PeriodesRapides.ItemsSource = new List<ChoixPeriode>
        {
            new(null, "Période rapide…"),
            new(PeriodeRapide.MoisEnCours, "Mois en cours"),
            new(PeriodeRapide.MoisPrecedent, "Mois précédent"),
            new(PeriodeRapide.TrimestreEnCours, "Trimestre en cours"),
            new(PeriodeRapide.AnneeEnCours, "Année en cours"),
            new(PeriodeRapide.AnneePrecedente, "Année précédente"),
        };
        PeriodesRapides.SelectedIndex = 0;
        Annee.ItemsSource = Enumerable.Range(DateTime.Today.Year - 15, 17).Reverse().ToList();
        Annee.SelectedItem = DateTime.Today.Year;
        Loaded += async (_, _) =>
        {
            if (_pret) return;
            await Dialogues.EssayerAsync(async () =>
            {
                _voitMarges = await ctx.Statistiques.VoitMargesAsync();
                foreach (var col in new DataGridColumn[] { ColAchatsClient, ColMargeClient, ColTauxClient, ColAchatsDetail, ColMargeDetail, ColTauxDetail,
                                                          ColAchatsJour, ColMargeJour, ColTauxJour, ColMargeN, ColTauxN, ColMargeN1, ColTauxN1 })
                    col.Visibility = _voitMarges ? Visibility.Visible : Visibility.Collapsed;
                Agence.ItemsSource = Liste("Toutes les agences", await ctx.Dossiers.AgencesAsync());
                Sens.ItemsSource = Liste("Tous les sens", await ctx.Dossiers.SensAsync());
                Service.ItemsSource = Liste("Tous les services", await ctx.Dossiers.ServicesAsync());
                Agence.SelectedIndex = Sens.SelectedIndex = Service.SelectedIndex = 0;
            });
            _pret = true;
            AdapterFiltres();
            await CalculerAsync();
        };
    }

    private static List<Choix> Liste(string tous, IEnumerable<ElementCode> elements)
        => [new Choix(null, tous), .. elements.Select(e => new Choix(e.Id, e.Libelle))];

    /// <summary>Affiche une des trois vues (depuis le menu Statistiques).</summary>
    public void Afficher(int vue) { if (Vues.Items[vue] is TabItem { Visibility: Visibility.Visible }) Vues.SelectedIndex = vue; }

    public async Task ActualiserAsync() => await CalculerAsync();

    private long? Id(ComboBox c) => (c.SelectedItem as Choix)?.Id;

    private void AdapterFiltres()
    {
        var comparaison = Vues.SelectedIndex == VueComparaison;
        var jours = Vues.SelectedIndex == VueJours;
        Regles.Visibility = Vues.SelectedIndex == VueAdr ? Visibility.Collapsed : Visibility.Visible;
        var v = (bool b) => b ? Visibility.Visible : Visibility.Collapsed;
        LibellePeriode.Visibility = Du.Visibility = LibelleAu.Visibility = Au.Visibility = PeriodesRapides.Visibility = v(!comparaison);
        LibelleAnnee.Visibility = Annee.Visibility = v(comparaison);
        LibelleSens.Visibility = Sens.Visibility = LibelleService.Visibility = Service.Visibility = v(jours);
    }

    private async void Vues_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.OriginalSource != Vues || !_pret) return;
        AdapterFiltres();
        await CalculerAsync();
    }

    private void PeriodeRapide_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (PeriodesRapides.SelectedItem is not ChoixPeriode { Periode: { } p }) return;
        var (du, au) = CalculsStatistiques.Periode(p, DateTime.Today);
        Du.SelectedDate = du; Au.SelectedDate = au;
        PeriodesRapides.SelectedIndex = 0;
    }

    private async void Calculer_Click(object sender, RoutedEventArgs e) => await CalculerAsync();

    private FiltreStatistiques? Filtre()
    {
        if (Du.SelectedDate is not { } du || Au.SelectedDate is not { } au) { Dialogues.Info("Choisissez les dates de début et de fin."); return null; }
        if (au < du) { Dialogues.Info("La date de fin doit suivre la date de début."); return null; }
        return new FiltreStatistiques(du, au, Id(Agence), Id(Sens), Id(Service));
    }

    private static string Euros(decimal m) => m.ToString("N2", CultureInfo.CurrentCulture) + " €";
    private static string Pct(decimal? p) => p is { } x ? x.ToString("0.0", CultureInfo.CurrentCulture) + " %" : "—";

    private async Task CalculerAsync()
    {
        if (_ctx is null || !_pret) return;
        await Dialogues.EssayerAsync(async () =>
        {
            Mouse.OverrideCursor = Cursors.Wait;
            try
            {
                switch (Vues.SelectedIndex)
                {
                    case VueClients: await CalculerClientsAsync(); break;
                    case VueJours: await CalculerJoursAsync(); break;
                    case VueComparaison: await CalculerComparaisonAsync(); break;
                    case VueAdr: await CalculerAdrAsync(); break;
                }
            }
            finally { Mouse.OverrideCursor = null; }
        });
    }

    private async Task CalculerClientsAsync()
    {
        if (Filtre() is not { } f) return;
        _filtreClients = f with { SensId = null, ServiceId = null };
        var garde = (GrilleClients.SelectedItem as StatClient)?.TiersId;
        _clients = [.. await _ctx!.Statistiques.ParClientAsync(_filtreClients)];
        AppliquerFiltreClient();
        GrilleClients.SelectedItem = _clients.FirstOrDefault(c => c.TiersId == garde && garde is not null);
        var ca = _clients.Sum(c => c.Ca);
        var resume = $"{_clients.Count} client(s) · {_clients.Sum(c => c.Dossiers)} dossier(s) dont {_clients.Sum(c => c.DossiersFoc)} FOC · CA {Euros(ca)}";
        if (_voitMarges)
        {
            var marge = _clients.Sum(c => c.Marge ?? 0);
            resume += $" · achats {Euros(_clients.Sum(c => c.Achats ?? 0))} · marge {Euros(marge)} ({Pct(CalculsStatistiques.TauxMarge(ca, marge))})";
        }
        Resume.Text = resume;
        if (GrilleClients.SelectedItem is null) { GrilleDetail.ItemsSource = null; TitreDetail.Text = "Dossiers du client : cliquez sur une ligne à gauche"; }
    }

    private void AppliquerFiltreClient()
    {
        var t = FiltreClient.Text.Trim();
        GrilleClients.ItemsSource = t == "" ? _clients
            : _clients.Where(c => $"{c.Code} {c.RaisonSociale}".Contains(t, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private void FiltreClient_Changed(object sender, TextChangedEventArgs e) => AppliquerFiltreClient();

    private async void Clients_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.OriginalSource != GrilleClients || _ctx is null || _filtreClients is null) return;
        if (GrilleClients.SelectedItem is not StatClient c) return;
        await Dialogues.EssayerAsync(async () =>
        {
            TitreDetail.Text = $"Dossiers de {(c.Code == "" ? "" : c.Code + " — ")}{c.RaisonSociale} du {_filtreClients.Du:dd/MM/yyyy} au {_filtreClients.Au:dd/MM/yyyy}";
            GrilleDetail.ItemsSource = await _ctx.Statistiques.DossiersClientAsync(c.TiersId, _filtreClients);
        });
    }

    private void Detail_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_ctx is not null && GrilleDetail.SelectedItem is StatDossier d) FenetreDossier.Ouvrir(_ctx, d.Id, Window.GetWindow(this));
    }

    private async Task CalculerJoursAsync()
    {
        if (Filtre() is not { } f) return;
        var jours = await _ctx!.Statistiques.ParJourAsync(f);
        GrilleJours.ItemsSource = jours;
        var ca = jours.Sum(j => j.Ca);
        var nbJours = jours.Count;
        var resume = $"{nbJours} jour(s) d'activité · {jours.Sum(j => j.Dossiers)} lot(s) · {jours.Sum(j => j.Quantite):0.##} colis · "
                     + $"{jours.Sum(j => j.PoidsKg):N0} kg · {jours.Sum(j => j.Ml):N2} ml · CA {Euros(ca)}";
        if (nbJours > 0) resume += $" · moyenne {Euros(Math.Round(ca / nbJours, 2))} par jour";
        if (_voitMarges)
        {
            var marge = jours.Sum(j => j.Marge ?? 0);
            resume += $" · marge {Euros(marge)} ({Pct(CalculsStatistiques.TauxMarge(ca, marge))})";
        }
        Resume.Text = resume;
    }

    private async Task CalculerComparaisonAsync()
    {
        var annee = Annee.SelectedItem as int? ?? DateTime.Today.Year;
        var mois = await _ctx!.Statistiques.ComparaisonAsync(annee, Id(Agence), DateTime.Today);
        GrilleMois.ItemsSource = mois;
        ColDossiersN.Header = $"Dossiers {annee}"; ColDossiersN1.Header = $"Dossiers {annee - 1}";
        ColCaN.Header = $"CA {annee}"; ColCaN1.Header = $"CA {annee - 1}";
        ColCumulN.Header = $"Cumul {annee}"; ColCumulN1.Header = $"Cumul {annee - 1}";
        ColMargeN.Header = $"Marge {annee}"; ColMargeN1.Header = $"Marge {annee - 1}";
        ColTauxN.Header = $"Marge % {annee}"; ColTauxN1.Header = $"Marge % {annee - 1}";
        var dernier = mois.LastOrDefault(m => !m.AVenir);
        Resume.Text = dernier is null
            ? $"{annee} n'a pas commencé."
            : $"Cumul à fin {dernier.Nom.ToLowerInvariant()} : {annee} = {Euros(dernier.CumulCaN ?? 0)} ({dernier.CumulDossiersN} dossiers), "
              + $"{annee - 1} = {Euros(dernier.CumulCaN1 ?? 0)} ({dernier.CumulDossiersN1} dossiers) · évolution {Pct(dernier.EvolutionCumul)}"
              + (dernier.Mois < 12 ? $" · année {annee - 1} complète : {Euros(mois.Sum(m => m.CaN1))}" : "");
    }

    private async Task CalculerAdrAsync()
    {
        if (Filtre() is not { } f) return;
        var lignes = await _ctx!.Statistiques.RapportAdrAsync(f.Du, f.Au, f.AgenceId);
        GrilleAdr.ItemsSource = lignes;
        var onu = lignes.Select(l => l.Onu).Where(o => o != "").Distinct().Count();
        Resume.Text = $"{lignes.Count} dossier(s) ADR du {f.Du:dd/MM/yyyy} au {f.Au:dd/MM/yyyy} · {onu} numéro(s) ONU différent(s)";
    }

    private void Adr_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_ctx is not null && GrilleAdr.SelectedItem is LigneRapportAdr l) FenetreDossier.Ouvrir(_ctx, l.Id, Window.GetWindow(this));
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        GrilleTableur g = Vues.SelectedIndex switch { VueJours => GrilleJours, VueComparaison => GrilleMois, VueAdr => GrilleAdr, _ => _derniereGrilleClients ?? GrilleClients };
        await Dialogues.EssayerAsync(g.ExporterExcelAsync);
    }
}
