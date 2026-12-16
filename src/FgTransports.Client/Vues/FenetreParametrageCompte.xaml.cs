using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using FgTransports.Client.Services;
using FgTransports.Domaine.Securite;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>
/// Paramétrage de la première connexion (demande de Ludovic, 14/12/2026) : pas un tutoriel, mais un réglage rapide
/// du compte de la personne (coordonnées, taille des caractères, plannings affichés, imprimantes). Proposé à chaque
/// compte hors administrateur tant qu'il n'est pas enregistré ; l'administrateur peut le faire revenir
/// (Paramètres › Utilisateurs › « Refaire le paramétrage »). Rouvrable à tout moment : Fichier › Paramétrer mon compte.
/// </summary>
public partial class FenetreParametrageCompte : Window
{
    private readonly Contexte? _ctx;
    private readonly double _tailleAvant = Contexte.TaillePolice;
    private readonly List<(string Code, CheckBox Case)> _plannings = [];
    private readonly List<(string Code, ComboBox Choix, string? Initiale)> _imprimantes = [];
    private bool _enregistre;
    private bool _chargement = true;   // pendant le chargement, cocher la taille actuelle ne la change pas
    private bool _tailleChoisie;
    private int _version;

    /// <summary>Documents dont on règle l'imprimante : la même sert pour un dossier et pour un groupage.</summary>
    private static readonly (string Code, string Libelle)[] Documents =
        [("CMR", "CMR"), ("ETIQUETTES", "Étiquettes"), ("MANIFESTE", "Manifeste de groupage")];

    private FenetreParametrageCompte() { InitializeComponent(); }

    public FenetreParametrageCompte(Contexte ctx, bool premiereConnexion) : this()
    {
        _ctx = ctx;
        if (!premiereConnexion)
        {
            BoutonPlusTard.Content = "Annuler";
            BoutonPlusTard.ToolTip = null;
        }
        MaxHeight = SystemParameters.WorkArea.Height - 20;   // au-delà, le contenu défile et les boutons restent visibles
        Closed += (_, _) => { if (!_enregistre) Contexte.AppliquerTaillePolice(_tailleAvant); };
        Loaded += async (_, _) => await ChargerAsync(premiereConnexion);
    }

    private async Task ChargerAsync(bool premiere)
    {
        if (_ctx is null) return;
        BoutonEnregistrer.IsEnabled = false;
        var taille = Contexte.TaillePolice;
        // Taille réglée au pas de 1 par le menu Affichage : on ne coche une case que si elle correspond exactement.
        foreach (var r in new[] { TailleNormale, TailleGrande, TailleTresGrande })
            r.IsChecked = r.Tag is string t && double.TryParse(t, CultureInfo.InvariantCulture, out var v) && Math.Abs(v - taille) < 0.01;
        await Dialogues.EssayerAsync(async () =>
        {
            var m = await _ctx.Systeme.MonCompteAsync();
            Nom.Text = m.Nom; Prenom.Text = m.Prenom; Telephone.Text = m.Telephone; Email.Text = m.Email;
            _version = m.Version;
            if (premiere) Titre.Text = $"Bienvenue {(string.IsNullOrWhiteSpace(m.Prenom) ? m.Login : m.Prenom)} : réglez votre compte";

            if (_ctx.Droits.A(Droits.PlanningsConsulter))
            {
                var preferes = (await _ctx.Systeme.LirePreferenceAsync("plannings.affiches"))?.Split(',').ToHashSet() ?? [];
                foreach (var t in await _ctx.Plannings.TypesAsync())
                {
                    // Même choix par défaut que l'écran Plannings : ceux de son agence cochés « affiché par défaut ».
                    var coche = preferes.Count == 0
                        ? t.AgenceId == _ctx.Session.AgenceId && t.AfficheParDefaut
                        : preferes.Contains(t.Code);
                    var c = new CheckBox { Content = t.ToString(), IsChecked = coche, Margin = new Thickness(0, 2, 18, 2) };
                    ChoixPlannings.Children.Add(c);
                    _plannings.Add((t.Code, c));
                }
                BlocPlannings.Visibility = _plannings.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            }

            if (_ctx.Droits.A(Droits.DossiersConsulter))
            {
                var installees = Impression.Imprimantes();
                var defaut = Impression.ImprimanteParDefaut();
                var memo = await LireAsync("dossiers").ConfigureAwait(true);
                var memoGroupage = await LireAsync("groupages").ConfigureAwait(true);
                var ligne = 0;
                foreach (var (code, libelle) in Documents)
                {
                    GrilleImprimantes.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    var memorisee = (code == "MANIFESTE" ? memoGroupage.GetValueOrDefault(code) : memo.GetValueOrDefault(code))?.Imprimante;
                    var actuelle = memorisee ?? defaut;
                    // Préférences par personne, pas par PC : une imprimante choisie sur un autre PC reste proposée.
                    var liste = installees.ToList();
                    if (actuelle is not null && !liste.Contains(actuelle)) liste.Insert(0, actuelle);
                    var etiquette = new TextBlock { Text = libelle, Style = (Style)FindResource("Libelle"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 8, 3) };
                    var choix = new ComboBox { ItemsSource = liste, SelectedItem = actuelle, Margin = new Thickness(0, 3, 0, 3) };
                    Grid.SetRow(etiquette, ligne); Grid.SetRow(choix, ligne); Grid.SetColumn(choix, 1);
                    GrilleImprimantes.Children.Add(etiquette); GrilleImprimantes.Children.Add(choix);
                    _imprimantes.Add((code, choix, actuelle));
                    ligne++;
                }
                BlocImprimantes.Visibility = _imprimantes.Any(i => i.Choix.Items.Count > 0) ? Visibility.Visible : Visibility.Collapsed;
            }
        });
        _chargement = false;
        BoutonEnregistrer.IsEnabled = true;
        Nom.Focus();
    }

