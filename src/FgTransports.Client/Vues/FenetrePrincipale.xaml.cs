using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using FgTransports.Client.Services;
using FgTransports.Domaine.Securite;

namespace FgTransports.Client.Vues;

public partial class FenetrePrincipale : Window
{
    public static readonly RoutedCommand Rechercher = new();
    public static readonly RoutedCommand NouveauDossier = new();
    public static readonly RoutedCommand Enregistrer = new();
    public static readonly RoutedCommand ToutEnregistrer = new();
    public static readonly RoutedCommand Actualiser = new();
    public static readonly RoutedCommand Agrandir = new();
    public static readonly RoutedCommand Reduire = new();

    /// <summary>Vrai si l'utilisateur a demandé à se déconnecter : le logiciel se relance sur l'écran de connexion.</summary>
    public bool Deconnexion { get; private set; }

    private readonly Contexte? _ctx;
    private ListeTiers? _tiers;
    private ListeDossiers? _dossiers;
    private ListeGroupages? _groupages;
    private EcranPlannings? _plannings;
    private EcranPalettes? _palettes;
    private EcranGasoil? _gasoil;
    private EcranAFacturer? _aFacturer;
    private EcranAttenteCmr? _attenteCmr;
    private EcranSuiviFactures? _suiviFactures;
    private EcranReglements? _reglements;
    private EcranFournisseurs? _fournisseurs;
    private EcranStatistiques? _statistiques;
    private EcranParametres? _parametres;
    private EcranJournal? _journal;
    private EcranAccueil? _accueil;
    private readonly DispatcherTimer _suiviModifications = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _verificationSauvegardes = new() { Interval = TimeSpan.FromMinutes(15) };

    private FenetrePrincipale() { InitializeComponent(); }

