using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using FgTransports.Client.Services;
using FgTransports.Donnees.Depots;
using FgTransports.Domaine.Securite;

namespace FgTransports.Client.Vues;

/// <summary>Liste D-ROUTE : les dossiers, avec filtres compacts, totaux, statuts en couleur et libellé.</summary>
public partial class ListeDossiers : UserControl
{
    private readonly Contexte? _ctx;
    private readonly ObservableCollection<DossierLigne> _lignes = [];
    private readonly ICollectionView _vue;
    private readonly DispatcherTimer _frappe = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private IReadOnlyList<StatutListe> _statuts = [];
    private bool _pret;
    private int _derniereRequete;
    private int? _limite;
    private bool _tronquee;

    private ListeDossiers()
    {
        InitializeComponent();
        _vue = CollectionViewSource.GetDefaultView(_lignes);
        // Retour de debug n°20 : par défaut, les derniers dossiers créés en haut (un clic sur un en-tête change le tri).
        _vue.SortDescriptions.Add(new SortDescription(nameof(DossierLigne.CreeLe), ListSortDirection.Descending));
        Grille.ItemsSource = _vue;
        ColonneDateC.SortDirection = ListSortDirection.Descending;
        _frappe.Tick += (_, _) => { _frappe.Stop(); FiltrerTexte(); };
    }

    public ListeDossiers(Contexte ctx) : this()
    {
        _ctx = ctx;
        Grille.Contexte = ctx;
        FiltreTiers.Contexte = ctx;
        FiltreTiers.TiersChange += () => { if (_pret) _ = ChargerAsync(); };
        BoutonAjouter.IsEnabled = BoutonDupliquer.IsEnabled = ctx.Droits.A(Droits.DossiersCreer);
        BoutonStatut.IsEnabled = MenuStatut.IsEnabled = ctx.Droits.A(Droits.DossiersStatut);
        BoutonExport.IsEnabled = ctx.Droits.A(Droits.ExportExcel);
        MenuInserer.Visibility = MenuDegrouper.Visibility = ctx.Droits.A(Droits.GroupagesModifier) ? Visibility.Visible : Visibility.Collapsed;
        BoutonArchiver.Visibility = MenuArchiver.Visibility = ctx.Droits.A(Droits.DossiersArchiver) ? Visibility.Visible : Visibility.Collapsed;
        BoutonSupprimer.Visibility = MenuSupprimer.Visibility = ctx.Droits.A(Droits.DossiersSupprimer) ? Visibility.Visible : Visibility.Collapsed;
        ctx.AbonnerTable("dossiers", async ch => await AppliquerChangementsAsync(ch));
        Grille.ManipulationColonnesTerminee += async (_, _) =>
        {
            if (_enAttente.Count == 0) return;
            var ch = _enAttente.ToList();
            _enAttente.Clear();
            await AppliquerChangementsAsync(ch);
        };
        InputBindings.Add(new KeyBinding(new CommandeSimple(() => Dupliquer_Click(this, new RoutedEventArgs())), Key.D, ModifierKeys.Control));
        Loaded += async (_, _) =>
        {
            if (_pret) return;
            await Dialogues.EssayerAsync(async () =>
            {
                var depot = ctx.Dossiers;
                Utilisateur.ItemsSource = (await depot.UtilisateursAsync()).Prepend(new ElementCode { Id = 0, Libelle = "Tous" }).ToList();
                Utilisateur.SelectedIndex = 0;
                Agence.ItemsSource = (await depot.AgencesAsync()).Prepend(new ElementCode { Id = 0, Libelle = "Toutes" }).ToList();
                Agence.SelectedIndex = 0;
                _statuts = await depot.StatutsAsync();
            });
            await Grille.ChargerDispositionAsync();
            _pret = true;
            await ChargerAsync();
        };
    }

    public void PlacerDansRecherche() { Recherche.Focus(); Recherche.SelectAll(); }

    public Task ActualiserAsync() => ChargerAsync();

