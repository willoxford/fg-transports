using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ClosedXML.Excel;
using FgTransports.Client.Services;
using FgTransports.Domaine.Securite;
using FgTransports.Domaine.Tarifs;
using FgTransports.Donnees.Depots;
using Microsoft.Win32;

namespace FgTransports.Client.Vues;

/// <summary>
/// Module « Grilles tarifaires » (lot 10) : liste des grilles, saisie d'une grille en tableau (départements × tranches
/// de palettes), import / export Excel, et essai du prix proposé. Modification réservée au droit « tarifs.gerer ».
/// </summary>
public partial class FenetreGrillesTarifaires : Window
{
    public sealed record Choix(long? Id, string Texte);

    private const string ColonneDep = "dep";
    private static readonly string[] TranchesParDefaut = ["1; 2; 3-4; 5-6"];

    private readonly Contexte? _ctx;
    private readonly bool _peutModifier;
    private FicheGrille? _fiche;
    private List<Tranche> _tranches = [];
    private DataTable? _table;
    private bool _modifie, _affichage, _retourSelection;
    private IDisposable? _abonnement;

    private FenetreGrillesTarifaires() { InitializeComponent(); }

    public FenetreGrillesTarifaires(Contexte ctx) : this()
    {
        _ctx = ctx;
        _peutModifier = ctx.Droits.A(Droits.TarifsGerer);
        BoutonNouvelle.IsEnabled = BoutonDupliquer.IsEnabled = BoutonSupprimer.IsEnabled = _peutModifier;
        if (!_peutModifier) Title += " (consultation : modification réservée au droit « Créer et modifier les grilles tarifaires »)";
        EssaiDate.SelectedDate = DateTime.Today;
        Afficher(null);
        _abonnement = ctx.AbonnerTable("grilles_tarifaires", ch => { if (IsLoaded) _ = Dialogues.EssayerAsync(() => ChargerListeAsync(_fiche?.Id)); });
        Loaded += async (_, _) => await Dialogues.EssayerAsync(async () =>
        {
            var donneurs = (await ctx.Tiers.ListerAsync()).Where(t => t.EstDonneurOrdre && t.Actif && t.FusionneDansCode is null)
                .Select(t => new Choix(t.Id, $"{t.Code} — {t.RaisonSociale}")).ToList();
            ChampClient.ItemsSource = new List<Choix> { new(null, "Grille générale (tous les clients)") }.Concat(donneurs).ToList();
            EssaiClient.ItemsSource = new List<Choix> { new(null, "(aucun client : grille générale)") }.Concat(donneurs).ToList();
            EssaiClient.SelectedIndex = 0;
            await ChargerListeAsync(null);
        });
        Closing += Fermeture;
        // Mêmes raccourcis que les autres écrans : Ctrl+S enregistre la grille.
        InputBindings.Add(new KeyBinding(new CommandeSimple(() => { if (BoutonEnregistrer.IsEnabled) Enregistrer_Click(this, new RoutedEventArgs()); }),
            Key.S, ModifierKeys.Control));
        // Échap ferme, comme les autres fiches (les modifications non enregistrées sont demandées à la fermeture).
        InputBindings.Add(new KeyBinding(new CommandeSimple(Close), Key.Escape, ModifierKeys.None));
        Closed += (_, _) => _abonnement?.Dispose();
    }

    public static void Ouvrir(Contexte ctx, Window? proprietaire)
    {
        var existante = proprietaire?.OwnedWindows.OfType<FenetreGrillesTarifaires>().FirstOrDefault();
        if (existante is not null) { existante.Activate(); return; }
        new FenetreGrillesTarifaires(ctx) { Owner = proprietaire }.Show();
    }

    private void Fermeture(object? sender, CancelEventArgs e)
    {
        if (_modifie && !Dialogues.Confirmer("La grille a des changements non enregistrés. Fermer quand même (les changements seront perdus) ?"))
            e.Cancel = true;
    }

    // ------------------------------------------------------------------ liste

    private async Task ChargerListeAsync(long? choisir)
    {
        if (_ctx is null) return;
        var liste = await _ctx.Tarifs.ListerAsync();
        _retourSelection = true;
        ListeGrilles.ItemsSource = liste;
        ListeGrilles.SelectedItem = liste.FirstOrDefault(g => g.Id == choisir);
        _retourSelection = false;
        if (choisir is null && _fiche is null && liste.Count > 0) ListeGrilles.SelectedIndex = 0;
    }

