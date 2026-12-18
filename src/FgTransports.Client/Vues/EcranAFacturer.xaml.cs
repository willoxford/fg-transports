using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using FgTransports.Client.Services;
using FgTransports.Documents;
using FgTransports.Domaine.Securite;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>
/// Dossiers à facturer (§15) : regroupés par client, anomalies en rouge et en tête ; aperçu, génération
/// (une facture par client, numéros sans trou), puis brouillons Outlook avec facture et CMR signées.
/// </summary>
public partial class EcranAFacturer : UserControl
{
    private readonly Contexte? _ctx;
    private bool _pret;
    private readonly ListeEnDirect<LigneAFacturer> _liste;
    private int _aEnvoyer;

    private EcranAFacturer()
    {
        InitializeComponent();
        _liste = new ListeEnDirect<LigneAFacturer>(Grille, l => l.DossierId, LireAsync, ApresChargement) { Actif = () => _pret && IsVisible };
        AppliquerClassement();
    }

    private IReadOnlyList<LigneAFacturer> Lignes => _liste.Lignes;

    public EcranAFacturer(Contexte ctx) : this()
    {
        _ctx = ctx;
        Grille.Contexte = ctx;
        DateFacture.SelectedDate = DateTime.Today;
        BoutonGenerer.IsEnabled = ctx.Droits.A(Droits.FacturesEmettre);
        if (!BoutonGenerer.IsEnabled) BoutonGenerer.ToolTip = "Droit « Émettre les factures » nécessaire.";
        _liste.Abonner(ctx, "dossiers", "dossiers_prefacturation", "factures");
        IsVisibleChanged += (_, _) => { if (_pret && IsVisible) _liste.Planifier(); };
        Loaded += async (_, _) => { if (_pret) return; await ActualiserAsync(); _pret = true; };
    }

    /// <summary>Rechargement demandé (bouton, retour d'une fenêtre) : une erreur s'affiche en fenêtre.</summary>
    public Task ActualiserAsync() => _liste.ChargerAsync();

    private async Task<IReadOnlyList<LigneAFacturer>> LireAsync()
    {
        if (_ctx is null) return [];
        var lignes = await _ctx.Facturation.AFacturerAsync();
        _aEnvoyer = await _ctx.Facturation.NombreAEnvoyerAsync();
        return lignes;
    }

    private void ApresChargement()
    {
        BoutonAEnvoyer.Content = _aEnvoyer > 0 ? $"Factures et avoirs à envoyer ({_aEnvoyer})" : "Factures et avoirs à envoyer";
        BoutonAEnvoyer.FontWeight = _aEnvoyer > 0 ? FontWeights.SemiBold : FontWeights.Normal;
        MettreAJourResume();
    }

