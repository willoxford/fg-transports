using System.Data;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using FgTransports.Client.Services;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>Tableau des droits : une ligne par droit, une colonne par type de compte.</summary>
public partial class EditeurDroits : UserControl
{
    private readonly Contexte? _ctx;
    private DataTable? _table;
    private IReadOnlyList<TypeCompte> _types = [];

    private EditeurDroits() { InitializeComponent(); }

    public EditeurDroits(Contexte ctx) : this()
    {
        _ctx = ctx;
        Loaded += async (_, _) => { if (_table is null) await ChargerAsync(); };
    }

    private async Task ChargerAsync()
    {
        if (_ctx is null) return;
        await Dialogues.EssayerAsync(async () =>
        {
            _types = (await _ctx.Systeme.TypesCompteAsync()).Where(t => !t.EstAdmin).ToList();
            var catalogue = await _ctx.Systeme.CatalogueDroitsAsync();
            var accordes = (await _ctx.Systeme.DroitsAccordesAsync()).ToHashSet();

            var t = new DataTable();
            t.Columns.Add("code", typeof(string));
            t.Columns.Add("ecran", typeof(string));
            t.Columns.Add("libelle", typeof(string));
            foreach (var tc in _types) t.Columns.Add("t" + tc.Id, typeof(bool));
            foreach (var d in catalogue)
            {
                var r = t.NewRow();
                r["code"] = d.Code; r["ecran"] = d.Ecran; r["libelle"] = d.Libelle;
                foreach (var tc in _types) r["t" + tc.Id] = accordes.Contains((tc.Id, d.Code));
                t.Rows.Add(r);
            }
            t.AcceptChanges();
            _table = t;

            Grille.Columns.Clear();
            Grille.Columns.Add(new DataGridTextColumn { Header = "Écran", Binding = new Binding("[ecran]"), IsReadOnly = true, Width = 110 });
            Grille.Columns.Add(new DataGridTextColumn { Header = "Droit", Binding = new Binding("[libelle]"), IsReadOnly = true, Width = 300 });
            foreach (var tc in _types)
                Grille.Columns.Add(new DataGridCheckBoxColumn
                {
                    Header = tc.Nom,
                    Binding = new Binding($"[t{tc.Id}]") { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged },
                    Width = 120,
                });
            Grille.ItemsSource = t.DefaultView;
        });
    }

    private async void Enregistrer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || _table is null) return;
        Grille.CommitEdit(DataGridEditingUnit.Row, true);
        var accordes = new List<(long, string)>();
        foreach (DataRow r in _table.Rows)
        foreach (var tc in _types)
            if (r["t" + tc.Id] is true) accordes.Add((tc.Id, (string)r["code"]));
        // Les droits des types administrateur ne sont pas affichés : on ne les touche pas.
        var admins = (await _ctx.Systeme.TypesCompteAsync()).Where(t => t.EstAdmin).Select(t => t.Id).ToHashSet();
        accordes.AddRange((await _ctx.Systeme.DroitsAccordesAsync()).Where(x => admins.Contains(x.TypeCompteId)));
        if (await Dialogues.EssayerAsync(() => _ctx.Systeme.EnregistrerDroitsAsync(accordes)))
        {
            _table.AcceptChanges();
            Notifications.Afficher("Droits enregistrés. Ils s'appliquent à la prochaine connexion des utilisateurs.");
        }
    }

    private async void Recharger_Click(object sender, RoutedEventArgs e) => await ChargerAsync();
}