    public FenetrePrincipale(Contexte ctx)
    {
        _ctx = ctx;
        InitializeComponent();
        var s = ctx.Session;
        Title = $"FG Transports — {s.NomComplet}";
        TexteUtilisateurHaut.Text = $"{s.NomComplet} · {s.TypeCompte}";
        TexteUtilisateur.Text = $"{s.NomComplet} ({s.TypeCompte}) — {Environment.MachineName}";
        TexteVersion.Text = $"Version {Contexte.VersionLogiciel}" + (DossierInstallation() is { } racine ? $" · {racine}" : "");
        TexteVersion.ToolTip = "Version du logiciel et dossier d'installation sur ce PC";

        if (ctx.Droits.A(Droits.DossiersConsulter))
        {
            _dossiers = new ListeDossiers(ctx);
            OngletDossiers.Content = _dossiers;
        }
        else
        {
            OngletDossiers.Visibility = Visibility.Collapsed;
            MenuDroute.Visibility = Visibility.Collapsed;
        }
        MenuNouveauDossier.IsEnabled = MenuDrouteNouveau.IsEnabled = BarreNouveauDossier.IsEnabled = ctx.Droits.A(Droits.DossiersCreer);

        if (ctx.Droits.A(Droits.PlanningsConsulter))
        {
            _groupages = new ListeGroupages(ctx);
            OngletGroupages.Content = _groupages;
            _plannings = new EcranPlannings(ctx);
            OngletPlannings.Content = _plannings;
        }
        else
        {
            foreach (var o in new[] { OngletGroupages, OngletPlannings }) o.Visibility = Visibility.Collapsed;
            foreach (var m in new[] { MenuGroupages, MenuPlannings }) m.Visibility = Visibility.Collapsed;
        }
        // Écran « Arrivages » retiré à la demande de Ludovic (11/12/2026) : les plannings suffisent.
        OngletArrivages.Visibility = Visibility.Collapsed;
        MenuArrivages.Visibility = Visibility.Collapsed;

        if (ctx.Droits.A(Droits.PalettesConsulter)) OngletPalettes.Content = _palettes = new EcranPalettes(ctx);
        else { OngletPalettes.Visibility = Visibility.Collapsed; MenuPalettes.Visibility = Visibility.Collapsed; }
        if (ctx.Droits.A(Droits.GasoilConsulter) || ctx.Droits.A(Droits.GasoilAppliquer)) OngletGasoil.Content = _gasoil = new EcranGasoil(ctx);
        else { OngletGasoil.Visibility = Visibility.Collapsed; MenuGasoil.Visibility = Visibility.Collapsed; }
        if (ctx.Droits.A(Droits.FacturesConsulter))
        {
            OngletAFacturer.Content = _aFacturer = new EcranAFacturer(ctx);
            OngletAttenteCmr.Content = _attenteCmr = new EcranAttenteCmr(ctx);
            OngletSuiviFactures.Content = _suiviFactures = new EcranSuiviFactures(ctx);
        }
        else
        {
            OngletAFacturer.Visibility = OngletAttenteCmr.Visibility = OngletSuiviFactures.Visibility = Visibility.Collapsed;
            MenuAFacturer.Visibility = MenuAttenteCmr.Visibility = MenuSuiviFactures.Visibility = Visibility.Collapsed;
        }
        if (ctx.Droits.A(Droits.FacturesConsulter) || ctx.Droits.A(Droits.ReglementsSaisir)) OngletReglements.Content = _reglements = new EcranReglements(ctx);
        else { OngletReglements.Visibility = Visibility.Collapsed; MenuReglements.Visibility = Visibility.Collapsed; }
        if (ctx.Droits.A(Droits.FournisseursConsulter)) OngletFournisseurs.Content = _fournisseurs = new EcranFournisseurs(ctx);
        else { OngletFournisseurs.Visibility = Visibility.Collapsed; MenuFournisseurs.Visibility = Visibility.Collapsed; }

        MenuExportDocuments.Visibility = ctx.Droits.A(Droits.DocumentsExporter) ? Visibility.Visible : Visibility.Collapsed;
        MenuGrilles.Visibility = ctx.Droits.A(Droits.DossiersConsulter) || ctx.Droits.A(Droits.TarifsGerer) ? Visibility.Visible : Visibility.Collapsed;
        if (ctx.Droits.A(Droits.StatistiquesConsulter) || ctx.Droits.A(Droits.StatistiquesAdr))
        {
            OngletStatistiques.Content = _statistiques = new EcranStatistiques(ctx);
            var stats = ctx.Droits.A(Droits.StatistiquesConsulter) ? Visibility.Visible : Visibility.Collapsed;
            MenuStatsClients.Visibility = MenuStatsJours.Visibility = MenuStatsComparaison.Visibility = stats;
            MenuStatsAdr.Visibility = ctx.Droits.A(Droits.StatistiquesAdr) ? Visibility.Visible : Visibility.Collapsed;
        }
        else { OngletStatistiques.Visibility = Visibility.Collapsed; MenuStatistiques.Visibility = Visibility.Collapsed; }

        _accueil = new EcranAccueil(ctx, this);
        OngletAccueil.Content = _accueil;

        if (ctx.Droits.A(Droits.TiersConsulter))
        {
            _tiers = new ListeTiers(ctx);
            OngletTiers.Content = _tiers;
        }
        else
        {
            OngletTiers.Visibility = Visibility.Collapsed;
            MenuTiers.Visibility = Visibility.Collapsed;
        }
        var peutCreer = ctx.Droits.A(Droits.TiersCreer);
        MenuNouveauTiers.IsEnabled = BarreNouveauTiers.IsEnabled = peutCreer;
        MenuFusion.Visibility = ctx.Droits.A(Droits.TiersFusionner) ? Visibility.Visible : Visibility.Collapsed;
        MenuExport.IsEnabled = BarreExport.IsEnabled = ctx.Droits.A(Droits.ExportExcel);
        var sauvegardes = ctx.Droits.A(Droits.SauvegardesGerer);
        MenuSauvegarder.Visibility = BarreSauvegarde.Visibility = sauvegardes ? Visibility.Visible : Visibility.Collapsed;

        var droitsParametres = new[] { Droits.ParametresModifier, Droits.UtilisateursGerer, Droits.SauvegardesGerer };
        if (droitsParametres.Any(ctx.Droits.A))
        {
            _parametres = new EcranParametres(ctx);
            OngletParametres.Content = _parametres;
            ConstruireMenuParametres();
        }
        else
        {
            OngletParametres.Visibility = Visibility.Collapsed;
            MenuParametres.Visibility = Visibility.Collapsed;
            BarreParametres.Visibility = Visibility.Collapsed;
        }

        if (ctx.Droits.A(Droits.JournalConsulter))
        {
            _journal = new EcranJournal(ctx);
            OngletJournal.Content = _journal;
        }
        else { OngletJournal.Visibility = Visibility.Collapsed; MenuJournal.Visibility = Visibility.Collapsed; }

        Onglets.SelectedItem = OngletAccueil;
        Loaded += async (_, _) => await RangerOngletsAsync();

        Notifications.Message += (texte, alerte) =>
        {
            TexteNotification.Text = texte;
            TexteNotification.Foreground = (Brush)FindResource(alerte ? "Danger" : "Primaire");
        };
        ctx.LiaisonTempsReel += ok =>
        {
            TexteTempsReel.Text = ok ? "Temps réel actif" : "Liaison interrompue — reconnexion…";
            TexteTempsReel.Foreground = (Brush)FindResource(ok ? "Succes" : "Danger");
            IndicateurTempsReel.Foreground = (Brush)FindResource(ok ? "VoyantOk" : "VoyantKo");
            IndicateurTempsReel.ToolTip = ok ? "Temps réel : les modifications des collègues s'affichent automatiquement."
                                             : "Liaison temps réel interrompue : reconnexion en cours…";
        };
        ctx.SessionInvalide += () =>
        {
            if (MiseAJourPoste.VersionDisponible() is { } v)
            {
                // Mise à jour publiée (normalement le soir) : obligatoire pour continuer.
                var relance = MiseAJourPoste.Lanceur is not null;
                Dialogues.Erreur($"Une mise à jour du logiciel a été publiée (version {v}).\n\n" +
                                 (relance ? "Le logiciel va se fermer, se mettre à jour, puis se rouvrir sur l'écran de connexion."
                                          : MiseAJourPoste.ConseilSansLanceur));
                // La mise à jour ne se lance qu'une fois la fenêtre vraiment fermée (une fiche non enregistrée peut retenir la fermeture).
                if (relance) Closed += (_, _) => MiseAJourPoste.Relancer();
                Close();
                if (IsLoaded)
                    Dialogues.Erreur("Une fiche ouverte retient la fermeture. Fermez-la (répondez « Non » pour ne pas l'enregistrer), " +
                                     "puis fermez le logiciel : la mise à jour se fera alors.");
                return;
            }
            Dialogues.Erreur("Votre session n'est plus valable (PC resté en veille longtemps, fin de journée, mot de passe changé ailleurs, mise à jour du logiciel ou compte modifié).\n\n" +
                             "Le logiciel va se fermer : relancez-le pour vous reconnecter.");
            Close();
        };
        if (sauvegardes)
        {
            ctx.AbonnerTable("sauvegardes", ch => { _ = VerifierSauvegardesAsync(); });
            Loaded += async (_, _) => await VerifierSauvegardesAsync();
            // Un service de sauvegarde arrêté n'envoie plus rien : on revérifie aussi tous les quarts d'heure.
            _verificationSauvegardes.Tick += async (_, _) => await VerifierSauvegardesAsync();
            _verificationSauvegardes.Start();
            Closed += (_, _) => _verificationSauvegardes.Stop();
        }
        // Alerte du matin du recouvrement (types de compte cochés dans les paramètres).
        ContentRendered += async (_, _) =>
        {
            // Paramétrage de la première connexion (comptes hors administrateur), une fois l'écran principal affiché :
            // la surveillance de la session (mise à jour publiée, compte désactivé) reste active pendant ce temps.
            try { if (await ctx.Systeme.ParametrageAFaireAsync()) await ParametrerCompteAsync(premiereConnexion: true); }
            catch { /* jamais bloquant : la fenêtre reviendra à la prochaine connexion */ }
            await AlerteRecouvrement.DemarrerAsync(ctx, this);
        };
        _suiviModifications.Tick += (_, _) => AfficherModificationsEnCours();
        _suiviModifications.Start();
        ActualiserClaude();
    }

