using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FgTransports.Client.Services;
using FgTransports.Domaine.Securite;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>
/// Fiche d'un tiers. Plusieurs fiches peuvent être ouvertes en même temps sans bloquer le reste du logiciel.
/// </summary>
public partial class FenetreTiers : Window, IEnregistrable
{
    public bool ADesModifications => _ctx is not null && IsLoaded
        && (SaisieEnCours.Dans(this, GrillePrefact) || JsonSerializer.Serialize(_fiche) != _instantane || PrefactModifiee);
    public string Nom => Title;
    Task<bool> IEnregistrable.EnregistrerAsync() => EnregistrerAsync();

    private static readonly Dictionary<long, FenetreTiers> Ouvertes = new();
    private long? _cleOuverte;

    private readonly Contexte? _ctx;
    private readonly Action<long>? _apresEnregistrement;
    private FicheTiers _fiche = new();
    private string _instantane = "";
    private readonly ObservableCollection<LignePrefacturationDefaut> _prefact = [];
    private string _instantanePrefact = "";
    private string? _codePropose;
    private bool _doublonsVerifies;
    private bool _fermetureAcceptee;
    private IDisposable? _abonnement;
    private IDisposable? _abonnementVerrou;
    private IDisposable? _suiviFiche;
    /// <summary>Vrai quand un collègue a la main sur cette fiche : on la consulte sans pouvoir la modifier.</summary>
    private bool _lectureSeule;
    private RibTiers? _ribCourant;
    private GenerateurCodeTiers _generateur = new();

    private FenetreTiers() { InitializeComponent(); }

