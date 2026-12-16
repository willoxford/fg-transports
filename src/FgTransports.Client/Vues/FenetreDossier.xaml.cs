using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Dapper;
using FgTransports.Client.Controles;
using FgTransports.Client.Services;
using FgTransports.Domaine.Dossiers;
using FgTransports.Domaine.Tarifs;
using FgTransports.Domaine.Securite;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>
/// Fiche d'un dossier (D-ROUTE) : saisie rapide au clavier, dans l'ordre du cahier des charges.
/// Plusieurs dossiers peuvent être ouverts en même temps.
/// </summary>
public partial class FenetreDossier : Window, IEnregistrable
{
    private static readonly Dictionary<long, FenetreDossier> Ouvertes = new();
    private long? _cleOuverte;

    private readonly Contexte? _ctx;
    private readonly Action<long>? _apres;
    private FicheDossier _d = new();
    private string _instantane = "";
    private readonly ObservableCollection<MarchandiseDossier> _marchandises = [];
    private readonly ObservableCollection<PrefacturationDossier> _prefact = [];
    private Dictionary<long, decimal> _mlEmballages = new();
    private IReadOnlyList<EmballageListe> _emballages = [];
    /// <summary>Quantités + emballages des lignes au dernier calcul du métrage (retour de test n°30).</summary>
    private string _empreinteLignes = "";
    /// <summary>Fond rouge pâle des champs obligatoires encore vides (métrage, poids : n°30).</summary>
    private static readonly Brush FondManquant = Geler(new SolidColorBrush(Color.FromRgb(0xFD, 0xEC, 0xEC)));
    private static Brush Geler(Brush b) { b.Freeze(); return b; }
    private Dictionary<long, decimal> _equivEmballages = new();
    private bool _moduleTarifs;
    private long? _articleTransportId;
    private decimal? _dernierPrixPropose;
    private readonly System.Windows.Threading.DispatcherTimer _attenteTarif = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private Dictionary<long, decimal> _indicesCo2 = new();
    private decimal _kgParMl = 1000m;
    private IReadOnlyList<StatutListe> _statuts = [];
    private bool _chargement;
    private bool _fermetureAcceptee;
    private bool _trajetAMemoriser;
    private bool _refObligatoire;
    private string? _descriptionExpediteur;
    private IDisposable? _abonnement;
    private IDisposable? _abonnementVerrou;
    private IDisposable? _suiviFiche;
    /// <summary>Vrai quand un collègue a la main sur ce dossier : on le consulte sans pouvoir le modifier.</summary>
    private bool _lectureSeule;

    public bool ADesModifications => _ctx is not null && IsLoaded && ModifieSansValider;
    public string Nom => Title;
    Task<bool> IEnregistrable.EnregistrerAsync() => EnregistrerAsync();

    private FenetreDossier() { InitializeComponent(); }

    private FenetreDossier(Contexte ctx, Action<long>? apres) : this()
    {
        _ctx = ctx;
        _apres = apres;
        GrilleMarchandises.ItemsSource = _marchandises;
        GrillePrefact.ItemsSource = _prefact;
        ChampDonneurOrdre.Contexte = ChampExpediteur.Contexte = ChampDestinataire.Contexte = ctx;
        ChampEnlevementPar.Contexte = ChampLivraisonPar.Contexte = ctx;
        ChampDonneurOrdre.Role = RoleTiers.DonneurOrdre;
        ChampDonneurOrdre.AccepteCodeHorsRole = true;
        _attenteTarif.Tick += async (_, _) => { _attenteTarif.Stop(); await ProposerPrixAsync(); };
        ChampEnlevementPar.Role = ChampLivraisonPar.Role = RoleTiers.SousTraitantOuChauffeur;
        ChampDonneurOrdre.TiersChange += async () => await DonneurOrdreChangeAsync();
        ChampExpediteur.TiersChange += async () => { await ExpediteurChangeAsync(); await AdressesChangeesAsync(); };
        ChampDestinataire.TiersChange += async () => await AdressesChangeesAsync();
        ChampEnlevementPar.TiersChange += () => Recalculer(this, new RoutedEventArgs());
        ChampLivraisonPar.TiersChange += () => Recalculer(this, new RoutedEventArgs());
        InputBindings.Add(new KeyBinding(new CommandeSimple(() => Enregistrer_Click(this, new RoutedEventArgs())), Key.S, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new CommandeSimple(() => EnregistrerNouveau_Click(this, new RoutedEventArgs())), Key.N, ModifierKeys.Control | ModifierKeys.Shift));
        InputBindings.Add(new KeyBinding(new CommandeSimple(() => Nouveau(ctx, Owner, apres)), Key.A, ModifierKeys.Alt));
        InputBindings.Add(new KeyBinding(new CommandeSimple(Close), Key.Escape, ModifierKeys.None));
        InputBindings.Add(new KeyBinding(new CommandeSimple(() => Imprimer_Click(this, new RoutedEventArgs())), Key.P, ModifierKeys.Control));
        _abonnement = ctx.AbonnerTable("dossiers", async ch => await ChangementRecuAsync(ch));
        _abonnementVerrou = ctx.AbonnerTable("verrous.dossiers", async ch => await VerrouLibereAsync(ch));
    }

    // ------------------------------------------------------------------ ouverture

    public static void Nouveau(Contexte ctx, Window? proprietaire, Action<long>? apres = null, long? donneurOrdreId = null)
    {
        if (!ctx.Droits.A(Droits.DossiersCreer)) { Dialogues.Erreur("Vous n'avez pas le droit de créer un dossier."); return; }
        var f = new FenetreDossier(ctx, apres) { Owner = proprietaire };
        f.Show();
        _ = f.ChargerAsync(null, null, donneurOrdreId);
    }

    public static void Ouvrir(Contexte ctx, long id, Window? proprietaire, Action<long>? apres = null)
    {
        if (Ouvertes.TryGetValue(id, out var deja))
        {
            if (deja.WindowState == WindowState.Minimized) deja.WindowState = WindowState.Normal;
            deja.Activate();
            return;
        }
        var f = new FenetreDossier(ctx, apres) { Owner = proprietaire };
        // Inscrite avant le chargement : un double-clic rapide n'ouvre pas deux fenêtres sur le même dossier.
        Ouvertes[id] = f;
        f._cleOuverte = id;
        f.Show();
        _ = f.ChargerAsync(id, null, null);
    }

    public static void Dupliquer(Contexte ctx, long id, Window? proprietaire, Action<long>? apres = null)
    {
        var f = new FenetreDossier(ctx, apres) { Owner = proprietaire };
        f.Show();
        _ = f.ChargerAsync(null, id, null);
    }

    private async Task ChargerAsync(long? id, long? modeleId, long? donneurOrdreId)
    {
        if (_ctx is null) return;
        _chargement = true;
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            var dep = _ctx.Dossiers;
            ChampSens.ItemsSource = await dep.SensAsync();
            ChampService.ItemsSource = await dep.ServicesAsync();
            var agences = await dep.AgencesAsync();
            ChampQuai.ItemsSource = agences.Prepend(new ElementCode { Id = -1, Libelle = "(aucun)" }).ToList();
            // Audit n°7 : le métrage se calcule aussi avec les emballages qui ne sont plus « utilisés » (anciens dossiers) ;
            // la liste ne propose que les emballages utilisés, plus ceux déjà présents sur ce dossier.
            var emballages = await dep.EmballagesAsync(avecInactifs: true);
            _emballages = emballages;
            ColonneEmballage.ItemsSource = emballages.Where(e => e.Actif).ToList();
            _mlEmballages = emballages.ToDictionary(e => e.Id, e => e.MlUnitaire);
            _equivEmballages = emballages.ToDictionary(e => e.Id, e => e.EquivalentPalettes);
            var articles = await _ctx.Listes.ArticlesAsync();
            ColonneArticle.ItemsSource = articles;
            _moduleTarifs = await _ctx.Tarifs.ModuleActifAsync();
            var codeTransport = await _ctx.Tarifs.ArticleTransportAsync();
            _articleTransportId = articles.FirstOrDefault(a => a.Code == codeTransport)?.Id;
            (ColonneTva.ItemsSource, ColonneSousTraitant.ItemsSource, _indicesCo2, _kgParMl) = await _ctx.Base.AvecConnexionAsync(async c =>
            {
                var tva = (await c.QueryAsync<ElementCode>("select id, code, libelle from fg.taux_tva where actif order by ordre")).AsList();
                var st = (await c.QueryAsync<ElementCode>("select id, code, raison_sociale as libelle from fg.tiers where actif and fusionne_dans_id is null and (est_sous_traitant or est_chauffeur) order by code")).AsList();
                var co2 = (await c.QueryAsync<(long, decimal)>("select id, indice from fg.profils_co2")).ToDictionary(x => x.Item1, x => x.Item2);
                var k = decimal.TryParse(await c.ExecuteScalarAsync<string?>("select valeur from fg.parametres where cle = 'dossier.kg_par_ml'"),
                    NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : 1000m;
                return ((System.Collections.IEnumerable)tva, (System.Collections.IEnumerable)st, co2, k);
            });
            _instructions = await dep.InstructionsRapidesAsync();
            _statuts = await dep.StatutsAsync();

            if (id is { } i)
            {
                _d = await dep.LireAsync(i) ?? throw new ErreurMetier("Ce dossier n'existe plus.");
                Ouvertes[i] = this;
                await PrendreMainAsync();
            }
            else if (modeleId is { } m) _d = await dep.DupliquerAsync(m);
            else
            {
                _d = await dep.NouveauAsync();
                if (donneurOrdreId is { } doId)
                {
                    _d.DonneurOrdreId = doId;
                    await dep.AppliquerDefautsDonneurOrdreAsync(_d, doId);
                }
            }
            // Nouveau dossier : les cases « cochées d'office » préremplissent les instructions.
            _instructionsDefaut = id is null && modeleId is null;
            await AfficherAsync();
            _instructionsDefaut = false;
            if (modeleId is not null) RetirerTiersBloquesDeLaCopie();
            PrendreInstantane();
            ChampSens.Focus();
        }
        catch (Exception ex)
        {
            Dialogues.Erreur(ex);
            _fermetureAcceptee = true;
            Close();
        }
        finally
        {
            _chargement = false;
            Mouse.OverrideCursor = null;
        }
    }

