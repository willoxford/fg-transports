using System.Windows;
using System.Windows.Input;
using FgTransports.Client.Services;
using FgTransports.Domaine.Tiers;

namespace FgTransports.Client.Vues;

/// <summary>Retour de test n°41 : recherche des doublons de tiers, à fusionner ou à marquer « pas un doublon ».</summary>
public partial class FenetreDoublonsTiers : Window
{
    private readonly Contexte? _ctx;
    private List<PaireDoublon> _paires = [];

    private FenetreDoublonsTiers() { InitializeComponent(); }

    public FenetreDoublonsTiers(Contexte ctx) : this()
    {
        _ctx = ctx;
        Grille.Contexte = ctx;
        Loaded += async (_, _) => await ChargerAsync();
    }

    private async Task ChargerAsync() => await Dialogues.EssayerAsync(async () =>
    {
        if (_ctx is null) return;
        Resume.Text = "Recherche en cours…";
        _paires = (await _ctx.Tiers.ChercherDoublonsAsync()).ToList();
        Grille.ItemsSource = _paires;
        var immediats = _paires.Count(p => p.Immediat);
        Resume.Text = _paires.Count == 0 ? "Aucun doublon possible." :
            $"{_paires.Count} paire(s) à vérifier" + (immediats > 0 ? $", dont {immediats} avec le même n° de TVA ou SIREN" : "");
    });

    private async void Fusionner_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || Grille.SelectedItem is not PaireDoublon p) { Dialogues.Info("Sélectionnez une ligne."); return; }
        var a = await _ctx.Tiers.LireLigneAsync(p.A.Id);
        var b = await _ctx.Tiers.LireLigneAsync(p.B.Id);
        if (new FenetreFusion(_ctx, a, b) { Owner = this }.ShowDialog() == true) await ChargerAsync();
    }

    private void Grille_DoubleClick(object sender, MouseButtonEventArgs e) => Fusionner_Click(sender, e);

    private async void PasDoublon_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var sel = Grille.SelectedItems.OfType<PaireDoublon>().ToList();
        if (sel.Count == 0) { Dialogues.Info("Sélectionnez une ou plusieurs lignes (Ctrl ou Maj + clic)."); return; }
        var ids = sel.SelectMany(p => new[] { p.A.Id, p.B.Id }).Distinct().ToList();
        if (!Dialogues.Confirmer($"Cocher « Vérifié : pas un doublon » sur {ids.Count} tiers ?\n\nIls ne seront plus proposés ici (la case se décoche dans la fiche du tiers, onglet « Infos et état »)."))
            return;
        if (await Dialogues.EssayerAsync(() => _ctx.Tiers.MarquerPasDoublonAsync(ids))) await ChargerAsync();
    }
}
