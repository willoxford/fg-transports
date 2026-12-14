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
    private IReadOnlyList<LigneAttenteCmr> _lignes = [];

    private EcranAttenteCmr() { InitializeComponent(); }

    public EcranAttenteCmr(Contexte ctx) : this()
    {
        _ctx = ctx;
        Grille.Contexte = ctx;
        BoutonScan.IsEnabled = ctx.Droits.A(Droits.DossiersModifier);
        foreach (var t in new[] { "dossiers", "etapes" })
            ctx.AbonnerTable(t, ch => { if (_pret && IsVisible) { _ = ActualiserAsync(); } });
        IsVisibleChanged += (_, _) => { if (_pret && IsVisible) _ = ActualiserAsync(); };
        Loaded += async (_, _) => { if (_pret) return; await ActualiserAsync(); _pret = true; };
    }

    public async Task ActualiserAsync() => await Dialogues.EssayerAsync(async () =>
    {
        if (_ctx is null) return;
        _lignes = await new DepotScansCmr(_ctx.Base).AttenteCmrAsync();
        Grille.ItemsSource = _lignes;
        var retard = _lignes.Count(l => l.EnRetard);
        Resume.Text = $"{_lignes.Count} lot(s) en attente de CMR" + (retard > 0 ? $" — dont {retard} depuis {LigneAttenteCmr.JoursAlerte} jours ou plus" : "");
    });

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
        if (_ctx is not null && Grille.SelectedItem is LigneAttenteCmr l) FenetreDossier.Ouvrir(_ctx, l.DossierId, Window.GetWindow(this));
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
