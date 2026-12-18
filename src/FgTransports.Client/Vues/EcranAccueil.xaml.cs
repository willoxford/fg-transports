using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FgTransports.Client.Services;
using FgTransports.Domaine.Securite;

namespace FgTransports.Client.Vues;

/// <summary>Page d'accueil : tuiles d'accès rapide avec quelques chiffres.</summary>
public partial class EcranAccueil : UserControl
{
    private readonly Contexte? _ctx;
    private readonly FenetrePrincipale? _principale;
    private TextBlock? _valeurTiers, _valeurSauvegarde, _valeurDossiers, _valeurAFacturer;

    private EcranAccueil() { InitializeComponent(); }

    public EcranAccueil(Contexte ctx, FenetrePrincipale principale) : this()
    {
        _ctx = ctx;
        _principale = principale;
        var prenom = ctx.Session.NomComplet.Split(' ')[0];
        var heure = DateTime.Now.Hour;
        Bonjour.Text = (heure < 18 ? "Bonjour " : "Bonsoir ") + prenom;
        DateDuJour.Text = CultureInfo.CurrentCulture.TextInfo.ToTitleCase(DateTime.Now.ToString("dddd d MMMM yyyy", CultureInfo.CurrentCulture));

        if (ctx.Droits.A(Droits.TiersConsulter))
            _valeurTiers = Tuile("", "Tiers", "…", "Clients, sous-traitants, chauffeurs", principale.OuvrirTiers);
        if (ctx.Droits.A(Droits.TiersCreer))
            Tuile("", "Nouveau tiers", "", "Créer une fiche (touche Inser)", principale.NouveauTiers);
        if (ctx.Droits.A(Droits.DossiersConsulter))
            _valeurDossiers = Tuile("\uE8A5", "Dossiers du jour", "…", "Saisie des lots (Alt+A)", principale.OuvrirDossiers);
        if (ctx.Droits.A(Droits.PlanningsConsulter))
            Tuile("\uE787", "Plannings", "", "Ramasses, tractions, livraisons", principale.OuvrirPlannings);
        if (ctx.Droits.A(Droits.FacturesConsulter))
            _valeurAFacturer = Tuile("\uE8C7", "À facturer", "…", "Dossiers livrés à facturer", principale.OuvrirAFacturer);
        if (ctx.Droits.A(Droits.StatistiquesConsulter))
            Tuile("\uE9D2", "Statistiques", "", "CA, marges, activité, N / N-1", () => principale.OuvrirStatistiques(EcranStatistiques.VueClients));
        if (ctx.Droits.A(Droits.SauvegardesGerer))
            _valeurSauvegarde = Tuile("", "Sauvegardes", "…", "Voir et régler les sauvegardes", () => principale.OuvrirParametre("sauvegardes"));
        if (ctx.Droits.A(Droits.UtilisateursGerer))
            Tuile("", "Utilisateurs", "", "Comptes, droits, mots de passe", () => principale.OuvrirParametre("utilisateurs"));
        if (ctx.Droits.A(Droits.ParametresModifier))
            Tuile("", "Paramètres", "", "Emballages, articles, véhicules…", () => principale.OuvrirParametre("emballages"));
        Loaded += async (_, _) => await ActualiserAsync();
    }

    private TextBlock Tuile(string icone, string titre, string valeur, string detail, Action? action)
    {
        var grille = new Grid();
        grille.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grille.RowDefinitions.Add(new RowDefinition());
        grille.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var haut = new DockPanel();
        var texteValeur = new TextBlock
        {
            Text = valeur,
            FontSize = 22,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource(action is null ? "TexteDiscret" : "PrimaireFonce"),
        };
        DockPanel.SetDock(texteValeur, Dock.Right);
        haut.Children.Add(texteValeur);
        haut.Children.Add(new Border
        {
            Width = 40,
            Height = 40,
            CornerRadius = new CornerRadius(10),
            Background = (Brush)FindResource("PrimaireClair"),
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new TextBlock
            {
                Text = icone,
                FontFamily = (FontFamily)FindResource("Icones"),
                FontSize = 20,
                Foreground = (Brush)FindResource("Primaire"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        });
        grille.Children.Add(haut);
        var t = new TextBlock { Text = titre, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 0) };
        Grid.SetRow(t, 1);
        grille.Children.Add(t);
        var d = new TextBlock { Text = detail, Foreground = (Brush)FindResource("TexteDiscret"), FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
        Grid.SetRow(d, 2);
        grille.Children.Add(d);
        var bouton = new Button
        {
            Style = (Style)FindResource("Tuile"),
            Content = grille,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            IsEnabled = action is not null,
            ToolTip = action is null ? $"{titre} : disponible au {valeur.ToLowerInvariant()}" : detail,
        };
        ToolTipService.SetShowOnDisabled(bouton, true);
        if (action is not null) bouton.Click += (_, _) => action();
        Tuiles.Children.Add(bouton);
        return texteValeur;
    }

    public async Task ActualiserAsync()
    {
        if (_ctx is null) return;
        try
        {
            if (_valeurDossiers is not null)
                _valeurDossiers.Text = (await _ctx.Dossiers.ListerAsync(new Donnees.Depots.FiltreDossiers(DateTime.Today, DateTime.Today))).Count.ToString(CultureInfo.CurrentCulture);
            if (_valeurAFacturer is not null) _valeurAFacturer.Text = (await _ctx.Facturation.CompterAFacturerAsync()).ToString("N0", CultureInfo.CurrentCulture);
            if (_valeurTiers is not null) _valeurTiers.Text = (await _ctx.Tiers.CompterActifsAsync()).ToString("N0", CultureInfo.CurrentCulture);
            if (_valeurSauvegarde is not null)
            {
                var derniere = (await _ctx.Sauvegardes.HistoriqueAsync(1)).FirstOrDefault();
                _valeurSauvegarde.Text = derniere switch
                {
                    null => "aucune",
                    { Statut: "ECHEC" } => "⚠ échec",
                    _ => derniere.CreeLeLocal.Date == DateTime.Today ? derniere.CreeLeLocal.ToString("HH:mm") : derniere.CreeLeLocal.ToString("dd/MM"),
                };
                _valeurSauvegarde.Foreground = (Brush)FindResource(derniere?.Statut == "ECHEC" ? "Danger" : "PrimaireFonce");
            }
        }
        catch { /* l'accueil n'est jamais bloquant */ }
    }
}