    // ------------------------------------------------------------------ navigation

    private void ConstruireMenuParametres()
    {
        if (_parametres is null) return;
        MenuParametres.Items.Clear();
        foreach (var groupe in _parametres.Entrees.GroupBy(e => e.Groupe))
        {
            var g = new MenuItem { Header = groupe.Key };
            foreach (var e in groupe)
            {
                var cle = e.Cle;
                var m = new MenuItem { Header = e.Libelle };
                m.Click += (_, _) => OuvrirParametre(cle);
                g.Items.Add(m);
            }
            MenuParametres.Items.Add(g);
        }
    }

    public void OuvrirParametre(string cle)
    {
        if (_parametres is null) return;
        Onglets.SelectedItem = OngletParametres;
        _parametres.Ouvrir(cle);
    }

    public void OuvrirDossiers()
    {
        if (_dossiers is not null) Onglets.SelectedItem = OngletDossiers;
    }

    /// <summary>Onglet Dossiers filtré sur un tiers, toutes dates (depuis la fiche tiers).</summary>
    public void OuvrirDossiersDuTiers(Donnees.Depots.TiersLigne t)
    {
        if (_dossiers is null) return;
        Activate();
        Onglets.SelectedItem = OngletDossiers;
        _dossiers.FiltrerSurTiers(t);
    }