    private async void Actualiser_Click(object sender, RoutedEventArgs e) => await ChargerAsync();

    public async void ExporterExcel() => await Dialogues.EssayerAsync(Grille.ExporterExcelAsync);

    private const int IndexTout = 8, IndexDatesChoisies = 9;

    /// <summary>Affiche tous les dossiers d'un tiers, quelle que soit la date (bouton « Voir ses dossiers » de la fiche tiers).</summary>
    public void FiltrerSurTiers(TiersLigne t)
    {
        var pret = _pret; // écran pas encore affiché : il chargera lui-même avec ces filtres
        _pret = false;
        Periode.SelectedIndex = IndexTout;
        FiltreTiers.Choisir(t);
        _pret = pret;
        if (pret) _ = ChargerAsync();
    }

    private (DateTime? Du, DateTime? Au) Bornes()
    {
        var auj = DateTime.Today;
        var lundi = auj.AddDays(-(((int)auj.DayOfWeek + 6) % 7));
        var mois = new DateTime(auj.Year, auj.Month, 1);
        return Periode.SelectedIndex switch
        {
            0 => (auj, auj),
            1 => (auj.AddDays(1), auj.AddDays(1)),
            2 => (lundi, lundi.AddDays(6)),
            3 => (mois, mois.AddMonths(1).AddDays(-1)),
            4 => (mois.AddMonths(-1), mois.AddDays(-1)),
            5 => (mois.AddMonths(-2), mois.AddMonths(1).AddDays(-1)),
            6 => (new DateTime(auj.Year, 1, 1), new DateTime(auj.Year, 12, 31)),
            7 => (new DateTime(auj.Year - 1, 1, 1), new DateTime(auj.Year - 1, 12, 31)),
            IndexTout => (null, null),
            _ => (Du.SelectedDate, Au.SelectedDate),
        };
    }

    /// <summary>Le filtre affiché à l'écran.</summary>
    private FiltreDossiers Filtre()
    {
        var (du, au) = Bornes();
        return new FiltreDossiers(du, au,
            (Utilisateur.SelectedItem as ElementCode)?.Id is > 0 and var u ? u : null,
            (Agence.SelectedItem as ElementCode)?.Id is > 0 and var a ? a : null,
            FiltreTiers.TiersChoisi?.Id,
            string.IsNullOrWhiteSpace(CpVille.Text) ? null : CpVille.Text.Trim(),
            string.IsNullOrWhiteSpace(Pays.Text) ? null : Pays.Text.Trim());
    }

    private async Task ChargerAsync()
    {
        if (_ctx is null || !_pret) return;
        var requete = ++_derniereRequete;
        await Dialogues.EssayerAsync(async () =>
        {
            _limite ??= await _ctx.Dossiers.LimiteListeAsync();
            var f = Filtre() with { Limite = _limite.Value + 1 };
            var selection = (Grille.SelectedItem as DossierLigne)?.Id;
            var liste = await _ctx.Dossiers.ListerAsync(f);
            // n°21 : limite atteinte → on le dit (au lieu de couper la liste en silence).
            // Une recherche plus récente a été lancée pendant celle-ci (filtres changés vite) : on garde la plus récente.
            if (requete != _derniereRequete) return;
            _tronquee = liste.Count > _limite.Value;
            if (_tronquee) liste = liste.Take(_limite.Value).ToList();
            // Pas de DeferRefresh ici : une ListCollectionView refuse que sa source change pendant un report.
            {
                _lignes.Clear();
                foreach (var l in liste) _lignes.Add(l);
            }
            FiltrerTexte();
            if (selection is not null) Selectionner(selection.Value);
        });
    }

    // Changements reçus pendant qu'on tire une colonne : appliqués à la fin du geste.
    private readonly List<Donnees.Changement> _enAttente = [];

