using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FgTransports.Client.Controles;
using FgTransports.Client.Services;
using FgTransports.Domaine.Dossiers;
using FgTransports.Domaine.Securite;
using FgTransports.Donnees;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>Fiche d'un groupage (voyage) : en-tête, lots, ordre d'enlèvement / de livraison au glisser-déposer.</summary>
public partial class FenetreGroupage : Window, IEnregistrable
{
    private static readonly Dictionary<long, FenetreGroupage> Ouvertes = new();

    private readonly Contexte? _ctx;
    private FicheGroupage _g = new();
    private string _instantane = "";
    private readonly ObservableCollection<LignePlanning> _lots = [];
    private Point _debutGlisser;
    private LignePlanning? _glisse;
    private IDisposable? _abonnement;
    private IDisposable? _abonnementVerrou;
    private IDisposable? _suiviFiche;
    /// <summary>Vrai quand un collègue a la main sur ce groupage : on le consulte sans pouvoir le modifier.</summary>
    private bool _lectureSeule;
    private bool _fermetureAcceptee;
    private bool _enregistrementEnCours;
    private static bool _creationEnCours;

    public bool ADesModifications => _ctx is not null && IsLoaded && Modifie;
    public string Nom => Title;
    Task<bool> IEnregistrable.EnregistrerAsync() => EnregistrerAsync();

    private FenetreGroupage() { InitializeComponent(); }

    private FenetreGroupage(Contexte ctx) : this()
    {
        _ctx = ctx;
        Grille.ItemsSource = _lots;
        Grille.Contexte = ctx;
        foreach (var s in new[] { ChampChauffeur, ChampCorrespondant }) s.Contexte = ctx;
        ChampChauffeur.Role = RoleTiers.SousTraitantOuChauffeur;
        ChampCorrespondant.Role = RoleTiers.Correspondant;
        InputBindings.Add(new KeyBinding(new CommandeSimple(() => Enregistrer_Click(this, new RoutedEventArgs())), Key.S, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new CommandeSimple(Close), Key.Escape, ModifierKeys.None));
        InputBindings.Add(new KeyBinding(new CommandeSimple(() => Impressions_Click(this, new RoutedEventArgs())), Key.P, ModifierKeys.Control));
        BoutonSupprimer.Visibility = ctx.Droits.A(Droits.GroupagesSupprimer) ? Visibility.Visible : Visibility.Collapsed;
        BoutonEnregistrer.IsEnabled = ctx.Droits.A(Droits.GroupagesModifier);
        _abonnement = ctx.AbonnerTable("etapes", async ch => { if (!Modifie) await ChargerLotsAsync(); });
        _abonnementVerrou = ctx.AbonnerTable("verrous.groupages", async ch => await VerrouLibereAsync(ch));
    }

    public static void Ouvrir(Contexte ctx, long id, Window? proprietaire)
    {
        if (Ouvertes.TryGetValue(id, out var deja)) { deja.Activate(); return; }
        var f = new FenetreGroupage(ctx) { Owner = proprietaire };
        Ouvertes[id] = f;
        f.Show();
        _ = f.ChargerAsync(id);
    }

    /// <summary>Nouveau groupage : départ aujourd'hui, arrivée demain, sans heure (retour de test n°12).</summary>
    public static FicheGroupage NouveauGroupage(string nature, long? agenceId, long? sensId = null)
    {
        var (depart, arrivee) = DatesGroupage.ParDefaut(DateTime.Today);
        return new FicheGroupage
        {
            Nature = nature, AgenceId = agenceId, SensId = sensId,
            DateDepart = DatesGroupage.VersStockage(depart), DateArrivee = DatesGroupage.VersStockage(arrivee),
        };
    }

    public static void Nouveau(Contexte ctx, Window? proprietaire, string nature = "RAMASSE")
    {
        if (_creationEnCours) return;   // double clic sur « Nouveau » : un seul groupage créé
        _creationEnCours = true;
        _ = Task.Run(async () =>
        {
            try
            {
                var g = await ctx.Groupages.CreerAsync(NouveauGroupage(nature, ctx.Session.AgenceId), []);
                await Application.Current.Dispatcher.InvokeAsync(() => Ouvrir(ctx, g.Id, proprietaire));
            }
            catch (Exception ex) { await Application.Current.Dispatcher.InvokeAsync(() => Dialogues.Erreur(ex)); }
            finally { _creationEnCours = false; }
        });
    }

