using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using FgTransports.Client.Controles;
using FgTransports.Client.Services;
using FgTransports.Domaine.Securite;
using FgTransports.Donnees.Depots;
using Microsoft.Win32;

namespace FgTransports.Client.Vues;

/// <summary>
/// Facturation fournisseur (§16) : factures attendues d'après les prix d'achat, PDF glissé sur une ou plusieurs lignes,
/// états en couleur (attendue, reçue, écart, validée, payée, litige), export des achats vers EBP.
/// </summary>
public partial class EcranFournisseurs : UserControl
{
    private sealed record FiltreEtatItem(string? Code, string Libelle)
    {
        public override string ToString() => Libelle;
    }

    private readonly Contexte? _ctx;
    private bool _pret;
    private readonly ListeEnDirect<LigneAchat> _liste;

    private EcranFournisseurs()
    {
        InitializeComponent();
        _liste = new ListeEnDirect<LigneAchat>(Grille, l => (l.DossierId, l.TiersId, l.FactureFournisseurId), LireAsync, Filtrer) { Actif = () => _pret && IsVisible };
        _liste.Vue.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LigneAchat.Groupe)));
    }

    private IReadOnlyList<LigneAchat> Lignes => _liste.Lignes;

    public EcranFournisseurs(Contexte ctx) : this()
    {
        _ctx = ctx;
        Grille.Contexte = ctx;
        var saisir = ctx.Droits.A(Droits.FournisseursSaisir);
        BoutonRecue.IsEnabled = BoutonOuvrir.IsEnabled = BoutonLitige.IsEnabled = BoutonSupprimer.IsEnabled = saisir;
        BoutonValider.IsEnabled = BoutonReprendre.IsEnabled = ctx.Droits.A(Droits.FournisseursValider) || saisir;
        BoutonPayee.IsEnabled = ctx.Droits.A(Droits.FournisseursPayer);
        BoutonExport.IsEnabled = ctx.Droits.A(Droits.FournisseursExporter);
        Grille.AllowDrop = saisir;
        FiltreEtat.ItemsSource = new[]
        {
            new FiltreEtatItem(null, "Tous les états"), new("ATTENDUE", "Attendues"), new("RECUE", "Reçues"), new("ECART", "Écarts"),
            new("VALIDEE", "Validées"), new("PAYEE", "Payées"), new("LITIGE", "Litiges"),
        };
        FiltreEtat.SelectedIndex = 0;
        _liste.Abonner(ctx, "factures_fournisseurs", "factures_fournisseurs_dossiers", "dossiers_prefacturation");
        IsVisibleChanged += (_, _) => { if (_pret && IsVisible) _liste.Planifier(); };
        Loaded += async (_, _) => { if (_pret) return; await ActualiserAsync(); _pret = true; };
    }

    /// <summary>Rechargement demandé (bouton, case, retour d'une fenêtre) : une erreur s'affiche en fenêtre.</summary>
    public Task ActualiserAsync() => _liste.ChargerAsync();

    private async Task<IReadOnlyList<LigneAchat>> LireAsync()
        => _ctx is null ? [] : await _ctx.Fournisseurs.LignesAsync(AvecPayees.IsChecked == true ? null : DateTime.Today.AddDays(-1));

    private void Filtrer()
    {
        var f = Filtre.Text.Trim();
        var etat = (FiltreEtat.SelectedItem as FiltreEtatItem)?.Code;
        // Filtre sur la vue (et non nouvelle liste) : le tri choisi et la sélection restent.
        _liste.Vue.Filter = etat is null && f == "" ? null : o => o is LigneAchat l && (etat is null || l.Etat == etat)
            && (f == "" || $"{l.Numero} {l.TiersCode} {l.TiersNom} {l.FactureNumero} {l.DonneurCode}".Contains(f, StringComparison.OrdinalIgnoreCase));
        MettreAJourResume();
    }

    private void MettreAJourResume()
    {
        string N(string e) => Lignes.Count(l => l.Etat == e).ToString();
        var sel = Selection;
        Resume.Text = $"Attendues : {N("ATTENDUE")} ({Lignes.Where(l => l.Etat == "ATTENDUE").Sum(l => l.MontantAttendu):N2} € HT)   ·   Reçues : {N("RECUE")}"
                      + $"   ·   Écarts : {N("ECART")}   ·   Validées : {N("VALIDEE")}   ·   Litiges : {N("LITIGE")}"
                      + (sel.Count > 1 ? $"   ·   Sélection : {sel.Count} ligne(s), {sel.Sum(l => l.MontantAttendu):N2} € HT attendus" : "");
    }

    private void Filtre_Changed(object sender, TextChangedEventArgs e) { if (_pret) Filtrer(); }
    private void FiltreEtat_Changed(object sender, SelectionChangedEventArgs e) { if (_pret) Filtrer(); }
    private async void AvecPayees_Click(object sender, RoutedEventArgs e) => await ActualiserAsync();
    private void Grille_SelectionChanged(object sender, SelectionChangedEventArgs e) => MettreAJourResume();

    private List<LigneAchat> Selection => Grille.SelectedItems.OfType<LigneAchat>().ToList();

    /// <summary>La facture de la ligne choisie (rafraîchie), ou null avec un message.</summary>
    private async Task<FactureFournisseur?> FactureChoisieAsync()
    {
        if (_ctx is null) return null;
        if (Grille.SelectedItem is not LigneAchat { FactureFournisseurId: { } id })
        {
            Dialogues.Info("Choisissez une ligne qui a déjà une facture (pour une ligne attendue : « Facture reçue… » ou glissez le PDF).");
            return null;
        }
        var f = await _ctx.Fournisseurs.LireAsync(id);
        if (f is null) Dialogues.Info("Cette facture n'existe plus. Actualisez.");
        return f;
    }

    // ------------------------------------------------------------------ réception

    /// <summary>Ouvre la saisie d'une facture reçue pour les lignes données (même sous-traitant), avec le PDF éventuel.</summary>
    private async Task RecevoirAsync(IReadOnlyList<LigneAchat> lignes, string? pdf)
    {
        if (_ctx is null) return;
        if (lignes.Count == 0) { Dialogues.Info("Choisissez la ou les lignes que couvre la facture."); return; }
        if (lignes.Any(l => l.SansSousTraitant))
        {
            Dialogues.Info("Une des lignes n'a pas de sous-traitant : indiquez-le dans le dossier (préfacturation, colonne Sous-traitant), puis recommencez.");
            return;
        }
        var tiers = lignes.Select(l => l.TiersId).Distinct().ToList();
        if (tiers.Count > 1) { Dialogues.Info("Les lignes choisies sont de plusieurs sous-traitants : une facture ne concerne qu'un sous-traitant."); return; }
        var factures = lignes.Where(l => l.FactureFournisseurId is not null).Select(l => l.FactureFournisseurId!.Value).Distinct().ToList();
        if (factures.Count > 0)
        {
            if (factures.Count == 1 && pdf is not null && lignes.All(l => l.FactureFournisseurId == factures[0]))
            {
                if (Dialogues.Confirmer($"Joindre ce PDF à la facture {lignes[0].FactureNumero} déjà enregistrée ?"))
                    if (await Dialogues.EssayerAsync(() => _ctx.Fournisseurs.JoindrePdfAsync(factures[0], pdf)))
                    { Notifications.Afficher("PDF joint à la facture."); await ActualiserAsync(); }
                return;
            }
            Dialogues.Info("Une des lignes a déjà une facture. Pour la changer : « Modifier… ».");
            return;
        }
        var l0 = lignes[0];
        var fen = new FenetreFactureFournisseur(_ctx, l0.TiersId!.Value, $"{l0.TiersCode} — {l0.TiersNom}", lignes.Select(l => l.DossierId), pdf)
            { Owner = Window.GetWindow(this) };
        if (fen.ShowDialog() == true)
        {
            await ActualiserAsync();
            var f = await _ctx.Fournisseurs.LireAsync(fen.FactureId);
            Notifications.Afficher(f is null ? "Facture enregistrée." : $"Facture {f.Numero} enregistrée : {f.EtatLibelle}.", f?.Etat == "ECART");
        }
    }

    private async void Recue_Click(object sender, RoutedEventArgs e) => await RecevoirAsync(Selection, null);

    private void Grille_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = GlisserDeposer.ContientDesFichiers(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Grille_Drop(object sender, DragEventArgs e)
    {
        var pdf = GlisserDeposer.Fichiers(e.Data).FirstOrDefault();
        if (pdf is null) return;
        // La ligne sous la souris ; si elle fait partie de la sélection, toute la sélection (relevé de plusieurs lots).
        var source = e.OriginalSource as DependencyObject;
        while (source is not null and not DataGridRow) source = VisualTreeHelper.GetParent(source);
        if (source is not DataGridRow { Item: LigneAchat cible }) { Dialogues.Info("Déposez le PDF sur la ligne du dossier concerné."); return; }
        var sel = Selection;
        var lignes = sel.Contains(cible) ? sel : [cible];
        await RecevoirAsync(lignes, pdf);
    }

    private async void Ouvrir_Click(object sender, RoutedEventArgs e) => await OuvrirAsync();

    private async Task OuvrirAsync()
    {
        if (_ctx is null || await FactureChoisieAsync() is not { } f) return;
        if (f.EtatEnregistre is not ("RECUE" or "LITIGE"))
        {
            Dialogues.Info($"La facture {f.Numero} est « {f.EtatLibelle} » : remettez-la en « reçue » pour la modifier.");
            return;
        }
        var fen = new FenetreFactureFournisseur(_ctx, f.TiersId, $"{f.TiersCode} — {f.TiersNom}", [], null, f) { Owner = Window.GetWindow(this) };
        if (fen.ShowDialog() == true) { await ActualiserAsync(); Notifications.Afficher($"Facture {f.Numero} enregistrée."); }
    }

    private async void Grille_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Seulement sur une ligne : pas sur un en-tête de colonne ni sur la barre de défilement.
        if (e.OriginalSource is FrameworkElement { DataContext: LigneAchat l }) await OuvrirLigneAsync(l);
    }

    private async void Grille_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && Grille.SelectedItem is LigneAchat l) { e.Handled = true; await OuvrirLigneAsync(l); }
    }

    private async Task OuvrirLigneAsync(LigneAchat l)
    {
        if (_ctx is null) return;
        if (l.FactureFournisseurId is null) FenetreDossier.Ouvrir(_ctx, l.DossierId, Window.GetWindow(this));
        else if (l.DocumentId is not null) await VoirPdfAsync();
        else await OuvrirAsync();
    }

    private async void VoirPdf_Click(object sender, RoutedEventArgs e) => await VoirPdfAsync();

    private async Task VoirPdfAsync()
    {
        if (_ctx is null || await FactureChoisieAsync() is not { } f) return;
        await Dialogues.EssayerAsync(async () =>
        {
            if (await _ctx.Fournisseurs.DocumentAsync(f.Id) is { } doc) Impression.Ouvrir(await _ctx.Documents.CopieAOuvrirAsync(doc));
            else Dialogues.Info($"Aucun PDF n'est joint à la facture {f.Numero} : glissez-le sur la ligne.");
        });
    }

    // ------------------------------------------------------------------ états

    private async Task ChangerAsync(FactureFournisseur f, string etat, string? commentaire, string message)
    {
        if (await Dialogues.EssayerAsync(async () => { await _ctx!.Fournisseurs.ChangerEtatAsync(f.Id, f.Version, etat, commentaire); await ActualiserAsync(); }))
            Notifications.Afficher(message);
    }

    private async void Valider_Click(object sender, RoutedEventArgs e)
    {
        if (await FactureChoisieAsync() is not { } f) return;
        string? raison = null;
        if (f.Ecart != 0)
        {
            raison = FenetreSaisie.Demander(Window.GetWindow(this), "Valider malgré l'écart",
                $"La facture {f.Numero} a un écart de {f.Ecart:+0.00;-0.00} € avec le prix d'achat ({f.Attendu:N2} € HT attendus).\nPourquoi la validez-vous quand même ?");
            if (string.IsNullOrWhiteSpace(raison)) return;
        }
        else if (!Dialogues.Confirmer($"Valider la facture {f.Numero} de {f.TiersCode} ({f.MontantTtc:N2} € TTC) : bon pour paiement ?")) return;
        await ChangerAsync(f, "VALIDEE", raison, $"Facture {f.Numero} validée : bon pour paiement.");
    }

    private async void Payee_Click(object sender, RoutedEventArgs e)
    {
        if (await FactureChoisieAsync() is not { } f) return;
        if (!Dialogues.Confirmer($"Noter la facture {f.Numero} de {f.TiersCode} ({f.MontantTtc:N2} € TTC) payée aujourd'hui ?")) return;
        await ChangerAsync(f, "PAYEE", null, $"Facture {f.Numero} notée payée.");
    }

    private async void Litige_Click(object sender, RoutedEventArgs e)
    {
        if (await FactureChoisieAsync() is not { } f) return;
        var motif = FenetreSaisie.Demander(Window.GetWindow(this), "Litige", $"Motif du litige sur la facture {f.Numero} de {f.TiersCode} :", f.Commentaire ?? "");
        if (string.IsNullOrWhiteSpace(motif)) return;
        await ChangerAsync(f, "LITIGE", motif, $"Facture {f.Numero} en litige.");
    }

    private async void Reprendre_Click(object sender, RoutedEventArgs e)
    {
        if (await FactureChoisieAsync() is not { } f) return;
        var litige = f.Etat == "LITIGE";
        if (!Dialogues.Confirmer(litige
                ? $"Sortir la facture {f.Numero} du litige ? Elle retrouve l'état qu'elle avait avant (reçue, validée ou payée)."
                : $"Remettre la facture {f.Numero} en « reçue » (actuellement « {f.EtatLibelle} ») ?")) return;
        await ChangerAsync(f, "RECUE", null, litige ? $"Facture {f.Numero} sortie du litige." : $"Facture {f.Numero} remise en « reçue ».");
    }

    private async void Supprimer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || await FactureChoisieAsync() is not { } f) return;
        if (!Dialogues.Confirmer($"Supprimer la facture {f.Numero} de {f.TiersCode} (saisie erronée) ?\n\nSes {f.NbDossiers} ligne(s) redeviennent « attendues ».")) return;
        if (await Dialogues.EssayerAsync(async () => { await _ctx.Fournisseurs.SupprimerAsync(f.Id, f.Version); await ActualiserAsync(); }))
            Notifications.Afficher($"Facture {f.Numero} supprimée.");
    }

    // ------------------------------------------------------------------ export

    private async void ExportEbp_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var debut = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-1);
        var choix = Dialogues.Choisir("Exporter vers EBP les factures de sous-traitants validées ou payées ?\n\n"
                                      + "Oui : toutes celles qui n'ont pas encore été exportées, quelle que soit leur date.\n"
                                      + $"Non : toutes celles datées du {debut:dd/MM/yyyy} à aujourd'hui, y compris celles déjà exportées (pour refaire un fichier).",
                                      "Export comptable des achats");
        if (choix is null) return;
        // Une facture validée en retard (datée d'un mois plus ancien) doit partir aussi : pas de date de début pour les « non exportées ».
        if (choix == true) debut = new DateTime(2000, 1, 1);
        await Dialogues.EssayerAsync(async () =>
        {
            var (contenu, ids, nb) = await _ctx.Fournisseurs.ExportEbpAsync(debut, DateTime.Today, choix == false);
            if (ids.Count == 0) { Dialogues.Info("Aucune facture validée à exporter sur cette période."); return; }
            var dlg = new SaveFileDialog { Title = "Enregistrer le fichier pour EBP", FileName = $"Achats {debut:yyyy-MM-dd} au {DateTime.Today:yyyy-MM-dd}.csv", Filter = "Fichier CSV (*.csv)|*.csv" };
            if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            await File.WriteAllTextAsync(dlg.FileName, contenu, Encoding.GetEncoding(1252));
            await _ctx.Fournisseurs.NoterExportAsync(ids);
            await ActualiserAsync();
            Dialogues.Info($"{ids.Count} facture(s) exportée(s) ({nb} écritures) dans :\n{dlg.FileName}\n\nÀ importer dans EBP (journal des achats).");
        });
    }

    private async void Actualiser_Click(object sender, RoutedEventArgs e) => await ActualiserAsync();
    private async void Export_Click(object sender, RoutedEventArgs e) => await Dialogues.EssayerAsync(Grille.ExporterExcelAsync);
}