    private async Task AppliquerChangementsAsync(IReadOnlyList<Donnees.Changement> changements)
    {
        if (_ctx is null || !_pret) return;
        if (Grille.ColonneEnManipulation) { _enAttente.AddRange(changements); return; }
        if (changements.Count > 30) { await ChargerAsync(); return; }
        try
        {
            // Les dossiers changés sont relus avec les filtres de l'écran : un dossier hors filtre n'apparaît pas (et en sort s'il n'y répond plus).
            var ids = changements.Select(c => c.Id).OfType<long>().Distinct().ToList();
            var lus = (await _ctx.Dossiers.ListerAsync(Filtre() with { Ids = ids })).ToDictionary(l => l.Id);
            foreach (var id in ids)
            {
                var ancienne = _lignes.FirstOrDefault(l => l.Id == id);
                var ligne = lus.GetValueOrDefault(id);
                if (ancienne is not null)
                {
                    var i = _lignes.IndexOf(ancienne);
                    if (ligne is null) _lignes.RemoveAt(i); else _lignes[i] = ligne;
                }
                else if (ligne is not null) _lignes.Insert(0, ligne);
            }
            MettreAJourTotaux();
        }
        catch { }
    }

    private void Recherche_TextChanged(object sender, TextChangedEventArgs e) { _frappe.Stop(); _frappe.Start(); }

    private void Filtre_Changed(object? sender, EventArgs e)
    {
        // Appelé aussi pendant la construction de l'écran, avant que tous les champs existent.
        if (Du is null || Au is null || Periode is null) return;
        var dates = Periode.SelectedIndex == IndexDatesChoisies;
        Du.Visibility = Au.Visibility = dates ? Visibility.Visible : Visibility.Collapsed;
        if (_pret) _ = ChargerAsync();
    }