    private async Task ChargerAsync(long id)
    {
        if (_ctx is null) return;
        try
        {
            ChampSens.ItemsSource = await _ctx.Dossiers.SensAsync();
            ChampTracteur.ItemsSource = (await _ctx.Groupages.VehiculesAsync(false)).Prepend(new ElementCode { Id = -1, Libelle = "(aucun)" }).ToList();
            ChampRemorque.ItemsSource = (await _ctx.Groupages.VehiculesAsync(true)).Prepend(new ElementCode { Id = -1, Libelle = "(aucune)" }).ToList();
            _g = await _ctx.Groupages.LireAsync(id) ?? throw new ErreurMetier("Ce groupage n'existe plus.");
            await PrendreMainAsync();
            await AfficherAsync();
            ChampChauffeur.Focus();
        }
        catch (Exception ex)
        {
            Dialogues.Erreur(ex);
            _fermetureAcceptee = true;
            Close();
        }
    }

    private async Task AfficherAsync()
    {
        if (_ctx is null) return;
        DataContext = null;
        DataContext = _g;
        ChampTracteur.SelectedValue = _g.TracteurId ?? -1;
        ChampRemorque.SelectedValue = _g.RemorqueId ?? -1;
        ChampDepart.SelectedDate = DatesGroupage.VersJour(_g.DateDepart);
        ChampArrivee.SelectedDate = DatesGroupage.VersJour(_g.DateArrivee);
        foreach (var (s, id) in new[] { (ChampChauffeur, _g.ChauffeurId), (ChampCorrespondant, _g.CorrespondantId) })
            s.Choisir(id is { } i ? await _ctx.Tiers.LireLigneAsync(i) : null);
        Title = $"Groupage {_g.Numero}";
        TitreFiche.Text = $"Groupage {_g.Numero}";
        BandeauCloture.Visibility = _g.Cloture ? Visibility.Visible : Visibility.Collapsed;
        await ChargerLotsAsync();
        PrendreInstantane();
        Semi_Changed(this, null!);
    }

    /// <summary>Le premier qui ouvre le groupage en a la main ; pour les autres, il est en lecture seule.</summary>
    private async Task PrendreMainAsync()
    {
        if (_ctx is null || _g.Id == 0) return;
        _suiviFiche ??= _ctx.SuivreFiche("groupages", _g.Id, EtatFicheAsync);
        try
        {
            var etat = await _ctx.Systeme.OuvrirFicheAsync("groupages", _g.Id);
            _lectureSeule = !etat.ALaMain;
            BandeauOuvertPar.Visibility = _lectureSeule ? Visibility.Visible : Visibility.Collapsed;
            TexteOuvertPar.Text = etat.Texte + " : vous le voyez en lecture seule. Il redeviendra modifiable ici dès qu'il sera fermé.";
        }
        catch
        {
            // Sans réponse de la base, on ne sait pas qui a la main : lecture seule par prudence (réessai chaque minute).
            _lectureSeule = true;
            BandeauOuvertPar.Visibility = Visibility.Visible;
            TexteOuvertPar.Text = "Liaison avec le serveur coupée : impossible de vérifier que personne d'autre n'a ouvert cette fiche. Lecture seule ; le logiciel réessaie chaque minute.";
        }
        BoutonEnregistrer.IsEnabled = _ctx.Droits.A(Droits.GroupagesModifier) && !_lectureSeule;
        BoutonSupprimer.IsEnabled = CarteEntete.IsEnabled = ContenuAutres.IsEnabled = BoutonsLots.IsEnabled = !_lectureSeule;
        Grille.AllowDrop = !_lectureSeule;
    }

