using System.Globalization;
using System.Windows;
using System.Windows.Input;
using FgTransports.Client.Services;
using FgTransports.Domaine.Securite;

namespace FgTransports.Client.Vues;

public partial class FenetrePrincipale : Window
{
    public static readonly RoutedCommand Rechercher = new();
    public static readonly RoutedCommand NouveauDossier = new();
    public static readonly RoutedCommand Agrandir = new();
    public static readonly RoutedCommand Reduire = new();

    private readonly Contexte? _ctx;
    private ListeTiers? _tiers;
    private EcranParametres? _parametres;

    private FenetrePrincipale() { InitializeComponent(); }

    public FenetrePrincipale(Contexte ctx)
    {
        _ctx = ctx;
        InitializeComponent();
        var s = ctx.Session;
        Title = $"FG Transports — {s.NomComplet}";
        MenuUtilisateur.Header = $"{s.NomComplet} ▾";
        TexteUtilisateur.Text = $"{s.NomComplet} ({s.TypeCompte}) — {Environment.MachineName}";
        TexteVersion.Text = $"Version {Contexte.VersionLogiciel}";

        if (ctx.Droits.A(Droits.TiersConsulter))
        {
            _tiers = new ListeTiers(ctx);
            OngletTiers.Content = _tiers;
        }
        else OngletTiers.Visibility = Visibility.Collapsed;

        var droitsParametres = new[] { Droits.ParametresModifier, Droits.UtilisateursGerer, Droits.SauvegardesGerer };
        if (droitsParametres.Any(ctx.Droits.A))
        {
            _parametres = new EcranParametres(ctx);
            OngletParametres.Content = _parametres;
        }
        else OngletParametres.Visibility = Visibility.Collapsed;

        if (ctx.Droits.A(Droits.JournalConsulter)) OngletJournal.Content = new EcranJournal(ctx);
        else OngletJournal.Visibility = Visibility.Collapsed;

        Onglets.SelectedItem = OngletTiers.Visibility == Visibility.Visible ? OngletTiers : null;

        Notifications.Message += (texte, alerte) =>
        {
            TexteNotification.Text = texte;
            TexteNotification.Foreground = (System.Windows.Media.Brush)FindResource(alerte ? "Danger" : "Primaire");
        };
        ctx.LiaisonTempsReel += ok =>
        {
            IndicateurTempsReel.Text = ok ? "● Temps réel" : "● Liaison interrompue — reconnexion…";
            IndicateurTempsReel.Foreground = (System.Windows.Media.Brush)FindResource(ok ? "Succes" : "Danger");
        };
        ctx.SessionInvalide += () =>
        {
            Dialogues.Erreur("Votre session n'est plus valable (le logiciel a été mis à jour sur le serveur, ou votre compte a été modifié).\n\n" +
                             "Le logiciel va se fermer : relancez-le pour vous reconnecter.");
            Close();
        };
        if (ctx.Droits.A(Droits.SauvegardesGerer))
        {
            ctx.AbonnerTable("sauvegardes", ch => { _ = VerifierSauvegardesAsync(); });
            Loaded += async (_, _) => await VerifierSauvegardesAsync();
        }
    }

    private async Task VerifierSauvegardesAsync()
    {
        if (_ctx is null) return;
        try
        {
            var echec = await _ctx.Sauvegardes.DernierEchecNonResoluAsync();
            AlerteSauvegarde.Visibility = echec is null ? Visibility.Collapsed : Visibility.Visible;
            if (echec is not null)
                TexteAlerteSauvegarde.Text = $"⚠ La sauvegarde du {echec.CreeLeLocal:dd/MM/yyyy à HH:mm} a échoué : {echec.Message}  (cliquez pour voir les sauvegardes)";
        }
        catch { /* l'alerte n'est pas indispensable */ }
    }

    private void AlerteSauvegarde_Click(object sender, MouseButtonEventArgs e)
    {
        if (_parametres is null) return;
        Onglets.SelectedItem = OngletParametres;
        _parametres.Ouvrir("sauvegardes");
    }

    private void Rechercher_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        // Recherche globale : pour le lot 1, elle porte sur les tiers (dossiers et groupages au lot 2).
        if (_tiers is null) return;
        Onglets.SelectedItem = OngletTiers;
        _tiers.PlacerDansRecherche();
    }

    private void NouveauDossier_Executed(object sender, ExecutedRoutedEventArgs e)
        => Notifications.Afficher("Alt+A créera un dossier à partir du lot 2.");

    private void Agrandir_Executed(object sender, ExecutedRoutedEventArgs e) => ChangerTaille(+1);
    private void Reduire_Executed(object sender, ExecutedRoutedEventArgs e) => ChangerTaille(-1);
    private void Agrandir_Click(object sender, RoutedEventArgs e) => ChangerTaille(+1);
    private void Reduire_Click(object sender, RoutedEventArgs e) => ChangerTaille(-1);

    private void ChangerTaille(int pas)
    {
        Contexte.AppliquerTaillePolice(Contexte.TaillePolice + pas);
        if (_ctx is not null)
            _ = _ctx.Systeme.EcrirePreferenceAsync("affichage.taille_police", Contexte.TaillePolice.ToString(CultureInfo.InvariantCulture));
    }

    private void MotDePasse_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        new FenetreMotDePasse(_ctx.Base) { Owner = this }.ShowDialog();
    }

    private void Quitter_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // Les fiches ouvertes non enregistrées demandent confirmation avant de fermer.
        foreach (var f in OwnedWindows.OfType<FenetreTiers>().ToList())
        {
            f.Activate();
            if (!f.PeutFermer()) { e.Cancel = true; return; }
        }
        base.OnClosing(e);
    }
}