    public void CreerDossier()
    {
        if (_ctx is not null) FenetreDossier.Nouveau(_ctx, this);
    }

    private void OuvrirDossiers_Click(object sender, RoutedEventArgs e) => OuvrirDossiers();
    public void OuvrirPlannings() { if (_plannings is not null) Onglets.SelectedItem = OngletPlannings; }
    private void OuvrirGroupages_Click(object sender, RoutedEventArgs e) { if (_groupages is not null) Onglets.SelectedItem = OngletGroupages; }
    private void OuvrirPlannings_Click(object sender, RoutedEventArgs e) => OuvrirPlannings();
    // Écran retiré (menu caché) : le clic ne fait rien.
    private void OuvrirArrivages_Click(object sender, RoutedEventArgs e) { }
    private void OuvrirPalettes_Click(object sender, RoutedEventArgs e) { if (_palettes is not null) Onglets.SelectedItem = OngletPalettes; }
    private void OuvrirGasoil_Click(object sender, RoutedEventArgs e) { if (_gasoil is not null) Onglets.SelectedItem = OngletGasoil; }
    public void OuvrirAFacturer() { if (_aFacturer is not null) Onglets.SelectedItem = OngletAFacturer; }
    private void OuvrirAFacturer_Click(object sender, RoutedEventArgs e) => OuvrirAFacturer();
    private void OuvrirAttenteCmr_Click(object sender, RoutedEventArgs e) { if (_attenteCmr is not null) Onglets.SelectedItem = OngletAttenteCmr; }
    private void OuvrirSuiviFactures_Click(object sender, RoutedEventArgs e) { if (_suiviFactures is not null) Onglets.SelectedItem = OngletSuiviFactures; }
    private void OuvrirFournisseurs_Click(object sender, RoutedEventArgs e) { if (_fournisseurs is not null) Onglets.SelectedItem = OngletFournisseurs; }
    private void OuvrirReglements_Click(object sender, RoutedEventArgs e) { if (_reglements is not null) Onglets.SelectedItem = OngletReglements; }
    public void OuvrirGrilles() { if (_ctx is not null) FenetreGrillesTarifaires.Ouvrir(_ctx, this); }
    private void OuvrirGrilles_Click(object sender, RoutedEventArgs e) => OuvrirGrilles();
    public void OuvrirStatistiques(int vue)
    {
        if (_statistiques is null) return;
        Onglets.SelectedItem = OngletStatistiques;
        _statistiques.Afficher(vue);
    }
    private void StatsClients_Click(object sender, RoutedEventArgs e) => OuvrirStatistiques(EcranStatistiques.VueClients);
    private void StatsJours_Click(object sender, RoutedEventArgs e) => OuvrirStatistiques(EcranStatistiques.VueJours);
    private void StatsComparaison_Click(object sender, RoutedEventArgs e) => OuvrirStatistiques(EcranStatistiques.VueComparaison);
    private void StatsAdr_Click(object sender, RoutedEventArgs e) => OuvrirStatistiques(EcranStatistiques.VueAdr);

    public void OuvrirTiers()
    {
        if (_tiers is not null) Onglets.SelectedItem = OngletTiers;
    }