    /// <summary>
    /// Retour de test n°37 : par client (regroupé, comme avant) ou dernières livraisons d'abord (date de livraison
    /// décroissante). Les dossiers en anomalie restent en tête dans les deux cas.
    /// </summary>
    private void AppliquerClassement()
    {
        var vue = _liste.Vue;
        using (vue.DeferRefresh())
        {
            vue.SortDescriptions.Clear();
            vue.GroupDescriptions.Clear();
            if (Classement.SelectedIndex == 1)
            {
                vue.SortDescriptions.Add(new SortDescription(nameof(LigneAFacturer.Rang), ListSortDirection.Ascending));
                vue.SortDescriptions.Add(new SortDescription(nameof(LigneAFacturer.DateLivraisonClassement), ListSortDirection.Descending));
                vue.SortDescriptions.Add(new SortDescription(nameof(LigneAFacturer.Numero), ListSortDirection.Descending));
            }
            else vue.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LigneAFacturer.Groupe)));
        }
        foreach (var c in Grille.Columns) c.SortDirection = null;
    }

    private void Classement_Changed(object sender, SelectionChangedEventArgs e)
    {
        // Appelé aussi pendant la construction de l'écran, avant que la liste existe.
        if (_liste is not null) AppliquerClassement();
    }

    private async void AEnvoyer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        new FenetreFacturesAEnvoyer(_ctx) { Owner = Window.GetWindow(this) }.ShowDialog();
        await ActualiserAsync();
    }

    private List<LigneAFacturer> Selection => Grille.SelectedItems.OfType<LigneAFacturer>().ToList();

    private void MettreAJourResume()
    {
        var sel = Selection;
        var anomalies = Lignes.Count(l => l.EnAnomalie);
        Resume.Text = $"{Lignes.Count} dossier(s) à facturer pour {Lignes.Sum(l => l.TotalVente):N2} € HT"
                      + (anomalies > 0 ? $" — dont {anomalies} en anomalie" : "")
                      + (sel.Count > 0 ? $"   ·   Sélection : {sel.Count} dossier(s), {sel.Select(l => l.TiersId).Distinct().Count()} client(s), {sel.Sum(l => l.TotalVente):N2} € HT" : "");
    }

    private void Grille_SelectionChanged(object sender, SelectionChangedEventArgs e) => MettreAJourResume();

    private void ToutSelectionner_Click(object sender, RoutedEventArgs e)
    {
        Grille.SelectedItems.Clear();
        var date = (DateFacture.SelectedDate ?? DateTime.Today).Date;
        foreach (var l in Lignes.Where(l => !l.EnAnomalie && (l.LivreLeLocal ?? l.DateLivraison ?? DateTime.MinValue).Date <= date)) Grille.SelectedItems.Add(l);
        MettreAJourResume();
    }

    /// <summary>Contrôle la sélection : rien d'anormal, au moins un dossier.</summary>
    private List<IGrouping<long, LigneAFacturer>>? Clients()
    {
        var sel = Selection;
        if (sel.Count == 0) { Dialogues.Info("Sélectionnez les dossiers à facturer (Ctrl ou Maj + clic), ou « Tout sélectionner »."); return null; }
        var ko = sel.Where(l => l.EnAnomalie).ToList();
        if (ko.Count > 0)
        {
            Dialogues.Info("Ces dossiers sont en anomalie et ne peuvent pas être facturés :\n\n"
                           + string.Join("\n", ko.Take(15).Select(l => $"{l.Numero} : {l.Anomalies}"))
                           + "\n\nCorrigez-les (double-clic) ou retirez-les de la sélection.");
            return null;
        }
        if (DateFacture.SelectedDate is null) { Dialogues.Info("Indiquez la date de facture."); return null; }
        return sel.GroupBy(l => l.TiersId!.Value).OrderBy(g => g.First().TiersCode).ToList();
    }

    private async void Apercu_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || Clients() is not { } clients) return;
        if (clients.Count > 5 && !Dialogues.Confirmer($"Ouvrir l'aperçu des {clients.Count} factures ?")) return;
        await Dialogues.EssayerAsync(async () =>
        {
            foreach (var g in clients)
                Impression.Apercu(new GabaritFacture(await _ctx.Facturation.ApercuAsync(g.Key, g.Select(l => l.DossierId).ToList(), DateFacture.SelectedDate!.Value)));
        });
    }

    private async void Generer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || Clients() is not { } clients) return;
        var date = DateFacture.SelectedDate!.Value;
        if (date.Date > DateTime.Today && !Dialogues.Confirmer($"La date de facture ({date:dd/MM/yyyy}) est dans le futur. Continuer ?")) return;
        var total = clients.Sum(g => g.Sum(l => l.TotalVente));
        if (!Dialogues.Confirmer($"Générer {clients.Count} facture(s) datée(s) du {date:dd/MM/yyyy} pour {total:N2} € HT ?\n\n"
                                 + "Une facture émise ne peut plus être modifiée : une erreur se corrige par un avoir.")) return;
        // Case grisée : chaque client selon sa fiche ; cochée ou décochée : pour toute la sélection.
        var forcer = CmrJointes.IsChecked;
        var emises = new List<long>();
        var erreurs = new List<string>();
        // Pas de second clic ni d'autre action pendant l'émission.
        BoutonGenerer.IsEnabled = false;
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            foreach (var g in clients)
            {
                try
                {
                    // Version 1.60.0 : la facture n'est émise qu'au montant affiché (sinon : rien d'émis, message).
                    emises.Add(await _ctx.Facturation.EmettreAsync(g.Key, g.Select(l => l.DossierId).ToList(), date, forcer ?? g.First().CmrJointesFactureDefaut,
                                                                   g.ToDictionary(l => l.DossierId, l => l.TotalVente)));
                }
                catch (Exception ex) { erreurs.Add($"{g.First().TiersCode} : {Dialogues.Texte(ex)}"); }
            }
        }
        finally
        {
            Mouse.OverrideCursor = null;
            BoutonGenerer.IsEnabled = _ctx.Droits.A(Droits.FacturesEmettre);
        }
        await ActualiserAsync();
        if (erreurs.Count > 0)
            Dialogues.Erreur($"{emises.Count} facture(s) émise(s). Non émises :\n\n" + string.Join("\n", erreurs));
        if (emises.Count == 0) return;
        if (!Dialogues.Confirmer($"{emises.Count} facture(s) émise(s).\n\nPréparer maintenant les mails dans Outlook (un brouillon par client, avec la facture et, selon le client, les CMR signées) ?\n\n"
                                 + "Vous pourrez aussi le faire plus tard avec le bouton « Factures et avoirs à envoyer »."))
            return;
        await Dialogues.EssayerAsync(async () =>
        {
            var factures = (await _ctx.Facturation.SuiviAsync(date, date)).Where(f => emises.Contains(f.Id)).ToList();
            var n = await EnvoiFactures.PreparerMailsAsync(_ctx, factures);
            if (n > 0) Notifications.Afficher($"{n} brouillon(s) préparé(s) dans Outlook.");
            await ActualiserAsync();
        });
    }

    private void Grille_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Seulement sur une ligne : pas sur un en-tête de colonne ni sur la barre de défilement.
        if (e.OriginalSource is FrameworkElement { DataContext: LigneAFacturer l }) OuvrirDossier(l);
    }

    private void Grille_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && Grille.SelectedItem is LigneAFacturer l) { e.Handled = true; OuvrirDossier(l); }
    }

    private void OuvrirDossier(LigneAFacturer l)
    {
        if (_ctx is not null) FenetreDossier.Ouvrir(_ctx, l.DossierId, Window.GetWindow(this));
    }

    private async void Actualiser_Click(object sender, RoutedEventArgs e) => await ActualiserAsync();
    private async void Export_Click(object sender, RoutedEventArgs e) => await Dialogues.EssayerAsync(Grille.ExporterExcelAsync);
}
