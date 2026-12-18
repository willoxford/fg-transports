using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FgTransports.Client.Services;
using FgTransports.Domaine.Facturation;
using FgTransports.Domaine.Securite;
using FgTransports.Donnees.Depots;
using Microsoft.Win32;

namespace FgTransports.Client.Vues;

/// <summary>
/// Suivi des factures (§15) : état en couleur (à échéance, en retard, relancée, réglée…), PDF tel qu'émis,
/// mails, avoirs, relances et export comptable EBP.
/// </summary>
public partial class EcranSuiviFactures : UserControl
{
    private readonly Contexte? _ctx;
    private bool _pret;
    private readonly ListeEnDirect<LigneSuiviFacture> _liste;

    private EcranSuiviFactures()
    {
        InitializeComponent();
        // Audit n°7 : le compteur « Relances » suit aussi les mises à jour en direct (relances faites sur un autre poste).
        _liste = new ListeEnDirect<LigneSuiviFacture>(Grille, f => f.Id, LireAsync, () => { Filtrer(); _ = CompterRelancesAsync(); }) { Actif = () => _pret && IsVisible };
    }

    public EcranSuiviFactures(Contexte ctx) : this()
    {
        _ctx = ctx;
        Grille.Contexte = ctx;
        Du.SelectedDate = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-3);
        BoutonMail.IsEnabled = BoutonEnvoyee.IsEnabled = BoutonRelances.IsEnabled = BoutonEtape.IsEnabled = ctx.Droits.A(Droits.FacturesSuivre);
        BoutonAvoir.IsEnabled = ctx.Droits.A(Droits.FacturesAvoir);
        BoutonExport.IsEnabled = ctx.Droits.A(Droits.FacturesExporter);
        _liste.Abonner(ctx, "factures", "reglements_affectations", "factures_recouvrement");
        IsVisibleChanged += (_, _) => { if (_pret && IsVisible) _liste.Planifier(); };
        Loaded += async (_, _) =>
        {
            if (_pret) return;
            await ColonnesEtapesAsync();
            await ActualiserAsync();
            _pret = true;
            // n°29 : bouton visible pour l'administrateur tant que la phase de test le permet.
            try
            {
                if (ctx.Droits.EstAdministrateur && await ctx.Facturation.SuppressionTestPermiseAsync())
                    BoutonSupprimerTest.Visibility = Visibility.Visible;
            }
            catch { /* réglage illisible : pas de bouton */ }
        };
    }

    /// <summary>Une colonne par étape de recouvrement active (relance 1, mise en demeure, huissier…), dans l'ordre réglé.</summary>
    private async Task ColonnesEtapesAsync() => await Dialogues.EssayerAsync(async () =>
    {
        if (_ctx is null) return;
        var avant = Grille.Columns.FirstOrDefault(c => (c.SortMemberPath ?? "") == "ExporteeLe");
        var position = avant is null ? Grille.Columns.Count : Grille.Columns.IndexOf(avant);
        foreach (var e in Recouvrement.Ordonner(await _ctx.Facturation.EtapesRecouvrementAsync()))
            Grille.Columns.Insert(position++, new DataGridTextColumn
            {
                Header = e.Libelle,
                Width = new DataGridLength(Math.Max(78, e.Libelle.Length * 7.5)),
                CanUserSort = false,
                Binding = new System.Windows.Data.Binding($"DatesEtapes[{e.Id}]") { StringFormat = "dd/MM/yyyy" },
            });
        await Grille.ChargerDispositionAsync();
    });
    /// <summary>Rechargement demandé (bouton, filtres, retour d'une fenêtre) : une erreur s'affiche en fenêtre.</summary>
    public async Task ActualiserAsync()
    {
        await _liste.ChargerAsync();   // le compteur des relances est recalculé après chaque chargement
    }

    /// <summary>
    /// Retour de debug n°28 : le bouton affiche combien de relances sont à faire aujourd'hui
    /// (« Relances : 0 », ou le nombre avec « n'oubliez pas ! » sur fond orange).
    /// </summary>
    private async Task CompterRelancesAsync()
    {
        if (_ctx is null || !_ctx.Droits.A(Droits.FacturesSuivre)) return;
        try
        {
            var n = (await _ctx.Facturation.RelancesAsync(DateTime.Today)).Count;
            BoutonRelances.Content = n == 0 ? "Relances : 0" : $"Relances : {n} — n'oubliez pas !";
            if (n > 0)
            {
                BoutonRelances.Background = (System.Windows.Media.Brush)FindResource("FondAlerte");
                BoutonRelances.Foreground = (System.Windows.Media.Brush)FindResource("Alerte");
                BoutonRelances.FontWeight = FontWeights.SemiBold;
            }
            else
            {
                BoutonRelances.ClearValue(BackgroundProperty);
                BoutonRelances.ClearValue(ForegroundProperty);
                BoutonRelances.ClearValue(FontWeightProperty);
            }
        }
        catch
        {
            BoutonRelances.Content = "Relances…";
            BoutonRelances.ClearValue(BackgroundProperty);
            BoutonRelances.ClearValue(ForegroundProperty);
            BoutonRelances.ClearValue(FontWeightProperty);
        }
    }

    private async Task<IReadOnlyList<LigneSuiviFacture>> LireAsync()
        => _ctx is null ? [] : await _ctx.Facturation.SuiviAsync(Du.SelectedDate, Au.SelectedDate, null, NonReglees.IsChecked == true);

    private void Filtrer()
    {
        var f = Filtre.Text.Trim();
        // Filtre sur la vue (et non nouvelle liste) : le tri choisi et la sélection restent.
        _liste.Vue.Filter = f == "" ? null : o => o is LigneSuiviFacture x && $"{x.Numero} {x.TiersCode} {x.TiersNom}".Contains(f, StringComparison.OrdinalIgnoreCase);
        var liste = _liste.Vue.Cast<LigneSuiviFacture>().ToList();
        var factures = liste.Where(x => !x.EstAvoir).ToList();
        Resume.Text = $"{factures.Count} facture(s), {liste.Count - factures.Count} avoir(s)   ·   Total TTC {liste.Sum(x => x.TotalTtc):N2} €"
                      + $"   ·   Reste dû {liste.Sum(x => x.Reste):N2} €"
                      + $"   ·   En retard : {factures.Count(x => x.Reste > 0 && x.DateEcheance < DateTime.Today)}";
    }

    private void Filtre_Changed(object sender, EventArgs e) { if (_pret) _ = ActualiserAsync(); }
    private void FiltreTexte_Changed(object sender, TextChangedEventArgs e) { if (_pret) Filtrer(); }

    private List<LigneSuiviFacture> Selection => Grille.SelectedItems.OfType<LigneSuiviFacture>().ToList();

    private LigneSuiviFacture? Une()
    {
        if (Grille.SelectedItem is LigneSuiviFacture f) return f;
        Dialogues.Info("Choisissez une facture dans la liste.");
        return null;
    }

    private async void Visualiser_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || Une() is not { } f) return;
        await Dialogues.EssayerAsync(() => EnvoiFactures.VisualiserAsync(_ctx, f));
    }

    private async void Grille_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Seulement sur une ligne : pas sur un en-tête de colonne ni sur la barre de défilement.
        if (e.OriginalSource is FrameworkElement { DataContext: LigneSuiviFacture f }) await VisualiserAsync(f);
    }

    private async void Grille_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && Grille.SelectedItem is LigneSuiviFacture f) { e.Handled = true; await VisualiserAsync(f); }
    }

    private async Task VisualiserAsync(LigneSuiviFacture f)
    {
        if (_ctx is not null) await Dialogues.EssayerAsync(() => EnvoiFactures.VisualiserAsync(_ctx, f));
    }

    private async void Mail_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var sel = Selection;
        if (sel.Count == 0) { Dialogues.Info("Choisissez la ou les factures à envoyer."); return; }
        var deja = sel.Count(f => f.EnvoyeeLe is not null);
        if (deja > 0 && !Dialogues.Confirmer($"{deja} facture(s) ont déjà été envoyée(s). Préparer quand même le mail ?")) return;
        await Dialogues.EssayerAsync(async () =>
        {
            var n = await EnvoiFactures.PreparerMailsAsync(_ctx, sel);
            if (n > 0) Notifications.Afficher($"{n} brouillon(s) préparé(s) dans Outlook.");
            await ActualiserAsync();
        });
    }

    private async void MarquerEnvoyee_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var sel = Selection;
        if (sel.Count == 0) { Dialogues.Info("Choisissez la ou les factures envoyées autrement (courrier…)."); return; }
        if (await Dialogues.EssayerAsync(async () => { await _ctx.Facturation.NoterSuiviAsync(sel.Select(f => f.Id).ToList(), "ENVOI"); await ActualiserAsync(); }))
            Notifications.Afficher($"{sel.Count} facture(s) marquée(s) envoyée(s).");
    }

    private async void Avoir_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || Une() is not { } f) return;
        if (f.EstAvoir) { Dialogues.Info("On ne fait pas d'avoir sur un avoir."); return; }
        var fen = new FenetreAvoir(_ctx, f) { Owner = Window.GetWindow(this) };
        if (fen.ShowDialog() == true)
        {
            await ActualiserAsync();
            Notifications.Afficher($"Avoir {fen.NumeroAvoir} émis. Les dossiers entièrement crédités sont de nouveau « à facturer ».");
        }
    }

    /// <summary>Retour de debug n°29 : suppression d'une facture par l'administrateur, pendant la phase de test seulement.</summary>
    private async void SupprimerTest_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || Une() is not { } f) return;
        if (!Dialogues.Confirmer($"PHASE DE TEST — supprimer définitivement {(f.EstAvoir ? "l'avoir" : "la facture")} {f.Numero} ({f.TiersCode}) ?\n\n" +
                                 (f.EstAvoir ? "Ses dossiers reviennent sur la facture d'origine (facturés). "
                                             : "Ses dossiers redeviennent « à facturer ». ") +
                                 "Seule la dernière facture (ou le dernier avoir) émise peut être supprimée : son numéro sera repris par la prochaine, la numérotation reste sans trou. "
                                 + "La suppression est notée dans le journal.\n\n" +
                                 "Une fois le logiciel en service sur le serveur, ce bouton n'existe plus : on fera un avoir.")) return;
        string? numero = null;
        if (await Dialogues.EssayerAsync(async () => numero = await _ctx.Facturation.SupprimerFactureTestAsync(f.Id)))
        {
            await ActualiserAsync();
            Notifications.Afficher(f.EstAvoir ? $"Avoir {numero} supprimé. Ses dossiers sont de nouveau facturés sur la facture d'origine."
                                              : $"{numero} supprimée. Ses dossiers sont de nouveau dans « À facturer ».");
        }
    }

    private void Relances_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        new FenetreRelances(_ctx) { Owner = Window.GetWindow(this) }.ShowDialog();
        _ = ActualiserAsync();
    }

    private async void Etape_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var sel = Selection.Where(f => !f.EstAvoir).ToList();
        if (sel.Count == 0) { Dialogues.Info("Choisissez la ou les factures concernées."); return; }
        if (new FenetreEtapeRecouvrement(_ctx, sel) { Owner = Window.GetWindow(this) }.ShowDialog() == true) await ActualiserAsync();
    }

    private async void ExportEbp_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var debut = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-1);
        var du = Du.SelectedDate ?? debut;
        var au = Au.SelectedDate ?? DateTime.Today;
        var choix = Dialogues.Choisir($"Exporter vers EBP les factures du {du:dd/MM/yyyy} au {au:dd/MM/yyyy} (période des filtres ci-dessus) ?\n\n"
                                      + "Oui : seulement celles qui n'ont pas encore été exportées.\nNon : toutes, y compris celles déjà exportées (pour refaire un fichier).",
            "Export comptable");
        if (choix is null) return;
        await Dialogues.EssayerAsync(async () =>
        {
            // Version 1.60.0 : « seulement les nouvelles » réserve les factures d'abord (jamais deux fois dans EBP, même si
            // deux postes exportent en même temps) ; si le fichier n'est pas enregistré, elles redeviennent « à exporter ».
            var export = choix == true
                ? await _ctx.Facturation.ReserverExportEbpAsync(du, au)
                : await ExporterToutAsync(du, au);
            if (export.Factures.Count == 0) { Dialogues.Info("Aucune facture à exporter sur cette période."); return; }
            var enregistre = false;
            string? fichier = null;
            try
            {
                var dlg = new SaveFileDialog
                {
                    Title = "Enregistrer le fichier pour EBP",
                    FileName = $"Ventes {du:yyyy-MM-dd} au {au:yyyy-MM-dd}.csv",
                    Filter = "Fichier CSV (*.csv)|*.csv",
                };
                if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                await File.WriteAllTextAsync(dlg.FileName, export.Contenu, Encoding.GetEncoding(1252)); // encodage Windows attendu par EBP
                enregistre = true;
                fichier = dlg.FileName;
            }
            finally
            {
                if (!enregistre && export.ReserveeLe is { } le)
                {
                    try { await _ctx.Facturation.AnnulerExportEbpAsync(export.Factures, le); }
                    catch (Exception ex)
                    {
                        Dialogues.Erreur($"Le fichier n'a pas été enregistré, et {export.Factures.Count} facture(s) n'ont pas pu être remises « à exporter » "
                                         + $"({Dialogues.Texte(ex)}).\n\nRefaites l'export de cette période en répondant « Non : toutes » pour les retrouver.");
                    }
                }
            }
            if (export.ReserveeLe is null) await _ctx.Facturation.NoterSuiviAsync(export.Factures, "EXPORT");
            await ActualiserAsync();
            Dialogues.Info($"{export.Factures.Count} facture(s) exportée(s) ({export.NbEcritures} écritures) dans :\n{fichier}\n\nÀ importer dans EBP (journal des ventes).");
        });
    }

    private async Task<ExportEbpReserve> ExporterToutAsync(DateTime du, DateTime au)
    {
        var (contenu, ids, nb) = await _ctx!.Facturation.ExportEbpAsync(du, au, true);
        return new ExportEbpReserve(contenu, ids, nb, null);
    }

    private async void Actualiser_Click(object sender, RoutedEventArgs e) => await ActualiserAsync();
    private async void Export_Click(object sender, RoutedEventArgs e) => await Dialogues.EssayerAsync(Grille.ExporterExcelAsync);
}
