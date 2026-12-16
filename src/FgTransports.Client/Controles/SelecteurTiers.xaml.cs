using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using FgTransports.Client.Services;
using FgTransports.Client.Vues;
using FgTransports.Domaine.Securite;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Controles;

/// <summary>
/// Choix d'un tiers au clavier, comme dans Winfret :
/// - on tape un code (même incomplet) puis Entrée ; s'il est ambigu, une petite liste propose les tiers correspondants ;
/// - « * » puis Entrée ouvre la saisie d'une adresse ponctuelle (si le champ l'accepte) ;
/// - le bouton + crée un tiers sans quitter l'écran.
/// </summary>
public partial class SelecteurTiers : UserControl
{
    private readonly DispatcherTimer _frappe = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private bool _miseAJourInterne;
    private int _requete;

    public Contexte? Contexte { get; set; }
    public RoleTiers Role { get; set; } = RoleTiers.Tous;

    /// <summary>Vrai pour un expéditeur ou un destinataire ; jamais pour le donneur d'ordre.</summary>
    public bool AccepteAdressePonctuelle { get; set; }

    /// <summary>
    /// Vrai dans un dossier : un tiers bloqué (par la Compta ou le Secrétariat) ne peut pas y être choisi.
    /// Un tiers déjà présent dans un dossier enregistré reste affiché : seul un nouveau choix est refusé.
    /// </summary>
    public bool RefuseTiersBloques { get; set; }

    /// <summary>
    /// Vrai pour le donneur d'ordre (retour de debug n°11) : la liste ne propose que les tiers du rôle, mais le code exact
    /// d'un autre tiers reste accepté. Il est alors surligné en orange, sans bloquer.
    /// </summary>
    public bool AccepteCodeHorsRole { get; set; }