    private FenetreTiers(Contexte ctx, Action<long>? apresEnregistrement) : this()
    {
        _ctx = ctx;
        _apresEnregistrement = apresEnregistrement;
        InputBindings.Add(new KeyBinding(new CommandeSimple(() => Enregistrer_Click(this, new RoutedEventArgs())), Key.S, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(new CommandeSimple(Close), Key.Escape, ModifierKeys.None));
        GrillePrefact.ItemsSource = _prefact;
        OngletRib.Visibility = ctx.Droits.A(Droits.TiersRib) ? Visibility.Visible : Visibility.Collapsed;
        OngletHistorique.Visibility = ctx.Droits.A(Droits.JournalConsulter) ? Visibility.Visible : Visibility.Collapsed;
        _abonnement = ctx.AbonnerTable("tiers", async ch => await ChangementRecuAsync(ch));
        _abonnementVerrou = ctx.AbonnerTable("verrous.tiers", async ch => await VerrouLibereAsync(ch));
    }

    // ------------------------------------------------------------------ ouverture

    /// <summary>Ouvre la fiche d'un tiers (ou une fiche vide si <paramref name="id"/> est nul).</summary>
    public static void Ouvrir(Contexte ctx, long? id, Window? proprietaire, Action<long>? apresEnregistrement = null)
    {
        if (id is { } i && Ouvertes.TryGetValue(i, out var deja))
        {
            if (deja.WindowState == WindowState.Minimized) deja.WindowState = WindowState.Normal;
            deja.Activate();
            return;
        }
        var f = new FenetreTiers(ctx, apresEnregistrement) { Owner = proprietaire };
        // Inscrite avant le chargement : un double-clic rapide n'ouvre pas deux fenêtres sur la même fiche.
        if (id is { } cle) { Ouvertes[cle] = f; f._cleOuverte = cle; }
        f.Show();
        _ = f.ChargerAsync(id, null);
    }

    /// <summary>Nouvelle fiche à partir d'une fiche existante (code, SIREN et RIB non repris).</summary>
    public static void Dupliquer(Contexte ctx, long id, Window? proprietaire, Action<long>? apresEnregistrement = null)
    {
        var f = new FenetreTiers(ctx, apresEnregistrement) { Owner = proprietaire };
        f.Show();
        _ = f.ChargerAsync(null, id);
    }

    /// <summary>Nouvelle fiche préremplie (par exemple : « transformer une adresse ponctuelle en tiers »).</summary>
    public static FenetreTiers OuvrirNouveau(Contexte ctx, FicheTiers prerempli, Window? proprietaire, Action<long>? apresEnregistrement = null)
    {
        var f = new FenetreTiers(ctx, apresEnregistrement) { Owner = proprietaire };
        f.Show();
        _ = f.ChargerAsync(null, null, prerempli);
        return f;
    }

    private async Task ChargerAsync(long? id, long? modeleId, FicheTiers? prerempli = null)
    {
        if (_ctx is null) return;
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            _generateur = GenerateurCodeTiers.DepuisParametre(await _ctx.Systeme.ParametreAsync("code_tiers.mots_ignores"));
            var pays = await _ctx.Listes.PaysAsync();
            ChampPays.ItemsSource = pays;
            ChampPaysFacturation.ItemsSource = pays;
            var modes = (await _ctx.Listes.ModesReglementAsync()).Prepend(new ElementCode { Id = -1, Libelle = "(aucun)" }).ToList();
            ChampModeReglement.ItemsSource = modes;
            ChampModeReglementFournisseur.ItemsSource = modes;
            ColonneArticle.ItemsSource = await _ctx.Listes.ArticlesAsync();

            if (id is { } i)
            {
                _fiche = await _ctx.Tiers.LireAsync(i) ?? throw new ErreurMetier("Ce tiers n'existe plus.");
                Ouvertes[i] = this;
                await AfficherVerrouAsync();
            }
            else if (modeleId is { } m)
            {
                var modele = await _ctx.Tiers.LireAsync(m) ?? throw new ErreurMetier("Ce tiers n'existe plus.");
                _fiche = Copier(modele);
                _fiche.Id = 0; _fiche.Version = 0; _fiche.Code = ""; _fiche.Siren = null; _fiche.TvaIntra = null;
                _fiche.FusionneDansId = null; _fiche.Actif = true;
                // Audit n°7 : sans le droit Compta, la copie repart des valeurs comptables de départ (sinon la base
                // refuse l'enregistrement et l'onglet Compta, grisé, ne permet pas de les vider).
                if (!_ctx.Droits.A(Droits.TiersCompta))
                {
                    _fiche.DelaiPaiementJours = 30; _fiche.FinDeMois = false; _fiche.ModeReglementId = null; _fiche.RegimeTva = null;
                    _fiche.CompteGeneralClient = null; _fiche.CompteAuxiliaireClient = null;
                    _fiche.DelaiPaiementFournisseurJours = 30; _fiche.ModeReglementFournisseurId = null;
                    _fiche.CompteGeneralFournisseur = null; _fiche.CompteAuxiliaireFournisseur = null;
                }
            }
            else
            {
                _fiche = prerempli ?? new FicheTiers { EstDonneurOrdre = true };
            }

            DataContext = _fiche;
            await ChargerAnnexesAsync();
            if (_fiche.Id == 0 && (modeleId is not null || prerempli is not null)) await ProposerCodeAsync(false);
            Prendre_instantane();
            MettreAJourEntete();
            ChampRaisonSociale.Focus();
            if (_fiche.Id != 0) ChampRaisonSociale.CaretIndex = ChampRaisonSociale.Text.Length;
        }
        catch (Exception ex)
        {
            Dialogues.Erreur(ex);
            _fermetureAcceptee = true;
            Close();
        }
        finally { Mouse.OverrideCursor = null; }
    }

