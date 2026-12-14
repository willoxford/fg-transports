using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FgTransports.Client.Services;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>
/// Retour de test n°35 : « Ajouter » dans un groupage ouvre la liste des commandes encore à grouper (celles du planning
/// correspondant) ; on coche celles à ajouter. Clic, espace ou double-clic cochent une ligne ; Ctrl/Maj + clic en
/// sélectionnent plusieurs, et espace les coche toutes.
/// </summary>
public partial class FenetreChoixLots : Window
{
    public sealed class LotAChoisir(LignePlanning ligne) : INotifyPropertyChanged
    {
        private bool _choisi;
        public LignePlanning Ligne { get; } = ligne;
        public bool Choisi
        {
            get => _choisi;
            set { if (_choisi == value) return; _choisi = value; PropertyChanged?.Invoke(this, new(nameof(Choisi))); }
        }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private readonly List<LotAChoisir> _lots;

    private FenetreChoixLots() : this([]) { }

    private FenetreChoixLots(IReadOnlyList<LignePlanning> lignes)
    {
        InitializeComponent();
        _lots = lignes.Select(l => new LotAChoisir(l)).ToList();
        foreach (var l in _lots) l.PropertyChanged += (_, _) => Compter();
        Grille.ItemsSource = _lots;
        Compter();
    }

    /// <summary>Renvoie les étapes cochées (vide si on annule).</summary>
    public static IReadOnlyList<long> Choisir(Window? proprietaire, string explication, IReadOnlyList<LignePlanning> lignes)
    {
        var f = new FenetreChoixLots(lignes) { Owner = proprietaire };
        f.Explication.Text = explication;
        return f.ShowDialog() == true ? f._lots.Where(l => l.Choisi).Select(l => l.Ligne.EtapeId).ToList() : [];
    }

    private void Compter() => Compte.Text = $"{_lots.Count(l => l.Choisi)} coché(s) sur {_lots.Count}";

    private void Case_Click(object sender, RoutedEventArgs e) => Compter();

    private void ToutCocher_Click(object sender, RoutedEventArgs e) { foreach (var l in _lots) l.Choisi = true; }
    private void ToutDecocher_Click(object sender, RoutedEventArgs e) { foreach (var l in _lots) l.Choisi = false; }

    private void Grille_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Grille.SelectedItem is LotAChoisir l) l.Choisi = !l.Choisi;
    }

    private void Grille_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Space) return;
        var sel = Grille.SelectedItems.OfType<LotAChoisir>().ToList();
        if (sel.Count == 0) return;
        var valeur = !sel.All(l => l.Choisi);
        foreach (var l in sel) l.Choisi = valeur;
        e.Handled = true;
    }

    private void Valider_Click(object sender, RoutedEventArgs e)
    {
        if (!_lots.Any(l => l.Choisi)) { Dialogues.Info("Cochez au moins un lot (ou Annuler)."); return; }
        DialogResult = true;
    }
}
