using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using FgTransports.Client.Services;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>Recherche globale (Ctrl+K) : dossiers et tiers, par n°, référence, code, ville ou nom.</summary>
public partial class FenetreRecherche : Window
{
    private readonly Contexte? _ctx;
    private readonly DispatcherTimer _frappe = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private int _requete;

    private FenetreRecherche() { InitializeComponent(); }

    public FenetreRecherche(Contexte ctx) : this()
    {
        _ctx = ctx;
        _frappe.Tick += async (_, _) => { _frappe.Stop(); await RechercherAsync(); };
        InputBindings.Add(new KeyBinding(new CommandeSimple(Close), Key.Escape, ModifierKeys.None));
        Loaded += (_, _) => Saisie.Focus();
    }

    private void Saisie_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) { _frappe.Stop(); _frappe.Start(); }

    private async Task RechercherAsync()
    {
        if (_ctx is null) return;
        var texte = Saisie.Text.Trim();
        var n = ++_requete;
        if (texte.Length < 2) { Resultats.ItemsSource = null; return; }
        try
        {
            var r = await _ctx.Dossiers.RechercherAsync(texte);
            if (n != _requete) return;
            Resultats.ItemsSource = r;
            Aide.Text = r.Count == 0 ? "Aucun résultat." : $"{r.Count} résultat(s). ↑ ↓ pour choisir, Entrée pour ouvrir.";
            if (r.Count > 0) Resultats.SelectedIndex = 0;
        }
        catch { }
    }

    private void Saisie_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down && Resultats.Items.Count > 0) { e.Handled = true; Resultats.Focus(); Resultats.SelectedIndex = Math.Min(1, Resultats.Items.Count - 1); }
        else if (e.Key == Key.Enter) { e.Handled = true; Ouvrir(); }
    }

    private void Resultats_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; Ouvrir(); }
    }

    private void Resultats_MouseDoubleClick(object sender, MouseButtonEventArgs e) => Ouvrir();

    private void Ouvrir()
    {
        if (_ctx is null || Resultats.SelectedItem is not ResultatRecherche r) return;
        var proprietaire = Owner;
        Close();
        if (r.Type == "Dossier") FenetreDossier.Ouvrir(_ctx, r.Id, proprietaire);
        else FenetreTiers.Ouvrir(_ctx, r.Id, proprietaire);
    }
}
