using System.Data;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using FgTransports.Client.Services;
using FgTransports.Donnees.Parametrage;

namespace FgTransports.Client.Vues;

/// <summary>
/// Édition d'une table de paramétrage (emballages, articles, véhicules…), construite à partir de sa description.
/// Les modifications sont enregistrées toutes ensemble avec le bouton Enregistrer.
/// </summary>
public partial class EditeurTable : UserControl, IEnregistrable
{
    public string Nom => _d?.Libelle ?? "Paramètres";

    private readonly Contexte? _ctx;
    private readonly DescripteurTable? _d;
    private DataTable? _table;
    private IDisposable? _abonnement;
    private bool _enregistrementEnCours;
    private bool _sauvegardeEnCours;

    private EditeurTable() { InitializeComponent(); }

    public EditeurTable(Contexte ctx, DescripteurTable d) : this()
    {
        _ctx = ctx;
        _d = d;
        Titre.Text = d.Libelle;
        Explication.Text = d.Explication ?? "";
        Explication.Visibility = d.Explication is null ? Visibility.Collapsed : Visibility.Visible;
        var modifiable = ctx.Droits.A(d.Droit);
        Grille.IsReadOnly = !modifiable;
        BandeauLectureSeule.Visibility = modifiable ? Visibility.Collapsed : Visibility.Visible;
        BoutonEnregistrer.IsEnabled = BoutonAnnuler.IsEnabled = modifiable;
        BoutonAjouter.Visibility = modifiable && d.AjoutPermis ? Visibility.Visible : Visibility.Collapsed;
        BoutonSupprimer.Visibility = modifiable && d.SuppressionPermise ? Visibility.Visible : Visibility.Collapsed;
        BoutonMotDePasse.Visibility = d.Table == "utilisateurs" && modifiable ? Visibility.Visible : Visibility.Collapsed;
        BoutonDebloquer.Visibility = BoutonMotDePasse.Visibility;
        BoutonParametrage.Visibility = BoutonMotDePasse.Visibility;
        BoutonImporter.Visibility = d.Table == "trajets" ? Visibility.Visible : Visibility.Collapsed;
        BoutonLogo.Visibility = d.Table == "societes" && modifiable ? Visibility.Visible : Visibility.Collapsed;
        InputBindings.Add(new KeyBinding(new CommandeSimple(() => Enregistrer_Click(this, new RoutedEventArgs())), Key.S, ModifierKeys.Control));
        // Codes qui portent une règle (statut FACTURÉ, numérotation FACTURE…) : modifiables seulement sur une ligne nouvelle.
        Grille.BeginningEdit += (_, e) =>
        {
            if (e.Row.Item is DataRowView v && v.Row.Table.Columns.Contains("id") && v["id"] is long
                && _d.Colonnes.FirstOrDefault(c => c.Nom == e.Column.SortMemberPath) is { FigeApresCreation: true })
                e.Cancel = true;
        };
        Abonner();
        Unloaded += (_, _) => { _abonnement?.Dispose(); _abonnement = null; };
        // Revenir sur l'onglet réabonne au temps réel (il est coupé quand l'onglet est quitté) et relit la table.
        Loaded += async (_, _) =>
        {
            if (_table is null) { await ConstruireAsync(); return; }
            if (_abonnement is null) { Abonner(); if (!ADesModifications) await ChargerAsync(); }
        };
    }

    private bool _signalCollegue;

    private void Abonner()
    {
        if (_ctx is null || _d is null || _abonnement is not null) return;
        _abonnement = _ctx.AbonnerTable(_d.Table, ch =>
        {
            if (_enregistrementEnCours)
            {
                // Pendant notre enregistrement, on ignore nos propres signaux… mais pas ceux d'un collègue.
                if (ch.Any(c => c.UtilisateurId != _ctx.Base.Session.UtilisateurId)) _signalCollegue = true;
                return;
            }
            if (ADesModifications) BandeauChangement.Visibility = Visibility.Visible;
            else _ = ChargerAsync();
        });
    }

    public bool ADesModifications => _table?.GetChanges() is not null;