    /// <summary>
    /// Faux dans les dossiers (retour de debug n°22) : pas de bouton « + », un tiers se crée depuis l'onglet Tiers.
    /// </summary>
    public bool CreationPermise
    {
        get => BoutonPlus.Visibility == Visibility.Visible;
        set => BoutonPlus.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    public TiersLigne? TiersChoisi { get; private set; }
    public AdressePonctuelle? AdressePonctuelle { get; private set; }

    public event Action? TiersChange;

    public new void Focus() => Saisie.Focus();

    public SelecteurTiers()
    {
        InitializeComponent();
        _frappe.Tick += async (_, _) => { _frappe.Stop(); await RechercherAsync(false); };
    }

    /// <summary>
    /// Tiers mis par le programme (dossier enregistré qu'on ouvre) : s'il est bloqué, le choisir de nouveau dans la liste
    /// est permis (on remet ce qui était déjà là, ce n'est pas un nouveau choix).
    /// </summary>
    public void Choisir(TiersLigne? t)
    {
        _dejaEnregistre = t?.Id;
        Afficher(t);
    }

    private long? _dejaEnregistre;

    private void Afficher(TiersLigne? t)
    {
        TiersChoisi = t;
        AdressePonctuelle = null;
        _miseAJourInterne = true;
        Saisie.Text = t?.Code ?? "";
        _miseAJourInterne = false;
        var horsRole = t is not null && !t.Bloque && !EstDuRole(t, Role);
        Libelle.Text = t is null ? "" : $"{t.RaisonSociale} — {t.CodePostal} {t.Ville}" + (t.Bloque ? "  — BLOQUÉ" : horsRole ? $"  — pas {NomRole(Role)}" : "");
        Libelle.ToolTip = t is { Bloque: true } ? $"Tiers bloqué{(string.IsNullOrWhiteSpace(t.MotifBlocage) ? "" : " : " + t.MotifBlocage)}"
            : horsRole ? $"Ce tiers n'est pas coché « {NomRole(Role)} » sur sa fiche. Vérifiez que c'est bien lui." : t?.InfoInfobulle ?? Libelle.Text;
        Libelle.Foreground = (System.Windows.Media.Brush)FindResource(t is { Bloque: true } ? "Danger" : horsRole ? "Alerte" : "Texte");
        if (horsRole) Saisie.Background = (System.Windows.Media.Brush)FindResource("FondAlerte");
        else Saisie.ClearValue(BackgroundProperty);
        Propositions.IsOpen = false;
        TiersChange?.Invoke();
    }

    /// <summary>Choix fait par l'utilisateur : refusé (message bloquant) si le tiers est bloqué et que le champ les refuse.</summary>
    private bool ChoisirSaisi(TiersLigne t)
    {
        if (RefuseTiersBloques && t.Bloque && t.Id != _dejaEnregistre)
        {
            Propositions.IsOpen = false;
            var motif = string.IsNullOrWhiteSpace(t.MotifBlocage) ? "" : $"\n\nMotif : {t.MotifBlocage}";
            Dialogues.Erreur($"Le tiers {t.Code} ({t.RaisonSociale}) est bloqué : il ne peut pas être pris dans un dossier.{motif}\n\nVoyez avec la Compta ou le Secrétariat.");
            Afficher(TiersChoisi is { } avant && avant.Id != t.Id ? avant : null);
            Saisie.Focus();
            Saisie.SelectAll();
            return false;
        }
        Afficher(t);
        return true;
    }

    /// <summary>Double-clic sur le code ou le nom : ouvre la fiche du tiers choisi (pour la consulter ou la modifier).</summary>
    private void Zone_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2 || Contexte is null || TiersChoisi is null || e.OriginalSource is DependencyObject o && EstDans(o, BoutonPlus)) return;
        e.Handled = true;
        var ctx = Contexte;
        var id = TiersChoisi.Id;
        FenetreTiers.Ouvrir(ctx, id, Window.GetWindow(this), async _ =>
        {
            // Fiche enregistrée : le nom et la ville affichés suivent, sans rien changer d'autre au dossier.
            if (TiersChoisi?.Id == id && await ctx.Tiers.LireLigneAsync(id) is { } t)
            {
                // La fiche a pu être bloquée ou débloquée : la marque « BLOQUÉ » et la couleur suivent.
                var signaler = TiersChange;
                TiersChange = null;
                try { Afficher(t); } finally { TiersChange = signaler; }
            }
        });
    }

    private static bool EstDans(DependencyObject o, DependencyObject parent)
    {
        for (var x = o; x is not null; x = x is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D ? System.Windows.Media.VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x))
            if (x == parent) return true;
        return false;
    }

    public void ChoisirAdresse(AdressePonctuelle a)
    {
        TiersChoisi = null;
        AdressePonctuelle = a;
        _miseAJourInterne = true;
        Saisie.Text = "*";
        _miseAJourInterne = false;
        Libelle.Text = $"Adresse ponctuelle : {a.Nom} — {a.CodePostal} {a.Ville}";
        Libelle.ToolTip = string.Join("\n", a.LignesImpression());
        TiersChange?.Invoke();
    }

    private void Saisie_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_miseAJourInterne) return;
        if (TiersChoisi is not null && Saisie.Text != TiersChoisi.Code) { TiersChoisi = null; Libelle.Text = ""; TiersChange?.Invoke(); }
        _frappe.Stop();
        if (Saisie.Text.Trim().Length >= 2 && !AdressePonctuelleDemandee) _frappe.Start();
        else Propositions.IsOpen = false;
    }

    private bool AdressePonctuelleDemandee => Domaine.Tiers.AdressePonctuelle.EstDeclencheur(Saisie.Text);

    private async Task<IReadOnlyList<TiersLigne>> RechercherAsync(bool validation)
    {
        if (Contexte is null) return [];
        var numero = ++_requete;
        var texte = Saisie.Text.Trim();
        if (texte.Length == 0) return [];
        try
        {
            var r = await Contexte.Tiers.RechercherAsync(texte, Role);
            if (numero != _requete) return r; // une frappe plus récente a pris le relais
            Liste.ItemsSource = r;
            var exact = r.Count > 0 && r[0].Code == texte;
            // La liste ne s'ouvre que si l'on est encore dans la case : sinon elle recouvrirait les champs suivants.
            var dansLaCase = Saisie.IsKeyboardFocusWithin || Liste.IsKeyboardFocusWithin;
            Propositions.IsOpen = dansLaCase && r.Count > 0 && !(validation && (exact || r.Count == 1)) && !(exact && r.Count == 1);
            if (r.Count == 0 && validation)
            {
                Libelle.Text = CreationPermise ? "Aucun tiers ne correspond. « + » pour le créer." : "Aucun tiers ne correspond (un tiers se crée dans l'onglet Tiers).";
                Libelle.Foreground = (System.Windows.Media.Brush)FindResource("Danger");
            }
            return r;
        }
        catch { return []; }
    }

    private async void Saisie_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down when Propositions.IsOpen && Liste.Items.Count > 0:
                e.Handled = true;
                Liste.SelectedIndex = 0;
                (Liste.ItemContainerGenerator.ContainerFromIndex(0) as ListBoxItem)?.Focus();
                break;
            case Key.Escape when Propositions.IsOpen:
                e.Handled = true;
                Propositions.IsOpen = false;
                break;
            case Key.Enter:
                e.Handled = true;
                await ValiderSaisieAsync();
                break;
        }
    }

    private async Task ValiderSaisieAsync()
    {
        if (AdressePonctuelleDemandee)
        {
            if (!AccepteAdressePonctuelle)
            {
                Libelle.Text = "L'adresse ponctuelle n'est pas permise ici (donneur d'ordre).";
                return;
            }
            var f = new FenetreAdressePonctuelle(AdressePonctuelle) { Owner = Window.GetWindow(this) };
            if (f.ShowDialog() == true && f.Adresse is { } a)
            {
                ChoisirAdresse(a);
                Avancer();
            }
            return;
        }
        if (Propositions.IsOpen && Liste.SelectedItem is TiersLigne s) { if (ChoisirSaisi(s)) Avancer(); return; }
        if (TiersChoisi is not null && TiersChoisi.Code == Saisie.Text.Trim()) { Avancer(); return; }
        if (Saisie.Text.Trim().Length == 0) { Afficher(null); Avancer(); return; }
        var r = await RechercherAsync(true);
        var exact = r.FirstOrDefault(t => t.Code == Saisie.Text.Trim());
        if (exact is null && AccepteCodeHorsRole && Role != RoleTiers.Tous && Contexte is not null)
        {
            // Code exact d'un tiers qui n'a pas le rôle : accepté (surligné en orange), sans bloquer.
            var code = Saisie.Text.Trim();
            exact = (await Contexte.Tiers.RechercherAsync(code, RoleTiers.Tous, 5)).FirstOrDefault(t => t.Code == code);
            if (exact is not null) { if (ChoisirSaisi(exact)) Avancer(); return; }
        }
        if (exact is not null || r.Count == 1) { if (ChoisirSaisi(exact ?? r[0])) Avancer(); }
    }

    /// <summary>Vrai si le tiers a le rôle demandé par le champ (toujours vrai pour un champ sans rôle).</summary>
    public static bool EstDuRole(TiersLigne t, RoleTiers role) => role switch
    {
        RoleTiers.DonneurOrdre => t.EstDonneurOrdre,
        RoleTiers.SousTraitant => t.EstSousTraitant,
        RoleTiers.Chauffeur => t.EstChauffeur,
        RoleTiers.Correspondant => t.EstCorrespondant,
        RoleTiers.Agence => t.EstAgence,
        RoleTiers.SousTraitantOuChauffeur => t.EstSousTraitant || t.EstChauffeur,
        _ => true,
    };

    private static string NomRole(RoleTiers role) => role switch
    {
        RoleTiers.DonneurOrdre => "donneur d'ordre",
        RoleTiers.SousTraitant => "sous-traitant",
        RoleTiers.Chauffeur => "chauffeur",
        RoleTiers.Correspondant => "correspondant",
        RoleTiers.Agence => "agence",
        RoleTiers.SousTraitantOuChauffeur => "sous-traitant ni chauffeur",
        _ => "",
    };

    private void Avancer() => Saisie.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));

    private void Liste_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Liste.SelectedItem is TiersLigne t)
        {
            e.Handled = true;
            if (!ChoisirSaisi(t)) return;
            Saisie.Focus();
            Avancer();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Propositions.IsOpen = false;
            Saisie.Focus();
        }
    }

    /// <summary>Un seul clic sur un tiers de la liste le choisit.</summary>
    private void Liste_Clic(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject o
            || ItemsControl.ContainerFromElement(Liste, o) is not ListBoxItem { DataContext: TiersLigne t }) return;
        e.Handled = true;
        if (!ChoisirSaisi(t)) return;
        Saisie.Focus();
        Avancer();
    }

    private void Saisie_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (e.NewFocus is DependencyObject d && (Liste.IsAncestorOf(d) || d == Liste)) return;
        _frappe.Stop();
        Propositions.IsOpen = false;
    }

    private void Plus_Click(object sender, RoutedEventArgs e)
    {
        if (Contexte is null) return;
        if (!Contexte.Droits.A(Droits.TiersCreer)) { Dialogues.Erreur("Vous n'avez pas le droit de créer un tiers."); return; }
        var fiche = new FicheTiers
        {
            EstDonneurOrdre = Role == RoleTiers.DonneurOrdre,
            EstSousTraitant = Role == RoleTiers.SousTraitant,
            EstChauffeur = Role == RoleTiers.Chauffeur,
            EstCorrespondant = Role == RoleTiers.Correspondant,
        };
        FenetreTiers.OuvrirNouveau(Contexte, fiche, Window.GetWindow(this), async id =>
        {
            if (await Contexte.Tiers.LireLigneAsync(id) is { } t) ChoisirSaisi(t);
        });
    }
}
