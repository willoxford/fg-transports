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
    public sealed class TiersChoix(EmpreinteTiers t, string groupe, bool garder, ActiviteTiers activite) : INotifyPropertyChanged
    {
        public long Id => t.Id;
        public string Code => t.Code;
        public string Groupe => groupe;
        public string Description => string.Join(" — ", new[] { t.RaisonSociale, t.Adresse1, $"{t.CodePostal} {t.Ville}".Trim(),
            string.IsNullOrWhiteSpace(t.Siren) ? null : "SIREN " + t.Siren }.Where(x => !string.IsNullOrWhiteSpace(x)));
        public string Activite => activite.Dossiers == 0 ? "aucun dossier"
            : $"{activite.Dossiers:N0} dossier(s), dernier le {activite.DernierDossier:dd/MM/yyyy}";
        private bool _garder = garder;
        public bool Garder { get => _garder; set { _garder = value; PropertyChanged?.Invoke(this, new(nameof(Garder))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public sealed class GroupeDoublons(IReadOnlyList<TiersChoix> tiers, string explication, CertitudeDoublon certitude, string libelleCertitude)
        : INotifyPropertyChanged
    {
        public IReadOnlyList<TiersChoix> Tiers => tiers;
        public string Explication => explication;
        public CertitudeDoublon Certitude => certitude;
        public string LibelleCertitude => libelleCertitude;
        public bool TresProbable => certitude == CertitudeDoublon.TresProbable;
        public bool AVerifier => certitude == CertitudeDoublon.AVerifier;
        private bool _aFusionner = certitude == CertitudeDoublon.TresProbable;
        /// <summary>Coché d'office pour les groupes très probables : « Fusionner les groupes cochés » les traite d'un coup.</summary>
        public bool AFusionner { get => _aFusionner; set { _aFusionner = value; PropertyChanged?.Invoke(this, new(nameof(AFusionner))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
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
            Dialogues.Erreur("Ce bouton lit directement la base Winfret : il faut d'abord la connexion à Winfret (onglet 1).\n\n" +
                             "Sans cette connexion, utilisez le bouton « Reprendre l'historique depuis les exports Excel de Winfret » " +
                             "et choisissez vos fichiers « exporte.xls ».");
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
        var dlg = new SaveFileDialog
        {
            Title = "Enregistrer l'analyse de Winfret",
            Filter = "Classeur Excel (*.xlsx)|*.xlsx",
            FileName = $"Analyse Winfret {DateTime.Now:yyyy-MM-dd}.xlsx"
        };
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

    private async void Exports_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Choisir les exports Winfret : liste des tiers et/ou liste des dossiers (vous pouvez en choisir plusieurs)",
            Filter = "Exports Winfret (*.xls;*.xlsx;*.csv)|*.xls;*.xlsx;*.csv|Tous les fichiers (*.*)|*.*",
            Multiselect = true,
        };
        if (dlg.ShowDialog() != true || dlg.FileNames.Length == 0) return;
        var src = new SourceExportWinfret(dlg.FileNames);
        ResumeExport? r = null;
        Progression.Foreground = (Brush)FindResource("TexteDiscret");
        Progression.Text = "Lecture des fichiers…";
        BoutonExports.IsEnabled = false;
        try
        {
            if (!await Dialogues.EssayerAsync(async () => r = await src.AnalyserAsync())) { Progression.Text = ""; return; }
        }
        finally { BoutonExports.IsEnabled = true; }
        Progression.Text = "";
        if (r is null) return;
        var tiers = r.Tiers == 0 ? "" :
            $"Tiers : {r.Tiers:N0} fiches" + (r.TiersEnDouble > 0 ? $" ({r.TiersEnDouble:N0} code(s) en double : repris une seule fois)" : "") + ". " +
            (r.TotalTiersWinfret is null ? "" : r.TiersConformes
                ? "Le nombre donné par Winfret en bas du fichier correspond.\n"
                : $"ATTENTION : Winfret annonce {r.TotalTiersWinfret:N0} tiers en bas du fichier, {r.Tiers + r.TiersEnDouble:N0} ont été lus.\n") +
            (r.ColonnesTiersAbsentes.Count == 0 ? "" :
                $"Colonnes absentes du fichier (ces informations des fiches ne seront pas changées) : {string.Join(", ", r.ColonnesTiersAbsentes)}.\n") +
            "Les doublons se traitent ensuite avec « Doublons » (rien n'est fusionné tout seul).\n\n";
        if (r.Lignes == 0 && r.Tiers > 0)
        {
            if (!Dialogues.Confirmer(
                    $"{r.Fichiers} fichier(s) lu(s).\n\n{tiers}" +
                    "Lancer la reprise des tiers ?\n\n" +
                    "Le fichier est seulement lu. Un tiers déjà repris est mis à jour avec la fiche de Winfret, sans rien doubler. " +
                    "Les tiers bloqués dans Winfret arrivent bloqués, avec leur remarque comme motif. Cela peut durer quelques minutes.",
                    "Reprise des tiers Winfret")) return;
            await LancerAsync(src);
            return;
        }
        var periode = r.PremiereDate is { } p1 && r.DerniereDate is { } p2 ? $"du {p1:dd/MM/yyyy} au {p2:dd/MM/yyyy}" : "";
        var controle = r.TotalDossiersWinfret is null
            ? "Aucune ligne de total Winfret trouvée en bas des fichiers : le contrôle se fera sur les lignes lues."
            : r.TotauxConformes
                ? "Les totaux de Winfret (en bas de chaque fichier) correspondent exactement à ce qui a été lu."
                : $"ATTENTION : les totaux de Winfret ({r.TotalDossiersWinfret:N0} dossiers, {r.TotalCaWinfret:N2} €) ne correspondent pas à ce qui a été lu " +
                  $"({r.Lignes:N0} lignes, {r.CaToutesLignes:N2} €). Un fichier est peut-être coupé.";
        if (!Dialogues.Confirmer(
                $"{r.Fichiers} fichier(s) lu(s) : {tiers}{r.Dossiers:N0} dossiers {periode}, chiffre d'affaires {r.ChiffreAffaires:N2} € HT." +
                (r.EnDouble > 0 ? $"\n{r.EnDouble:N0} dossier(s) présent(s) dans deux fichiers : repris une seule fois." : "") +
                (r.SansNumero > 0 ? $"\n{r.SansNumero:N0} ligne(s) sans numéro de dossier : ignorée(s)." : "") +
                $"\n\n{controle}\n\n" +
                "Lancer la reprise de cet historique ?\n\n" +
                "Les fichiers sont seulement lus. Un dossier ou un tiers qui existe déjà dans FG Transports n'est jamais écrasé. " +
                "Les dossiers anciens sont considérés comme déjà facturés dans Winfret : ils n'arrivent pas dans « À facturer ». " +
                "Relancer la reprise met à jour sans rien doubler. Cela peut durer plusieurs minutes.",
                "Reprise de l'historique Winfret")) return;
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
        BoutonReprendre.IsEnabled = BoutonDemo.IsEnabled = BoutonExports.IsEnabled = false;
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
            BoutonReprendre.IsEnabled = BoutonDemo.IsEnabled = BoutonExports.IsEnabled = true;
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
        var dlg = new SaveFileDialog
        {
            Title = "Enregistrer le rapport de contrôle",
            Filter = "Classeur Excel (*.xlsx)|*.xlsx",
            FileName = $"Contrôle reprise Winfret {ch.E.Debut.ToLocalTime():yyyy-MM-dd HH-mm}.xlsx"
        };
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

    private List<GroupeDoublons> _groupes = [];

    public async Task ChercherDoublonsAsync()
    {
        if (_depot is null) return;
        await Dialogues.EssayerAsync(async () =>
        {
            TexteDoublons.Text = "Recherche…";
            var groupes = await _depot.GroupesDoublonsClassesAsync();
            var n = 0;
            _groupes = groupes.Select(g =>
            {
                var nom = "g" + n++;
                return new GroupeDoublons(
                    g.Tiers.Select(t => new TiersChoix(t, nom, t.Id == g.Garde.Id, g.Activites[t.Id])).ToList(),
                    $"{g.Tiers.Count} tiers : {string.Join(", ", g.Raisons.Select(DetectionDoublons.Libelle))}",
                    g.Certitude, g.LibelleCertitude);
            }).ToList();
            foreach (var g in _groupes) g.PropertyChanged += (_, _) => CompterCoches();
            ListeGroupes.ItemsSource = _groupes;
            CompterCoches();
        });
    }

    private void CompterCoches()
    {
        var coches = _groupes.Count(g => g.AFusionner);
        TexteDoublons.Text = _groupes.Count == 0 ? "Aucun doublon probable."
            : $"{_groupes.Count} groupe(s), du plus sûr au moins sûr : {_groupes.Count(g => g.TresProbable)} très probable(s), " +
              $"{_groupes.Count(g => g.AVerifier)} à vérifier. {coches} coché(s) pour la fusion.";
        BoutonFusionCoches.IsEnabled = coches > 0;
        BoutonFusionCoches.Content = $"Fusionner les groupes cochés ({coches})";
    }

    private static async Task FusionnerGroupeAsync(DepotTiers d, GroupeDoublons g)
    {
        var garde = g.Tiers.First(t => t.Garder);
        await d.FusionnerGroupeAsync(garde.Id, [.. g.Tiers.Where(t => t != garde).Select(t => t.Id)]);
    }

    private async void Fusionner_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || (sender as FrameworkElement)?.DataContext is not GroupeDoublons g) return;
        var garde = g.Tiers.FirstOrDefault(t => t.Garder);
        if (garde is null) { Dialogues.Erreur("Cochez le tiers à garder."); return; }
        var autres = g.Tiers.Where(t => t != garde).ToList();
        var bloquees = await new DepotTiers(_ctx.Base).CodesBloquesAsync([.. g.Tiers.Select(t => t.Id)]);
        if (!Dialogues.Confirmer(FenetreFusion.AvertissementBloquees(bloquees, garde.Code) +
                                 $"Garder {garde.Code} et y rattacher {string.Join(", ", autres.Select(t => t.Code))} ?\n\n" +
                                 "Tous leurs dossiers, factures, règlements et palettes iront sur " + garde.Code + ". " +
                                 "Les autres fiches restent visibles comme « fusionnées ».")) return;
        var ok = await Dialogues.EssayerAsync(() => FusionnerGroupeAsync(new DepotTiers(_ctx.Base), g));
        if (ok) { Notifications.Afficher($"Tiers fusionnés dans {garde.Code}."); await ChercherDoublonsAsync(); }
    }

    private async void FusionnerCoches_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var coches = _groupes.Where(g => g.AFusionner).ToList();
        if (coches.Count == 0) return;
        var bloquees = await new DepotTiers(_ctx.Base).CodesBloquesAsync([.. coches.SelectMany(g => g.Tiers).Select(t => t.Id)]);
        var avertissement = bloquees.Count == 0 ? ""
            : $"⚠ ATTENTION : fusion avec des fiches bloquées ({string.Join(", ", bloquees.Take(10))}{(bloquees.Count > 10 ? $"… {bloquees.Count} en tout" : "")}).\n" +
              "Dans leur groupe, la fiche gardée sera bloquée (plus de nouvelle commande tant que la Compta ou le Secrétariat ne l'aura pas débloquée).\n\n";
        if (!Dialogues.Confirmer(avertissement + $"Fusionner les {coches.Count} groupe(s) cochés ?\n\n" +
                                 "Dans chaque groupe, la fiche cochée (en premier) est gardée : les dossiers, factures, règlements et palettes " +
                                 "des autres lui sont rattachés. Les autres fiches restent visibles comme « fusionnées ».\n\n" +
                                 "Seuls les groupes « très probables » sont cochés d'office ; les groupes « à vérifier » se cochent un par un.")) return;
        var faits = 0;
        var d = new DepotTiers(_ctx.Base);
        BoutonFusionCoches.IsEnabled = false;
        // Un groupe qui échoue n'arrête pas les autres : on dit à la fin lesquels n'ont pas été fusionnés et pourquoi.
        var echecs = new List<string>();
        foreach (var g in coches)
        {
            try { await FusionnerGroupeAsync(d, g); faits++; }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                echecs.Add($"• {string.Join(", ", g.Tiers.Select(t => t.Code))} : {ex.Message}");
            }
            TexteDoublons.Text = $"Fusion en cours : {faits + echecs.Count} / {coches.Count}…";
        }
        if (echecs.Count > 0)
            Dialogues.Erreur($"{echecs.Count} groupe(s) n'ont pas été fusionnés (rien n'a changé pour eux) :\n\n"
                             + string.Join("\n", echecs.Take(15)) + (echecs.Count > 15 ? $"\n… et {echecs.Count - 15} autre(s)." : ""));
        Notifications.Afficher($"{faits} groupe(s) de tiers fusionné(s).");
        await ChercherDoublonsAsync();
    }

    /// <summary>Coche tous les groupes sauf ceux « à vérifier », qui se regardent un par un.</summary>
    private void ToutCocher_Click(object sender, RoutedEventArgs e) { foreach (var g in _groupes.Where(g => !g.AVerifier)) g.AFusionner = true; }

    private void ToutDecocher_Click(object sender, RoutedEventArgs e) { foreach (var g in _groupes) g.AFusionner = false; }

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