    private async void ListeGrilles_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_retourSelection || _ctx is null || e.OriginalSource != ListeGrilles) return;
        if (ListeGrilles.SelectedItem is not GrilleResume g || g.Id == _fiche?.Id) return;
        if (_modifie && !Dialogues.Confirmer("La grille affichée a des changements non enregistrés. Les abandonner ?"))
        {
            _retourSelection = true;
            ListeGrilles.SelectedItem = (ListeGrilles.ItemsSource as IEnumerable<GrilleResume>)?.FirstOrDefault(x => x.Id == _fiche?.Id);
            _retourSelection = false;
            return;
        }
        await Dialogues.EssayerAsync(async () => Afficher(await _ctx.Tarifs.LireAsync(g.Id)));
    }

    // ------------------------------------------------------------------ affichage et saisie

    private void Afficher(FicheGrille? f)
    {
        _affichage = true;
        _fiche = f;
        Edition.IsEnabled = f is not null;
        ChampNom.Text = f?.Nom ?? "";
        ChampClient.SelectedItem = (ChampClient.ItemsSource as IEnumerable<Choix>)?.FirstOrDefault(c => c.Id == f?.ClientId);
        ChampDu.SelectedDate = f?.ValableDu;
        ChampAu.SelectedDate = f?.ValableAu;
        ChampActif.IsChecked = f?.Actif ?? true;
        ChampCommentaire.Text = f?.Commentaire ?? "";
        _tranches = f?.Tranches.ToList() ?? [];
        ChampTranches.Text = GrilleTarifaire.EcrireTranches(_tranches);
        ConstruireTable(f?.Prix ?? new Dictionary<(string, int), decimal>(), f?.Prix.Keys.Select(k => k.Departement));
        var lecture = !_peutModifier;
        foreach (var c in new Control[] { ChampNom, ChampClient, ChampDu, ChampAu, ChampActif, ChampCommentaire, ChampTranches,
                                          BoutonTranches, BoutonEnregistrer, BoutonAnnuler, BoutonDepartements, BoutonImporter })
            c.IsEnabled = !lecture;
        Matrice.IsReadOnly = lecture;
        Matrice.CanUserAddRows = Matrice.CanUserDeleteRows = !lecture;
        _modifie = false;
        _affichage = false;
    }

    /// <summary>Tableau départements × tranches. Les départements sont rangés : métropole dans l'ordre, puis outre-mer.</summary>
    private void ConstruireTable(IReadOnlyDictionary<(string Departement, int Tranche), decimal> prix, IEnumerable<string>? departements)
    {
        var t = new DataTable();
        t.Columns.Add(ColonneDep, typeof(string)).Caption = "Département";
        for (var i = 0; i < _tranches.Count; i++) t.Columns.Add("t" + i, typeof(string)).Caption = _tranches[i].LibelleLong;
        var ordre = GrilleTarifaire.DepartementsMetropole().Select((d, i) => (d, i)).ToDictionary(x => x.d, x => x.i);
        foreach (var dep in (departements ?? []).Distinct().OrderBy(d => ordre.GetValueOrDefault(d, 1000)).ThenBy(d => d, StringComparer.Ordinal))
        {
            var r = t.NewRow();
            r[ColonneDep] = dep;
            for (var i = 0; i < _tranches.Count; i++)
                if (prix.TryGetValue((dep, i), out var p)) r["t" + i] = p.ToString("N2", CultureInfo.CurrentCulture);
            t.Rows.Add(r);
        }
        t.AcceptChanges();
        t.RowChanged += (_, _) => MarquerModifie();
        t.RowDeleted += (_, _) => MarquerModifie();
        _table = t;
        Matrice.ItemsSource = null;
        Matrice.Columns.Clear();
        Matrice.ItemsSource = t.DefaultView;
    }

    private void Matrice_AutoGeneratingColumn(object? sender, DataGridAutoGeneratingColumnEventArgs e)
    {
        if (_table is null || !_table.Columns.Contains(e.PropertyName)) return;
        e.Column.Header = _table.Columns[e.PropertyName]!.Caption;
        e.Column.Width = e.PropertyName == ColonneDep ? new DataGridLength(95) : new DataGridLength(105);
    }

    private void Matrice_CellEditEnding(object? sender, DataGridCellEditEndingEventArgs e) => MarquerModifie();

    private void Champ_Changed(object sender, RoutedEventArgs e) => MarquerModifie();

    private void MarquerModifie()
    {
        if (_affichage || _fiche is null) return;
        _modifie = true;
        Etat.Text = "Changements non enregistrés.";
    }

    /// <summary>Lit le tableau tel qu'il est à l'écran (mêmes contrôles qu'un import Excel).</summary>
    private MatriceGrille LireTable()
    {
        Matrice.CommitEdit(DataGridEditingUnit.Row, true);
        var lignes = new List<IReadOnlyList<string?>> { new List<string?> { "Département" }.Concat(_tranches.Select(t => (string?)t.Libelle)).ToList() };
        if (_table is not null)
            foreach (DataRow r in _table.Rows)
                if (r.RowState != DataRowState.Deleted)
                    lignes.Add(r.ItemArray.Select(v => v is DBNull ? null : Convert.ToString(v, CultureInfo.CurrentCulture)).ToList());
        return GrilleTarifaire.LireMatrice(lignes);
    }

    private void Tranches_Click(object sender, RoutedEventArgs e)
    {
        var (nouvelles, problemes) = GrilleTarifaire.LireTranches(ChampTranches.Text);
        if (problemes.Count > 0) { Dialogues.Info(string.Join("\n", problemes)); return; }
        var actuel = LireTable();
        if (actuel.Problemes.Count > 0) { Dialogues.Info("Corrigez d'abord le tableau :\n" + string.Join("\n", actuel.Problemes.Take(15))); return; }
        // Les prix suivent leur tranche ; ceux d'une tranche supprimée ou changée sont perdus (on prévient).
        var prix = new Dictionary<(string, int), decimal>();
        var perdus = 0;
        foreach (var ((dep, i), p) in actuel.Prix)
        {
            var j = nouvelles.ToList().IndexOf(actuel.Tranches[i]);
            if (j >= 0) prix[(dep, j)] = p; else perdus++;
        }
        if (perdus > 0 && !Dialogues.Confirmer($"{perdus} prix sont dans des tranches qui disparaissent ou changent : ils seront effacés. Continuer ?")) return;
        _tranches = nouvelles.ToList();
        ChampTranches.Text = GrilleTarifaire.EcrireTranches(_tranches);
        var deps = _table?.Rows.Cast<DataRow>().Where(r => r.RowState != DataRowState.Deleted)
            .Select(r => GrilleTarifaire.NormaliserDepartement(Convert.ToString(r[ColonneDep]))).OfType<string>().ToList();
        ConstruireTable(prix, deps);
        MarquerModifie();
    }

    private void Departements_Click(object sender, RoutedEventArgs e)
    {
        var actuel = LireTable();
        if (actuel.Problemes.Count > 0) { Dialogues.Info("Corrigez d'abord le tableau :\n" + string.Join("\n", actuel.Problemes.Take(15))); return; }
        var deps = actuel.Prix.Keys.Select(k => k.Departement)
            .Concat(_table?.Rows.Cast<DataRow>().Where(r => r.RowState != DataRowState.Deleted)
                .Select(r => GrilleTarifaire.NormaliserDepartement(Convert.ToString(r[ColonneDep]))).OfType<string>() ?? [])
            .Concat(GrilleTarifaire.DepartementsMetropole());
        ConstruireTable(actuel.Prix, deps);
        MarquerModifie();
    }

    // ------------------------------------------------------------------ actions

    private bool Abandonner() => !_modifie || Dialogues.Confirmer("La grille affichée a des changements non enregistrés. Les abandonner ?");

    private void Nouvelle_Click(object sender, RoutedEventArgs e)
    {
        if (!Abandonner()) return;
        _retourSelection = true; ListeGrilles.SelectedItem = null; _retourSelection = false;
        var f = new FicheGrille
        {
            Nom = "Nouvelle grille",
            ValableDu = new DateTime(DateTime.Today.Year, 1, 1),
            Tranches = GrilleTarifaire.LireTranches(TranchesParDefaut[0]).Tranches.ToList(),
        };
        Afficher(f);
        ConstruireTable(f.Prix, GrilleTarifaire.DepartementsMetropole());
        _modifie = true;
        Etat.Text = "Nouvelle grille : choisissez pour qui, tapez les prix, puis « Enregistrer ».";
        ChampNom.Focus();
        ChampNom.SelectAll();
    }

    private void Dupliquer_Click(object sender, RoutedEventArgs e)
    {
        if (_fiche is null) { Dialogues.Info("Choisissez d'abord la grille à copier."); return; }
        var lu = LireTable();
        if (lu.Problemes.Count > 0) { Dialogues.Info("Corrigez d'abord le tableau :\n" + string.Join("\n", lu.Problemes.Take(15))); return; }
        var copie = new FicheGrille
        {
            Nom = ChampNom.Text.Trim() + " (copie)",
            ClientId = (ChampClient.SelectedItem as Choix)?.Id,
            ValableDu = ChampDu.SelectedDate,
            ValableAu = ChampAu.SelectedDate,
            Actif = ChampActif.IsChecked == true,
            Commentaire = ChampCommentaire.Text,
            Tranches = lu.Tranches.ToList(),
            Prix = lu.Prix.ToDictionary(k => k.Key, k => k.Value),
        };
        _retourSelection = true; ListeGrilles.SelectedItem = null; _retourSelection = false;
        Afficher(copie);
        _modifie = true;
        Etat.Text = "Copie : changez le client ou les dates de validité, puis « Enregistrer ».";
    }

    private async void Supprimer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || _fiche is null) return;
        if (_fiche.Id == 0) { Afficher(null); return; }
        if (!Dialogues.Confirmer($"Supprimer la grille « {_fiche.Nom} » et tous ses prix ?\nLes dossiers déjà saisis ne changent pas.")) return;
        if (await Dialogues.EssayerAsync(() => _ctx.Tarifs.SupprimerAsync(_fiche.Id, _fiche.Version)))
        {
            _modifie = false;
            Afficher(null);
            await Dialogues.EssayerAsync(() => ChargerListeAsync(null));
        }
    }

    private async void Annuler_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || _fiche is null || !Abandonner()) return;
        _modifie = false;
        if (_fiche.Id == 0) Afficher(null);
        else await Dialogues.EssayerAsync(async () => Afficher(await _ctx.Tarifs.LireAsync(_fiche.Id)));
    }

    private async void Enregistrer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || _fiche is null) return;
        var (tranchesTapees, pbTranches) = GrilleTarifaire.LireTranches(ChampTranches.Text);
        if (pbTranches.Count == 0 && !tranchesTapees.SequenceEqual(_tranches))
        {
            Dialogues.Info("Vous avez changé les tranches sans cliquer sur « Appliquer les tranches ». Cliquez dessus d'abord.");
            return;
        }
        var lu = LireTable();
        if (lu.Problemes.Count > 0) { Dialogues.Info("À corriger avant d'enregistrer :\n" + string.Join("\n", lu.Problemes.Take(20))); return; }
        var g = new FicheGrille
        {
            Id = _fiche.Id,
            Version = _fiche.Version,
            Nom = ChampNom.Text.Trim(),
            ClientId = (ChampClient.SelectedItem as Choix)?.Id,
            ValableDu = ChampDu.SelectedDate,
            ValableAu = ChampAu.SelectedDate,
            Actif = ChampActif.IsChecked == true,
            Commentaire = ChampCommentaire.Text,
            Tranches = lu.Tranches.ToList(),
            Prix = lu.Prix.ToDictionary(k => k.Key, k => k.Value),
        };
        long id = 0;
        if (!await Dialogues.EssayerAsync(async () => id = await _ctx.Tarifs.EnregistrerAsync(g))) return;
        _modifie = false;
        await Dialogues.EssayerAsync(async () =>
        {
            Afficher(await _ctx.Tarifs.LireAsync(id));
            await ChargerListeAsync(id);
        });
        Etat.Text = $"Grille enregistrée : {lu.Prix.Count} prix, {lu.Prix.Keys.Select(k => k.Departement).Distinct().Count()} département(s).";
        Notifications.Afficher("Grille tarifaire enregistrée");
    }

    private void Importer_Click(object sender, RoutedEventArgs e)
    {
        if (_fiche is null) { Dialogues.Info("Créez d'abord une grille (« Nouvelle grille »), puis importez ses prix."); return; }
        var dlg = new OpenFileDialog { Title = "Grille tarifaire Excel", Filter = "Classeur Excel (*.xlsx)|*.xlsx" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            List<IReadOnlyList<string?>> lignes;
            using (var classeur = new XLWorkbook(dlg.FileName))
            {
                var plage = classeur.Worksheets.First().RangeUsed();
                lignes = plage is null ? [] : plage.Rows().Select(r => (IReadOnlyList<string?>)r.Cells(1, plage.ColumnCount())
                    .Select(c => c.IsEmpty() ? null : c.DataType == XLDataType.Number ? c.GetDouble().ToString(CultureInfo.InvariantCulture) : c.GetFormattedString()).ToList()).ToList();
            }
            var m = GrilleTarifaire.LireMatrice(lignes);
            if (m.Problemes.Count > 0)
            {
                Dialogues.Info("Le fichier n'a pas été importé :\n" + string.Join("\n", m.Problemes.Take(20)) +
                               "\n\nPrésentation attendue : en ligne 1, « Département » puis les tranches (1, 2, 3-4…) ; ensuite une ligne par département.");
                return;
            }
            if (_table is { Rows.Count: > 0 } && !Dialogues.Confirmer($"Remplacer les tranches et les prix affichés par ceux du fichier ({m.Prix.Count} prix) ?")) return;
            _tranches = m.Tranches.ToList();
            ChampTranches.Text = GrilleTarifaire.EcrireTranches(_tranches);
            ConstruireTable(m.Prix, m.Prix.Keys.Select(k => k.Departement));
            MarquerModifie();
            Etat.Text = $"Fichier lu : {m.Prix.Count} prix. Vérifiez, puis « Enregistrer ».";
        }
        catch (IOException) { Dialogues.Info("Le fichier est ouvert dans Excel : fermez-le, puis recommencez."); }
        catch (Exception ex) { Dialogues.Erreur(ex); }
    }

    private void Exporter_Click(object sender, RoutedEventArgs e)
    {
        if (_fiche is null) return;
        var lu = LireTable();
        if (lu.Problemes.Count > 0) { Dialogues.Info("Corrigez d'abord le tableau :\n" + string.Join("\n", lu.Problemes.Take(15))); return; }
        var nom = string.Concat((ChampNom.Text.Trim() == "" ? "Grille" : ChampNom.Text.Trim()).Split(Path.GetInvalidFileNameChars()));
        var dlg = new SaveFileDialog { Title = "Exporter la grille", FileName = nom + ".xlsx", Filter = "Classeur Excel (*.xlsx)|*.xlsx" };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            using var classeur = new XLWorkbook();
            var f = classeur.Worksheets.Add("Grille");
            f.Cell(1, 1).Value = "Département";
            for (var j = 0; j < lu.Tranches.Count; j++) f.Cell(1, j + 2).Value = lu.Tranches[j].Libelle;
            f.Row(1).Style.Font.Bold = true;
            var ordre = GrilleTarifaire.DepartementsMetropole().Select((d, i) => (d, i)).ToDictionary(x => x.d, x => x.i);
            var deps = lu.Prix.Keys.Select(k => k.Departement).Distinct().OrderBy(d => ordre.GetValueOrDefault(d, 1000)).ThenBy(d => d, StringComparer.Ordinal).ToList();
            for (var i = 0; i < deps.Count; i++)
            {
                f.Cell(i + 2, 1).Value = deps[i];
                f.Cell(i + 2, 1).Style.NumberFormat.Format = "@";
                for (var j = 0; j < lu.Tranches.Count; j++)
                    if (lu.Prix.TryGetValue((deps[i], j), out var p)) { f.Cell(i + 2, j + 2).Value = p; f.Cell(i + 2, j + 2).Style.NumberFormat.Format = "#,##0.00"; }
            }
            f.SheetView.FreezeRows(1);
            f.Columns().AdjustToContents();
            classeur.SaveAs(dlg.FileName);
            Impression.Ouvrir(dlg.FileName);
        }
        catch (IOException) { Dialogues.Info("Le fichier est ouvert dans Excel : fermez-le, puis recommencez."); }
        catch (Exception ex) { Dialogues.Erreur(ex); }
    }

    private async void Essayer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var dep = GrilleTarifaire.NormaliserDepartement(EssaiDepartement.Text);
        if (dep is null) { EssaiResultat.Text = "Tapez un département (33, 2A, 971…)."; return; }
        if (!int.TryParse(EssaiPalettes.Text.Trim(), out var pal) || pal < 1) { EssaiResultat.Text = "Tapez un nombre de palettes (1 ou plus)."; return; }
        await Dialogues.EssayerAsync(async () =>
        {
            var p = await _ctx.Tarifs.ProposerAsync((EssaiClient.SelectedItem as Choix)?.Id, dep, pal, EssaiDate.SelectedDate ?? DateTime.Today);
            EssaiResultat.Text = p is null
                ? $"Hors grille : pas de prix pour le {dep} et {pal} palette(s)" + (await _ctx.Tarifs.ModuleActifAsync() ? "." : " (le module est désactivé dans les Paramètres).")
                : $"{p.Prix:N2} € — grille « {p.GrilleNom} »{(p.GrilleClient ? " du client" : " générale")}, tranche {p.Tranche.LibelleLong}"
                  + (_modifie ? " (grilles enregistrées seulement)" : "");
        });
    }
}
