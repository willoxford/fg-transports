using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using ClosedXML.Excel;
using FgTransports.Client.Services;
using FgTransports.Domaine.Securite;
using Microsoft.Win32;

namespace FgTransports.Client.Controles;

/// <summary>
/// Liste façon tableur, utilisée partout : tri, colonnes déplaçables et masquables, regroupement par colonne,
/// disposition mémorisée par utilisateur (« Enregistrer le modèle »), export Excel, sélection multiple,
/// infobulle sur chaque cellule (aucun texte tronqué sans infobulle).
/// </summary>
public class GrilleTableur : DataGrid
{
    /// <summary>Nom sous lequel la disposition des colonnes est mémorisée pour l'utilisateur.</summary>
    public string? NomDisposition { get; set; }

    /// <summary>Titre utilisé pour l'export Excel.</summary>
    public string TitreExport { get; set; } = "Liste";

    public Contexte? Contexte { get; set; }

    private string? _dispositionParDefaut;

    /// <summary>
    /// Vrai pendant qu'on tire un en-tête (déplacer ou élargir une colonne). Les listes rafraîchies en temps réel
    /// attendent la fin du geste (<see cref="ManipulationColonnesTerminee"/>) : sinon la colonne saute sous la souris.
    /// </summary>
    public bool ColonneEnManipulation { get; private set; }
    public event EventHandler? ManipulationColonnesTerminee;

    private void FinManipulation()
    {
        if (!ColonneEnManipulation) return;
        ColonneEnManipulation = false;
        ManipulationColonnesTerminee?.Invoke(this, EventArgs.Empty);
    }