    public void NouveauTiers()
    {
        if (_ctx is null || !_ctx.Droits.A(Droits.TiersCreer)) return;
        FenetreTiers.Ouvrir(_ctx, null, this);
    }

    // Onglets rangés : écrans autorisés mais dont l'onglet n'est pas coché pour ce type de compte (droits « onglet.xxx »,
    // dans Paramètres › Droits par type de compte ; l'administrateur les a tous). Leur onglet apparaît quand on les
    // ouvre par un menu, et reste jusqu'à la fin de la session.
    private readonly HashSet<TabItem> _ongletsRanges = [];

    /// <summary>Vrai si l'onglet est autorisé mais rangé (il s'ouvre par un menu).</summary>
    public bool EstRange(TabItem onglet) => _ongletsRanges.Contains(onglet);

    private async Task RangerOngletsAsync()
    {
        if (_ctx is null) return;
        await Task.CompletedTask;
        var codes = new Dictionary<TabItem, string>
        {
            [OngletDossiers] = "DOSSIERS",
            [OngletGroupages] = "GROUPAGES",
            [OngletPlannings] = "PLANNINGS",
            [OngletAFacturer] = "A_FACTURER",
            [OngletAttenteCmr] = "ATTENTE_CMR",
            [OngletSuiviFactures] = "SUIVI_FACTURES",
            [OngletFournisseurs] = "FOURNISSEURS",
            [OngletReglements] = "REGLEMENTS",
            [OngletPalettes] = "PALETTES",
            [OngletGasoil] = "GASOIL",
            [OngletStatistiques] = "STATISTIQUES",
            [OngletTiers] = "TIERS",
            [OngletParametres] = "PARAMETRES",
            [OngletJournal] = "JOURNAL",
        };
        foreach (var (onglet, code) in codes)
        {
            if (onglet.Visibility != Visibility.Visible || Domaine.Systeme.OngletsPermanents.Affiche(code, _ctx.Droits.A)
                || onglet == Onglets.SelectedItem) continue;
            onglet.Visibility = Visibility.Collapsed;
            _ongletsRanges.Add(onglet);
        }
    }

    private void OuvrirJournal_Click(object sender, RoutedEventArgs e) { if (_journal is not null) Onglets.SelectedItem = OngletJournal; }