    private async Task ChargerAnnexesAsync()
    {
        if (_ctx is null) return;
        var existe = _fiche.Id != 0;
        OngletDocuments.IsEnabled = existe;
        OngletRib.IsEnabled = existe;
        OngletHistorique.IsEnabled = existe;
        if (!existe)
        {
            foreach (var o in new[] { OngletDocuments, OngletRib, OngletHistorique })
                o.ToolTip = "Enregistrez d'abord la fiche.";
            return;
        }
        _prefact.Clear();
        foreach (var l in await _ctx.Tiers.ListerPrefacturationAsync(_fiche.Id)) _prefact.Add(l);
        GrilleDocuments.ItemsSource = await _ctx.Documents.ListerAsync("tiers", _fiche.Id);
        if (_ctx.Droits.A(Droits.TiersRib)) GrilleRib.ItemsSource = await _ctx.Tiers.ListerRibAsync(_fiche.Id);
        if (_ctx.Droits.A(Droits.JournalConsulter))
            GrilleHistorique.ItemsSource = await _ctx.Systeme.JournalAsync(new FiltreJournal(null, null, null, "tiers", _fiche.Id, null, 500));
    }

    /// <summary>Le premier qui ouvre la fiche en a la main ; pour les autres, elle est en lecture seule.</summary>
    private async Task AfficherVerrouAsync()
    {
        if (_ctx is null || _fiche.Id == 0) return;
        _suiviFiche ??= _ctx.SuivreFiche("tiers", _fiche.Id, EtatFicheAsync);
        try
        {
            var etat = await _ctx.Systeme.OuvrirFicheAsync("tiers", _fiche.Id);
            _lectureSeule = !etat.ALaMain;
            BandeauVerrou.Visibility = _lectureSeule ? Visibility.Visible : Visibility.Collapsed;
            TexteVerrou.Text = etat.Texte + " : vous la voyez en lecture seule. Elle redeviendra modifiable ici dès qu'elle sera fermée.";
        }
        catch
        {
            // Sans réponse de la base, on ne sait pas qui a la main : lecture seule par prudence (réessai chaque minute).
            _lectureSeule = true;
            BandeauVerrou.Visibility = Visibility.Visible;
            TexteVerrou.Text = "Liaison avec le serveur coupée : impossible de vérifier que personne d'autre n'a ouvert cette fiche. Lecture seule ; le logiciel réessaie chaque minute.";
        }
        MettreAJourEntete();
    }

    /// <summary>Signe de vie (chaque minute) : la base dit si ce poste a toujours la main sur la fiche.</summary>
    private async Task EtatFicheAsync(EtatVerrou etat)
    {
        if (_ctx is null || _fiche.Id == 0) return;
        if (etat.ALaMain && _lectureSeule)
            await VerrouLibereAsync([new Changement("verrous.tiers", _fiche.Id, 'D', null)]);
        else if (!etat.ALaMain && !_lectureSeule)
        {
            await AfficherVerrouAsync();
            Notifications.Afficher($"Fiche {_fiche.Code} : la liaison a été coupée et un collègue la tient maintenant. Ce qui n'était pas enregistré ne pourra pas l'être.", true);
        }
    }

    private async Task VerrouLibereAsync(IReadOnlyList<Changement> ch)
    {
        if (_ctx is null || _fiche.Id == 0 || !_lectureSeule || !ch.Any(c => c.Id == _fiche.Id || c.Id is null)) return;
        await AfficherVerrouAsync();
        if (_lectureSeule) return;
        await Recharger(seulementSansSaisie: true);
        Notifications.Afficher($"Fiche {_fiche.Code} : vous pouvez maintenant la modifier.");
    }

    /// <summary>Onglets de saisie grisés quand un collègue a la main (les documents et l'historique restent consultables).</summary>
    private void AppliquerLectureSeule()
    {
        foreach (var t in Onglets.Items.OfType<TabItem>())
        {
            if (t == OngletDocuments || t == OngletHistorique) continue;
            var contenu = t.Content is ScrollViewer sv ? sv.Content : t.Content;
            if (contenu is UIElement u) u.IsEnabled = !_lectureSeule;
        }
        // Onglet Compta : droit à part (Compta et Secrétariat par défaut), contrôlé aussi par la base.
        var peutCompta = _ctx is not null && _ctx.Droits.A(Droits.TiersCompta);
        ContenuCompta.IsEnabled = peutCompta && !_lectureSeule;
        BandeauCompta.Visibility = peutCompta ? Visibility.Collapsed : Visibility.Visible;
    }

