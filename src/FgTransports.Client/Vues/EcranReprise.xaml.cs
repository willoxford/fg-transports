using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FgTransports.Client.Services;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees.Depots;
using FgTransports.Reprise;
using Microsoft.Win32;

namespace FgTransports.Client.Vues;

/// <summary>Reprise des données Winfret : connexion en lecture seule, analyse, reprise rejouable, contrôle, doublons.</summary>
public partial class EcranReprise : UserControl
{
    public sealed class TiersChoix(EmpreinteTiers t, string groupe, bool garder) : INotifyPropertyChanged
    {
        public long Id => t.Id;
        public string Code => t.Code;
        public string Groupe => groupe;
        public string Description => string.Join(" — ", new[] { t.RaisonSociale, t.Adresse1, $"{t.CodePostal} {t.Ville}".Trim(),
            string.IsNullOrWhiteSpace(t.Siren) ? null : "SIREN " + t.Siren }.Where(x => !string.IsNullOrWhiteSpace(x)));
        private bool _garder = garder;
        public bool Garder { get => _garder; set { _garder = value; PropertyChanged?.Invoke(this, new(nameof(Garder))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public sealed class GroupeDoublons(IReadOnlyList<TiersChoix> tiers, string explication)
    {
        public IReadOnlyList<TiersChoix> Tiers => tiers;
        public string Explication => explication;
    }

    private sealed record ChoixExecution(ExecutionReprise E)
    {
        public override string ToString()
            => $"{E.Debut.ToLocalTime():dd/MM/yyyy HH:mm} — {E.Source} — {E.StatutLibelle}{(E.Message is null ? "" : " (" + E.Message + ")")}";
    }

    private readonly Contexte? _ctx;
    private readonly DepotReprise? _depot;
    private CancellationTokenSource? _arret;
    private bool _pret;

    private EcranReprise() { InitializeComponent(); }

    public EcranReprise(Contexte ctx) : this()
    {
        _ctx = ctx;
        _depot = new DepotReprise(ctx.Base);
        var c = ConnexionWinfretLocale.Lire();
        Serveur.Text = c.Serveur;
        NomBase.Text = c.Base;
        AuthWindows.IsChecked = c.AuthentificationWindows;
        Identifiant.Text = c.Utilisateur;
        MotDePasse.Password = c.MotDePasse;
        Certificat.IsChecked = c.FaireConfianceAuCertificat;
        Windows_Click(this, new RoutedEventArgs());
        ChoixEntite.ItemsSource = Entites.Toutes;
        Loaded += async (_, _) => { if (!_pret) { _pret = true; await ChargerExecutionsAsync(); } };
    }

    private ConnexionWinfret Connexion() => new()
    {
        Serveur = Serveur.Text.Trim(),
        Base = NomBase.Text.Trim(),
        AuthentificationWindows = AuthWindows.IsChecked == true,
        Utilisateur = Identifiant.Text.Trim(),
        MotDePasse = MotDePasse.Password,
        FaireConfianceAuCertificat = Certificat.IsChecked == true,
    };

    private SourceSqlServer? SourceWinfret()
    {
        var c = Connexion();
        if (!c.EstComplete)
        {
            Dialogues.Erreur("Renseignez d'abord la connexion à Winfret (onglet 1) : serveur, base, et identifiant en lecture seule.");
            Etapes.SelectedIndex = 0;
            return null;
        }
        return new SourceSqlServer(c);
    }

    // ------------------------------------------------------------------ 1. connexion

    private void Windows_Click(object sender, RoutedEventArgs e)
        => Identifiant.IsEnabled = MotDePasse.IsEnabled = AuthWindows.IsChecked != true;

    private async void Tester_Click(object sender, RoutedEventArgs e)
    {
        var c = Connexion();
        if (!c.EstComplete) { Dialogues.Erreur("Renseignez le serveur, la base et l'identifiant."); return; }
        ConnexionWinfretLocale.Enregistrer(c);
        ResultatTest.Foreground = (Brush)FindResource("TexteDiscret");
        ResultatTest.Text = "Connexion en cours…";
        try
        {
            var v = await new SourceSqlServer(c).VerifierAsync();
            ResultatTest.Foreground = (Brush)FindResource(v.LectureSeule ? "Succes" : "Danger");
            ResultatTest.Text = v.LectureSeule
                ? $"Connexion réussie à la base {v.Base}. Le compte est bien en lecture seule : la reprise est possible."
                : "Connexion réussie, mais ce compte n'est PAS en lecture seule : la reprise est refusée.\n" + string.Join("\n", v.Refus);
        }
        catch (Exception ex)
        {
            ResultatTest.Foreground = (Brush)FindResource("Danger");
            ResultatTest.Text = ex.Message;
        }
    }

    private void Effacer_Click(object sender, RoutedEventArgs e)
    {
        if (!Dialogues.Confirmer("Effacer de ce poste la connexion à Winfret ?")) return;
        ConnexionWinfretLocale.Effacer();
        Serveur.Text = Identifiant.Text = "";
        MotDePasse.Password = "";
        ResultatTest.Text = "";
    }

    private async void Analyser_Click(object sender, RoutedEventArgs e)
    {
        if (SourceWinfret() is not { } src || _depot is null) return;
        var dlg = new SaveFileDialog { Title = "Enregistrer l'analyse de Winfret", Filter = "Classeur Excel (*.xlsx)|*.xlsx",
                                       FileName = $"Analyse Winfret {DateTime.Now:yyyy-MM-dd}.xlsx" };
        if (dlg.ShowDialog() != true) return;
        BoutonAnalyser.IsEnabled = false;
        try
        {
            await Dialogues.EssayerAsync(async () =>
            {
                var p = new Progress<string>(m => ResultatTest.Text = m);
                ResultatTest.Foreground = (Brush)FindResource("TexteDiscret");
                using var wb = await AnalyseWinfret.ProduireAsync(src, await _depot.RequetesAdapteesAsync(), p);
                wb.SaveAs(dlg.FileName);
                Impression.Ouvrir(dlg.FileName);
                ResultatTest.Text = "Analyse enregistrée : " + dlg.FileName;
            });
        }
        finally { BoutonAnalyser.IsEnabled = true; }
    }

    // ------------------------------------------------------------------ 2. reprise

    private async Task ChargerExecutionsAsync(long? choisir = null)
    {
        if (_depot is null) return;
        await Dialogues.EssayerAsync(async () =>
        {
            var l = (await _depot.ExecutionsAsync()).Select(x => new ChoixExecution(x)).ToList();
            Executions.ItemsSource = l;
            Executions.SelectedItem = l.FirstOrDefault(x => x.E.Id == choisir) ?? l.FirstOrDefault();
        });
    }

    private async void Executions_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_depot is null || Executions.SelectedItem is not ChoixExecution ch) return;
        await Dialogues.EssayerAsync(async () =>
        {
            GrilleControle.ItemsSource = await _depot.ControleAsync(ch.E.Id);
            GrilleAnomalies.ItemsSource = await _depot.AnomaliesAsync(ch.E.Id);
        });
    }

    private async void Reprendre_Click(object sender, RoutedEventArgs e)
    {
        if (SourceWinfret() is not { } src) return;
        if (!Dialogues.Confirmer("Lancer la reprise des données depuis Winfret ?\n\n" +
                                 "Winfret est seulement lu. Ce qui a déjà été repris est mis à jour, sans rien doubler. Cela peut durer plusieurs minutes.\n\n" +
                                 "Rappel : pendant la phase de test, ne saisissez jamais de vrais dossiers dans les deux logiciels à la fois.")) return;
        await LancerAsync(src);
    }

    private async void Demo_Click(object sender, RoutedEventArgs e)
    {
        if (!Dialogues.Confirmer("Essayer la reprise avec un petit jeu de données « comme Winfret » (5 dossiers, 7 tiers, 3 factures) ?\n\n" +
                                 "Ces données arrivent dans votre base de test (codes de tiers commençant par W, dossiers 10500001 à 10500005). " +
                                 "« Réinitialiser les données de test » les enlève.")) return;
        await LancerAsync(Demonstration.Source());
    }

    private async Task LancerAsync(ISourceReprise src)
    {
        if (_ctx is null) return;
        _arret = new CancellationTokenSource();
        BoutonReprendre.IsEnabled = BoutonDemo.IsEnabled = false;
        BoutonArreter.IsEnabled = true;
        Progression.Foreground = (Brush)FindResource("TexteDiscret");
        try
        {
            ResultatReprise? r = null;
            var ok = await Dialogues.EssayerAsync(async () =>
                r = await new ImportWinfret(_ctx.Base).ExecuterAsync(src, new Progress<string>(m => Progression.Text = m), _arret.Token));
            if (r is not null)
            {
                await ChargerExecutionsAsync(r.ExecutionId);
                var ecarts = (GrilleControle.ItemsSource as IEnumerable<LigneControle>)?.Count(l => l.EnEcart) ?? 0;
                Progression.Foreground = (Brush)FindResource(r.Reussie && r.RequetesEnEchec.Count == 0 && ecarts == 0 ? "Succes" : "Danger");
                Progression.Text = !r.Reussie ? r.Erreur ?? "Reprise interrompue."
                    : $"Reprise terminée. {r.Lues.Values.Sum():N0} lignes lues" +
                      (r.RequetesEnEchec.Count > 0 ? $", {r.RequetesEnEchec.Count} requête(s) à adapter (voir les anomalies)" : "") +
                      (ecarts > 0 ? $", {ecarts} écart(s) au contrôle (en rouge)" : ", aucun écart au contrôle") + ".";
                Notifications.Afficher("Reprise Winfret terminée.");
            }
            else if (!ok) Progression.Text = "";
        }
        finally
        {
            BoutonReprendre.IsEnabled = BoutonDemo.IsEnabled = true;
            BoutonArreter.IsEnabled = false;
            _arret.Dispose();
            _arret = null;
        }
    }

    private void Arreter_Click(object sender, RoutedEventArgs e)
    {
        _arret?.Cancel();
        Progression.Text = "Arrêt demandé… (l'étape en cours se termine)";
    }

    private async void RapportExcel_Click(object sender, RoutedEventArgs e)
    {
        if (_depot is null || Executions.SelectedItem is not ChoixExecution ch) { Dialogues.Info("Aucune reprise à présenter."); return; }
        var dlg = new SaveFileDialog { Title = "Enregistrer le rapport de contrôle", Filter = "Classeur Excel (*.xlsx)|*.xlsx",
                                       FileName = $"Contrôle reprise Winfret {ch.E.Debut.ToLocalTime():yyyy-MM-dd HH-mm}.xlsx" };
        if (dlg.ShowDialog() != true) return;
        await Dialogues.EssayerAsync(async () =>
        {
            using var wb = AnalyseWinfret.RapportControle(await _depot.ControleAsync(ch.E.Id), await _depot.AnomaliesAsync(ch.E.Id));
            wb.SaveAs(dlg.FileName);
            Impression.Ouvrir(dlg.FileName);
        });
    }

    // ------------------------------------------------------------------ 3. doublons

    private async void Doublons_Click(object sender, RoutedEventArgs e) => await ChercherDoublonsAsync();

    public async Task ChercherDoublonsAsync()
    {
        if (_depot is null) return;
        await Dialogues.EssayerAsync(async () =>
        {
            TexteDoublons.Text = "Recherche…";
            var groupes = await _depot.GroupesDoublonsAsync();
            var n = 0;
            ListeGroupes.ItemsSource = groupes.Select(g =>
            {
                var nom = "g" + n++;
                // Proposé : le plus complet (SIREN renseigné, adresse), sinon le premier.
                var garde = g.OrderByDescending(t => (string.IsNullOrWhiteSpace(t.Siren) ? 0 : 2) + (string.IsNullOrWhiteSpace(t.Adresse1) ? 0 : 1))
                             .ThenBy(t => t.Code.Length).First();
                var raisons = g.Skip(1).Select(t => DetectionDoublons.Comparer(g[0], t)).Where(d => d is not null)
                               .SelectMany(d => d!.Raisons).Distinct().Select(DetectionDoublons.Libelle);
                return new GroupeDoublons(g.Select(t => new TiersChoix(t, nom, t.Id == garde.Id)).ToList(),
                                          $"{g.Count} tiers : {string.Join(", ", raisons)}");
            }).ToList();
            TexteDoublons.Text = groupes.Count == 0 ? "Aucun doublon probable." : $"{groupes.Count} groupe(s) à examiner.";
        });
    }

    private async void Fusionner_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || (sender as FrameworkElement)?.DataContext is not GroupeDoublons g) return;
        var garde = g.Tiers.FirstOrDefault(t => t.Garder);
        if (garde is null) { Dialogues.Erreur("Cochez le tiers à garder."); return; }
        var autres = g.Tiers.Where(t => t != garde).ToList();
        if (!Dialogues.Confirmer($"Garder {garde.Code} et y rattacher {string.Join(", ", autres.Select(t => t.Code))} ?\n\n" +
                                 "Tous leurs dossiers, factures, règlements et palettes iront sur " + garde.Code + ". " +
                                 "Les autres fiches restent visibles comme « fusionnées »." )) return;
        var ok = await Dialogues.EssayerAsync(async () =>
        {
            var d = new DepotTiers(_ctx.Base);
            foreach (var a in autres) await d.FusionnerAsync(garde.Id, a.Id);
        });
        if (ok) { Notifications.Afficher($"Tiers fusionnés dans {garde.Code}."); await ChercherDoublonsAsync(); }
    }