    private async Task ConstruireAsync()
    {
        if (_ctx is null || _d is null) return;
        await Dialogues.EssayerAsync(async () =>
        {
            Grille.Columns.Clear();
            foreach (var col in _d.Colonnes)
            {
                DataGridColumn c;
                var chemin = new Binding($"[{col.Nom}]") { UpdateSourceTrigger = UpdateSourceTrigger.LostFocus, TargetNullValue = "" };
                switch (col.Type)
                {
                    case TypeColonne.Booleen:
                        c = ColonneCase(col.Nom);
                        break;
                    case TypeColonne.Reference:
                        var liste = await _ctx.Parametrage.ListeReferenceAsync(col);
                        c = new DataGridComboBoxColumn
                        {
                            ItemsSource = liste,
                            SelectedValuePath = nameof(ElementListe.Id),
                            DisplayMemberPath = nameof(ElementListe.Libelle),
                            SelectedValueBinding = new Binding($"[{col.Nom}]"),
                        };
                        break;
                    case TypeColonne.Couleur:
                        c = ColonneCouleur(col.Nom);
                        break;
                    default:
                        var t = new DataGridTextColumn { Binding = chemin };
                        if (col.Majuscules)
                        {
                            var style = new Style(typeof(TextBox), TryFindResource(typeof(TextBox)) as Style);
                            style.Setters.Add(new Setter(TextBox.CharacterCasingProperty, CharacterCasing.Upper));
                            t.EditingElementStyle = style;
                        }
                        if (col.Type is TypeColonne.Entier or TypeColonne.Decimal)
                        {
                            var droite = new Style(typeof(TextBlock));
                            droite.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Right));
                            t.ElementStyle = droite;
                        }
                        c = t;
                        break;
                }
                c.Header = new TextBlock
                {
                    Text = col.Libelle + (col.Obligatoire ? " *" : ""),
                    ToolTip = col.Aide,
                };
                c.SortMemberPath = col.Nom;
                if (col.FigeApresCreation && c.Header is TextBlock h)
                    h.ToolTip = (col.Aide is null ? "" : col.Aide + "\n") + "Se choisit à la création, puis ne change plus : le logiciel s'en sert pour ses règles.";
                c.Width = new DataGridLength(col.Largeur);
                Grille.Columns.Add(c);
            }
            await ChargerAsync();
        });
    }

    /// <summary>
    /// Retour de debug n°15 : une case se coche ou se décoche d'un seul clic (sans sélectionner la cellule d'abord).
    /// </summary>
    private DataGridTemplateColumn ColonneCase(string nom)
    {
        var caseACocher = new FrameworkElementFactory(typeof(CheckBox));
        caseACocher.SetBinding(CheckBox.IsCheckedProperty, new Binding($"[{nom}]") { UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged, Mode = BindingMode.TwoWay });
        caseACocher.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        caseACocher.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        caseACocher.SetValue(IsEnabledProperty, !Grille.IsReadOnly);
        caseACocher.SetValue(FocusableProperty, false);
        caseACocher.AddHandler(CheckBox.ClickEvent, new RoutedEventHandler((_, _) => MettreAJourEtat()));
        // Audit n°7 : une ligne en cours de saisie est d'abord validée ; sinon Échap annulait aussi le clic sur la case.
        caseACocher.AddHandler(PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler((_, _) =>
        {
            try { Grille.CommitEdit(DataGridEditingUnit.Row, true); } catch (InvalidOperationException) { }
        }));
        return new DataGridTemplateColumn { CellTemplate = new DataTemplate { VisualTree = caseACocher }, IsReadOnly = true };
    }

    /// <summary>Coche ou décoche « Utilisé » sur toutes les lignes affichées (n°15).</summary>
    private void ToutCocher(bool valeur)
    {
        if (_table is null || !_table.Columns.Contains("actif")) return;
        foreach (DataRowView v in _table.DefaultView)
            if (v["actif"] is not bool b || b != valeur) { v.BeginEdit(); v["actif"] = valeur; v.EndEdit(); }
        MettreAJourEtat();
    }

    private void ToutCocher_Click(object sender, RoutedEventArgs e) => ToutCocher(true);
    private void ToutDecocher_Click(object sender, RoutedEventArgs e) => ToutCocher(false);

    private void NonUtilises_Click(object sender, RoutedEventArgs e) => FiltrerUtilises();

    /// <summary>« Afficher les non utilisés » décoché : seuls les éléments utilisés restent à l'écran (rien n'est effacé).</summary>
    private void FiltrerUtilises()
    {
        if (_table is null || !_table.Columns.Contains("actif")) return;
        _table.DefaultView.RowFilter = CaseNonUtilises.IsChecked == true ? "" : "actif = true or actif is null";
    }

    /// <summary>
    /// Retour de test n°48 : colonne couleur = pastille + code ; un clic ouvre la palette (le code reste modifiable).
    /// </summary>
    private DataGridTemplateColumn ColonneCouleur(string nom)
    {
        var bouton = new FrameworkElementFactory(typeof(Button));
        bouton.SetValue(Button.TagProperty, nom);
        bouton.SetValue(Button.HorizontalContentAlignmentProperty, HorizontalAlignment.Left);
        bouton.SetValue(Button.PaddingProperty, new Thickness(4, 1, 4, 1));
        bouton.SetValue(Button.MarginProperty, new Thickness(0));
        bouton.SetValue(Button.MinWidthProperty, 0d);
        bouton.SetValue(Button.ToolTipProperty, "Cliquez pour choisir la couleur");
        bouton.AddHandler(Button.ClickEvent, new RoutedEventHandler(Couleur_Click));
        var pile = new FrameworkElementFactory(typeof(StackPanel));
        pile.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        var pastille = new FrameworkElementFactory(typeof(Border));
        pastille.SetValue(Border.WidthProperty, 16d);
        pastille.SetValue(Border.HeightProperty, 16d);
        pastille.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
        pastille.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0)));
        pastille.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        pastille.SetValue(Border.MarginProperty, new Thickness(0, 0, 6, 0));
        pastille.SetBinding(Border.BackgroundProperty, new Binding($"[{nom}]") { Converter = (IValueConverter)FindResource("CouleurVersPinceau") });
        var texte = new FrameworkElementFactory(typeof(TextBlock));
        texte.SetBinding(TextBlock.TextProperty, new Binding($"[{nom}]"));
        texte.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
        pile.AppendChild(pastille);
        pile.AppendChild(texte);
        bouton.AppendChild(pile);
        return new DataGridTemplateColumn { CellTemplate = new DataTemplate { VisualTree = bouton }, IsReadOnly = true };
    }

    private void Couleur_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string nom, DataContext: DataRowView ligne }) return;
        var actuelle = ligne[nom] as string;
        if (FenetreCouleur.Choisir(Window.GetWindow(this), actuelle) is { } choisie && choisie != actuelle)
        {
            ligne.BeginEdit();
            ligne[nom] = choisie;
            ligne.EndEdit();
        }
    }

    private async Task ChargerAsync()
    {
        if (_ctx is null || _d is null) return;
        BandeauChangement.Visibility = Visibility.Collapsed;
        await Dialogues.EssayerAsync(async () =>
        {
            _table = await _ctx.Parametrage.ChargerAsync(_d);
            _table.RowChanged += (_, _) => MettreAJourEtat();
            _table.RowDeleted += (_, _) => MettreAJourEtat();
            Grille.ItemsSource = _table.DefaultView;
            // Audit n°7 : pas de « Tout décocher » sur les comptes, types de compte, agences et sociétés (on bloquerait tout le monde).
            BarreUtilises.Visibility = _table.Columns.Contains("actif") && _d.Colonnes.Any(c => c is { Nom: "actif", Libelle: "Utilisé" })
                                       && _d.Table is not ("types_compte" or "utilisateurs" or "agences" or "societes")
                ? Visibility.Visible : Visibility.Collapsed;
            ToutCocherBouton.IsEnabled = ToutDecocherBouton.IsEnabled = !Grille.IsReadOnly;
            FiltrerUtilises();
            MettreAJourEtat();
        });
    }

    private void MettreAJourEtat()
    {
        if (_table is null) return;
        var n = _table.Rows.Cast<DataRow>().Count(r => r.RowState != DataRowState.Deleted);
        Etat.Text = ADesModifications ? $"{n} ligne(s) — modifications non enregistrées" : $"{n} ligne(s)";
    }

    private void Grille_CellEditEnding(object? sender, DataGridCellEditEndingEventArgs e) => Dispatcher.BeginInvoke(MettreAJourEtat);

    private async void Enregistrer_Click(object sender, RoutedEventArgs e) => await EnregistrerAsync();

    public async Task<bool> EnregistrerAsync()
    {
        if (_ctx is null || _d is null || _table is null || !BoutonEnregistrer.IsEnabled) return false;
        if (_sauvegardeEnCours) return false;   // Ctrl+S tapé deux fois : un seul enregistrement
        Grille.CommitEdit(DataGridEditingUnit.Row, true);
        if (!ADesModifications) { Notifications.Afficher("Rien à enregistrer."); return true; }
        _enregistrementEnCours = true;
        _sauvegardeEnCours = true;
        try
        {
            var ok = await Dialogues.EssayerAsync(async () =>
            {
                var bilan = await _ctx.Parametrage.EnregistrerAsync(_d, _table);
                Notifications.Afficher($"{_d.Libelle} : {bilan.Ajouts} ajout(s), {bilan.Modifications} modification(s), {bilan.Suppressions} suppression(s).");
            });
            MettreAJourEtat();
            return ok;
        }
        finally
        {
            _sauvegardeEnCours = false;
            // On ignore les signaux temps réel provoqués par notre propre enregistrement.
            await Task.Delay(500);
            _enregistrementEnCours = false;
            if (_signalCollegue)
            {
                _signalCollegue = false;
                if (ADesModifications) BandeauChangement.Visibility = Visibility.Visible;
                else _ = ChargerAsync();
            }
        }
    }

    private async void Recharger_Click(object sender, RoutedEventArgs e)
    {
        if (ADesModifications && !Dialogues.Confirmer("Abandonner les modifications non enregistrées ?")) return;
        await ChargerAsync();
    }

    private void Ajouter_Click(object sender, RoutedEventArgs e)
    {
        if (_table is null) return;
        var r = _table.NewRow();
        _table.Rows.Add(r);
        Grille.SelectedIndex = Grille.Items.Count - 1;
        Grille.ScrollIntoView(Grille.SelectedItem);
        Grille.CurrentCell = new DataGridCellInfo(Grille.SelectedItem, Grille.Columns[0]);
        Grille.Focus();
        Grille.BeginEdit();
    }

    private void Supprimer_Click(object sender, RoutedEventArgs e)
    {
        if (Grille.SelectedItem is not DataRowView v || _d is null) return;
        if (!Dialogues.Confirmer($"Supprimer la ligne « {v[_d.Colonnes[0].Nom]} » ?\n\nLa suppression sera faite quand vous cliquerez sur Enregistrer. " +
                                 "Si cet élément est utilisé ailleurs, elle sera refusée : décochez « Utilisé » à la place.")) return;
        v.Row.Delete();
        MettreAJourEtat();
    }

    private async void Logo_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Images (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg", Title = "Logo de la société" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        if (new System.IO.FileInfo(dlg.FileName).Length > 2_000_000) { Dialogues.Erreur("Image trop lourde (2 Mo au plus)."); return; }
        if (await Dialogues.EssayerAsync(() => new Donnees.Depots.DepotImpressions(_ctx.Base).DefinirLogoAsync(System.IO.File.ReadAllBytes(dlg.FileName))))
            Notifications.Afficher("Logo enregistré : il apparaîtra sur les confirmations d'affrètement.");
    }

    private async void Importer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Fichier CSV ou texte (*.csv;*.txt)|*.csv;*.txt|Tous les fichiers|*.*", Title = "Importer des trajets" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        await Dialogues.EssayerAsync(async () =>
        {
            var (ok, ko) = await _ctx.Dossiers.ImporterTrajetsAsync(dlg.FileName);
            Dialogues.Info($"{ok} trajet(s) importé(s), {ko} ligne(s) ignorée(s) (en-tête ou ligne incomplète). Les trajets déjà connus ne sont pas remplacés.");
            await ChargerAsync();
        });
    }

    private void MotDePasse_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || Grille.SelectedItem is not DataRowView v) { Dialogues.Info("Sélectionnez d'abord un utilisateur dans la liste."); return; }
        if (v["id"] is not long id) { Dialogues.Info("Enregistrez d'abord le nouvel utilisateur."); return; }
        new FenetreMotDePasseAdmin(_ctx, id, Convert.ToString(v["login"]) ?? "") { Owner = Window.GetWindow(this) }.ShowDialog();
    }

    private async void Parametrage_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || Grille.SelectedItem is not DataRowView v) { Dialogues.Info("Sélectionnez d'abord un utilisateur dans la liste."); return; }
        if (v["id"] is not long id) { Dialogues.Info("Enregistrez d'abord le nouvel utilisateur."); return; }
        if (!Dialogues.Confirmer($"À sa prochaine connexion, {v["login"]} reverra la fenêtre « Paramétrage de mon compte » " +
                                 "(coordonnées, taille des caractères, plannings, imprimantes).\n\nUn compte administrateur ne la voit jamais. Continuer ?")) return;
        if (await Dialogues.EssayerAsync(() => _ctx.Systeme.ReinitialiserParametrageAsync(id)))
        {
            Notifications.Afficher($"{v["login"]} reverra le paramétrage de son compte à sa prochaine connexion.");
            await ChargerAsync();   // la fiche a changé de version : on relit la liste pour éviter un faux conflit
        }
    }

    private async void Debloquer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || Grille.SelectedItem is not DataRowView v || v["id"] is not long id) return;
        if (await Dialogues.EssayerAsync(() => _ctx.Systeme.DebloquerAsync(id)))
        {
            Notifications.Afficher($"Compte {v["login"]} débloqué.");
            await ChargerAsync();
        }
    }
}