    private static FicheTiers Copier(FicheTiers f) => JsonSerializer.Deserialize<FicheTiers>(JsonSerializer.Serialize(f))!;

    private void Prendre_instantane()
    {
        _instantane = JsonSerializer.Serialize(_fiche);
        _instantanePrefact = JsonSerializer.Serialize(_prefact);
    }

    private void ValiderSaisieEnCours()
    {
        GrillePrefact.CommitEdit(DataGridEditingUnit.Row, true);
        if (Keyboard.FocusedElement is TextBox tb) tb.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }

    private bool PrefactModifiee => JsonSerializer.Serialize(_prefact) != _instantanePrefact;

    public bool Modifiee
    {
        get
        {
            ValiderSaisieEnCours();
            return JsonSerializer.Serialize(_fiche) != _instantane || PrefactModifiee;
        }
    }

    private void MettreAJourEntete()
    {
        MettreAJourDemat();
        BoutonVoirDossiers.IsEnabled = _fiche.Id != 0;
        TitreFiche.Text = _fiche.Id == 0
            ? "Nouveau tiers"
            : $"{_fiche.Code} — {_fiche.RaisonSociale}" + (_fiche.FusionneDansId is not null ? "  (fusionné : fiche archivée)" : "");
        Title = _fiche.Id == 0 ? "Nouveau tiers" : $"Tiers {_fiche.Code}";
        TexteTrace.Text = _fiche.Id == 0 ? "" :
            $"Créé le {_fiche.CreeLe.ToLocalTime():dd/MM/yyyy HH:mm}" + (_fiche.ModifieLe is { } m ? $" — modifié le {m.ToLocalTime():dd/MM/yyyy HH:mm}" : "");
        var conseils = _fiche.Conseils();
        BandeauConseils.Visibility = conseils.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        TexteConseils.Text = "Conseil : " + string.Join("  •  ", conseils);
        var editable = _ctx is not null && _ctx.Droits.A(_fiche.Id == 0 ? Droits.TiersCreer : Droits.TiersModifier);
        BoutonEnregistrer.IsEnabled = editable && !_lectureSeule;
        if (!editable) BoutonEnregistrer.ToolTip = "Vous n'avez pas le droit de modifier les tiers.";
        AppliquerLectureSeule();
        // Bloquer ou débloquer : droit à part (Compta et Secrétariat par défaut), contrôlé aussi par la base.
        var peutBloquer = _ctx is not null && _ctx.Droits.A(Droits.TiersBloquer);
        CaseBloque.IsEnabled = ChampMotifBlocage.IsEnabled = peutBloquer && !_lectureSeule;
        if (!peutBloquer) CaseBloque.ToolTip = ChampMotifBlocage.ToolTip = "Seules la Compta et le Secrétariat peuvent bloquer ou débloquer un tiers.";
    }

    // ------------------------------------------------------------------ code tiers et doublons