    /// <summary>
    /// Copie d'un dossier : un tiers bloqué depuis ne peut pas être repris dans le nouveau dossier. On le dit tout de suite
    /// (et non à l'enregistrement, une fois tout saisi) et on vide le champ pour qu'un autre tiers soit choisi.
    /// </summary>
    private void RetirerTiersBloquesDeLaCopie()
    {
        var retires = new List<string>();
        foreach (var (champ, nom) in new[] { (ChampDonneurOrdre, "donneur d'ordre"), (ChampExpediteur, "expéditeur"),
                     (ChampDestinataire, "destinataire"), (ChampEnlevementPar, "enlèvement par"), (ChampLivraisonPar, "livraison par") })
            if (champ.TiersChoisi is { Bloque: true } t)
            {
                retires.Add($"• {nom} : {t.Code} ({t.RaisonSociale}){(string.IsNullOrWhiteSpace(t.MotifBlocage) ? "" : " — " + t.MotifBlocage)}");
                champ.Choisir(null);
            }
        if (retires.Count > 0)
            Dialogues.Erreur("Dans la copie, ces tiers sont bloqués et ont été retirés : choisissez-en un autre.\n\n"
                             + string.Join("\n", retires) + "\n\nVoyez avec la Compta ou le Secrétariat.");
    }

    // ------------------------------------------------------------------ instructions rapides

    private IReadOnlyList<InstructionRapide> _instructions = [];
    private bool _instructionsDefaut;

    /// <summary>
    /// Une case par instruction rapide (retour de test n°18) : les cases cochées sont enregistrées à part et n'écrivent
    /// rien dans le texte libre ; la ligne imprimée se compose dessous. Nouveau dossier : cases cochées d'office.
    /// Dossier d'avant la 1.32.0 : les lignes des cases sont retirées du texte et les cases recochées.
    /// </summary>
    private void AfficherCasesInstructions()
    {
        HashSet<string> cochees;
        if (_instructionsDefaut) cochees = _instructions.Where(i => i.CocheDefaut).Select(i => i.Code).ToHashSet();
        else if (_d.InstructionsCochees.Length == 0 && !string.IsNullOrWhiteSpace(_d.Commentaires) && _instructions.Count > 0)
        {
            var (anciennes, libre) = InstructionsRapides.Separer(_d.Commentaires, _instructions);
            cochees = anciennes;
            if (anciennes.Count > 0) { _d.Commentaires = libre; ChampInstructions.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget(); }
        }
        else cochees = _d.InstructionsCochees.ToHashSet(StringComparer.OrdinalIgnoreCase);
        CasesInstructions.Children.Clear();
        foreach (var i in _instructions)
        {
            var c = new CheckBox { Content = i.Libelle, Tag = i.Code, IsChecked = cochees.Contains(i.Code), Margin = new Thickness(0, 2, 0, 2) };
            c.Click += (_, _) => LireCasesInstructions();
            CasesInstructions.Children.Add(c);
        }
        // Une case qui n'existe plus (désactivée dans les paramètres) reste enregistrée telle quelle.
        var inconnues = _d.InstructionsCochees.Where(code => _instructions.All(i => !i.Code.Equals(code, StringComparison.OrdinalIgnoreCase)));
        _d.InstructionsCochees = _instructions.Where(i => cochees.Contains(i.Code)).Select(i => i.Code).Concat(inconnues).ToArray();
        AfficherInstructionsAuto();
    }

    private void LireCasesInstructions()
    {
        var cochees = CasesInstructions.Children.OfType<CheckBox>().Where(c => c.IsChecked == true).Select(c => (string)c.Tag).ToHashSet();
        var inconnues = _d.InstructionsCochees.Where(code => _instructions.All(i => !i.Code.Equals(code, StringComparison.OrdinalIgnoreCase)));
        _d.InstructionsCochees = _instructions.Where(i => cochees.Contains(i.Code)).Select(i => i.Code).Concat(inconnues).ToArray();
        AfficherInstructionsAuto();
        Recalculer(this, new RoutedEventArgs());
    }

    private void AfficherInstructionsAuto()
    {
        var lignes = InstructionsRapides.LignesAuto(_instructions, _d.InstructionsCochees, _d.DateLivraison);
        var dateAttendue = _instructions.Any(i => _d.InstructionsCochees.Contains(i.Code) && InstructionsRapides.Ligne(i, _d.DateLivraison) is null);
        TexteInstructionsAuto.Text = lignes.Count == 0 && !dateAttendue ? "(aucune case cochée)"
            : string.Join("  •  ", lignes) + (dateAttendue ? (lignes.Count > 0 ? "  •  " : "") + "date de livraison à saisir" : "");
    }

