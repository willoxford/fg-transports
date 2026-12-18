using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using FgTransports.Client.Services;
using FgTransports.Domaine.Dossiers;
using FgTransports.Domaine.Securite;
using FgTransports.Donnees.Depots;
using FgTransports.Scans;

namespace FgTransports.Client.Vues;

/// <summary>
/// Range les CMR d'un scan : chaque page est lue (code-barres, numéro en haut de page, lecture de caractères de Windows),
/// rapprochée d'un dossier, puis jointe comme CMR signée. Tout se fait sur le PC.
/// </summary>
public partial class FenetreScanCmr : Window
{
    public sealed class PageCmr : INotifyPropertyChanged
    {
        public required string Fichier { get; init; }
        public required int Page { get; init; }
        public required string CheminPage { get; init; }
        private string? _numero;
        public string? Numero { get => _numero; set { _numero = value?.Trim(); Changer(nameof(Numero)); } }
        public long? DossierId { get; set; }
        private string? _client, _statut, _etat, _detail;
        public string? Client { get => _client; set { _client = value; Changer(nameof(Client)); } }
        public string? Statut { get => _statut; set { _statut = value; Changer(nameof(Statut)); } }
        public string? Etat { get => _etat; set { _etat = value; Changer(nameof(Etat)); } }
        public string? Detail { get => _detail; set { _detail = value; Changer(nameof(Detail)); } }
        public bool Rangee { get; set; }
        /// <summary>Retour de debug n°32 : signature absente en case 22 ou 24 (vide : rien à redire).</summary>
        public string Anomalie { get; set; } = "";
        /// <summary>Rangée quand même après vérification à l'œil (« Ranger quand même »).</summary>
        public bool Forcee { get; set; }
        /// <summary>Retour de debug n°33 : cases Palettes Europe lues (null : CMR d'un autre modèle) et image du bandeau.</summary>
        public CasePaletteLue[]? Palettes { get; set; }
        public byte[]? ImagePalettes { get; set; }
        public bool EnAnomalie => DossierId is not null && !Rangee && Anomalie.Length > 0 && !Forcee;
        public bool ARanger => DossierId is not null && !Rangee && (Anomalie.Length == 0 || Forcee);
        public event PropertyChangedEventHandler? PropertyChanged;
        private void Changer(string p) => PropertyChanged?.Invoke(this, new(p));
    }