    private async Task<Dictionary<string, LigneDocument>> LireAsync(string objetType)
    {
        try
        {
            var json = await _ctx!.Systeme.LirePreferenceAsync($"impressions.{objetType}");
            if (json is not null) return JsonSerializer.Deserialize<List<LigneDocument>>(json)!.ToDictionary(l => l.Code);
        }
        catch { /* préférence illisible : on repart des valeurs par défaut */ }
        return [];
    }

    private void Taille_Checked(object sender, RoutedEventArgs e)
    {
        if (_chargement) return;
        if (sender is RadioButton { Tag: string t } && double.TryParse(t, CultureInfo.InvariantCulture, out var taille))
        {
            Contexte.AppliquerTaillePolice(taille);
            _tailleChoisie = true;
        }
    }

    private async void Enregistrer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        Erreur.Text = "";
        if (string.IsNullOrWhiteSpace(Nom.Text)) { Erreur.Text = "Le nom est obligatoire."; Nom.Focus(); return; }
        // Même contrôle que la base, avant d'enregistrer quoi que ce soit (sinon les réglages partiraient sans le compte).
        if (!string.IsNullOrWhiteSpace(Email.Text) && !System.Text.RegularExpressions.Regex.IsMatch(Email.Text.Trim(), @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
        {
            Erreur.Text = $"L'adresse e-mail « {Email.Text.Trim()} » n'est pas valable."; Email.Focus(); return;
        }
        BoutonEnregistrer.IsEnabled = false;
        try
        {
            var plannings = _plannings.Where(p => p.Case.IsChecked == true).Select(p => p.Code).ToList();
            if (_plannings.Count > 0 && plannings.Count == 0) { Erreur.Text = "Cochez au moins un planning."; return; }

            // Seules les imprimantes que la personne a changées sont écrites : le reste de ses réglages ne bouge pas.
            var changees = _imprimantes.Where(i => i.Choix.SelectedItem is string choisie && choisie != i.Initiale)
                                       .ToDictionary(i => i.Code, i => (string)i.Choix.SelectedItem);
            if (changees.Count > 0)
            {
                var cmrExemplaires = int.TryParse(await new DepotImpressions(_ctx.Base).ParametreAsync("cmr.exemplaires", "1"), out var n) ? n : 1;
                foreach (var objet in new[] { "dossiers", "groupages" })
                {
                    var memo = await LireAsync(objet);
                    var codes = objet == "dossiers" ? new[] { "CMR", "ETIQUETTES" } : new[] { "MANIFESTE", "CMR", "ETIQUETTES" };
                    foreach (var code in codes.Where(changees.ContainsKey))
                    {
                        // Mêmes valeurs par défaut que la fenêtre Impressions ; seule l'imprimante change.
                        var l = memo.GetValueOrDefault(code) ?? new LigneDocument
                        {
                            Code = code,
                            Imprimer = code is "MANIFESTE" or "CMR",
                            Exemplaires = code == "CMR" ? cmrExemplaires : 1,
                        };
                        l.Imprimante = changees[code];
                        memo[code] = l;
                    }
                    await _ctx.Systeme.EcrirePreferenceAsync($"impressions.{objet}", JsonSerializer.Serialize(memo.Values));
                }
            }
            if (_plannings.Count > 0) await _ctx.Systeme.EcrirePreferenceAsync("plannings.affiches", string.Join(",", plannings));
            if (_tailleChoisie)
                await _ctx.Systeme.EcrirePreferenceAsync("affichage.taille_police", Contexte.TaillePolice.ToString(CultureInfo.InvariantCulture));
            // En dernier : le paramétrage n'est noté « fait » que si tout le reste est enregistré.
            await _ctx.Systeme.EnregistrerMonCompteAsync(new MonCompte
            {
                Nom = Nom.Text,
                Prenom = Prenom.Text,
                Telephone = Telephone.Text,
                Email = Email.Text,
                Version = _version,
            });
            _enregistre = true;
            DialogResult = true;
        }
        catch (Donnees.ErreurMetier ex) when (ex.Code == "FG019")
        {
            // Un administrateur a corrigé la fiche entre-temps : on reprend ses valeurs, la personne vérifie et réenregistre.
            var m = await _ctx.Systeme.MonCompteAsync();
            Nom.Text = m.Nom; Prenom.Text = m.Prenom; Telephone.Text = m.Telephone; Email.Text = m.Email;
            _version = m.Version;
            Erreur.Text = "Un administrateur vient de modifier votre fiche : vos coordonnées ont été rechargées. Vérifiez-les puis enregistrez.";
        }
        catch (Exception ex) { Erreur.Text = Dialogues.Texte(ex); }
        finally { BoutonEnregistrer.IsEnabled = true; }
    }
}