    /// <summary>Signe de vie (chaque minute) : la base dit si ce poste a toujours la main sur la fiche.</summary>
    private async Task EtatFicheAsync(EtatVerrou etat)
    {
        if (_ctx is null || _g.Id == 0) return;
        if (etat.ALaMain && _lectureSeule)
            await VerrouLibereAsync([new Changement("verrous.groupages", _g.Id, 'D', null)]);
        else if (!etat.ALaMain && !_lectureSeule)
        {
            await PrendreMainAsync();
            Notifications.Afficher($"Groupage {_g.Numero} : la liaison a été coupée et un collègue le tient maintenant. Ce qui n'était pas enregistré ne pourra pas l'être.", true);
        }
    }

    private async Task VerrouLibereAsync(IReadOnlyList<Changement> ch)
    {
        if (_ctx is null || _g.Id == 0 || !_lectureSeule || !ch.Any(c => c.Id == _g.Id || c.Id is null)) return;
        await PrendreMainAsync();
        if (_lectureSeule) return;
        _g = await _ctx.Groupages.LireAsync(_g.Id) ?? _g;
        await AfficherAsync();
        Notifications.Afficher($"Groupage {_g.Numero} : vous pouvez maintenant le modifier.");
    }

    private async Task ChargerLotsAsync()
    {
        if (_ctx is null || _g.Id == 0) return;
        var lots = await _ctx.Groupages.ContenuAsync(_g.Id);
        if (_g.Nature == "LIVRAISON") lots = lots.OrderBy(l => l.OrdreLivraison).ThenBy(l => l.Numero).ToList();
        _lots.Clear();
        foreach (var l in lots) _lots.Add(l);
        Totaux.Text = string.Create(CultureInfo.CurrentCulture,
            $"{lots.Select(l => l.DossierId).Distinct().Count()} lot(s)  ·  {lots.Sum(l => l.Quantite):0.##} colis  ·  {lots.Sum(l => l.PoidsKg ?? 0):N0} kg  ·  {lots.Sum(l => l.Ml):N2} ml  ·  CA {lots.Sum(l => l.TotalVente):N2} €");
    }

    private void Semi_Changed(object sender, SelectionChangedEventArgs e)
    {
        var semi = ChampRemorque.SelectedValue is long r && r > 0;
        BandeauSemi.Visibility = _g.Nature == "TRACTION" && !semi ? Visibility.Visible : Visibility.Collapsed;
    }

    // ------------------------------------------------------------------ lots