    private void DateLivraison_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (_chargement) return;
        _d.DateLivraison = (sender as DatePicker)?.SelectedDate ?? _d.DateLivraison;
        AfficherInstructionsAuto();
    }

    private async Task AfficherAsync()
    {
        if (_ctx is null) return;
        _chargement = true;
        try
        {
            DataContext = null;
            DataContext = _d;
            _marchandises.Clear();
            foreach (var m in _d.Marchandises) _marchandises.Add(m);
            if (_emballages.Count > 0)
            {
                var presents = _d.Marchandises.Select(m => m.EmballageId).OfType<long>().ToHashSet();
                ColonneEmballage.ItemsSource = _emballages.Where(e => e.Actif || presents.Contains(e.Id)).ToList();
            }
            _descriptionExpediteur = _d.ExpediteurId is { } idExp ? (await _ctx.Tiers.LireAsync(idExp))?.DescriptionMarchandises : null;
            if (_marchandises.Count == 0) _marchandises.Add(DescriptionMarchandises.NouvelleLigne(_descriptionExpediteur));
            _prefact.Clear();
            foreach (var p in _d.Prefacturation) _prefact.Add(p);
            ChampQuai.SelectedValue = _d.QuaiTransbordementAgenceId ?? -1;
            AfficherCasesInstructions();
            await ChoisirAsync(ChampDonneurOrdre, _d.DonneurOrdreId, null);
            await ChoisirAsync(ChampExpediteur, _d.ExpediteurId, _d.ExpediteurPonctuel);
            await ChoisirAsync(ChampDestinataire, _d.DestinataireId, _d.DestinatairePonctuel);
            await ChoisirAsync(ChampEnlevementPar, _d.EnlevementParId, null);
            await ChoisirAsync(ChampLivraisonPar, _d.LivraisonParId, null);
            await ChargerAnnexesAsync();
        }
        finally { _chargement = false; }
        _empreinteLignes = EmpreinteLignes();
        MettreAJourEntete();
        Recalculer(this, new RoutedEventArgs());
    }

    private async Task ChoisirAsync(SelecteurTiers s, long? id, AdressePonctuelle? ponctuel)
    {
        if (_ctx is null) return;
        if (ponctuel is not null) s.ChoisirAdresse(ponctuel);
        else s.Choisir(id is { } i ? await _ctx.Tiers.LireLigneAsync(i) : null);
    }

    private async Task ChargerAnnexesAsync()
    {
        if (_ctx is null) return;
        var existe = _d.Id != 0;
        OngletHistorique.IsEnabled = OngletGroupages.IsEnabled = existe;
        if (!existe) { GrilleDocuments.ItemsSource = GrilleGroupages.ItemsSource = null; return; }
        await ChargerGroupagesAsync();
        GrilleDocuments.ItemsSource = await _ctx.Documents.ListerAsync("dossiers", _d.Id);
        await AfficherSoldePalettesAsync();
        GrilleStatuts.ItemsSource = await _ctx.Dossiers.HistoriqueStatutsAsync(_d.Id);
        // Retour de test n°25 : qui peut ouvrir le dossier voit tout son historique, journal compris.
        GrilleJournal.ItemsSource = await _ctx.Systeme.JournalAsync(new FiltreJournal(null, null, null, "dossiers", _d.Id, null, 300));
    }

    private async Task ChargerGroupagesAsync()
    {
        if (_ctx is null || _d.Id == 0) return;
        try { GrilleGroupages.ItemsSource = await _ctx.Groupages.GroupagesDuDossierAsync(_d.Id); }
        catch (Exception ex) { Dialogues.Erreur(ex); }
    }

    private async void Onglets_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // Les groupages ont pu changer depuis l'ouverture (planning, autre poste) : on relit à chaque passage sur l'onglet.
        if (ReferenceEquals(e.Source, Onglets) && OngletGroupages.IsSelected) await ChargerGroupagesAsync();
    }

    private void GrilleGroupages_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_ctx is null || GrilleGroupages.SelectedItem is not EtapeGroupageDossier { GroupageId: { } id }) return;
        FenetreGroupage.Ouvrir(_ctx, id, this);
    }

    /// <summary>Le premier qui ouvre le dossier en a la main ; pour les autres, il est en lecture seule.</summary>
    private async Task PrendreMainAsync()
    {
        if (_ctx is null || _d.Id == 0) return;
        _suiviFiche ??= _ctx.SuivreFiche("dossiers", _d.Id, EtatFicheAsync);
        try
        {
            var etat = await _ctx.Systeme.OuvrirFicheAsync("dossiers", _d.Id);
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
        AppliquerModifiable();
    }

    /// <summary>Signe de vie (chaque minute) : la base dit si ce poste a toujours la main sur la fiche.</summary>
    private async Task EtatFicheAsync(EtatVerrou etat)
    {
        if (_ctx is null || _d.Id == 0) return;
        if (etat.ALaMain && _lectureSeule)
            await VerrouLibereAsync([new Changement("verrous.dossiers", _d.Id, 'D', null)]);
        else if (!etat.ALaMain && !_lectureSeule)
        {
            await PrendreMainAsync();
            Notifications.Afficher($"Dossier {_d.Numero} : la liaison a été coupée et un collègue le tient maintenant. Ce qui n'était pas enregistré ne pourra pas l'être.", true);
        }
    }

    private async Task VerrouLibereAsync(IReadOnlyList<Changement> ch)
    {
        if (_ctx is null || _d.Id == 0 || !_lectureSeule || !ch.Any(c => c.Id == _d.Id || c.Id is null)) return;
        await PrendreMainAsync();
        if (_lectureSeule) return;
        await Recharger(seulementSansSaisie: true);
        Notifications.Afficher($"Dossier {_d.Numero} : vous pouvez maintenant le modifier.");
    }

    /// <summary>Ce qui peut être modifié : rien si un collègue a la main ; après facture, tout sauf ce qui est sur la facture.</summary>
    private void AppliquerModifiable()
    {
        var peutModifierFacture = _ctx?.Droits.A(Droits.DossiersFactures) == true;
        var droit = _d.Id == 0 ? Droits.DossiersCreer : Droits.DossiersModifier;
        // Tiers bloqué (décision du 16/12/2026) : refusé partout dans une nouvelle commande ; sur une commande existante,
        // seulement comme donneur d'ordre, expéditeur ou destinataire (le transporteur / correspondant reste libre).
        ChampEnlevementPar.RefuseTiersBloques = ChampLivraisonPar.RefuseTiersBloques = _d.Id == 0;
        BoutonEnregistrer.IsEnabled = BoutonEnregistrerNouveau.IsEnabled = _ctx?.Droits.A(droit) == true && !_lectureSeule;
        ContenuCommande.IsEnabled = ContenuPrefact.IsEnabled = ContenuAutres.IsEnabled = !_lectureSeule;
        var figes = _d.Verrouille && !peutModifierFacture;
        GrilleMarchandises.IsReadOnly = GrillePrefact.IsReadOnly = figes;
        foreach (var c in new UIElement[] { ChampDonneurOrdre, CaseFacturable, ChampPoids, ChampMl, CasePalettes, ChampPalettesNombre, ChampVolume,
                                            BoutonLigneMarchandise, BoutonAjouterPrefact, BoutonRetirerPrefact })
            c.IsEnabled = !figes;
        // Consultation seule (un collègue a la main) : rien ne doit changer le dossier, ni statut, ni pièce jointe, ni déblocage.
        var modifiable = _ctx?.Droits.A(droit) == true && !_lectureSeule;
        _statutModifiable = modifiable && _ctx?.Droits.A(Droits.DossiersStatut) == true;
        AppliquerBoutonStatut();
        BoutonJoindre.IsEnabled = BoutonRetirerDocument.IsEnabled = modifiable;
        BoutonDebloquer.IsEnabled = !_lectureSeule;
    }

    private void MettreAJourEntete()
    {
        Title = _d.Id == 0 ? "Nouveau dossier" : $"Dossier {_d.Numero}";
        TitreFiche.Text = _d.Id == 0 ? "Nouveau dossier" : $"Dossier {_d.Numero}";
        var statut = _statuts.FirstOrDefault(s => s.Id == _d.StatutId);
        BoutonStatut.Visibility = statut is null ? Visibility.Collapsed : Visibility.Visible;
        if (statut is not null)
        {
            BoutonStatut.Background = (Brush)new CouleurVersPinceau().Convert(statut.Couleur, typeof(Brush), null, CultureInfo.CurrentCulture);
            var texte = (Brush)new CouleurVersTexte().Convert(statut.Couleur, typeof(Brush), null, CultureInfo.CurrentCulture);
            TexteStatut.Foreground = ChevronStatut.Foreground = texte;
            TexteStatut.Text = statut.Libelle;
        }
        AppliquerBoutonStatut();
        TexteTrace.Text = _d.Id == 0 ? "" : $"Créé le {_d.CreeLe.ToLocalTime():dd/MM/yyyy HH:mm}" +
            (_d.ModifieLe is { } m ? $" — modifié le {m.ToLocalTime():dd/MM/yyyy HH:mm}" : "") +
            (_d.LivreLe is { } l ? $" — livré le {l.ToLocalTime():dd/MM/yyyy}" : "");
        var peutModifierFacture = _ctx?.Droits.A(Droits.DossiersFactures) == true;
        BandeauVerrou.Visibility = _d.Verrouille ? Visibility.Visible : Visibility.Collapsed;
        TexteVerrou.Text = peutModifierFacture
            ? "Dossier facturé : le client, la préfacturation et les marchandises sont bloqués. Vous pouvez le débloquer pour les corriger (la facture émise ne change pas)."
            : "Dossier facturé : le client, la préfacturation et les marchandises (colis, poids, palettes) sont bloqués. Le reste du dossier reste modifiable.";
        BoutonDebloquer.Visibility = _d.Verrouille && peutModifierFacture ? Visibility.Visible : Visibility.Collapsed;
        AppliquerModifiable();
    }

    // ------------------------------------------------------------------ saisie

    private async Task DonneurOrdreChangeAsync()
    {
        if (_chargement || _ctx is null) return;
        var t = ChampDonneurOrdre.TiersChoisi;
        _d.DonneurOrdreId = t?.Id;
        _refObligatoire = false;
        if (t is null) return;
        var fiche = await _ctx.Tiers.LireAsync(t.Id);
        _refObligatoire = fiche?.RefFactureObligatoire == true;
        if (_d.Id == 0)
        {
            SynchroniserLignes();
            await _ctx.Dossiers.AppliquerDefautsDonneurOrdreAsync(_d, t.Id);
            var focus = Keyboard.FocusedElement;
            _chargement = true;
            DataContext = null;
            DataContext = _d;
            _prefact.Clear();
            foreach (var p in _d.Prefacturation) _prefact.Add(p);
            _chargement = false;
            (focus as IInputElement)?.Focus();
        }
        Recalculer(this, new RoutedEventArgs());
    }

    /// <summary>Retour de test n°4 : la description des marchandises de l'expéditeur remplit les lignes vides (jamais un texte tapé).</summary>
    private async Task ExpediteurChangeAsync()
    {
        if (_chargement || _ctx is null) return;
        var ancienne = _descriptionExpediteur;
        _descriptionExpediteur = ChampExpediteur.TiersChoisi is { } t ? (await _ctx.Tiers.LireAsync(t.Id))?.DescriptionMarchandises : null;
        if (GrilleMarchandises.IsReadOnly) return;
        GrilleMarchandises.CommitEdit(DataGridEditingUnit.Row, true);
        if (DescriptionMarchandises.Appliquer(_marchandises, ancienne, _descriptionExpediteur) > 0) GrilleMarchandises.Items.Refresh();
    }

    private async Task AdressesChangeesAsync()
    {
        if (_chargement || _ctx is null) return;
        DemanderPrixGrille();
        var exp = await Adresse(ChampExpediteur);
        var des = await Adresse(ChampDestinataire);
        BoutonTransformerExp.Visibility = ChampExpediteur.AdressePonctuelle is null ? Visibility.Collapsed : Visibility.Visible;
        BoutonTransformerDes.Visibility = ChampDestinataire.AdressePonctuelle is null ? Visibility.Collapsed : Visibility.Visible;
        if (exp is null || des is null) { TexteKm.Text = ""; return; }
        var cle = CleTrajet.Creer(exp.Value.Pays, exp.Value.Cp, exp.Value.Ville, des.Value.Pays, des.Value.Cp, des.Value.Ville);
        if (!cle.Complete) return;
        var km = await _ctx.Dossiers.KmMemorisesAsync(cle);
        if (km is not null)
        {
            _d.Km = km;
            ChampKm.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
            TexteKm.Text = "trajet déjà connu";
            _trajetAMemoriser = false;
        }
        else TexteKm.Text = _d.Km is null ? "trajet inconnu : tapez les km une fois, ils seront mémorisés" : "";
        Recalculer(this, new RoutedEventArgs());
    }

    private async Task<(string Pays, string Cp, string Ville)?> Adresse(SelecteurTiers s)
    {
        if (s.AdressePonctuelle is { } a) return (a.PaysCode, a.CodePostal, a.Ville);
        if (s.TiersChoisi is { } t) return (t.PaysCode, t.CodePostal, t.Ville);
        await Task.CompletedTask;
        return null;
    }

    private void ChampKm_LostFocus(object sender, RoutedEventArgs e)
    {
        _trajetAMemoriser = _d.Km is > 0;
        if (_trajetAMemoriser) TexteKm.Text = "sera mémorisé pour ce trajet à l'enregistrement";
        Recalculer(sender, e);
    }

    private void ChampMl_LostFocus(object sender, RoutedEventArgs e)
    {
        // Retour de test n°30 : le métrage tapé à la main reste, jusqu'au prochain changement de quantité ou d'emballage.
        if (!_chargement && !_d.Verrouille)
        {
            _empreinteLignes = EmpreinteLignes();
            (_d.Ml, _d.MlForce) = CalculsDossier.MetrageTape(LignesCalcul(), _d.Ml);
        }
        Recalculer(sender, e);
    }

    /// <summary>
    /// Retour de debug n°17 : le fond rouge pâle du poids et du métrage s'en va dès qu'un nombre est tapé,
    /// sans attendre de quitter la case (et revient si on l'efface).
    /// </summary>
    private void ChampObligatoire_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_chargement || sender is not TextBox t) return;
        Signaler(t, !decimal.TryParse(t.Text.Trim().Replace('.', ','), System.Globalization.NumberStyles.Number,
                                      System.Globalization.CultureInfo.GetCultureInfo("fr-FR"), out var v) || v == 0);
    }

    private static void Signaler(Control champ, bool manquant)
    {
        if (manquant) champ.Background = FondManquant; else champ.ClearValue(Control.BackgroundProperty);
    }

    private string EmpreinteLignes()
        => CalculsDossier.EmpreinteLignes(_marchandises.Select(m => (m.Quantite, m.EmballageId)));

    /// <summary>Métrage recalculé une seule fois, quand une quantité ou un emballage change (n°30).</summary>
    private void MetrageSiLignesChangees()
    {
        var empreinte = EmpreinteLignes();
        if (empreinte == _empreinteLignes) return;
        _empreinteLignes = empreinte;
        (_d.Ml, _d.MlForce) = CalculsDossier.MetrageApresLignes(LignesCalcul(), _d.Ml);
        ChampMl.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
    }

    private IEnumerable<LigneMarchandise> LignesCalcul()
        => _marchandises.Select(m => new LigneMarchandise(m.Quantite, m.EmballageId is { } e ? _mlEmballages.GetValueOrDefault(e) : 0m));

    private void Grille_CellEditEnding(object? sender, DataGridCellEditEndingEventArgs e)
    {
        // Article de la ligne avant la validation de la case (la valeur choisie n'est écrite qu'après cet événement).
        var articleAvant = (e.Row.Item as PrefacturationDossier)?.ArticleId;
        Dispatcher.BeginInvoke(() =>
        {
            // n°27 : une ligne de préfacturation sans taux prend celui de son article (la colonne TVA n'est plus vide).
            // Audit n°7 : quand on change d'article, la TVA suit le nouvel article (sinon la ligne gardait le taux du
            // premier article de la liste, posé à la création, et la facture partait avec un mauvais taux).
            if (sender == GrillePrefact && e.Column == ColonneArticle && e.Row.Item is PrefacturationDossier l
                && (l.TauxTvaId is null || l.ArticleId != articleAvant)
                && (ColonneArticle.ItemsSource as IEnumerable<ArticleListe>)?.FirstOrDefault(a => a.Id == l.ArticleId) is { } article
                && article.TauxTvaId != l.TauxTvaId)
            {
                var taux = article.TauxTvaId;
                l.TauxTvaId = taux;
                try { if (GrillePrefact.CommitEdit(DataGridEditingUnit.Row, true)) GrillePrefact.Items.Refresh(); }
                catch (InvalidOperationException) { /* ligne encore en saisie : la TVA s'affichera à la sortie de la ligne */ }
            }
            // Lignes de marchandise changées : Recalculer refait le métrage si une quantité ou un emballage a changé.
            Recalculer(this, new RoutedEventArgs());
        });
    }

    /// <summary>
    /// Retour de debug n°18 : Entrée valide la case et passe à la suivante (quantité → emballage → description) ;
    /// après la description de la dernière ligne, on sort du tableau vers le poids.
    /// </summary>
    private void GrilleMarchandises_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None || GrilleMarchandises.CurrentColumn is not { } colonne) return;
        if (colonne == ColonneEmballage && Keyboard.FocusedElement is DependencyObject f && TrouverParent<ComboBox>(f) is { IsDropDownOpen: true } liste)
            liste.IsDropDownOpen = false;   // Entrée dans la liste ouverte : on garde l'emballage choisi et on avance
        e.Handled = true;
        GrilleMarchandises.CommitEdit(DataGridEditingUnit.Row, true);
        var derniere = colonne.DisplayIndex == GrilleMarchandises.Columns.Count - 1;
        if (derniere && GrilleMarchandises.SelectedIndex >= _marchandises.Count - 1) { ChampPoids.Focus(); return; }
        var ligne = derniere ? _marchandises[GrilleMarchandises.SelectedIndex + 1] : GrilleMarchandises.CurrentItem;
        var suivante = GrilleMarchandises.Columns.First(c => c.DisplayIndex == (derniere ? 0 : colonne.DisplayIndex + 1));
        GrilleMarchandises.SelectedItem = ligne;
        GrilleMarchandises.CurrentCell = new DataGridCellInfo(ligne, suivante);
        Dispatcher.BeginInvoke(() =>
        {
            GrilleMarchandises.BeginEdit();
            if (suivante == ColonneEmballage && Keyboard.FocusedElement is DependencyObject x && TrouverParent<ComboBox>(x) is { } menu) menu.IsDropDownOpen = true;
        }, System.Windows.Threading.DispatcherPriority.Input);
    }

    /// <summary>Arrivée au clavier sur le tableau Marchandises : la quantité de la première ligne (créée si besoin) est en saisie.</summary>
    private bool _ajoutLigne;

    private void GrilleMarchandises_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (_ajoutLigne || e.NewFocus != GrilleMarchandises || _d.Verrouille || GrilleMarchandises.IsReadOnly
            || Mouse.LeftButton == MouseButtonState.Pressed) return;
        if (_marchandises.Count == 0) { AjouterMarchandise_Click(this, new RoutedEventArgs()); return; }
        GrilleMarchandises.SelectedItem = _marchandises[0];
        GrilleMarchandises.CurrentCell = new DataGridCellInfo(_marchandises[0], GrilleMarchandises.Columns.First(c => c.DisplayIndex == 0));
        Dispatcher.BeginInvoke(() => GrilleMarchandises.BeginEdit(), System.Windows.Threading.DispatcherPriority.Input);
    }

    private static T? TrouverParent<T>(DependencyObject? o) where T : DependencyObject
    {
        while (o is not null and not T) o = o is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o);
        return o as T;
    }

    /// <summary>
    /// Retour de debug n°18 : ordre de saisie au clavier. Entrée passe au champ suivant comme Tab, avec trois raccourcis :
    /// après le métrage → date d'enlèvement ; après la réf. de livraison → enlèvement par ; après le volume → instructions.
    /// Dans les instructions, Entrée fait une nouvelle ligne et Tab va à la préfacturation.
    /// </summary>
    private void Fenetre_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.None && Keyboard.FocusedElement is DependencyObject f)
        {
            if (e.Key == Key.Tab && f == ChampInstructions)
            {
                e.Handled = true;
                AllerALaPrefact();
                return;
            }
            if (e.Key == Key.Enter)
            {
                if (f == ChampMl) { e.Handled = true; ChampDateEnlevement.Focus(); return; }
                if (f == ChampRefLivraison) { e.Handled = true; ChampEnlevementPar.Focus(); return; }
                if (f == ChampVolume) { e.Handled = true; ChampInstructions.Focus(); ChampInstructions.CaretIndex = ChampInstructions.Text.Length; return; }
            }
        }
        Clavier.Traiter(e);
    }

    private void AllerALaPrefact()
    {
        GrillePrefact.Focus();
        if (GrillePrefact.Items.Count == 0 || GrillePrefact.IsReadOnly) return;
        var premiere = GrillePrefact.Items[0];
        GrillePrefact.SelectedItem = premiere;
        GrillePrefact.CurrentCell = new DataGridCellInfo(premiere, GrillePrefact.Columns.First(c => c.DisplayIndex == 0));
    }

    /// <summary>
    /// Retours de debug n°13 et 14 : un seul clic sur une case du tableau Marchandises la met en saisie
    /// (et ouvre directement la liste des emballages), au lieu de deux.
    /// </summary>
    private void GrilleMarchandises_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject o) return;
        DependencyObject? x = o;
        while (x is not null and not DataGridCell) x = x is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x);
        if (x is not DataGridCell { IsEditing: false, IsReadOnly: false } cellule) return;
        if (cellule.IsFocused == false) cellule.Focus();
        GrilleMarchandises.SelectedItem = cellule.DataContext;
        GrilleMarchandises.CurrentCell = new DataGridCellInfo(cellule);
        if (GrilleMarchandises.BeginEdit() && cellule.Column == ColonneEmballage)
        {
            e.Handled = true;
            Dispatcher.BeginInvoke(() =>
            {
                if (cellule.Content is ComboBox menu) { menu.Focus(); menu.IsDropDownOpen = true; }
            }, System.Windows.Threading.DispatcherPriority.Input);
        }
    }

    private void AjouterMarchandise_Click(object sender, RoutedEventArgs e)
    {
        var m = DescriptionMarchandises.NouvelleLigne(_descriptionExpediteur);
        _marchandises.Add(m);
        GrilleMarchandises.SelectedItem = m;
        GrilleMarchandises.CurrentCell = new DataGridCellInfo(m, GrilleMarchandises.Columns[0]);
        _ajoutLigne = true;
        try { GrilleMarchandises.Focus(); } finally { _ajoutLigne = false; }
        // La quantité de la nouvelle ligne est tout de suite en saisie : le premier chiffre tapé compte.
        Dispatcher.BeginInvoke(() => GrilleMarchandises.BeginEdit(), System.Windows.Threading.DispatcherPriority.Input);
    }

    /// <summary>
    /// Points à vérifier (CA à 0, référence manquante…). Retour de test n°3 : plus de bandeau pendant la saisie,
    /// un message qui disparaît tout seul à l'enregistrement, sans bloquer ni changer la taille de la fenêtre.
    /// </summary>
    private IReadOnlyList<string> PointsAVerifier()
    {
        var vente = CalculsDossier.MargeTotale(_prefact.Select(l => new LignePrix(l.Quantite, l.PrixVente, l.PrixAchat))).Vente;
        var enlSt = ChampEnlevementPar.TiersChoisi is { EstSousTraitant: true, EstChauffeur: false };
        var livSt = ChampLivraisonPar.TiersChoisi is { EstSousTraitant: true, EstChauffeur: false };
        return AlertesDossier.Calculer(new EtatDossierPourAlertes(
            _d.Facturable, vente, enlSt, livSt, _prefact.Any(l => l.PrixAchat is > 0), _refObligatoire, _d.RefEnlevement,
            _d.PalettesConsignees, _d.PalettesNombre, _d.Adr, _d.AdrOnu, ChampDonneurOrdre.TiersChoisi is not null,
            _d.EnlOnTruck || _d.LivOnTruck, _d.Commentaires));
    }

    private void Recalculer(object sender, RoutedEventArgs e)
    {
        if (_chargement) return;
        // Dossier facturé : colis, métrage et poids taxable restent ceux de la facture (comme à l'enregistrement).
        if (!_d.Verrouille)
        {
            var lignes = LignesCalcul().ToList();
            MetrageSiLignesChangees();
            _d.Quantite = CalculsDossier.Quantite(lignes);
            _d.PoidsTaxableKg = CalculsDossier.PoidsTaxable(_d.PoidsKg, _d.Ml, _kgParMl);
        }
        // n°30 : métrage et poids encore vides en rouge pâle (obligatoires à l'enregistrement, n°32).
        Signaler(ChampMl, _d.Ml == 0);
        Signaler(ChampPoids, _d.PoidsKg is null or 0);
        TextePoidsTaxable.Text = $"Qté {_d.Quantite:0.##} · poids taxable {_d.PoidsTaxableKg:N0} kg (information)";
        var indice = _d.ProfilCo2Id is { } p ? _indicesCo2.GetValueOrDefault(p) : (decimal?)null;
        _d.Co2Kg = CalculsDossier.Co2Kg(_d.Km, indice, _d.PoidsKg);
        TexteCo2.Text = _d.Co2Kg is { } co2 ? $"{co2:N2} kg (indice {indice:0.##})" : "à calculer : kilomètres et poids nécessaires";

        var marge = CalculsDossier.MargeTotale(_prefact.Select(l => new LignePrix(l.Quantite, l.PrixVente, l.PrixAchat)));
        EnteteCa.Text = $"{marge.Vente:N2} €";
        EnteteCout.Text = $"{marge.Achat:N2} €";
        EnteteMarge.Text = marge.Pourcentage is { } pc ? $"{marge.Montant:N2} € ({pc:0.#} %)" : $"{marge.Montant:N2} €";
        EnteteMarge.Foreground = (Brush)FindResource(marge.Montant < 0 ? "Danger" : "Succes");
        EnteteMl.Text = $"{_d.Ml:N2}";
        TotauxPrefact.Text = $"CA {marge.Vente:N2} €   ·   Coût {marge.Achat:N2} €   ·   Marge {marge.Montant:N2} €" + (marge.Pourcentage is { } p2 ? $" ({p2:0.#} %)" : "");

        DemanderPrixGrille();
    }

    // ------------------------------------------------------------------ grilles tarifaires (module, lot 10)

    private void DemanderPrixGrille()
    {
        if (!_moduleTarifs || _chargement) return;
        _attenteTarif.Stop();
        _attenteTarif.Start();
    }

    /// <summary>
    /// Cherche le prix de la grille (département de livraison, nombre de palettes, donneur d'ordre, date d'enlèvement)
    /// et le met dans la ligne Transport si elle est vide ou si c'est le logiciel qui l'avait rempli. Un prix tapé
    /// à la main (celui de la commande) n'est jamais remplacé : la différence est seulement signalée.
    /// </summary>
    private async Task ProposerPrixAsync()
    {
        if (_ctx is null || !_moduleTarifs || _chargement || _articleTransportId is null) return;
        // Une cellule est ouverte (quantité, menu des emballages…) : on attend que l'utilisateur ait fini.
        if (SaisieEnCours.DansTableau(GrilleMarchandises, GrillePrefact)) { DemanderPrixGrille(); return; }
        try
        {
            var des = await Adresse(ChampDestinataire);
            var donneur = ChampDonneurOrdre.TiersChoisi?.Id;
            var dep = des is { } a ? GrilleTarifaire.Departement(a.Pays, a.Cp) : null;
            var palettes = GrilleTarifaire.NombrePalettes(_marchandises.Select(m =>
                (m.Quantite, m.EmballageId is { } e ? _equivEmballages.GetValueOrDefault(e, 1m) : 1m)));
            if (donneur is null || des is null || palettes == 0)
            {
                AfficherPrixGrille(palettes == 0 && des is not null && donneur is not null
                    ? "Grille tarifaire : envoi sans palette (colis), prix à saisir." : "", false);
                return;
            }
            if (dep is null) { AfficherPrixGrille("Grille tarifaire : livraison hors de France, prix à saisir.", false); return; }

            var p = await _ctx.Tarifs.ProposerAsync(donneur, dep, palettes, _d.DateEnlevement ?? DateTime.Today);
            var envoi = $"département {dep}, {palettes} palette{(palettes > 1 ? "s" : "")}";
            if (p is null) { AfficherPrixGrille($"Grille tarifaire : hors grille ({envoi}) : prix à saisir.", false); return; }

            var ligne = _prefact.FirstOrDefault(l => l.ArticleId == _articleTransportId && !l.EstHausseGasoil);
            var modifiable = BoutonEnregistrer.IsEnabled && !_d.Verrouille && (_d.Id == 0 || ModifieSansValider);
            var grille = $"grille « {p.GrilleNom} »{(p.GrilleClient ? " du client" : "")}";
            switch (GrilleTarifaire.Decider(p.Prix, ligne is not null, ligne?.PrixVente, _dernierPrixPropose, modifiable))
            {
                case ActionPrix.AjouterLigne:
                    _prefact.Add(new PrefacturationDossier { ArticleId = _articleTransportId.Value, PrixVente = p.Prix });
                    _dernierPrixPropose = p.Prix;
                    AfficherPrixGrille($"Ligne Transport ajoutée au prix de la {grille} : {p.Prix:N2} € ({envoi}, tranche {p.Tranche.LibelleLong}). Vous pouvez le changer.", false);
                    Recalculer(this, new RoutedEventArgs());
                    break;
                case ActionPrix.Remplir:
                    ligne!.PrixVente = p.Prix;
                    _dernierPrixPropose = p.Prix;
                    if (!SaisieEnCours.DansTableau(GrillePrefact)) try { GrillePrefact.Items.Refresh(); } catch (InvalidOperationException) { }
                    AfficherPrixGrille($"Prix de la {grille} mis dans la ligne Transport : {p.Prix:N2} € ({envoi}, tranche {p.Tranche.LibelleLong}). Vous pouvez le changer.", false);
                    Recalculer(this, new RoutedEventArgs());
                    break;
                case ActionPrix.Signaler:
                    AfficherPrixGrille(ligne?.PrixVente is { } pv
                        ? $"Attention : la {grille} donne {p.Prix:N2} € ({envoi}), la ligne Transport est à {pv:N2} €."
                        : $"La {grille} donne {p.Prix:N2} € ({envoi}).", true);
                    break;
                default:
                    AfficherPrixGrille(ligne is null ? $"La {grille} donne {p.Prix:N2} € ({envoi})."
                        : $"Prix conforme à la {grille} ({envoi}, tranche {p.Tranche.LibelleLong}).", false);
                    break;
            }
        }
        catch (Exception ex) { AfficherPrixGrille("Grille tarifaire : prix non disponible (" + ex.Message + ")", true); }
    }

    /// <summary>
    /// Retour de test n°29 : l'emballage se choisit comme un tiers. On tape « PAL » : la liste ne garde que les emballages
    /// dont le code commence par ces lettres ou dont le libellé les contient ; Entrée ou Tab prend le premier proposé.
    /// </summary>
    private void GrilleMarchandises_PreparingCellForEdit(object? sender, DataGridPreparingCellForEditEventArgs e)
    {
        if (e.Column != ColonneEmballage || e.EditingElement is not ComboBox menu
            || ColonneEmballage.ItemsSource is not IEnumerable<EmballageListe> emballages) return;
        var vue = new System.Windows.Data.ListCollectionView(emballages.ToList());
        var choisi = menu.SelectedValue;
        menu.ItemsSource = vue;
        menu.SelectedValue = choisi;
        menu.ApplyTemplate();
        if (menu.Template.FindName("PART_EditableTextBox", menu) is not TextBox saisie) return;
        // n°14 : la lettre tapée pour entrer dans la case n'est plus perdue, elle commence la recherche.
        if (e.EditingEventArgs is TextCompositionEventArgs { Text: { Length: > 0 } premiere })
            Dispatcher.BeginInvoke(() =>
            {
                saisie.Focus();
                if (saisie.Text.Length > 0 && saisie.SelectionLength < saisie.Text.Length) return; // déjà en cours de frappe
                saisie.Text = premiere;
                saisie.CaretIndex = saisie.Text.Length;
            }, System.Windows.Threading.DispatcherPriority.Input);
        saisie.TextChanged += (_, _) =>
        {
            var texte = saisie.Text.Trim();
            if (menu.SelectedItem is EmballageListe s && s.Libelle == saisie.Text) { vue.Filter = null; return; }
            vue.Filter = texte == "" ? null : o => o is EmballageListe x
                && (x.Code.StartsWith(texte, StringComparison.OrdinalIgnoreCase) || x.Libelle.Contains(texte, StringComparison.OrdinalIgnoreCase));
            if (!menu.IsDropDownOpen && menu.IsKeyboardFocusWithin) menu.IsDropDownOpen = true;
        };
        menu.PreviewKeyDown += (_, k) =>
        {
            if (k.Key is not (Key.Enter or Key.Tab) || menu.SelectedItem is not null || vue.Count == 0) return;
            var premier = vue.GetItemAt(0);
            vue.Filter = null;
            menu.SelectedItem = premier;
        };
    }

    /// <summary>
    /// Essai automatique (Windows) : ouvre le menu déroulant des emballages de la première ligne de marchandises,
    /// attend que tout ce qui tourne tout seul soit passé plusieurs fois (indicateur de la fenêtre principale chaque
    /// seconde, proposition du prix de la grille), et vérifie que le menu est resté ouvert. Puis annule la saisie.
    /// </summary>
    internal async Task<bool> EssaiMenuEmballageAsync()
    {
        GrilleMarchandises.Focus();
        var ligne = _marchandises.FirstOrDefault();
        if (ligne is null) return false;
        GrilleMarchandises.ScrollIntoView(ligne, ColonneEmballage);
        GrilleMarchandises.CurrentCell = new DataGridCellInfo(ligne, ColonneEmballage);
        GrilleMarchandises.BeginEdit();
        await Task.Delay(300);
        var menu = ColonneEmballage.GetCellContent(ligne) as ComboBox;
        if (menu is null) return false;
        menu.IsDropDownOpen = true;
        await Task.Delay(3000);
        var resteOuvert = menu.IsDropDownOpen && SaisieEnCours.DansTableau(GrilleMarchandises);
        menu.IsDropDownOpen = false;
        GrilleMarchandises.CancelEdit(DataGridEditingUnit.Row);
        GrilleMarchandises.CancelEdit(DataGridEditingUnit.Row);
        return resteOuvert;
    }

    private void DateEnlevement_Changed(object? sender, SelectionChangedEventArgs e) => DemanderPrixGrille();

    private void AfficherPrixGrille(string texte, bool attention)
    {
        TextePrixGrille.Text = texte;
        TextePrixGrille.Visibility = texte == "" ? Visibility.Collapsed : Visibility.Visible;
        TextePrixGrille.Foreground = (Brush)FindResource(attention ? "Danger" : "TexteDiscret");
        TextePrixGrille.FontWeight = attention ? FontWeights.SemiBold : FontWeights.Normal;
    }

    private void AjouterPrefact_Click(object sender, RoutedEventArgs e)
    {
        var art = (ColonneArticle.ItemsSource as IEnumerable<ArticleListe>)?.FirstOrDefault();
        var l = new PrefacturationDossier { ArticleId = art?.Id ?? 0, TauxTvaId = art?.TauxTvaId };
        _prefact.Add(l);
        GrillePrefact.SelectedItem = l;
        GrillePrefact.Focus();
    }

    private void RetirerPrefact_Click(object sender, RoutedEventArgs e)
    {
        if (GrillePrefact.SelectedItem is not PrefacturationDossier l) return;
        if (l.EstHausseGasoil)
        {
            Dialogues.Info("Cette ligne vient de la hausse gasoil : elle est recalculée automatiquement.\nPour la retirer, annulez la hausse dans l'onglet « Hausse gasoil », ou rendez le dossier non facturable.");
            return;
        }
        _prefact.Remove(l); Recalculer(sender, e);
    }

    private void GrillePrefact_BeginningEdit(object? sender, DataGridBeginningEditEventArgs e)
    {
        if (e.Row.Item is PrefacturationDossier { EstHausseGasoil: true })
        {
            e.Cancel = true;
            Notifications.Afficher("Ligne de hausse gasoil : calculée automatiquement (% × article de base), elle ne se modifie pas à la main.");
        }
    }

    // ------------------------------------------------------------------ palettes Europe

    private async void Palettes_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        if (_d.Id == 0 || Modifie)
        {
            if (!await EnregistrerAsync()) return;
        }
        if (await FenetrePalettes.DossierAsync(_ctx, _d.Id, _d.Numero, this)) await AfficherSoldePalettesAsync();
    }

    private async Task AfficherSoldePalettesAsync()
    {
        if (_ctx is null) return;
        TexteSoldePalettes.Text = "";
        if (!_ctx.Droits.A(Droits.PalettesConsulter) || _d.DonneurOrdreId is not { } donneur) return;
        try
        {
            var m = _d.Id == 0 ? null : await _ctx.Palettes.DuDossierAsync(_d.Id);
            var solde = await _ctx.Palettes.SoldeAsync(donneur);
            if (m is null && !_d.PalettesConsignees && solde == 0) return;
            TexteSoldePalettes.Text = (m is null ? (_d.PalettesConsignees ? "Grille non remplie" : "") : $"Ce dossier : {m.Chargees} ch. / {m.Rendues} rend. / {m.Livrees} liv. / {m.Recues} reç.")
                + $"   ·   Solde client : {solde}";
        }
        catch { /* information seulement */ }
    }

    private void TransformerExp_Click(object sender, RoutedEventArgs e) => Transformer(ChampExpediteur);
    private void TransformerDes_Click(object sender, RoutedEventArgs e) => Transformer(ChampDestinataire);

    private void Transformer(SelecteurTiers champ)
    {
        if (_ctx is null || champ.AdressePonctuelle is not { } a) return;
        FenetreTiers.OuvrirNouveau(_ctx, TransformationAdressePonctuelle.VersFiche(a), this, async id =>
        {
            var t = await _ctx.Tiers.LireLigneAsync(id);
            if (t is not null) champ.Choisir(t);
            Notifications.Afficher($"Fiche tiers {t?.Code} créée : pensez à enregistrer le dossier.");
        });
    }

    // ------------------------------------------------------------------ statut

    private bool _statutModifiable;

    /// <summary>Le statut est cliquable seulement sur un dossier existant, modifiable, avec le droit de changer le statut.</summary>
    private void AppliquerBoutonStatut()
    {
        var actif = _statutModifiable && _d.Id != 0 && _statuts.Any(s => s.Manuel);
        BoutonStatut.IsEnabled = actif;
        ChevronStatut.Visibility = actif ? Visibility.Visible : Visibility.Collapsed;
        BoutonStatut.ToolTip = actif ? "Cliquez pour changer le statut à la main" : null;
    }

    private void BoutonStatut_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = BoutonStatut, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var s in _statuts.Where(s => s.Manuel))
        {
            var choix = s;
            var item = new MenuItem { Header = s.Libelle, IsCheckable = false, FontWeight = s.Id == _d.StatutId ? FontWeights.SemiBold : FontWeights.Normal };
            item.Icon = new Border
            {
                Width = 10,
                Height = 10,
                CornerRadius = new CornerRadius(5),
                Background = (Brush)new CouleurVersPinceau().Convert(s.Couleur, typeof(Brush), null, CultureInfo.CurrentCulture),
            };
            item.Click += async (_, _) => await ChoisirStatutAsync(choix);
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private async Task ChoisirStatutAsync(StatutListe s)
    {
        if (_ctx is null || _d.Id == 0 || s.Id == _d.StatutId) return;
        if (!await PasModifieAilleursAsync()) { MettreAJourEntete(); return; }
        var modifie = Modifie;   // des saisies non enregistrées restent signalées comme telles
        if (await Dialogues.EssayerAsync(async () =>
            {
                await _ctx.Dossiers.PoserStatutAsync(_d.Id, s.Id);
                await _ctx.Dossiers.RelireEtatAsync(_d);
            }))
        {
            MettreAJourEntete();
            await ChargerAnnexesAsync();
            if (!modifie) PrendreInstantane();
            Notifications.Afficher($"Dossier {_d.Numero} : {s.Libelle}.");
        }
    }

    // ------------------------------------------------------------------ pièces jointes

    // On peut lâcher un fichier n'importe où sur la fiche (Commande, Préfacturation…) : c'est la seule chose qu'on y
    // glisse. Le passage « Preview » passe avant les cases de texte, qui refuseraient le fichier.
    private void Fenetre_PreviewDragOver(object sender, DragEventArgs e)
    {
        if (!GlisserDeposer.ContientDesFichiers(e.Data)) return; // texte glissé dans une case : comportement normal
        e.Effects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private async void Fenetre_PreviewDrop(object sender, DragEventArgs e)
    {
        if (!GlisserDeposer.ContientDesFichiers(e.Data)) return;
        e.Handled = true;
        if (!BoutonJoindre.IsEnabled) { Notifications.Afficher("Dossier en consultation : impossible d'y joindre un fichier."); return; }
        var fichiers = GlisserDeposer.Fichiers(e.Data);
        Activate();
        await JoindreAsync(fichiers);
    }

    private async void Joindre_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "Joindre au dossier" };
        if (dlg.ShowDialog(this) == true) await JoindreAsync(dlg.FileNames);
    }

    /// <summary>
    /// Joint des fichiers au dossier. Pour chaque fichier, une petite fenêtre demande son type (commande, CMR signée,
    /// BL…) ; le type peut poser un statut (commande → OTCLIENT, CMR signée → LIVRÉ, réglable dans Paramètres > Statuts).
    /// </summary>
    private async Task JoindreAsync(IReadOnlyList<string> fichiers)
    {
        if (_ctx is null || fichiers.Count == 0) return;
        var types = await _ctx.Listes.TypesDocumentsAsync();
        var parDefaut = types.FirstOrDefault(t => t.Code == "COMMANDE_CLIENT")?.Id;
        var aJoindre = new List<(string Fichier, TypeDocument Type)>();
        for (var i = 0; i < fichiers.Count; i++)
        {
            var t = FenetreTypeDocument.Choisir(this, fichiers[i], types, parDefaut, i + 1, fichiers.Count);
            if (t is not null) aJoindre.Add((fichiers[i], t));
        }
        if (aJoindre.Count == 0) return;
        if (_d.Id == 0 && !await EnregistrerAsync()) return; // le dossier doit exister pour recevoir des documents
        var modifie = Modifie;
        var aJour = await PasModifieAilleursAsync();
        var joints = 0;
        foreach (var (f, t) in aJoindre)
            if (await Dialogues.EssayerAsync(() => _ctx.Documents.JoindreAsync("dossiers", _d.Id, f, t.Id))) joints++;
        // Si un collègue a modifié le dossier entre-temps, on ne reprend pas son n° de version : ses changements ne seront pas écrasés.
        if (aJour) await _ctx.Dossiers.RelireEtatAsync(_d);
        await ChargerAnnexesAsync();
        MettreAJourEntete();
        if (!modifie) PrendreInstantane();
        var statut = aJoindre.Any(a => a.Type.StatutPose is not null) && _statuts.FirstOrDefault(s => s.Id == _d.StatutId) is { } st
            ? $" Statut du dossier : {st.Libelle}." : "";
        Notifications.Afficher((joints == 1 ? $"« {aJoindre[0].Type.Libelle} » joint au dossier {_d.Numero}." : $"{joints} document(s) joint(s) au dossier {_d.Numero}.") + statut);
        // CMR signée d'un dossier « palettes consignées » : la grille palettes s'ouvre d'elle-même.
        if (_d.PalettesConsignees && _ctx.Droits.A(Droits.PalettesSaisir))
            foreach (var categorie in aJoindre.Select(a => (long?)a.Type.Id).Distinct())
                if (await _ctx.Palettes.OuvrirGrilleApresJointAsync(categorie) && await _ctx.Palettes.DuDossierAsync(_d.Id) is null)
                {
                    if (await FenetrePalettes.DossierAsync(_ctx, _d.Id, _d.Numero, this)) await AfficherSoldePalettesAsync();
                    break;
                }
    }

    private async void OuvrirDocument_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || GrilleDocuments.SelectedItem is not DocumentJoint d) return;
        await Dialogues.EssayerAsync(async () =>
        {
            var copie = await _ctx.Documents.CopieAOuvrirAsync(d);
            Process.Start(new ProcessStartInfo(copie) { UseShellExecute = true });
        });
    }

    private async void RetirerDocument_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || GrilleDocuments.SelectedItem is not DocumentJoint d) return;
        if (!Dialogues.Confirmer($"Retirer « {d.NomFichier} » du dossier ?\n(Le fichier reste archivé ; le statut n'est pas modifié.)")) return;
        if (await Dialogues.EssayerAsync(() => _ctx.Documents.RetirerAsync(d))) await ChargerAnnexesAsync();
    }

    // ------------------------------------------------------------------ enregistrement

    private void SynchroniserLignes(bool validerSaisie = true)
    {
        if (validerSaisie)
        {
            GrilleMarchandises.CommitEdit(DataGridEditingUnit.Row, true);
            GrillePrefact.CommitEdit(DataGridEditingUnit.Row, true);
            if (Keyboard.FocusedElement is TextBox tb) tb.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
            // Retour de debug n°35 : le métrage affiché est celui qu'on enregistre. Tapé puis Ctrl+S sans quitter la
            // case, il n'était pas marqué « tapé à la main » et l'enregistrement le recalculait (0 sans emballage).
            if (!_d.Verrouille)
            {
                MetrageSiLignesChangees();
                (_d.Ml, _d.MlForce) = CalculsDossier.MetrageTape(LignesCalcul(), _d.Ml);
            }
        }
        _d.Marchandises = _marchandises.ToList();
        _d.Prefacturation = _prefact.ToList();
        _d.DonneurOrdreId = ChampDonneurOrdre.TiersChoisi?.Id;
        _d.ExpediteurId = ChampExpediteur.TiersChoisi?.Id;
        _d.ExpediteurPonctuel = ChampExpediteur.AdressePonctuelle;
        _d.DestinataireId = ChampDestinataire.TiersChoisi?.Id;
        _d.DestinatairePonctuel = ChampDestinataire.AdressePonctuelle;
        _d.EnlevementParId = ChampEnlevementPar.TiersChoisi?.Id;
        _d.LivraisonParId = ChampLivraisonPar.TiersChoisi?.Id;
        _d.QuaiTransbordementAgenceId = ChampQuai.SelectedValue is long q && q > 0 ? q : null;
    }

    private void PrendreInstantane()
    {
        SynchroniserLignes();
        _instantane = JsonSerializer.Serialize(_d);
    }

    private bool Modifie
    {
        get
        {
            SynchroniserLignes();
            return JsonSerializer.Serialize(_d) != _instantane;
        }
    }

    /// <summary>
    /// Même question que <see cref="Modifie"/>, mais sans valider la saisie en cours : sert à ce qui tourne tout
    /// seul (indicateur de la fenêtre principale chaque seconde, proposition du prix de la grille). Sinon la cellule
    /// ou le menu déroulant (emballage…) que l'utilisateur est en train d'utiliser se refermait.
    /// </summary>
    private bool ModifieSansValider
    {
        get
        {
            if (SaisieEnCours.Dans(this, GrilleMarchandises, GrillePrefact)) return true;
            SynchroniserLignes(validerSaisie: false);
            return JsonSerializer.Serialize(_d) != _instantane;
        }
    }

    /// <summary>Enregistrer ferme la fiche dès que c'est enregistré (demande de Ludovic).</summary>
    private async void Enregistrer_Click(object sender, RoutedEventArgs e)
    {
        if (!await EnregistrerAsync()) return;
        _fermetureAcceptee = true;
        Close();
    }

    /// <summary>
    /// Enregistre, ouvre un nouveau dossier pour le même donneur d'ordre et ferme celui-ci (il est enregistré).
    /// S'il manque une information essentielle, le logiciel le dit d'abord ; on peut enregistrer quand même.
    /// </summary>
    private async void EnregistrerNouveau_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || !BoutonEnregistrerNouveau.IsEnabled) return;
        SynchroniserLignes();
        if (!ObligatoiresRemplis()) return;
        var aVerifier = DossierIncomplet.AVerifier(Saisie());
        if (aVerifier.Count > 0 && !Dialogues.Confirmer(
                "Il manque des informations dans ce dossier :\n\n• " + string.Join("\n• ", aVerifier) +
                "\n\nEnregistrer quand même et passer au dossier suivant ?\n(Non = revenir compléter ce dossier)",
                "Dossier incomplet"))
            return;
        if (!await EnregistrerAsync()) return;
        Nouveau(_ctx, Owner, _apres, _d.DonneurOrdreId);
        _fermetureAcceptee = true;
        Close();
    }

    private SaisieDossier Saisie() => new(
        ChampDonneurOrdre.TiersChoisi is not null,
        ChampExpediteur.TiersChoisi is not null || ChampExpediteur.AdressePonctuelle is not null,
        ChampDestinataire.TiersChoisi is not null || ChampDestinataire.AdressePonctuelle is not null,
        _d.DateEnlevement, _marchandises.ToList(), _d.Facturable,
        CalculsDossier.MargeTotale(_prefact.Select(l => new LignePrix(l.Quantite, l.PrixVente, l.PrixAchat))).Vente)
    {
        Sens = _d.SensId is not null,
        Service = _d.ServiceId is not null,
        PoidsKg = _d.PoidsKg,
        Ml = _d.Ml,
        DateLivraison = _d.DateLivraison,
    };

    /// <summary>
    /// Retour de test n°32 : un dossier où manque une information obligatoire ne s'enregistre pas.
    /// Un dossier facturé (verrouillé) n'est pas concerné : ces informations n'y changent plus.
    /// </summary>
    private bool ObligatoiresRemplis()
    {
        if (_d.Verrouille) return true;
        var manquants = DossierIncomplet.Obligatoires(Saisie());
        if (manquants.Count == 0) return true;
        Dialogues.Erreur("Ce dossier ne peut pas être enregistré, il manque :\n\n• " + string.Join("\n• ", manquants));
        return false;
    }

    public async Task<bool> EnregistrerAsync()
    {
        if (_ctx is null || !BoutonEnregistrer.IsEnabled) return false;
        SynchroniserLignes();
        if (!ObligatoiresRemplis()) return false;
        BoutonEnregistrer.IsEnabled = false;
        try
        {
            var nouveau = _d.Id == 0;
            if (nouveau) await _ctx.Dossiers.CreerAsync(_d);
            else await _ctx.Dossiers.ModifierAsync(_d);
            if (_trajetAMemoriser && _d.Km is > 0 && await Adresse(ChampExpediteur) is { } exp && await Adresse(ChampDestinataire) is { } des)
            {
                var cle = CleTrajet.Creer(exp.Pays, exp.Cp, exp.Ville, des.Pays, des.Cp, des.Ville);
                if (cle.Complete) await _ctx.Dossiers.MemoriserTrajetAsync(cle, _d.Km.Value);
                _trajetAMemoriser = false;
            }
            if (nouveau)
            {
                Ouvertes[_d.Id] = this;
                await PrendreMainAsync();
            }
            BandeauModifieAilleurs.Visibility = Visibility.Collapsed;
            var aVerifier = PointsAVerifier();
            _d = await _ctx.Dossiers.LireAsync(_d.Id) ?? _d;
            await AfficherAsync();
            PrendreInstantane();
            Notifications.Afficher($"Dossier {_d.Numero} enregistré." + (aVerifier.Count == 0 ? "" : "  —  À vérifier : " + string.Join(" • ", aVerifier)), aVerifier.Count > 0);
            // Décision de Ludovic (14/12/2026) : un dossier facturé puis débloqué et modifié appelle l'avoir et la refacturation.
            if (!_d.Verrouille && _d.FactureLe is not null)
                Dialogues.Info($"Le dossier {_d.Numero} a déjà été facturé puis débloqué.\n\nPensez à faire l'avoir sur sa facture (Suivi des factures), puis à le refacturer : tant que ce n'est pas fait, la facture ne correspond plus au dossier.");
            _apres?.Invoke(_d.Id);
            return true;
        }
        catch (Exception ex)
        {
            Dialogues.Erreur(ex);
            if (ex is ConflitModificationException) AfficherModifieAilleurs("Vos modifications n'ont pas été enregistrées.");
            return false;
        }
        finally { MettreAJourEntete(); }
    }

    private async void Imprimer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        if (Modifie && !await EnregistrerAsync()) return; // on imprime ce qui est enregistré
        if (_d.Id == 0) return;
        FenetreImpressions.Dossier(_ctx, _d.Id, _d.Numero, this);
    }

    private async void Debloquer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        if (!Dialogues.Confirmer($"Débloquer le dossier {_d.Numero} pour le corriger ?\n\nLa facture déjà émise ne change pas : la correction passera par un avoir puis une nouvelle facture.")) return;
        if (await Dialogues.EssayerAsync(() => _ctx.Dossiers.DebloquerAsync(_d)))
        {
            PrendreInstantane();
            MettreAJourEntete();
        }
    }

    // ------------------------------------------------------------------ modifications faites ailleurs

    private async Task ChangementRecuAsync(IReadOnlyList<Changement> ch)
    {
        if (_ctx is null || _d.Id == 0 || !ch.Any(c => c.Id == _d.Id || c.Id is null)) return;   // sans numéro : relecture après une coupure
        try
        {
            var actuelle = await _ctx.Dossiers.LireLigneAsync(_d.Id);
            if (actuelle is null) { AfficherModifieAilleurs("Ce dossier vient d'être supprimé."); return; }
            var version = await _ctx.Base.AvecConnexionAsync(c => c.ExecuteScalarAsync<int>("select version from fg.dossiers where id = @Id", _d));
            if (version <= _d.Version) return;
            if (!ModifieSansValider) await Recharger(seulementSansSaisie: true);
            else AfficherModifieAilleurs("Ce dossier vient d'être modifié par un collègue. Rechargez-le pour voir ses changements (vos modifications non enregistrées seront perdues).");
        }
        catch { }
    }

    /// <summary>Faux, avec le bandeau, si un collègue a enregistré ce dossier depuis qu'on l'a ouvert.</summary>
    private async Task<bool> PasModifieAilleursAsync()
    {
        if (_ctx is null || _d.Id == 0) return true;
        try
        {
            var version = await _ctx.Base.AvecConnexionAsync(c => c.ExecuteScalarAsync<int>("select version from fg.dossiers where id = @Id", _d));
            if (version == _d.Version) return true;
        }
        catch { return true; }
        AfficherModifieAilleurs("Ce dossier vient d'être modifié par un collègue. Rechargez-le pour voir ses changements avant de continuer.");
        return false;
    }

    private void AfficherModifieAilleurs(string texte)
    {
        TexteModifieAilleurs.Text = texte;
        BandeauModifieAilleurs.Visibility = Visibility.Visible;
    }

    private async void Recharger_Click(object sender, RoutedEventArgs e)
    {
        if (Modifie && !Dialogues.Confirmer("Abandonner vos modifications et recharger le dossier ?")) return;
        await Recharger();
    }

    private async Task Recharger(bool seulementSansSaisie = false)
    {
        if (_ctx is null) return;
        BandeauModifieAilleurs.Visibility = Visibility.Collapsed;
        await Dialogues.EssayerAsync(async () =>
        {
            var lu = await _ctx.Dossiers.LireAsync(_d.Id) ?? throw new ErreurMetier("Ce dossier n'existe plus.");
            // Rechargement automatique : si l'utilisateur a commencé à taper pendant la lecture, on ne l'écrase pas.
            if (seulementSansSaisie && ModifieSansValider)
            {
                AfficherModifieAilleurs("Ce dossier vient d'être modifié par un collègue. Rechargez-le pour voir ses changements (vos modifications non enregistrées seront perdues).");
                return;
            }
            _d = lu;
            await AfficherAsync();
            PrendreInstantane();
        });
    }

    // ------------------------------------------------------------------ fermeture

    private void Fermer_Click(object sender, RoutedEventArgs e) => Close();

    public bool PeutFermer()
    {
        if (_ctx is null || !IsLoaded || !Modifie) return true;
        Dialogues.Erreur($"« {Title} » a des modifications non enregistrées. Enregistrez-le ou annulez-le avant de quitter.");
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
        var choix = Dialogues.Choisir("Enregistrer ce dossier avant de le fermer ?");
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
        if (_d.Id != 0 && Ouvertes.TryGetValue(_d.Id, out var f) && f == this) Ouvertes.Remove(_d.Id);
        if (_cleOuverte is { } k && Ouvertes.TryGetValue(k, out var g) && g == this) Ouvertes.Remove(k);
        if (_ctx is not null && _d.Id != 0)
            try { await _ctx.Systeme.FermerFicheAsync("dossiers", _d.Id); } catch { }
    }
}
