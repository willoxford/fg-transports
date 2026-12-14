using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using FgTransports.Client.Services;
using FgTransports.Domaine.Securite;
using FgTransports.Donnees.Parametrage;

namespace FgTransports.Client.Vues;

/// <summary>Écran Paramètres : tout ce que l'administrateur règle sans développeur.</summary>
public sealed record Entree(string Cle, string Libelle, string Groupe, Func<UserControl> Creer);

public partial class EcranParametres : UserControl
{
    public IReadOnlyList<Entree> Entrees { get; private set; } = [];
    public object? EcranCourant => Contenu.Content;
    public IEnumerable<UserControl> EcransOuverts => _ecrans.Values;


    private readonly Contexte? _ctx;
    private readonly Dictionary<string, UserControl> _ecrans = new();
    private bool _retour;

    private EcranParametres() { InitializeComponent(); }

    public EcranParametres(Contexte ctx) : this()
    {
        _ctx = ctx;
        var entrees = new List<Entree>();
        foreach (var d in DescripteursTables.Tous)
        {
            if (!ctx.Droits.A(d.Droit) && !ctx.Droits.A(Droits.ParametresModifier)) continue;
            entrees.Add(new Entree(d.Table, d.Libelle, d.Groupe, () => new EditeurTable(ctx, d)));
        }
        if (ctx.Droits.A(Droits.UtilisateursGerer))
            entrees.Add(new Entree("droits", "Droits par type de compte", "Utilisateurs", () => new EditeurDroits(ctx)));
        if (ctx.Droits.A(Droits.DossiersArchiver))
            entrees.Add(new Entree("archives", "Dossiers archivés", "Exploitation", () => new EditeurArchives(ctx)));
        if (ctx.Droits.A(Droits.SauvegardesGerer))
            entrees.Add(new Entree("sauvegardes", "Sauvegardes", "Système", () => new EditeurSauvegardes(ctx)));
        if (ctx.Droits.A(Droits.ParametresModifier))
            entrees.Add(new Entree("systeme", "Mises à jour des postes", "Système", () => new EditeurSysteme(ctx)));
        if (ctx.Droits.A(Droits.RepriseExecuter))
            entrees.Add(new Entree("reprise", "Reprise des données Winfret", "Reprise Winfret", () => new EcranReprise(ctx)));

        var ordreGroupes = new[] { "Société", "Utilisateurs", "Exploitation", "Véhicules", "Facturation", "Documents", "Système", "Reprise Winfret" };
        Entrees = entrees
            // Dans un groupe, l'ordre logique de la liste des paramètres (sens → services → étapes → plannings…),
            // pas l'ordre alphabétique.
            .OrderBy(e => Array.IndexOf(ordreGroupes, e.Groupe) is var i && i < 0 ? 99 : i)
            .ToList();
        var vue = new ListCollectionView(Entrees.ToList());
        vue.GroupDescriptions.Add(new PropertyGroupDescription(nameof(Entree.Groupe)));
        Liste.ItemsSource = vue;
        Liste.SelectedIndex = 0;
    }

    /// <summary>Ouvre directement un paramètre (par exemple « sauvegardes » depuis l'alerte).</summary>
    public void Ouvrir(string cle)
    {
        foreach (var o in Liste.Items)
            if (o is Entree e && e.Cle == cle) { Liste.SelectedItem = o; return; }
    }

    /// <summary>Ouvre chaque paramètre l'un après l'autre (essai automatique).</summary>
    public async Task<IReadOnlyList<string>> ParcourirToutAsync()
    {
        var noms = new List<string>();
        foreach (var o in Liste.Items.Cast<object>().ToList())
        {
            Liste.SelectedItem = o;
            await Task.Delay(1500);
            noms.Add(((Entree)o).Libelle);
        }
        return noms;
    }

    private void Liste_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_retour || Liste.SelectedItem is not Entree entree) return;
        if (Contenu.Content is EditeurTable { ADesModifications: true } && e.RemovedItems.Count > 0)
        {
            if (!Dialogues.Confirmer("Les modifications de cette liste ne sont pas enregistrées. Les abandonner ?"))
            {
                _retour = true;
                Liste.SelectedItem = e.RemovedItems[0];
                _retour = false;
                return;
            }
            _ecrans.Remove(((Entree)e.RemovedItems[0]!).Cle);
        }
        if (!_ecrans.TryGetValue(entree.Cle, out var ecran)) _ecrans[entree.Cle] = ecran = entree.Creer();
        Contenu.Content = ecran;
    }
}
