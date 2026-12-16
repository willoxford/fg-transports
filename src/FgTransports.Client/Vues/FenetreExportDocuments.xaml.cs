using System.Windows;
using FgTransports.Client.Services;
using FgTransports.Donnees.Depots;
using Microsoft.Win32;

namespace FgTransports.Client.Vues;

/// <summary>Nouveauté Winfret V.6 n°09 : export d'un coup des documents d'une période, dans un fichier ZIP.</summary>
public partial class FenetreExportDocuments : Window
{
    private readonly Contexte? _ctx;
    private IReadOnlyList<CategorieExport> _categories = [];

    private FenetreExportDocuments() { InitializeComponent(); }

    public FenetreExportDocuments(Contexte ctx) : this()
    {
        _ctx = ctx;
        var moisDernier = DateTime.Today.AddMonths(-1);
        Du.SelectedDate = new DateTime(moisDernier.Year, moisDernier.Month, 1);
        Au.SelectedDate = Du.SelectedDate.Value.AddMonths(1).AddDays(-1);
        Loaded += async (_, _) => await Dialogues.EssayerAsync(async () =>
        {
            _categories = await new DepotExportDocuments(ctx.Base).CategoriesAsync();
            Categories.ItemsSource = _categories;
        });
    }

    private void Cocher(bool valeur)
    {
        foreach (var c in _categories) c.Coche = valeur;
        FacturesClients.IsChecked = valeur;
        Categories.Items.Refresh();
    }

    private void ToutCocher_Click(object sender, RoutedEventArgs e) => Cocher(true);
    private void ToutDecocher_Click(object sender, RoutedEventArgs e) => Cocher(false);

    private async void Exporter_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        if (Du.SelectedDate is not { } du || Au.SelectedDate is not { } au || au < du) { Dialogues.Erreur("Indiquez la période (du … au …)."); return; }
        var choix = _categories.Where(c => c.Coche).Select(c => c.Id).ToList();
        if (choix.Count == 0 && FacturesClients.IsChecked != true) { Dialogues.Erreur("Cochez au moins une sorte de document."); return; }
        var dlg = new SaveFileDialog
        {
            Title = "Enregistrer l'export",
            Filter = "Fichier ZIP (*.zip)|*.zip",
            FileName = $"Documents du {du:yyyy-MM-dd} au {au:yyyy-MM-dd}.zip",
        };
        if (dlg.ShowDialog(this) != true) return;
        var demande = new DemandeExport(du, au, SurDossier.IsChecked == true, choix, FacturesClients.IsChecked == true);
        BoutonExporter.IsEnabled = false;
        Etat.Text = "Export en cours…";
        try
        {
            await Dialogues.EssayerAsync(async () =>
            {
                var progression = new Progress<int>(n => Etat.Text = $"Export en cours… {n} fichier(s)");
                var bilan = await Task.Run(() => new DepotExportDocuments(_ctx.Base).ExporterAsync(demande, dlg.FileName, progression));
                Etat.Text = $"{bilan.Fichiers} fichier(s) exporté(s)" + (bilan.Manquants > 0 ? $", {bilan.Manquants} introuvable(s) (voir LISEZ-MOI.txt dans le ZIP)." : ".");
                Notifications.Afficher(Etat.Text);
            });
        }
        finally
        {
            BoutonExporter.IsEnabled = true;
            if (Etat.Text == "Export en cours…") Etat.Text = "";
        }
    }
}