    static GrilleTableur()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(GrilleTableur), new FrameworkPropertyMetadata(typeof(DataGrid)));
    }

    public GrilleTableur()
    {
        SetResourceReference(StyleProperty, typeof(DataGrid));
        IsReadOnly = true;
        Loaded += (_, _) =>
        {
            _dispositionParDefaut ??= Capturer();
            AjouterMenuEntetes();
        };
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Copy, (_, e) => { OnExecutedCopy(e); }));
        PreviewMouseLeftButtonUp += (_, _) => FinManipulation();
        LostMouseCapture += (_, _) => { if (Mouse.LeftButton != MouseButtonState.Pressed) FinManipulation(); };
        ColumnReordered += (_, _) => FinManipulation();
    }

    protected override void OnLoadingRow(DataGridRowEventArgs e)
    {
        base.OnLoadingRow(e);
    }

    // ------------------------------------------------------------------ disposition des colonnes

    private sealed record EtatColonne(string Cle, int Ordre, double Largeur, bool Visible);

    private static string Cle(DataGridColumn c) => c.SortMemberPath is { Length: > 0 } s ? s : Convert.ToString(c.Header) ?? "";

    private string Capturer()
        => JsonSerializer.Serialize(Columns.Select(c => new EtatColonne(Cle(c), c.DisplayIndex,
            c.Width.IsAbsolute ? c.Width.Value : c.ActualWidth, c.Visibility == Visibility.Visible)).ToList());

    private void Appliquer(string json)
    {
        List<EtatColonne>? etats;
        try { etats = JsonSerializer.Deserialize<List<EtatColonne>>(json); } catch { return; }
        if (etats is null) return;
        var parCle = Columns.ToDictionary(Cle);
        foreach (var e in etats.OrderBy(e => e.Ordre))
        {
            if (!parCle.TryGetValue(e.Cle, out var c)) continue;
            c.Visibility = e.Visible ? Visibility.Visible : Visibility.Collapsed;
            if (e.Largeur > 10) c.Width = new DataGridLength(e.Largeur);
            if (e.Ordre >= 0 && e.Ordre < Columns.Count) c.DisplayIndex = e.Ordre;
        }
    }

    /// <summary>Recharge la disposition enregistrée par l'utilisateur.</summary>
    public async Task ChargerDispositionAsync()
    {
        if (Contexte is null || NomDisposition is null) return;
        _dispositionParDefaut ??= Capturer();
        try
        {
            var json = await Contexte.Systeme.LirePreferenceAsync("disposition." + NomDisposition);
            if (json is not null) Appliquer(json);
        }
        catch { /* disposition illisible : on garde celle par défaut */ }
    }

    public async Task EnregistrerDispositionAsync()
    {
        if (Contexte is null || NomDisposition is null) return;
        if (await Dialogues.EssayerAsync(() => Contexte.Systeme.EcrirePreferenceAsync("disposition." + NomDisposition, Capturer())))
            Notifications.Afficher("Modèle de la liste enregistré pour vous.");
    }

    /// <summary>
    /// « Ajuster les colonnes » (retour de test, 16/12/2026) : chaque colonne visible prend la largeur de son contenu
    /// (en-tête et lignes affichées), puis la place libre de la liste est répartie entre elles. Seules les largeurs
    /// changent : l'ordre et l'emplacement des colonnes restent tels quels. Rien n'est enregistré (« Enregistrer le modèle »).
    /// </summary>
    public void AjusterColonnes()
    {
        var visibles = Columns.Where(c => c.Visibility == Visibility.Visible).ToList();
        if (visibles.Count == 0 || !IsLoaded) return;
        foreach (var c in visibles) c.Width = DataGridLength.Auto;
        UpdateLayout();
        var largeurs = visibles.Select(c => Domaine.Ecrans.LargeurColonnes.Contenu(c.ActualWidth)).ToList();
        var disponible = ActualWidth - SystemParameters.VerticalScrollBarWidth - BorderThickness.Left - BorderThickness.Right - 4;
        var finales = Domaine.Ecrans.LargeurColonnes.Repartir(largeurs, disponible);
        for (var i = 0; i < visibles.Count; i++) visibles[i].Width = new DataGridLength(finales[i]);
    }

    private void RetablirDisposition()
    {
        if (_dispositionParDefaut is not null) Appliquer(_dispositionParDefaut);
    }

    // ------------------------------------------------------------------ menu des en-têtes de colonnes

    private void AjouterMenuEntetes()
    {
        var style = new Style(typeof(DataGridColumnHeader), TryFindResource(typeof(DataGridColumnHeader)) as Style);
        style.Setters.Add(new EventSetter(ContextMenuOpeningEvent, new ContextMenuEventHandler(OuvertureMenuEntete)));
        style.Setters.Add(new EventSetter(PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler((_, _) => ColonneEnManipulation = true)));
        style.Setters.Add(new Setter(ContextMenuProperty, new ContextMenu()));
        ColumnHeaderStyle = style;
    }

    private void OuvertureMenuEntete(object sender, ContextMenuEventArgs e)
    {
        if (sender is not DataGridColumnHeader { Column: { } colonne } entete) return;
        var menu = new ContextMenu();
        menu.Items.Add(Element("Masquer cette colonne", () => colonne.Visibility = Visibility.Collapsed,
            Columns.Count(c => c.Visibility == Visibility.Visible) > 1));
        var afficher = new MenuItem { Header = "Colonnes affichées" };
        foreach (var c in Columns.OrderBy(c => c.DisplayIndex))
        {
            var col = c;
            var item = new MenuItem { Header = Convert.ToString(c.Header), IsCheckable = true, IsChecked = c.Visibility == Visibility.Visible, StaysOpenOnClick = true };
            item.Click += (_, _) => col.Visibility = item.IsChecked ? Visibility.Visible : Visibility.Collapsed;
            afficher.Items.Add(item);
        }
        menu.Items.Add(afficher);
        menu.Items.Add(new Separator());
        menu.Items.Add(Element($"Regrouper par « {colonne.Header} »", () => Regrouper(colonne), !string.IsNullOrEmpty(colonne.SortMemberPath)));
        menu.Items.Add(Element("Retirer les regroupements", () => Items.GroupDescriptions.Clear(), Items.GroupDescriptions.Count > 0));
        menu.Items.Add(new Separator());
        menu.Items.Add(Element("Ajuster la largeur des colonnes", AjusterColonnes));
        menu.Items.Add(Element("Enregistrer le modèle (pour moi)", () => _ = EnregistrerDispositionAsync(), NomDisposition is not null));
        menu.Items.Add(Element("Revenir à la disposition d'origine", RetablirDisposition));
        entete.ContextMenu = menu;
    }

    private static MenuItem Element(string titre, Action action, bool actif = true)
    {
        var m = new MenuItem { Header = titre, IsEnabled = actif };
        m.Click += (_, _) => action();
        return m;
    }

    /// <summary>Regroupe les lignes par la valeur d'une colonne (avec le nombre de lignes du groupe).</summary>
    public void Regrouper(DataGridColumn colonne)
    {
        if (string.IsNullOrEmpty(colonne.SortMemberPath)) return;
        Items.GroupDescriptions.Clear();
        Items.GroupDescriptions.Add(new PropertyGroupDescription(colonne.SortMemberPath));
        if (GroupStyle.Count == 0) GroupStyle.Add(StyleGroupe());
    }

    private static GroupStyle StyleGroupe()
    {
        var entete = new FrameworkElementFactory(typeof(TextBlock));
        entete.SetBinding(TextBlock.TextProperty, new MultiBinding
        {
            StringFormat = "{0}  ({1})",
            Bindings = { new Binding("Name"), new Binding("ItemCount") },
        });
        entete.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
        entete.SetValue(TextBlock.MarginProperty, new Thickness(4, 6, 0, 2));
        entete.SetResourceReference(TextBlock.ForegroundProperty, "Primaire");
        return new GroupStyle { HeaderTemplate = new DataTemplate { VisualTree = entete } };
    }

    // ------------------------------------------------------------------ export Excel

    /// <summary>Exporte les lignes affichées (filtrées, dans l'ordre et avec les colonnes visibles) vers Excel.</summary>
    public async Task ExporterExcelAsync()
    {
        if (Contexte is not null && !Contexte.Droits.A(Droits.ExportExcel))
        {
            Dialogues.Erreur("Vous n'avez pas le droit d'exporter vers Excel.");
            return;
        }
        var dlg = new SaveFileDialog
        {
            Filter = "Classeur Excel (*.xlsx)|*.xlsx",
            FileName = $"{TitreExport} {DateTime.Now:yyyy-MM-dd HH-mm}.xlsx",
        };
        if (dlg.ShowDialog() != true) return;

        var colonnes = Columns.Where(c => c.Visibility == Visibility.Visible).OrderBy(c => c.DisplayIndex).ToList();
        var lignes = Items.Cast<object>().Where(i => i != CollectionView.NewItemPlaceholder).ToList();
        using (var classeur = new XLWorkbook())
        {
            var feuille = classeur.Worksheets.Add(TitreExport.Length > 31 ? TitreExport[..31] : TitreExport);
            for (var j = 0; j < colonnes.Count; j++)
            {
                feuille.Cell(1, j + 1).Value = Convert.ToString(colonnes[j].Header);
                feuille.Cell(1, j + 1).Style.Font.Bold = true;
            }
            for (var i = 0; i < lignes.Count; i++)
            for (var j = 0; j < colonnes.Count; j++)
                Ecrire(feuille.Cell(i + 2, j + 1), ValeurCellule(lignes[i], colonnes[j]));
            feuille.SheetView.FreezeRows(1);
            feuille.RangeUsed()?.SetAutoFilter();
            feuille.Columns().AdjustToContents(1, Math.Min(lignes.Count + 1, 500));
            classeur.SaveAs(dlg.FileName);
        }
        if (Contexte is not null)
            await Contexte.Base.JournaliserAsync("export", null, "EXPORT_EXCEL", $"Export Excel « {TitreExport} » ({lignes.Count} lignes)");
        Notifications.Afficher($"{lignes.Count} lignes exportées vers {Path.GetFileName(dlg.FileName)}.");
    }

    private static void Ecrire(IXLCell cellule, object? v)
    {
        switch (v)
        {
            case null or DBNull: break;
            case decimal d: cellule.Value = d; break;
            case double d: cellule.Value = d; break;
            case int n: cellule.Value = n; break;
            case long n: cellule.Value = n; break;
            case bool b: cellule.Value = b ? "Oui" : "Non"; break;
            case DateTime dt:
                cellule.Value = dt.Kind == DateTimeKind.Utc ? dt.ToLocalTime() : dt;
                cellule.Style.DateFormat.Format = dt.TimeOfDay == TimeSpan.Zero ? "dd/mm/yyyy" : "dd/mm/yyyy hh:mm";
                break;
            default: cellule.Value = Convert.ToString(v, CultureInfo.CurrentCulture); break;
        }
    }

    /// <summary>Valeur d'une cellule, lue à partir du chemin de liaison de la colonne.</summary>
    public static object? ValeurCellule(object ligne, DataGridColumn colonne)
    {
        var chemin = (colonne as DataGridBoundColumn)?.Binding is Binding b ? b.Path?.Path : colonne.SortMemberPath;
        if (string.IsNullOrEmpty(chemin)) return null;
        object? courant = ligne;
        foreach (var morceau in chemin.Split('.'))
        {
            if (courant is null) return null;
            if (courant is DataRowView drv)
            {
                var nom = morceau.Trim('[', ']');
                courant = drv.Row.Table.Columns.Contains(nom) ? drv[nom] : null;
                continue;
            }
            // « DatesEtapes[12] » : une entrée d'un dictionnaire (colonnes ajoutées selon le paramétrage).
            var crochet = morceau.IndexOf('[');
            var nomPropriete = crochet > 0 ? morceau[..crochet] : morceau;
            var p = courant.GetType().GetProperty(nomPropriete, BindingFlags.Public | BindingFlags.Instance);
            courant = p?.GetValue(courant);
            if (crochet > 0 && courant is System.Collections.IDictionary dico)
            {
                var cle = morceau[(crochet + 1)..].TrimEnd(']');
                courant = dico.Contains(cle) ? dico[cle] : null;
            }
        }
        return courant;
    }
}

/// <summary>
/// Filtre instantané d'une liste : chaque mot tapé doit se retrouver dans le texte de la ligne (sans tenir compte des accents ni des majuscules).
/// </summary>
public static class FiltreInstantane
{
    public static void Appliquer(ICollectionView vue, string? saisie, Func<object, string> texteLigne)
    {
        var mots = Domaine.Texte.Normalisation.Mots(saisie);
        vue.Filter = mots.Count == 0
            ? null
            : o =>
            {
                var t = Domaine.Texte.Normalisation.Comparable(texteLigne(o));
                return mots.All(m => t.Contains(m, StringComparison.Ordinal));
            };
    }
}
