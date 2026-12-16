using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FgTransports.Client.Controles;
using FgTransports.Client.Services;
using FgTransports.Domaine.Securite;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>
/// Retours de test n°38 et 39 : les lots sortis des plannings et pas encore livrés, en attente de leur CMR signée
/// (à partir de J+1 après la livraison prévue, en rouge à J+3). Une CMR glissée sur une ligne est jointe au dossier
/// comme CMR signée : le dossier passe LIVRÉ et part dans « À facturer ». Winfret n'avait rien de tel.
/// </summary>
public partial class EcranAttenteCmr : UserControl
{
    private readonly Contexte? _ctx;
    private bool _pret;
    private readonly ListeEnDirect<LigneAttenteCmr> _liste;

    private EcranAttenteCmr()
    {
        InitializeComponent();
        _liste = new ListeEnDirect<LigneAttenteCmr>(Grille, l => l.DossierId, LireAsync, MettreAJourResume) { Actif = () => _pret && IsVisible };
    }

    public EcranAttenteCmr(Contexte ctx) : this()
    {
        _ctx = ctx;
        Grille.Contexte = ctx;
        BoutonScan.IsEnabled = ctx.Droits.A(Droits.DossiersModifier);
        _liste.Abonner(ctx, "dossiers", "etapes", "cmr_anomalies");   // anomalies notées sur un autre poste (audit n°7)
        IsVisibleChanged += (_, _) => { if (_pret && IsVisible) _liste.Planifier(); };
        Loaded += async (_, _) => { if (_pret) return; await ActualiserAsync(); _pret = true; };
    }

    /// <summary>Rechargement demandé (bouton, retour d'une fenêtre) : une erreur s'affiche en fenêtre.</summary>
    public Task ActualiserAsync() => _liste.ChargerAsync();

    private async Task<IReadOnlyList<LigneAttenteCmr>> LireAsync()
        => _ctx is null ? [] : await new DepotScansCmr(_ctx.Base).AttenteCmrAsync();

    private void MettreAJourResume()
    {
        var lignes = _liste.Lignes;
        var retard = lignes.Count(l => l.EnRetard);
        Resume.Text = $"{lignes.Count} lot(s) en attente de CMR" + (retard > 0 ? $" — dont {retard} depuis {LigneAttenteCmr.JoursAlerte} jours ou plus" : "");
    }

    private void Grille_DragOver(object sender, DragEventArgs e)
    {
        var ok = _ctx?.Droits.A(Droits.DossiersModifier) == true && GlisserDeposer.ContientDesFichiers(e.Data)
                 && (e.OriginalSource as FrameworkElement)?.DataContext is LigneAttenteCmr;
        e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Grille_Drop(object sender, DragEventArgs e)
    {
        if (_ctx is null || !_ctx.Droits.A(Droits.DossiersModifier)) return;
        if ((e.OriginalSource as FrameworkElement)?.DataContext is not LigneAttenteCmr ligne) return;
        var fichiers = GlisserDeposer.Fichiers(e.Data);
        if (fichiers.Count == 0) return;
        if (fichiers.Count > 1)
        {
            Dialogues.Info("Glissez une seule CMR à la fois sur la ligne de son dossier.");
            return;
        }
        if (!Dialogues.Confirmer($"Joindre « {Path.GetFileName(fichiers[0])} » au dossier {ligne.Numero} comme CMR signée ?\n\nLe dossier passe LIVRÉ et part dans « À facturer »."))
            return;
        if (await Dialogues.EssayerAsync(() => new DepotScansCmr(_ctx.Base).JoindreAsync(ligne.DossierId, fichiers[0], "CMR glissée dans « En attente de CMR »")))
        {
            Notifications.Afficher($"CMR jointe au dossier {ligne.Numero} : il passe LIVRÉ.");
            await ActualiserAsync();
        }
    }

    private void Grille_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Seulement sur une ligne : pas sur un en-tête de colonne ni sur la barre de défilement.
        if (e.OriginalSource is FrameworkElement { DataContext: LigneAttenteCmr l }) OuvrirDossier(l);
    }

    private void Grille_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && Grille.SelectedItem is LigneAttenteCmr l) { e.Handled = true; OuvrirDossier(l); }
    }

    private void OuvrirDossier(LigneAttenteCmr l)
    {
        if (_ctx is not null) FenetreDossier.Ouvrir(_ctx, l.DossierId, Window.GetWindow(this));
    }

    private async void Actualiser_Click(object sender, RoutedEventArgs e) => await ActualiserAsync();
    private async void Export_Click(object sender, RoutedEventArgs e) => await Dialogues.EssayerAsync(Grille.ExporterExcelAsync);

    private async void ScanCmr_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        new FenetreScanCmr(_ctx) { Owner = Window.GetWindow(this) }.ShowDialog();
        await ActualiserAsync();
    }
}