    private async void ChampCle_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        MettreAJourEntete();
        if (_fiche.Id == 0)
        {
            if (string.IsNullOrWhiteSpace(_fiche.Code) || _fiche.Code == _codePropose) await ProposerCodeAsync(false);
            await VerifierDoublonsAsync();
        }
    }

    private async void ProposerCode_Click(object sender, RoutedEventArgs e) => await ProposerCodeAsync(true);

    private async Task ProposerCodeAsync(bool force)
    {
        if (_ctx is null) return;
        if (string.IsNullOrWhiteSpace(_fiche.RaisonSociale) || string.IsNullOrWhiteSpace(_fiche.CodePostal) || string.IsNullOrWhiteSpace(_fiche.Ville))
        {
            if (force) AideCode.Text = "Saisissez d'abord la raison sociale, le code postal et la ville.";
            return;
        }
        try
        {
            var code = await _generateur.ProposerAsync(_fiche.RaisonSociale, _fiche.CodePostal, _fiche.Ville,
                async prefixe =>
                {
                    var pris = new HashSet<string>(await _ctx.Tiers.CodesCommencantParAsync(prefixe));
                    if (_fiche.Id != 0) pris.Remove(_fiche.Code); // son propre code n'est pas « pris »
                    return pris;
                });
            if (code.Length == 0) return;
            _fiche.Code = code;
            _codePropose = code;
            ChampCode.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
            AideCode.Text = "Code proposé automatiquement. Vous pouvez le modifier.";
        }
        catch (Exception ex) { Dialogues.Erreur(ex); }
    }

    private void ChampCode_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded) return;
        var erreur = string.IsNullOrEmpty(ChampCode.Text) ? null : GenerateurCodeTiers.VerifierCodeSaisi(GenerateurCodeTiers.MettreEnForme(ChampCode.Text));
        if (erreur is not null) AideCode.Text = erreur;
        else if (ChampCode.Text != _codePropose) AideCode.Text = string.IsNullOrEmpty(ChampCode.Text) ? "" : "Code saisi à la main.";
    }

    private void ChampPays_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded) ChampCle_LostFocus(sender, e);
    }

    private async Task<IReadOnlyList<DoublonProbable>> VerifierDoublonsAsync()
    {
        if (_ctx is null || string.IsNullOrWhiteSpace(_fiche.RaisonSociale)) return [];
        try
        {
            var doublons = await _ctx.Tiers.RechercherDoublonsAsync(_fiche);
            ListeDoublons.ItemsSource = doublons;
            BandeauDoublons.Visibility = doublons.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            return doublons;
        }
        catch { return []; }
    }

    private void OuvrirDoublon_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || sender is not FrameworkContentElement { Tag: long id }) return;
        Ouvrir(_ctx, id, Owner, _apresEnregistrement);
    }

    // ------------------------------------------------------------------ enregistrement

    /// <summary>Enregistrer ferme la fiche dès que c'est enregistré (demande de Ludovic).</summary>
    private async void Enregistrer_Click(object sender, RoutedEventArgs e)
    {
        if (!await EnregistrerAsync()) return;
        _fermetureAcceptee = true;
        Close();
    }

    private async Task<bool> EnregistrerAsync()
    {
        if (_ctx is null || !BoutonEnregistrer.IsEnabled) return false;
        ValiderSaisieEnCours();
        if (_fiche.ModeReglementId <= 0) _fiche.ModeReglementId = null;
        if (_fiche.ModeReglementFournisseurId <= 0) _fiche.ModeReglementFournisseurId = null;
        if (string.IsNullOrWhiteSpace(_fiche.FactPaysCode)) _fiche.FactPaysCode = null;

        var manquants = _fiche.ChampsObligatoiresManquants();
        if (manquants.Count > 0)
        {
            Dialogues.Erreur($"À compléter : {string.Join(", ", manquants)}.");
            return false;
        }
        if (string.IsNullOrWhiteSpace(_fiche.Code)) await ProposerCodeAsync(true);

        BoutonEnregistrer.IsEnabled = false;
        try
        {
            var nouveau = _fiche.Id == 0;
            if (nouveau && !_doublonsVerifies)
            {
                var doublons = await VerifierDoublonsAsync();
                if (doublons.Count > 0)
                {
                    var liste = string.Join("\n", doublons.Take(5).Select(d => $"  • {d.Tiers.Code} — {d.Tiers.RaisonSociale}, {d.Tiers.CodePostal} {d.Tiers.Ville} ({d.Explication})"));
                    if (!Dialogues.Confirmer($"Ce tiers ressemble à :\n{liste}\n\nCréer quand même un nouveau tiers ?\n" +
                                             "(Répondez Non pour revenir à la fiche et ouvrir le tiers existant.)", "Tiers en double ?"))
                        return false;
                }
                _doublonsVerifies = true;
            }

            if (nouveau) await _ctx.Tiers.CreerAsync(_fiche);
            else await _ctx.Tiers.ModifierAsync(_fiche);
            if (PrefactModifiee) await _ctx.Tiers.EnregistrerPrefacturationAsync(_fiche.Id, _prefact.ToList());

            if (nouveau)
            {
                Ouvertes[_fiche.Id] = this;
                await AfficherVerrouAsync();
            }
            ChampCode.GetBindingExpression(TextBox.TextProperty)?.UpdateTarget();
            BandeauModifieAilleurs.Visibility = Visibility.Collapsed;
            BandeauDoublons.Visibility = Visibility.Collapsed;
            await ChargerAnnexesAsync();
            Prendre_instantane();
            Notifications.Afficher($"Tiers {_fiche.Code} enregistré.");
            _apresEnregistrement?.Invoke(_fiche.Id);
            return true;
        }
        catch (Exception ex)
        {
            Dialogues.Erreur(ex);
            if (ex is ConflitModificationException) AfficherModifieAilleurs("Vos modifications n'ont pas été enregistrées.");
            return false;
        }
        finally
        {
            MettreAJourEntete();
        }
    }

    // ------------------------------------------------------------------ modifications faites ailleurs

    private async Task ChangementRecuAsync(IReadOnlyList<Changement> changements)
    {
        if (_ctx is null || _fiche.Id == 0 || !changements.Any(c => c.Id == _fiche.Id || c.Id is null)) return;   // sans numéro : relecture après une coupure
        try
        {
            var actuelle = await _ctx.Tiers.LireAsync(_fiche.Id);
            if (actuelle is null) AfficherModifieAilleurs("Ce tiers vient d'être supprimé ou fusionné par un collègue.");
            else if (actuelle.Version > _fiche.Version)
            {
                if (!ADesModifications) await Recharger(seulementSansSaisie: true);
                else AfficherModifieAilleurs("Cette fiche vient d'être modifiée par un collègue. Rechargez-la pour voir ses changements (vos modifications non enregistrées seront perdues).");
            }
        }
        catch { }
    }

    private void AfficherModifieAilleurs(string texte)
    {
        TexteModifieAilleurs.Text = texte;
        BandeauModifieAilleurs.Visibility = Visibility.Visible;
    }

    private async void Recharger_Click(object sender, RoutedEventArgs e)
    {
        if (Modifiee && !Dialogues.Confirmer("Abandonner vos modifications et recharger la fiche ?")) return;
        await Recharger();
    }

    private async Task Recharger(bool seulementSansSaisie = false)
    {
        BandeauModifieAilleurs.Visibility = Visibility.Collapsed;
        if (_ctx is null || _fiche.Id == 0) return;
        await Dialogues.EssayerAsync(async () =>
        {
            var lue = await _ctx.Tiers.LireAsync(_fiche.Id) ?? throw new ErreurMetier("Ce tiers n'existe plus.");
            // Rechargement automatique : si l'utilisateur a commencé à taper pendant la lecture, on ne l'écrase pas.
            if (seulementSansSaisie && ADesModifications)
            {
                AfficherModifieAilleurs("Cette fiche vient d'être modifiée par un collègue. Rechargez-la pour voir ses changements (vos modifications non enregistrées seront perdues).");
                return;
            }
            _fiche = lue;
            DataContext = _fiche;
            await ChargerAnnexesAsync();
            Prendre_instantane();
            MettreAJourEntete();
            Notifications.Afficher($"Fiche {_fiche.Code} rechargée.");
        });
    }

    // ------------------------------------------------------------------ préfacturation par défaut

    private void AjouterLignePrefact_Click(object sender, RoutedEventArgs e)
    {
        if (_prefact.Count >= Domaine.Dossiers.PrefacturationDefaut.Maximum)
        {
            Dialogues.Info($"{Domaine.Dossiers.PrefacturationDefaut.Maximum} lignes au plus par défaut.");
            return;
        }
        var premier = (ColonneArticle.ItemsSource as IEnumerable<ArticleListe>)?.FirstOrDefault();
        var l = new LignePrefacturationDefaut { ArticleId = premier?.Id ?? 0, Quantite = 1 };
        _prefact.Add(l);
        GrillePrefact.SelectedItem = l;
        GrillePrefact.Focus();
    }

    private void RetirerLignePrefact_Click(object sender, RoutedEventArgs e)
    {
        if (GrillePrefact.SelectedItem is LignePrefacturationDefaut l) _prefact.Remove(l);
    }

    // ------------------------------------------------------------------ RIB

    private void GrilleRib_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _ribCourant = GrilleRib.SelectedItem as RibTiers;
        RibIban.Text = Identifiants.FormaterIban(_ribCourant?.Iban);
        RibBic.Text = _ribCourant?.Bic ?? "";
        RibTitulaire.Text = _ribCourant?.Titulaire ?? "";
        RibBanque.Text = _ribCourant?.Banque ?? "";
        RibParDefaut.IsChecked = _ribCourant?.ParDefaut ?? true;
        RibAlerte.Text = "";
    }

    private void RibIban_LostFocus(object sender, RoutedEventArgs e)
    {
        RibAlerte.Text = RibIban.Text.Length > 0 && !Identifiants.IbanValide(RibIban.Text) ? "Cet IBAN semble incorrect (clé de contrôle)." : "";
        if (RibIban.Text.Length > 0) RibIban.Text = Identifiants.FormaterIban(RibIban.Text);
    }

    private void NouveauRib_Click(object sender, RoutedEventArgs e)
    {
        GrilleRib.SelectedItem = null;
        _ribCourant = null;
        RibIban.Text = RibBic.Text = RibBanque.Text = "";
        RibTitulaire.Text = _fiche.RaisonSociale;
        RibParDefaut.IsChecked = true;
        RibIban.Focus();
    }

    private async void EnregistrerRib_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || _fiche.Id == 0) return;
        if (!Identifiants.IbanValide(RibIban.Text) && !Dialogues.Confirmer("Cet IBAN semble incorrect. L'enregistrer quand même ?")) return;
        var rib = _ribCourant ?? new RibTiers { TiersId = _fiche.Id };
        rib.Iban = RibIban.Text; rib.Bic = NullSiVide(RibBic.Text); rib.Titulaire = NullSiVide(RibTitulaire.Text);
        rib.Banque = NullSiVide(RibBanque.Text); rib.ParDefaut = RibParDefaut.IsChecked == true;
        if (await Dialogues.EssayerAsync(() => _ctx.Tiers.EnregistrerRibAsync(rib)))
        {
            GrilleRib.ItemsSource = await _ctx.Tiers.ListerRibAsync(_fiche.Id);
            Notifications.Afficher("RIB enregistré.");
        }
    }

    private async void SupprimerRib_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || _ribCourant is null) return;
        if (!Dialogues.Confirmer($"Supprimer le RIB {Identifiants.FormaterIban(_ribCourant.Iban)} ?")) return;
        if (await Dialogues.EssayerAsync(() => _ctx.Tiers.SupprimerRibAsync(_ribCourant)))
            GrilleRib.ItemsSource = await _ctx.Tiers.ListerRibAsync(_fiche.Id);
    }

    private static string? NullSiVide(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    // ------------------------------------------------------------------ documents liés

    private void ZoneDepot_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) && _fiche.Id != 0 ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void ZoneDepot_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] fichiers) await JoindreAsync(fichiers);
    }

    private async void JoindreDocument_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "Joindre des documents au tiers" };
        if (dlg.ShowDialog(this) == true) await JoindreAsync(dlg.FileNames);
    }

    private async Task JoindreAsync(IEnumerable<string> fichiers)
    {
        if (_ctx is null || _fiche.Id == 0) return;
        var autre = (await _ctx.Listes.CategoriesDocumentsAsync()).FirstOrDefault(c => c.Code == "AUTRE")?.Id;
        foreach (var f in fichiers.Where(File.Exists))
            await Dialogues.EssayerAsync(() => _ctx.Documents.JoindreAsync("tiers", _fiche.Id, f, autre));
        GrilleDocuments.ItemsSource = await _ctx.Documents.ListerAsync("tiers", _fiche.Id);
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
        if (!Dialogues.Confirmer($"Retirer « {d.NomFichier} » de la fiche ?\n(Le fichier reste archivé sur le serveur.)")) return;
        if (await Dialogues.EssayerAsync(() => _ctx.Documents.RetirerAsync(d)))
            GrilleDocuments.ItemsSource = await _ctx.Documents.ListerAsync("tiers", _fiche.Id);
    }

    // ------------------------------------------------------------------ fermeture

    private void Fermer_Click(object sender, RoutedEventArgs e) => Close();

    private async void VoirDossiers_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || _fiche.Id == 0) return;
        if (await _ctx.Tiers.LireLigneAsync(_fiche.Id) is not { } t) return;
        Application.Current.Windows.OfType<FenetrePrincipale>().FirstOrDefault()?.OuvrirDossiersDuTiers(t);
    }

    /// <summary>Pour la fermeture du logiciel : faux si la fiche a des modifications non enregistrées.</summary>
    public bool PeutFermer()
    {
        if (!Modifiee) return true;
        Dialogues.Erreur($"La fiche « {TitreFiche.Text} » a des modifications non enregistrées. Enregistrez-la ou annulez-la avant de quitter.");
        return false;
    }

    protected override async void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (_fermetureAcceptee || _ctx is null || !Modifiee)
        {
            base.OnClosing(e);
            return;
        }
        e.Cancel = true;
        // Fiche repassée en lecture seule (un collègue a la main) : on ne peut plus enregistrer, seulement abandonner.
        if (_lectureSeule)
        {
            if (!Dialogues.Confirmer("Cette fiche est en lecture seule : vos modifications ne peuvent plus être enregistrées. Les abandonner et fermer ?")) return;
            _fermetureAcceptee = true;
            Close();
            return;
        }
        var choix = Dialogues.Choisir("Enregistrer les modifications de cette fiche avant de la fermer ?");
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
        if (_fiche.Id != 0 && Ouvertes.TryGetValue(_fiche.Id, out var f) && f == this) Ouvertes.Remove(_fiche.Id);
        if (_cleOuverte is { } k && Ouvertes.TryGetValue(k, out var g) && g == this) Ouvertes.Remove(k);
        if (_ctx is not null && _fiche.Id != 0)
            try { await _ctx.Systeme.FermerFicheAsync("tiers", _fiche.Id); } catch { }
    }

    private async void Appeler_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var numero = (sender as FrameworkElement)?.Tag as string == "Portable" ? _fiche.Portable : _fiche.Telephone;
        await Services.Appel.AppelerAsync(_ctx, numero);
    }

    private void Demat_LostFocus(object sender, RoutedEventArgs e) => MettreAJourDemat();

    /// <summary>Nouveauté Winfret V.6 n°06 : la fiche est-elle prête pour la facture électronique ?</summary>
    private void MettreAJourDemat()
    {
        var anomalie = Domaine.Tiers.Dematerialisation.Anomalie(_fiche.PaysCode, _fiche.Siren, _fiche.TvaIntra, _fiche.HorsReforme,
            string.IsNullOrWhiteSpace(_fiche.DematAdresseVente) ? _fiche.DematAdresseAchat : _fiche.DematAdresseVente);
        EtatDemat.Text = anomalie ?? (_fiche.HorsReforme ? "Hors réforme" : "Prêt pour la facture électronique");
        EtatDemat.Foreground = (System.Windows.Media.Brush)FindResource(anomalie is null ? "Succes" : "Alerte");
    }
}
