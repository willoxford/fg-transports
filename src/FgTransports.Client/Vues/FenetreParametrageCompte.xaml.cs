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
    private readonly List<(string Code, ComboBox Choix)> _imprimantes = [];
    private bool _enregistre;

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
        Closed += (_, _) => { if (!_enregistre) Contexte.AppliquerTaillePolice(_tailleAvant); };
        Loaded += async (_, _) => await ChargerAsync(premiereConnexion);
    }

    private async Task ChargerAsync(bool premiere)
    {
        if (_ctx is null) return;
        var taille = Contexte.TaillePolice;
        (taille >= 16.5 ? TailleTresGrande : taille >= 14.5 ? TailleGrande : TailleNormale).IsChecked = true;
        await Dialogues.EssayerAsync(async () =>
        {
            var m = await _ctx.Systeme.MonCompteAsync();
            Nom.Text = m.Nom; Prenom.Text = m.Prenom; Telephone.Text = m.Telephone; Email.Text = m.Email;
            if (premiere) Titre.Text = $"Bienvenue {(string.IsNullOrWhiteSpace(m.Prenom) ? m.Login : m.Prenom)} : réglez votre compte";

            if (_ctx.Droits.A(Droits.PlanningsConsulter))
            {
                var preferes = (await _ctx.Systeme.LirePreferenceAsync("plannings.affiches"))?.Split(',').ToHashSet() ?? [];
                foreach (var t in await _ctx.Plannings.TypesAsync())
                {
                    // Même choix par défaut que l'écran Plannings : ceux de son agence, hors traction.
                    var coche = preferes.Count == 0
                        ? t.AgenceId == _ctx.Session.AgenceId && !t.Libelle.StartsWith("Traction", StringComparison.OrdinalIgnoreCase)
                        : preferes.Contains(t.Code);
                    var c = new CheckBox { Content = t.ToString(), IsChecked = coche, Margin = new Thickness(0, 2, 18, 2) };
                    ChoixPlannings.Children.Add(c);
                    _plannings.Add((t.Code, c));
                }
                BlocPlannings.Visibility = _plannings.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            }

            if (_ctx.Droits.A(Droits.DossiersConsulter))
            {
                var liste = Impression.Imprimantes();
                var defaut = Impression.ImprimanteParDefaut();
                var memo = await LireAsync("dossiers").ConfigureAwait(true);
                var memoGroupage = await LireAsync("groupages").ConfigureAwait(true);
                var ligne = 0;
                foreach (var (code, libelle) in Documents)
                {
                    GrilleImprimantes.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    var actuelle = (memo.GetValueOrDefault(code) ?? memoGroupage.GetValueOrDefault(code))?.Imprimante ?? defaut;
                    var etiquette = new TextBlock { Text = libelle, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 3, 8, 3) };
                    var choix = new ComboBox { ItemsSource = liste, SelectedItem = liste.Contains(actuelle ?? "") ? actuelle : defaut, Margin = new Thickness(0, 3, 0, 3) };
                    Grid.SetRow(etiquette, ligne); Grid.SetRow(choix, ligne); Grid.SetColumn(choix, 1);
                    GrilleImprimantes.Children.Add(etiquette); GrilleImprimantes.Children.Add(choix);
                    _imprimantes.Add((code, choix));
                    ligne++;
                }
                BlocImprimantes.Visibility = liste.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
        });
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
        if (sender is RadioButton { Tag: string t } && double.TryParse(t, CultureInfo.InvariantCulture, out var taille))
            Contexte.AppliquerTaillePolice(taille);
    }

    private async void Enregistrer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        Erreur.Text = "";
        if (string.IsNullOrWhiteSpace(Nom.Text)) { Erreur.Text = "Le nom est obligatoire."; Nom.Focus(); return; }
        BoutonEnregistrer.IsEnabled = false;
        try
        {
            var plannings = _plannings.Where(p => p.Case.IsChecked == true).Select(p => p.Code).ToList();
            if (_plannings.Count > 0 && plannings.Count == 0) { Erreur.Text = "Cochez au moins un planning."; return; }

            if (_imprimantes.Count > 0)
            {
                var cmrExemplaires = int.TryParse(await new DepotImpressions(_ctx.Base).ParametreAsync("cmr.exemplaires", "1"), out var n) ? n : 1;
                foreach (var objet in new[] { "dossiers", "groupages" })
                {
                    var memo = await LireAsync(objet);
                    var codes = objet == "dossiers" ? new[] { "CMR", "ETIQUETTES" } : new[] { "MANIFESTE", "CMR", "ETIQUETTES" };
                    foreach (var code in codes)
                    {
                        // Mêmes valeurs par défaut que la fenêtre Impressions ; seule l'imprimante change.
                        var l = memo.GetValueOrDefault(code) ?? new LigneDocument
                        {
                            Code = code, Imprimer = code is "MANIFESTE" or "CMR", Exemplaires = code == "CMR" ? cmrExemplaires : 1,
                        };
                        l.Imprimante = _imprimantes.First(i => i.Code == code).Choix.SelectedItem as string ?? l.Imprimante;
                        memo[code] = l;
                    }
                    await _ctx.Systeme.EcrirePreferenceAsync($"impressions.{objet}", JsonSerializer.Serialize(memo.Values));
                }
            }
            if (_plannings.Count > 0) await _ctx.Systeme.EcrirePreferenceAsync("plannings.affiches", string.Join(",", plannings));
            await _ctx.Systeme.EcrirePreferenceAsync("affichage.taille_police", Contexte.TaillePolice.ToString(CultureInfo.InvariantCulture));
            // En dernier : le paramétrage n'est noté « fait » que si tout le reste est enregistré.
            await _ctx.Systeme.EnregistrerMonCompteAsync(new MonCompte
            {
                Nom = Nom.Text, Prenom = Prenom.Text, Telephone = Telephone.Text, Email = Email.Text,
            });
            _enregistre = true;
            Notifications.Afficher("Votre compte est paramétré.");
            DialogResult = true;
        }
        catch (Exception ex) { Erreur.Text = Dialogues.Texte(ex); }
        finally { BoutonEnregistrer.IsEnabled = true; }
    }
}