    /// <summary>Petite animation à l'ouverture d'un onglet : le contenu glisse et apparaît.</summary>
    private void Onglets_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.Source == Onglets && Onglets.SelectedItem is TabItem choisi && _ongletsRanges.Remove(choisi))
            choisi.Visibility = Visibility.Visible;
        if (e.Source != Onglets || Onglets.SelectedItem is not TabItem { Content: FrameworkElement contenu }) return;
        var deplacement = new TranslateTransform(0, 10);
        contenu.RenderTransform = deplacement;
        contenu.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        deplacement.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        if (contenu is EcranAccueil a) _ = a.ActualiserAsync();
    }

    private void Accueil_Click(object sender, RoutedEventArgs e) => Onglets.SelectedItem = OngletAccueil;
    private void OuvrirTiers_Click(object sender, RoutedEventArgs e) => OuvrirTiers();
    private void ExportDocuments_Click(object sender, RoutedEventArgs e) { if (_ctx is not null) new FenetreExportDocuments(_ctx) { Owner = this }.ShowDialog(); }
    private void ControleSiren_Click(object sender, RoutedEventArgs e) { if (_ctx is not null) new FenetreControleSiren(_ctx) { Owner = this }.Show(); }
    private void NouveauTiers_Click(object sender, RoutedEventArgs e) => NouveauTiers();
    private void OuvrirParametres_Click(object sender, RoutedEventArgs e) { if (_parametres is not null) Onglets.SelectedItem = OngletParametres; }

    private void Rechercher_Click(object sender, RoutedEventArgs e) => Rechercher_Executed(sender, null!);

    private void Rechercher_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        // Recherche globale : n° de dossier, référence d'enlèvement, code tiers, ville, nom.
        if (_ctx is null) return;
        new FenetreRecherche(_ctx) { Owner = this }.Show();
    }

    private void Fusion_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || !_ctx.Droits.A(Droits.TiersFusionner)) return;
        new FenetreFusion(_ctx, null, null) { Owner = this }.ShowDialog();
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        if (Onglets.SelectedContent is ListeTiers l) l.ExporterExcel();
        else if (Onglets.SelectedContent is ListeDossiers d) d.ExporterExcel();
        else if (Onglets.SelectedContent is ListeGroupages g) g.ExporterExcel();
        else if (Onglets.SelectedContent is EcranPlannings p) _ = p.ExporterAsync();
        else if (Onglets.SelectedContent is EcranJournal j) j.ExporterExcel();
        else Notifications.Afficher("Ouvrez d'abord une liste (Tiers, Journal) pour l'exporter.");
    }

    /// <summary>« Colonnes » : ajuste les largeurs de toutes les listes visibles de l'onglet affiché.</summary>
    private void AjusterColonnes_Click(object sender, RoutedEventArgs e)
    {
        var grilles = Onglets.SelectedContent is DependencyObject racine ? GrillesVisibles(racine).ToList() : [];
        if (grilles.Count == 0) { Notifications.Afficher("Ouvrez d'abord une liste (Dossiers, À facturer, Tiers…)."); return; }
        foreach (var g in grilles) g.AjusterColonnes();
    }

    private static IEnumerable<Controles.GrilleTableur> GrillesVisibles(DependencyObject parent)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var enfant = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if (enfant is Controles.GrilleTableur g) { if (g.IsVisible) yield return g; continue; }
            foreach (var x in GrillesVisibles(enfant)) yield return x;
        }
    }

    private void NouveauDossier_Executed(object sender, ExecutedRoutedEventArgs e) => NouveauDossier_Click(sender, e);
    private void NouveauDossier_Click(object sender, RoutedEventArgs e) => CreerDossier();

    private void Actualiser_Executed(object sender, ExecutedRoutedEventArgs e) => Actualiser_Click(sender, e);
    private async void Actualiser_Click(object sender, RoutedEventArgs e)
    {
        switch (Onglets.SelectedContent)
        {
            case ListeTiers l: await l.ActualiserAsync(); break;
            case ListeDossiers d: await d.ActualiserAsync(); break;
            case ListeGroupages g: await g.ActualiserAsync(); break;
            case EcranPlannings p: await p.ChargerAsync(); break;
            case EcranArrivages a2: await a2.ChargerAsync(); break;
            case EcranPalettes pe: await pe.ActualiserAsync(); break;
            case EcranGasoil ga: await ga.ActualiserAsync(); break;
            case EcranStatistiques st: await st.ActualiserAsync(); break;
            case EcranAFacturer af: await af.ActualiserAsync(); break;
            case EcranAttenteCmr ac: await ac.ActualiserAsync(); break;
            case EcranSuiviFactures sf: await sf.ActualiserAsync(); break;
            case EcranReglements rg: await rg.ActualiserAsync(); break;
            case EcranFournisseurs fo: await fo.ActualiserAsync(); break;
            case EcranJournal j: await j.ActualiserAsync(); break;
            case EcranAccueil a: await a.ActualiserAsync(); break;
        }
        Notifications.Afficher("Affichage actualisé.");
    }

    // ------------------------------------------------------------------ enregistrer

    /// <summary>L'écran sur lequel on travaille : la fiche active, ou la liste de paramètres affichée.</summary>
    private IEnregistrable? EcranActif()
    {
        var active = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);
        if (active is IEnregistrable fiche) return fiche;
        return Onglets.SelectedContent is EcranParametres p ? p.EcranCourant as IEnregistrable : null;
    }

    private IEnumerable<IEnregistrable> TousLesEcrans()
    {
        foreach (var f in Application.Current.Windows.OfType<IEnregistrable>()) yield return f;
        if (_parametres is not null)
            foreach (var p in _parametres.EcransOuverts.OfType<IEnregistrable>()) yield return p;
    }

    private void Enregistrer_Executed(object sender, ExecutedRoutedEventArgs e) => Enregistrer_Click(sender, e);

    private async void Enregistrer_Click(object sender, RoutedEventArgs e)
    {
        var ecran = EcranActif();
        if (ecran is null) { Notifications.Afficher("Rien à enregistrer sur cet écran."); return; }
        if (!ecran.ADesModifications) { Notifications.Afficher($"{ecran.Nom} : rien de nouveau à enregistrer."); return; }
        await ecran.EnregistrerAsync();
    }

    private void ToutEnregistrer_Executed(object sender, ExecutedRoutedEventArgs e) => ToutEnregistrer_Click(sender, e);

    private async void ToutEnregistrer_Click(object sender, RoutedEventArgs e)
    {
        var aFaire = TousLesEcrans().Where(x => x.ADesModifications).ToList();
        if (aFaire.Count == 0) { Notifications.Afficher("Tout est déjà enregistré."); return; }
        var ok = 0;
        foreach (var ecran in aFaire) if (await ecran.EnregistrerAsync()) ok++;
        Notifications.Afficher(ok == aFaire.Count ? $"{ok} écran(s) enregistré(s)." : $"{ok} sur {aFaire.Count} écran(s) enregistré(s) : vérifiez les autres.", ok != aFaire.Count);
    }

    private void AfficherModificationsEnCours()
    {
        var n = TousLesEcrans().Count(x => x.ADesModifications);
        TexteModifications.Text = n == 0 ? "" : $"● {n} écran(s) avec des modifications non enregistrées (Ctrl+Maj+S pour tout enregistrer)";
    }

    // ------------------------------------------------------------------ sauvegardes

    private async Task VerifierSauvegardesAsync()
    {
        if (_ctx is null) return;
        try
        {
            var echec = await _ctx.Sauvegardes.DernierEchecNonResoluAsync();
            string? texte = null;
            if (echec is not null)
                texte = $"⚠ La sauvegarde du {echec.CreeLeLocal:dd/MM/yyyy à HH:mm} a échoué : {echec.Message}";
            else
            {
                // Rien n'a échoué, mais rien n'a réussi depuis trop longtemps (service ou PC des sauvegardes arrêté).
                var p = await _ctx.Sauvegardes.ParametresAsync();
                var reussie = await _ctx.Sauvegardes.DerniereReussiteAsync();
                texte = Domaine.Systeme.AlerteSauvegarde.Message(p.AlerteHeures, DateTime.UtcNow, reussie?.ToUniversalTime(), p.CreeLe.ToUniversalTime());
            }
            AlerteSauvegarde.Visibility = texte is null ? Visibility.Collapsed : Visibility.Visible;
            if (texte is not null)
                TexteAlerteSauvegarde.Text = texte + "  (cliquez pour voir les sauvegardes)";
        }
        catch { /* l'alerte n'est pas indispensable */ }
    }

    private void AlerteSauvegarde_Click(object sender, MouseButtonEventArgs e) => OuvrirParametre("sauvegardes");

    private async void SauvegarderMaintenant_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        if (await Dialogues.EssayerAsync(_ctx.Sauvegardes.DemanderMaintenantAsync))
            Notifications.Afficher("Sauvegarde demandée : elle se fait dans la minute, sans bloquer personne.");
    }

    // ------------------------------------------------------------------ affichage

    private void Agrandir_Executed(object sender, ExecutedRoutedEventArgs e) => ChangerTaille(+1);
    private void Reduire_Executed(object sender, ExecutedRoutedEventArgs e) => ChangerTaille(-1);
    private void Agrandir_Click(object sender, RoutedEventArgs e) => ChangerTaille(+1);
    private void Reduire_Click(object sender, RoutedEventArgs e) => ChangerTaille(-1);
    private void TailleNormale_Click(object sender, RoutedEventArgs e) => ChangerTaille(13 - Contexte.TaillePolice);

    private void ChangerTaille(double pas)
    {
        Contexte.AppliquerTaillePolice(Contexte.TaillePolice + pas);
        if (_ctx is not null)
            _ = _ctx.Systeme.EcrirePreferenceAsync("affichage.taille_police", Contexte.TaillePolice.ToString(CultureInfo.InvariantCulture));
    }

    private void MenuFenetres_SubmenuOpened(object sender, RoutedEventArgs e)
    {
        MenuFenetres.Items.Clear();
        var fenetres = OwnedWindows.OfType<Window>().ToList();
        if (fenetres.Count == 0) { MenuFenetres.Items.Add(new MenuItem { Header = "(aucune fiche ouverte)", IsEnabled = false }); return; }
        foreach (var w in fenetres)
        {
            var f = w;
            var m = new MenuItem { Header = (f is IEnregistrable { ADesModifications: true } ? "● " : "") + f.Title };
            m.Click += (_, _) => { if (f.WindowState == WindowState.Minimized) f.WindowState = WindowState.Normal; f.Activate(); };
            MenuFenetres.Items.Add(m);
        }
        MenuFenetres.Items.Add(new Separator());
        var toutes = new MenuItem { Header = "Fermer toutes les fiches" };
        toutes.Click += (_, _) => { foreach (var f in OwnedWindows.OfType<Window>().ToList()) f.Close(); };
        MenuFenetres.Items.Add(toutes);
    }

    private void Raccourcis_Click(object sender, RoutedEventArgs e) => Dialogues.Info(
        "Raccourcis clavier\n\n" +
        "Ctrl+S\tenregistrer\nCtrl+Maj+S\ttout enregistrer\nÉchap\tfermer / annuler\nEntrée\tchamp suivant\n" +
        "F2\tmodifier\nInser\tnouveau tiers\nCtrl+D\tdupliquer\nCtrl+K\trechercher\nF5\tactualiser\n" +
        "Alt+A\tnouveau dossier\nCtrl+Maj+N\tenregistrer le dossier et en créer un autre\nCtrl + / Ctrl −\ttaille du texte\nClic droit sur un titre de colonne\tmasquer, regrouper, enregistrer le modèle");

    private void APropos_Click(object sender, RoutedEventArgs e) => Dialogues.Info(
        $"FG Transports — version {Contexte.VersionLogiciel}\nLogiciel de gestion de transport de Transports Mazzariol SAS.\n\n" +
        $"Connecté : {_ctx?.Session.NomComplet} ({_ctx?.Session.TypeCompte})\nBase : {_ctx?.Base.Parametres.Hote}");

    // ------------------------------------------------------------------ compte

    private async void ParametrerCompte_Click(object sender, RoutedEventArgs e) => await ParametrerCompteAsync(premiereConnexion: false);

    /// <summary>Paramétrage du compte : à la première connexion (comptes hors administrateur) ou par le menu Fichier.</summary>
    private async Task ParametrerCompteAsync(bool premiereConnexion)
    {
        if (_ctx is null) return;
        if (new FenetreParametrageCompte(_ctx, premiereConnexion) { Owner = this }.ShowDialog() != true) return;
        Notifications.Afficher("Votre compte est paramétré.");
        if (_plannings is not null) await _plannings.RelireChoixAsync();
    }

    private void MotDePasse_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        new FenetreMotDePasse(_ctx.Base) { Owner = this }.ShowDialog();
    }

    private void Deconnecter_Click(object sender, RoutedEventArgs e)
    {
        Deconnexion = true;
        Close();
        if (IsLoaded) Deconnexion = false; // fermeture annulée
    }

    private void Quitter_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // Les fiches non enregistrées demandent confirmation avant de fermer.
        foreach (var f in Application.Current.Windows.OfType<FenetreTiers>().ToList())
        {
            f.Activate();
            if (!f.PeutFermer()) { e.Cancel = true; return; }
        }
        foreach (var f in Application.Current.Windows.OfType<FenetreGroupage>().ToList())
        {
            f.Activate();
            if (!f.PeutFermer()) { e.Cancel = true; return; }
        }
        foreach (var f in Application.Current.Windows.OfType<FenetreDossier>().ToList())
        {
            f.Activate();
            if (!f.PeutFermer()) { e.Cancel = true; return; }
        }
        if (_parametres?.EcransOuverts.OfType<IEnregistrable>().FirstOrDefault(x => x.ADesModifications) is { } p
            && !Dialogues.Confirmer($"« {p.Nom} » a des modifications non enregistrées. Quitter quand même ?"))
        {
            e.Cancel = true;
            return;
        }
        _suiviModifications.Stop();
        base.OnClosing(e);
    }

    /// <summary>Dossier d'installation (poste de test : celui qui contient « systeme »), pour savoir quelle installation est ouverte.</summary>
    private static string? DossierInstallation()
    {
        var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        for (var d = dir; d is not null; d = d.Parent)
            if (string.Equals(d.Name, "systeme", StringComparison.OrdinalIgnoreCase)) return d.Parent?.FullName;
        return null;
    }
}