    private async void AjoutReference_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; await AjouterAsync(); }
    }

    private async void Ajouter_Click(object sender, RoutedEventArgs e) => await AjouterAsync();

    private async Task AjouterAsync()
    {
        if (_ctx is null) return;
        if (string.IsNullOrWhiteSpace(AjoutReference.Text)) { await AjouterDepuisListeAsync(); return; }
        await Dialogues.EssayerAsync(async () =>
        {
            var etapes = await _ctx.Groupages.EtapesAGrouperAsync(AjoutReference.Text, _g.Nature);
            if (etapes.Count == 0) { Notifications.Afficher($"Aucune étape « {_g.Nature.ToLowerInvariant()} » à grouper pour « {AjoutReference.Text} ».", true); return; }
            await _ctx.Groupages.InsererAsync(_g.Id, etapes.Select(x => x.EtapeId).ToList());
            AjoutReference.Clear();
            await ChargerLotsAsync();
        });
    }

    /// <summary>Retour de test n°35 : sans référence tapée, « Ajouter » propose la liste des commandes à grouper, à cocher.</summary>
    private async Task AjouterDepuisListeAsync()
    {
        if (_ctx is null) return;
        IReadOnlyList<LignePlanning> lignes = [];
        if (!await Dialogues.EssayerAsync(async () => lignes = await _ctx.Groupages.EtapesAGrouperAsync(_g.Nature))) return;
        if (lignes.Count == 0) { Notifications.Afficher($"Aucune étape « {_g.Nature.ToLowerInvariant()} » à grouper en ce moment.", true); return; }
        var choix = FenetreChoixLots.Choisir(this,
            $"Commandes encore à grouper ({_g.Nature.ToLowerInvariant()}) : cochez celles à ajouter à ce groupage.", lignes);
        if (choix.Count == 0) return;
        if (await Dialogues.EssayerAsync(() => _ctx.Groupages.InsererAsync(_g.Id, choix)))
        {
            Notifications.Afficher($"{choix.Count} lot(s) ajouté(s) au groupage {_g.Numero}.");
            await ChargerLotsAsync();
        }
    }

    private async void Retirer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var sel = Grille.SelectedItems.OfType<LignePlanning>().Select(l => l.EtapeId).ToList();
        if (sel.Count == 0 || !Dialogues.Confirmer($"Retirer {sel.Count} lot(s) du groupage ? Ils reviennent dans le planning.")) return;
        if (await Dialogues.EssayerAsync(() => _ctx.Groupages.RetirerAsync(sel))) await ChargerLotsAsync();
    }

    private async void Monter_Click(object sender, RoutedEventArgs e) => await DeplacerAsync(-1);
    private async void Descendre_Click(object sender, RoutedEventArgs e) => await DeplacerAsync(+1);

    private async Task DeplacerAsync(int sens)
    {
        if (Grille.SelectedItem is not LignePlanning l) return;
        var i = _lots.IndexOf(l);
        var j = i + sens;
        if (j < 0 || j >= _lots.Count) return;
        _lots.Move(i, j);
        await EnregistrerOrdreAsync();
        Grille.SelectedItem = l;
    }

    private void Grille_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _debutGlisser = e.GetPosition(Grille);
        // Ctrl/Maj + clic = sélection de plusieurs lignes (n°35) : pas de glisser-déposer.
        _glisse = Keyboard.Modifiers == ModifierKeys.None ? (e.OriginalSource as FrameworkElement)?.DataContext as LignePlanning : null;
    }

    private void Grille_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _glisse is null || _lectureSeule) return;
        var p = e.GetPosition(Grille);
        if (Math.Abs(p.Y - _debutGlisser.Y) < SystemParameters.MinimumVerticalDragDistance * 2) return;
        DragDrop.DoDragDrop(Grille, _glisse, DragDropEffects.Move);
        _glisse = null;
    }

    private async void Grille_Drop(object sender, DragEventArgs e)
    {
        if (_lectureSeule || e.Data.GetData(typeof(LignePlanning)) is not LignePlanning source) return;
        var cible = (e.OriginalSource as FrameworkElement)?.DataContext as LignePlanning;
        if (cible is null || ReferenceEquals(cible, source)) return;
        _lots.Move(_lots.IndexOf(source), _lots.IndexOf(cible));
        await EnregistrerOrdreAsync();
    }

    private async Task EnregistrerOrdreAsync()
    {
        if (_ctx is null) return;
        if (await Dialogues.EssayerAsync(() => _ctx.Groupages.OrdonnerAsync(_lots.Select(l => l.EtapeId).ToList(), _g.Nature == "LIVRAISON")))
            await ChargerLotsAsync();
    }

    private void Grille_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_ctx is not null && (e.OriginalSource as FrameworkElement)?.DataContext is LignePlanning l) FenetreDossier.Ouvrir(_ctx, l.DossierId, this);
    }

    // ------------------------------------------------------------------ enregistrement

    /// <param name="validerSaisie">Pousser dans la fiche le champ en cours de frappe (seulement à l'enregistrement : la
    /// vérification « modifié ? », faite chaque seconde, ne doit pas valider un champ que l'utilisateur est en train de taper).</param>
    private void Synchroniser(bool validerSaisie = false)
    {
        if (validerSaisie && Keyboard.FocusedElement is TextBox tb) tb.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        _g.ChauffeurId = ChampChauffeur.TiersChoisi?.Id;
        _g.CorrespondantId = ChampCorrespondant.TiersChoisi?.Id;
        _g.TracteurId = ChampTracteur.SelectedValue is long t && t > 0 ? t : null;
        _g.RemorqueId = ChampRemorque.SelectedValue is long r && r > 0 ? r : null;
        // Retour de test n°12 : des jours, sans heure. Une heure déjà enregistrée n'est pas touchée tant que le jour ne change pas.
        if (DatesGroupage.VersJour(_g.DateDepart) != ChampDepart.SelectedDate) _g.DateDepart = DatesGroupage.VersStockage(ChampDepart.SelectedDate);
        if (DatesGroupage.VersJour(_g.DateArrivee) != ChampArrivee.SelectedDate) _g.DateArrivee = DatesGroupage.VersStockage(ChampArrivee.SelectedDate);
    }

    private void PrendreInstantane() { Synchroniser(); _instantane = JsonSerializer.Serialize(_g); }

    private bool Modifie
    {
        get
        {
            if (SaisieEnCours.Dans(this)) return true;
            Synchroniser();
            return JsonSerializer.Serialize(_g) != _instantane;
        }
    }

    /// <summary>Enregistrer ferme la fiche dès que c'est enregistré (demande de Ludovic).</summary>
    private async void Enregistrer_Click(object sender, RoutedEventArgs e)
    {
        if (!await EnregistrerAsync()) return;
        _fermetureAcceptee = true;
        Close();
    }

    public async Task<bool> EnregistrerAsync()
    {
        if (_ctx is null || !BoutonEnregistrer.IsEnabled || _enregistrementEnCours) return false;
        Synchroniser(validerSaisie: true);
        if (_g.DateDepart is { } dep && _g.DateArrivee is { } arr && arr < dep) { Dialogues.Erreur("L'arrivée est avant le départ."); return false; }
        _enregistrementEnCours = true;   // un double clic ou Ctrl+S tapé deux fois n'enregistre qu'une fois
        try
        {
            await _ctx.Groupages.ModifierAsync(_g);
            _g = await _ctx.Groupages.LireAsync(_g.Id) ?? _g;
            await AfficherAsync();
            Notifications.Afficher($"Groupage {_g.Numero} enregistré" + (_g.ChauffeurId is null ? "." : " : chauffeur recopié dans les dossiers."));
            return true;
        }
        catch (Exception ex) { Dialogues.Erreur(ex); return false; }
        finally { _enregistrementEnCours = false; }
    }

    private async void Impressions_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        if (Modifie && !await EnregistrerAsync()) return;
        FenetreImpressions.Groupage(_ctx, _g.Id, _g.Numero, this);
    }

    private async void Supprimer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || !Dialogues.Confirmer($"Supprimer le groupage {_g.Numero} ? Ses {_lots.Count} lot(s) reviennent dans les plannings.")) return;
        if (await Dialogues.EssayerAsync(() => _ctx.Groupages.SupprimerAsync(_g)))
        {
            _fermetureAcceptee = true;
            Close();
        }
    }

    private void Fermer_Click(object sender, RoutedEventArgs e) => Close();

    public bool PeutFermer()
    {
        if (!ADesModifications) return true;
        Dialogues.Erreur($"« {Title} » a des modifications non enregistrées.");
        return false;
    }

    protected override async void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (_fermetureAcceptee || _ctx is null || !Modifie) { base.OnClosing(e); return; }
        e.Cancel = true;
        // Fiche repassée en lecture seule (un collègue a la main) : on ne peut plus enregistrer, seulement abandonner.
        if (_lectureSeule)
        {
            if (!Dialogues.Confirmer("Cette fiche est en lecture seule : vos modifications ne peuvent plus être enregistrées. Les abandonner et fermer ?")) return;
            _fermetureAcceptee = true;
            Close();
            return;
        }
        var choix = Dialogues.Choisir("Enregistrer ce groupage avant de le fermer ?");
        if (choix is null) return;
        if (choix == true && !await EnregistrerAsync()) return;
        _fermetureAcceptee = true;
        Close();
    }

    protected override async void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _abonnement?.Dispose();
        _abonnementVerrou?.Dispose();
        _suiviFiche?.Dispose();
        // Retirée des fenêtres ouvertes tout de suite : une réouverture rapide crée bien une nouvelle fenêtre.
        foreach (var kv in Ouvertes.Where(kv => kv.Value == this).ToList()) Ouvertes.Remove(kv.Key);
        if (_ctx is not null && _g.Id != 0)
            try { await _ctx.Systeme.FermerFicheAsync("groupages", _g.Id); } catch { }
    }
}