    private void ChampFiltre_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Filtre_Changed(sender, e);
    }

    private void FiltrerTexte()
    {
        var mots = Domaine.Texte.Normalisation.Mots(Recherche.Text);
        _vue.Filter = mots.Count == 0 ? null : o =>
        {
            if (o is not DossierLigne d) return false;
            var t = Domaine.Texte.Normalisation.Comparable(
                $"{d.Numero} {d.DoCode} {d.DoNom} {d.EnlRef} {d.ExpCode} {d.ExpNom} {d.ExpCp} {d.ExpVille} {d.DesCode} {d.DesNom} {d.DesCp} {d.DesVille} {d.Transporteur} {d.StatutLibelle} {d.Poste}");
            return mots.All(m => t.Contains(m, StringComparison.Ordinal));
        };
        MettreAJourTotaux();
    }

    private void MettreAJourTotaux()
    {
        var v = _vue.Cast<DossierLigne>().ToList();
        var ca = v.Sum(x => x.TotalVente);
        var cout = v.Sum(x => x.TotalAchat);
        AvertissementLimite.Visibility = _tronquee ? Visibility.Visible : Visibility.Collapsed;
        AvertissementLimite.Text = $"Seuls les {_limite:N0} dossiers les plus récents sont affichés : choisissez une période plus courte.";
        Totaux.Text = string.Create(CultureInfo.CurrentCulture,
            $"{v.Count} dossier(s)  ·  Qté {v.Sum(x => x.Quantite):0.##}  ·  Poids {v.Sum(x => x.PoidsKg ?? 0):N0} kg  ·  {v.Sum(x => x.Ml):N2} ml  ·  CA {ca:N2} €  ·  Coût {cout:N2} €  ·  Marge {ca - cout:N2} €");
    }

    private void Grille_SelectionChanged(object sender, SelectionChangedEventArgs e) { }

    private void Selectionner(long id)
    {
        var l = _lignes.FirstOrDefault(x => x.Id == id);
        if (l is null) return;
        Grille.SelectedItem = l;
        Grille.ScrollIntoView(l);
    }

    private DossierLigne? Courant => Grille.SelectedItem as DossierLigne;

    private void Grille_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement { DataContext: DossierLigne }) Modifier_Click(sender, e);
    }

    private void Grille_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.F2 or Key.Enter && Keyboard.Modifiers == ModifierKeys.None) { e.Handled = true; Modifier_Click(sender, e); }
        else if (e.Key == Key.Delete && BoutonSupprimer.Visibility == Visibility.Visible) { e.Handled = true; Supprimer_Click(sender, e); }
    }

    private void Ajouter_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is not null) FenetreDossier.Nouveau(_ctx, Window.GetWindow(this), Selectionner);
    }

    private void Modifier_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is not null && Courant is { } d) FenetreDossier.Ouvrir(_ctx, d.Id, Window.GetWindow(this), Selectionner);
    }

    private void Dupliquer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is not null && Courant is { } d && _ctx.Droits.A(Droits.DossiersCreer))
            FenetreDossier.Dupliquer(_ctx, d.Id, Window.GetWindow(this), Selectionner);
    }

    private async void Imprimer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var sel = Grille.SelectedItems.OfType<DossierLigne>().ToList();
        if (sel.Count == 0) { Dialogues.Info("Sélectionnez un ou plusieurs dossiers."); return; }
        if (sel.Count == 1) { FenetreImpressions.Dossier(_ctx, sel[0].Id, sel[0].Numero, Window.GetWindow(this)); return; }
        // Plusieurs dossiers : CMR et étiquettes d'un coup, en aperçu PDF prêt à imprimer.
        await Dialogues.EssayerAsync(async () =>
        {
            var imp = new DepotImpressions(_ctx.Base);
            var cmr = new List<FgTransports.Documents.IGabarit>();
            foreach (var d in sel) cmr.Add(new FgTransports.Documents.GabaritCmr(await imp.CmrAsync(d.Id)));
            Impression.Apercu(new FgTransports.Documents.Recueil($"CMR de {sel.Count} dossiers", cmr));
            var format = await imp.FormatsAsync();
            Impression.Apercu(new FgTransports.Documents.Recueil($"Étiquettes de {sel.Count} dossiers",
                (await imp.EtiquettesAsync(sel.Select(d => d.Id))).Select(x => (FgTransports.Documents.IGabarit)new FgTransports.Documents.GabaritEtiquette(x, format))));
        });
    }

    private async void Export_Click(object sender, RoutedEventArgs e) => await Dialogues.EssayerAsync(Grille.ExporterExcelAsync);

    private void MenuContextuel_Opened(object sender, RoutedEventArgs e)
    {
        MenuStatut.Items.Clear();
        foreach (var (libelle, valeur) in new[] { ("Facturable (PAY)", true), ("Non facturable (FOC)", false) })
        {
            var m = new MenuItem { Header = libelle };
            m.Click += async (_, _) => await ChangerFacturableAsync(valeur);
            MenuStatut.Items.Add(m);
        }
        MenuStatut.Items.Add(new Separator());
        foreach (var s in _statuts.Where(s => s.Manuel))
        {
            var statut = s;
            var m = new MenuItem { Header = s.Libelle };
            m.Click += async (_, _) => await PoserStatutAsync(statut);
            MenuStatut.Items.Add(m);
        }
        // Retour de debug n°36 : un seul dossier à la fois, jamais plusieurs (trop risqué).
        MenuDegrouper.IsEnabled = Grille.SelectedItems.Count == 1;
        _ = RemplirInsererAsync();
    }

    /// <summary>
    /// Retour de debug n°36 : enlève le dossier de tous ses groupages, après une confirmation qui les nomme.
    /// Un seul dossier à la fois.
    /// </summary>
    private async void Degrouper_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || !_ctx.Droits.A(Droits.GroupagesModifier)) return;
        var sel = Grille.SelectedItems.OfType<DossierLigne>().ToList();
        if (sel.Count != 1) { Dialogues.Info("Sélectionnez un seul dossier : on ne l'enlève des groupages qu'un dossier à la fois."); return; }
        var d = sel[0];
        IReadOnlyList<EtapeGroupageDossier> etapes = [];
        if (!await Dialogues.EssayerAsync(async () => etapes = await _ctx.Groupages.GroupagesDuDossierAsync(d.Id))) return;
        var groupes = etapes.Where(x => x.GroupageId is not null).ToList();
        if (groupes.Count == 0) { Dialogues.Info($"Le dossier {d.Numero} n'est dans aucun groupage."); return; }
        var liste = string.Join("\n", groupes.Select(x => $"  • {x.Groupage} ({x.Nature.ToLowerInvariant()})").Distinct());
        if (!Dialogues.Confirmer($"Attention : êtes-vous sûr de vouloir enlever le dossier {d.Numero} de tous ses groupages ?\n\n{liste}\n\n" +
                                 "Le dossier revient « à grouper » dans les plannings. Le chauffeur que ces groupages avaient mis sur le dossier est retiré.",
                                 "Enlever de tous les groupages")) return;
        var n = 0;
        if (!await Dialogues.EssayerAsync(async () => n = await _ctx.Groupages.RetirerDossierAsync(d.Id, groupes.Select(x => x.EtapeId).ToList()))) return;
        Notifications.Afficher(n == 0 ? $"Le dossier {d.Numero} n'était plus dans aucun groupage."
                                      : $"Dossier {d.Numero} enlevé de tous ses groupages ({n} étape(s)).");
        await ChargerAsync();
    }

    /// <summary>Retour de test n°31 : insérer les dossiers choisis dans un groupage ouvert, sans ouvrir chaque commande.</summary>
    private async Task RemplirInsererAsync()
    {
        if (_ctx is null || MenuInserer.Visibility != Visibility.Visible) return;
        MenuInserer.Items.Clear();
        MenuInserer.Items.Add(new MenuItem { Header = "(chargement…)", IsEnabled = false });
        try
        {
            var groupages = await _ctx.Groupages.DerniersOuvertsAsync();
            MenuInserer.Items.Clear();
            foreach (var g in groupages)
            {
                var groupage = g;
                var m = new MenuItem { Header = g.ToString() };
                m.Click += async (_, _) => await InsererAsync(groupage);
                MenuInserer.Items.Add(m);
            }
            if (MenuInserer.Items.Count == 0) MenuInserer.Items.Add(new MenuItem { Header = "(aucun groupage ouvert)", IsEnabled = false });
        }
        catch { MenuInserer.Items.Clear(); }
    }

    private async Task InsererAsync(GroupageLigne g)
    {
        if (_ctx is null) return;
        var ids = Grille.SelectedItems.OfType<DossierLigne>().Select(d => d.Id).ToList();
        if (ids.Count == 0) return;
        await Dialogues.EssayerAsync(async () =>
        {
            var etapes = await _ctx.Groupages.EtapesAGrouperDesDossiersAsync(ids, g.Nature);
            if (etapes.Count == 0)
            {
                Notifications.Afficher($"Rien à insérer dans {g.Numero} : aucune étape « {g.Nature.ToLowerInvariant()} » encore à grouper dans ce(s) dossier(s).", true);
                return;
            }
            await _ctx.Groupages.InsererAsync(g.Id, etapes.Select(x => x.EtapeId).ToList());
            var dossiers = etapes.Select(x => x.DossierId).Distinct().Count();
            Notifications.Afficher($"{dossiers} dossier(s) inséré(s) dans le groupage {g.Numero}" +
                (dossiers < ids.Count ? $" ({ids.Count - dossiers} sans étape à grouper de ce type)." : "."));
        });
    }

    private void Statut_Click(object sender, RoutedEventArgs e)
    {
        MenuContextuel_Opened(sender, e);
        var menu = new ContextMenu { PlacementTarget = BoutonStatut, Placement = System.Windows.Controls.Primitives.PlacementMode.Top };
        foreach (var item in MenuStatut.Items.Cast<Control>().ToList())
        {
            MenuStatut.Items.Remove(item);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private async Task PoserStatutAsync(StatutListe s)
    {
        if (_ctx is null) return;
        var ids = Grille.SelectedItems.OfType<DossierLigne>().Select(d => d.Id).ToList();
        if (ids.Count == 0) return;
        if (await Dialogues.EssayerAsync(() => _ctx.Dossiers.PoserStatutAsync(ids, s.Id)))
            Notifications.Afficher($"{ids.Count} dossier(s) passé(s) en {s.Libelle}.");
    }

    private async Task ChangerFacturableAsync(bool facturable)
    {
        if (_ctx is null) return;
        var ids = Grille.SelectedItems.OfType<DossierLigne>().Select(d => d.Id).ToList();
        if (ids.Count == 0) return;
        var mot = facturable ? "facturables (PAY)" : "non facturables (FOC)";
        if (ids.Count > 1 && !Dialogues.Confirmer($"Passer les {ids.Count} dossiers sélectionnés en {mot} ?", "Facturable ou non")) return;
        (int Changes, int Verrouilles) r = default;
        if (!await Dialogues.EssayerAsync(async () => r = await _ctx.Dossiers.ChangerFacturableAsync(ids, facturable))) return;
        Notifications.Afficher($"{r.Changes} dossier(s) passé(s) en {mot}." +
            (r.Verrouilles > 0 ? $" {r.Verrouilles} dossier(s) déjà facturé(s) laissé(s) tel(s) quel(s)." : ""));
    }

    /// <summary>Retour de test n°9 : archiver = retirer des plannings, avec confirmation. Rien d'autre ne change sur le dossier.</summary>
    private async void Archiver_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || !_ctx.Droits.A(Droits.DossiersArchiver)) return;
        var sel = Grille.SelectedItems.OfType<DossierLigne>().Where(d => !d.Archive).ToList();
        if (sel.Count == 0) { Dialogues.Info("Sélectionnez les dossiers à archiver (Ctrl+clic pour en prendre plusieurs, Ctrl+A pour toute la liste)."); return; }
        var quoi = sel.Count == 1 ? $"le dossier {sel[0].Numero}" : $"les {sel.Count} dossiers sélectionnés";
        if (!Dialogues.Confirmer($"Archiver {quoi} ?\n\nIls disparaîtront des plannings et de tous les autres écrans (palettes à vérifier, arrivages, " +
                                 "facturation, rangement des CMR…). Ils ne sont ni groupés, ni modifiés, ni changés de statut, " +
                                 "et restent dans la liste des dossiers.\nPour les remettre dans les plannings : Paramètres > Dossiers archivés.",
                                 "Archiver des dossiers")) return;
        var n = 0;
        if (!await Dialogues.EssayerAsync(async () => n = await _ctx.Dossiers.ArchiverAsync(sel.Select(d => d.Id)))) return;
        Notifications.Afficher($"{n} dossier(s) archivé(s) : retiré(s) des plannings.");
        await ChargerAsync();
    }

    private async void Supprimer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || Courant is not { } d || !_ctx.Droits.A(Droits.DossiersSupprimer)) return;
        // Retour n°28 : un lot qui est dans au moins un groupage ne se supprime pas (la base le refuse aussi).
        bool groupe = false;
        if (!await Dialogues.EssayerAsync(async () => groupe = await _ctx.Dossiers.EstGroupeAsync(d.Id))) return;
        if (groupe) { Dialogues.Erreur($"Attention : lot insupprimable, il est inséré dans un groupage.\n\nDossier {d.Numero} : retirez-le d'abord de ses groupages."); return; }
        if (!Dialogues.Confirmer($"Supprimer définitivement le dossier {d.Numero} ({d.DoCode}) ?", "Supprimer un dossier")) return;
        await Dialogues.EssayerAsync(async () =>
        {
            var fiche = await _ctx.Dossiers.LireAsync(d.Id) ?? throw new Donnees.ErreurMetier("Ce dossier n'existe plus.");
            await _ctx.Dossiers.SupprimerAsync(fiche.Id, fiche.Version);
            Notifications.Afficher($"Dossier {d.Numero} supprimé.");
        });
    }
}