    private readonly Contexte? _ctx;
    private readonly List<PageCmr> _pages = [];
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "FG-CMR", Guid.NewGuid().ToString("N"));

    private FenetreScanCmr() { InitializeComponent(); }

    public FenetreScanCmr(Contexte ctx) : this()
    {
        _ctx = ctx;
        Grille.Contexte = ctx;
        Grille.ItemsSource = _pages;
        Closed += (_, _) => { try { Directory.Delete(_temp, true); } catch { } };
    }

    private async void Choisir_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var dlg = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "Scan des CMR", Filter = "PDF|*.pdf" };
        if (dlg.ShowDialog(this) != true) return;
        IsEnabled = false;
        try { await Dialogues.EssayerAsync(() => LireAsync(dlg.FileNames)); }
        finally { IsEnabled = true; Grille.Items.Refresh(); MettreAJourResume(); }
    }

    private async Task LireAsync(IReadOnlyList<string> fichiers)
    {
        var scans = new DepotScansCmr(_ctx!.Base);
        var seuil = SignaturesCmr.LireSeuil(await scans.SeuilSignatureAsync());
        Directory.CreateDirectory(_temp);
        var illisibles = new List<string>();
        try
        {
            foreach (var fichier in fichiers)
            {
                // SEC-030 : un fichier énorme ou abîmé ne bloque pas le poste ; il est signalé avec les illisibles.
                if (LimitesFichiers.ControlerTaille(Path.GetFileName(fichier), new FileInfo(fichier).Length, LimitesFichiers.ScanPdfOctets) is { } tropGros)
                {
                    illisibles.Add(tropGros);
                    continue;
                }
                var pdf = await File.ReadAllBytesAsync(fichier);
                var n = await Task.Run(() => LectureScans.NombrePages(pdf));
                if (LimitesFichiers.ControlerPages(Path.GetFileName(fichier), n) is { } tropDePages)
                {
                    illisibles.Add(tropDePages);
                    continue;
                }
                for (var i = 0; i < n; i++)
                {
                    Resume.Text = $"Lecture de {Path.GetFileName(fichier)} : page {i + 1} / {n}…";
                    var index = i;
                    // Audit n°7 : une page abîmée n'arrête pas la lecture des suivantes ; elle est signalée à la fin.
                    try
                    {
                        var lue = await Task.Run(() => LectureScans.Lire(pdf, index, seuil));
                        var lecture = new LecturePage(lue.CodesBarres, lue.TexteHaut);
                        var existantsLus = await scans.ExistantsAsync(lue.CodesBarres.SelectMany(RapprochementCmr.Candidats)
                            .Concat(RapprochementCmr.Candidats(lue.TexteHaut)).Distinct().ToList());
                        var r = RapprochementCmr.Rapprocher(lecture, _ => existantsLus);
                        if (r.Etat == EtatRapprochement.Inconnu)
                        {
                            // Ni code-barres ni texte : on lit l'image du haut de la page.
                            var png = await Task.Run(() => LectureScans.ImageHautPng(pdf, index));
                            var ocr = await LectureCaracteres.LireAsync(png);
                            if (!string.IsNullOrWhiteSpace(ocr))
                            {
                                var candidats = RapprochementCmr.Candidats(ocr);
                                var existants = await scans.ExistantsAsync(candidats);
                                r = RapprochementCmr.Rapprocher(lecture with { TexteOcr = ocr }, _ => existants);
                            }
                        }
                        // Audit n°7 : nom unique (deux scans au même nom choisis dans la même fenêtre ne s'écrasent pas).
                        var chemin = Path.Combine(_temp, $"{Path.GetFileNameWithoutExtension(fichier)} - page {i + 1} - {Guid.NewGuid():N}.pdf");
                        await File.WriteAllBytesAsync(chemin, await Task.Run(() => LectureScans.ExtrairePage(pdf, index)));
                        var page = new PageCmr
                        {
                            Fichier = Path.GetFileName(fichier),
                            Page = i + 1,
                            CheminPage = chemin,
                            Numero = r.Numero,
                            Palettes = lue.Palettes,
                            ImagePalettes = lue.ImagePalettes
                        };
                        page.Detail = r.Explication;
                        // Les deux signatures (cases 22 et 24) sont obligatoires. Une page qui n'est pas une CMR imprimée par FG :
                        // on ne sait pas où sont ses cases, elle est à vérifier à l'œil.
                        page.Anomalie = lue.Signatures?.Anomalie ?? "signatures non contrôlées (CMR d'un autre modèle) : vérifiez à l'œil";
                        _pages.Add(page);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        illisibles.Add($"{Path.GetFileName(fichier)}, page {i + 1} : {ex.Message}");
                    }
                }
            }
        }
        finally { await CompleterAsync(_pages.Where(p => !p.Rangee).ToList()); }
        if (illisibles.Count > 0)
            Dialogues.Info($"{illisibles.Count} page(s) n'ont pas pu être lues : rescannez-les ou rangez-les à la main.\n\n"
                           + string.Join("\n", illisibles.Take(15)));
    }

    /// <summary>Client, statut et état de chaque page d'après son numéro de dossier.</summary>
    private async Task CompleterAsync(IReadOnlyList<PageCmr> pages)
    {
        var dossiers = await new DepotScansCmr(_ctx!.Base).DossiersAsync(pages.Select(p => p.Numero).OfType<string>().Distinct().ToList());
        foreach (var p in pages)
        {
            if (p.Numero is { } num && dossiers.TryGetValue(num, out var d) && !d.Archive)
            {
                p.DossierId = d.Id; p.Client = d.Client; p.Statut = d.Statut;
                p.Etat = p.EnAnomalie ? "Anomalie" : "À ranger";
                var alertes = new List<string>();
                if (p.EnAnomalie) alertes.Add(p.Anomalie);
                if (d.DejaUneCmr) alertes.Add("ce dossier a déjà une CMR signée");
                if (d.Facture) alertes.Add("dossier déjà facturé");
                if (alertes.Count > 0) p.Detail = string.Join(" ; ", alertes);
            }
            else
            {
                p.DossierId = null; p.Client = null; p.Statut = null;
                p.Etat = "À ranger à la main";
                // Retour de debug n°37 : un dossier archivé n'apparaît plus nulle part ; sa CMR n'y est pas rangée.
                if (p.Numero is not null)
                    p.Detail = dossiers.TryGetValue(p.Numero, out var archive) && archive.Archive
                        ? $"le dossier {p.Numero} est archivé : la CMR n'y est pas rangée"
                        : $"le dossier {p.Numero} n'existe pas";
            }
        }
    }

    private async void Grille_CellEditEnding(object? sender, DataGridCellEditEndingEventArgs e)
    {
        if (e.EditAction != DataGridEditAction.Commit || e.Row.Item is not PageCmr p || p.Rangee) return;
        if (e.EditingElement is TextBox t) p.Numero = t.Text;
        p.Detail = "numéro tapé à la main";
        await Dialogues.EssayerAsync(() => CompleterAsync([p]));
        MettreAJourResume();
    }

    private async void Ranger_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var aRanger = _pages.Where(p => p.ARanger).ToList();
        var anomalies = _pages.Where(p => p.EnAnomalie).ToList();
        if (aRanger.Count == 0 && anomalies.Count == 0) return;
        if (!Dialogues.Confirmer($"Joindre {aRanger.Count} CMR à leur dossier ?\n\nChaque dossier passe LIVRÉ et arrive dans « À facturer »."
                                 + (anomalies.Count > 0 ? $"\n\n{anomalies.Count} CMR en anomalie (signature manquante) ne sont pas rangées : "
                                                          + "leur lot reste « en attente de CMR » avec l'anomalie affichée." : "")))
            return;
        var depot = new DepotScansCmr(_ctx.Base);
        var faites = 0;
        var palettesLues = 0;
        var palettesAVerifier = 0;
        IsEnabled = false;
        try
        {
            // Retour de debug n°32 : l'anomalie est notée sur le lot, visible dans « En attente de CMR ».
            foreach (var p in anomalies)
                if (await Dialogues.EssayerAsync(() => depot.NoterAnomalieAsync(p.DossierId!.Value, p.Anomalie)))
                    p.Etat = "Anomalie notée";
            foreach (var p in aRanger)
            {
                // Le fichier joint porte le numéro du dossier : on le retrouve facilement dans les pièces jointes.
                var nom = Path.Combine(Path.GetDirectoryName(p.CheminPage)!, $"CMR {p.Numero} ({p.Fichier} p{p.Page}).pdf");
                File.Copy(p.CheminPage, nom, overwrite: true);   // toujours la page de cette ligne, jamais une ancienne copie
                if (await Dialogues.EssayerAsync(() => depot.JoindreAsync(p.DossierId!.Value, nom)))
                {
                    p.Rangee = true; p.Etat = "Rangée"; p.Statut = "LIVRÉ"; faites++;
                    // Retour de debug n°33 : les palettes Europe des 4 cases remplissent la grille du dossier, ou partent
                    // dans « Palettes à vérifier » au moindre doute.
                    string? resultat = null;
                    if (await Dialogues.EssayerAsync(async () => resultat = await RangerPalettesAsync(p)))
                    {
                        if (resultat == "ENREGISTRE") { palettesLues++; p.Detail = "palettes lues sur la CMR"; }
                        else if (resultat == "A_VERIFIER") { palettesAVerifier++; p.Detail = "palettes à vérifier"; }
                    }
                    else p.Detail = "palettes non enregistrées : saisissez-les dans le dossier (onglet Palettes)";
                }
            }
        }
        finally { IsEnabled = true; MettreAJourResume(); }
        Notifications.Afficher($"{faites} CMR rangée(s) dans leur dossier."
                               + (anomalies.Count > 0 ? $" {anomalies.Count} en anomalie, laissée(s) en attente de CMR." : "")
                               + (palettesLues > 0 ? $" Palettes lues : {palettesLues}." : ""));
        Grille.Items.Refresh();
        if (palettesAVerifier > 0)
        {
            if (_ctx.Droits.A(Droits.PalettesSaisir))
            {
                if (Dialogues.Confirmer($"{palettesAVerifier} CMR ont des palettes Europe à vérifier (rature, écriture difficile, nombre différent…).\n\nLes vérifier maintenant ?"))
                    FenetrePalettesAVerifier.Ouvrir(_ctx, this);
            }
            else Dialogues.Info($"{palettesAVerifier} CMR ont des palettes Europe à vérifier : elles sont dans « Palettes à vérifier » (écran Palettes Europe).");
        }
    }

    /// <summary>Décide les palettes de la page rangée (comparées à ce que FG a imprimé) et les enregistre.</summary>
    private async Task<string> RangerPalettesAsync(PageCmr p)
    {
        var palettes = _ctx!.Palettes;
        if (p.Palettes is null) return await palettes.DepuisCmrAsync(p.DossierId!.Value, null, false, null, null);
        var imprimees = await palettes.ImprimeesAsync(p.DossierId!.Value);
        var l = PalettesCmr.Decider(p.Palettes, imprimees);
        return await palettes.DepuisCmrAsync(p.DossierId!.Value, l.Cases.Select(c => c.Valeur).ToArray(), l.Sure, l.Doutes, p.ImagePalettes);
    }

    /// <summary>Après avoir regardé la page : la signature est bien là (lecture trompée par un scan pâle, etc.).</summary>
    private void Forcer_Click(object sender, RoutedEventArgs e)
    {
        var choisies = Grille.SelectedItems.OfType<PageCmr>().Where(p => p.EnAnomalie).ToList();
        if (choisies.Count == 0) { Dialogues.Info("Sélectionnez une ou plusieurs pages en anomalie, après les avoir regardées (« Voir la page »)."); return; }
        if (!Dialogues.Confirmer($"Vous avez vérifié à l'œil les signatures des cases 22 et 24 de {choisies.Count} page(s) ?\n\nElles seront rangées comme les autres.")) return;
        foreach (var p in choisies) { p.Forcee = true; p.Etat = "À ranger"; p.Detail = "signatures vérifiées à l'œil"; }
        Grille.Items.Refresh();
        MettreAJourResume();
    }

    private void Grille_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => Voir_Click(sender, e);

    private void Voir_Click(object sender, RoutedEventArgs e)
    {
        if (Grille.SelectedItem is PageCmr p) Impression.Ouvrir(p.CheminPage);
    }

    private void MettreAJourResume()
    {
        var aRanger = _pages.Count(p => p.ARanger);
        var main = _pages.Count(p => p.DossierId is null && !p.Rangee);
        var anomalies = _pages.Count(p => p.EnAnomalie);
        Resume.Text = _pages.Count == 0 ? "" :
            $"{_pages.Count} page(s) : {_pages.Count(p => p.Rangee)} rangée(s), {aRanger} reconnue(s) prête(s) à ranger, "
            + $"{anomalies} en anomalie, {main} à ranger à la main.";
        BoutonRanger.IsEnabled = aRanger + anomalies > 0 && _ctx?.Droits.A(Droits.DossiersModifier) == true;
        BoutonRanger.Content = $"Ranger les CMR reconnues ({aRanger})";
        BoutonForcer.IsEnabled = anomalies > 0 && _ctx?.Droits.A(Droits.DossiersModifier) == true;
    }
}