    private async void PasDoublons_Click(object sender, RoutedEventArgs e)
    {
        if (_depot is null || (sender as FrameworkElement)?.DataContext is not GroupeDoublons g) return;
        if (await Dialogues.EssayerAsync(() => _depot.IgnorerGroupeAsync(g.Tiers.Select(t => t.Id)))) await ChercherDoublonsAsync();
    }

    // ------------------------------------------------------------------ 4. requêtes

    private async void ChoixEntite_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_depot is null || ChoixEntite.SelectedItem is not Entite ent) return;
        ChampsAttendus.Text = $"Champs indispensables : {string.Join(", ", ent.Obligatoires)}.\nAutres champs reconnus : {string.Join(", ", ent.Champs.Except(ent.Obligatoires))}.";
        await Dialogues.EssayerAsync(async () =>
        {
            var adaptee = await _depot.RequeteAdapteeAsync(ent.Code);
            TexteRequete.Text = string.IsNullOrWhiteSpace(adaptee) ? ent.RequeteParDefaut : adaptee;
            EtatRequete.Text = string.IsNullOrWhiteSpace(adaptee) ? "Requête prévue dans le logiciel" : "Requête adaptée";
        });
    }

    private async void EnregistrerRequete_Click(object sender, RoutedEventArgs e)
    {
        if (_depot is null || ChoixEntite.SelectedItem is not Entite ent) return;
        var texte = TexteRequete.Text.Trim() == ent.RequeteParDefaut.Trim() ? null : TexteRequete.Text;
        if (await Dialogues.EssayerAsync(() => _depot.EnregistrerRequeteAsync(ent.Code, texte)))
        {
            EtatRequete.Text = texte is null ? "Requête prévue dans le logiciel" : "Requête adaptée";
            Notifications.Afficher("Requête enregistrée.");
        }
    }

    private void RequeteDefaut_Click(object sender, RoutedEventArgs e)
    {
        if (ChoixEntite.SelectedItem is Entite ent) TexteRequete.Text = ent.RequeteParDefaut;
    }

    private async void EssayerRequete_Click(object sender, RoutedEventArgs e)
    {
        if (ChoixEntite.SelectedItem is not Entite ent || SourceWinfret() is not { } src) return;
        await Dialogues.EssayerAsync(async () =>
        {
            if (GardeLecture.Verifier(TexteRequete.Text) is { } refus) { Dialogues.Erreur("Requête refusée : " + refus); return; }
            var colonnes = await src.ColonnesAsync(ent, TexteRequete.Text);
            var manquants = Entites.Manquants(ent, colonnes);
            var inconnues = colonnes.Where(c => !ent.Champs.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
            Dialogues.Info((manquants.Count == 0 ? "La requête fonctionne." : "Champs indispensables absents : " + string.Join(", ", manquants)) +
                           $"\n\nColonnes lues : {string.Join(", ", colonnes)}" +
                           (inconnues.Count > 0 ? $"\n\nNon reconnues (ignorées) : {string.Join(", ", inconnues)}" : ""));
        });
    }
}
