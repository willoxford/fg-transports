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
        public bool ARanger => DossierId is not null && !Rangee;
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
        Directory.CreateDirectory(_temp);
        foreach (var fichier in fichiers)
        {
            var pdf = await File.ReadAllBytesAsync(fichier);
            var n = await Task.Run(() => LectureScans.NombrePages(pdf));
            for (var i = 0; i < n; i++)
            {
                Resume.Text = $"Lecture de {Path.GetFileName(fichier)} : page {i + 1} / {n}…";
                var index = i;
                var lue = await Task.Run(() => LectureScans.Lire(pdf, index));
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
                var chemin = Path.Combine(_temp, $"{Path.GetFileNameWithoutExtension(fichier)} - page {i + 1}.pdf");
                await File.WriteAllBytesAsync(chemin, await Task.Run(() => LectureScans.ExtrairePage(pdf, index)));
                var page = new PageCmr { Fichier = Path.GetFileName(fichier), Page = i + 1, CheminPage = chemin, Numero = r.Numero };
                page.Detail = r.Explication;
                _pages.Add(page);
            }
        }
        await CompleterAsync(_pages.Where(p => !p.Rangee).ToList());
    }

    /// <summary>Client, statut et état de chaque page d'après son numéro de dossier.</summary>
    private async Task CompleterAsync(IReadOnlyList<PageCmr> pages)
    {
        var dossiers = await new DepotScansCmr(_ctx!.Base).DossiersAsync(pages.Select(p => p.Numero).OfType<string>().Distinct().ToList());
        foreach (var p in pages)
        {
            if (p.Numero is { } num && dossiers.TryGetValue(num, out var d))
            {
                p.DossierId = d.Id; p.Client = d.Client; p.Statut = d.Statut;
                p.Etat = "À ranger";
                var alertes = new List<string>();
                if (d.DejaUneCmr) alertes.Add("ce dossier a déjà une CMR signée");
                if (d.Facture) alertes.Add("dossier déjà facturé");
                if (alertes.Count > 0) p.Detail = string.Join(" ; ", alertes);
            }
            else
            {
                p.DossierId = null; p.Client = null; p.Statut = null;
                p.Etat = "À ranger à la main";
                if (p.Numero is not null) p.Detail = $"le dossier {p.Numero} n'existe pas";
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
        if (aRanger.Count == 0) return;
        if (!Dialogues.Confirmer($"Joindre {aRanger.Count} CMR à leur dossier ?\n\nChaque dossier passe LIVRÉ et arrive dans « À facturer »."))
            return;
        var depot = new DepotScansCmr(_ctx.Base);
        var faites = 0;
        IsEnabled = false;
        try
        {
            foreach (var p in aRanger)
            {
                // Le fichier joint porte le numéro du dossier : on le retrouve facilement dans les pièces jointes.
                var nom = Path.Combine(Path.GetDirectoryName(p.CheminPage)!, $"CMR {p.Numero} ({p.Fichier} p{p.Page}).pdf");
                if (!File.Exists(nom)) File.Copy(p.CheminPage, nom);
                if (await Dialogues.EssayerAsync(() => depot.JoindreAsync(p.DossierId!.Value, nom)))
                {
                    p.Rangee = true; p.Etat = "Rangée"; p.Statut = "LIVRÉ"; faites++;
                }
            }
        }
        finally { IsEnabled = true; MettreAJourResume(); }
        Notifications.Afficher($"{faites} CMR rangée(s) dans leur dossier.");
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
        Resume.Text = _pages.Count == 0 ? "" :
            $"{_pages.Count} page(s) : {_pages.Count(p => p.Rangee)} rangée(s), {aRanger} reconnue(s) prête(s) à ranger, {main} à ranger à la main.";
        BoutonRanger.IsEnabled = aRanger > 0 && _ctx?.Droits.A(Droits.DossiersModifier) == true;
        BoutonRanger.Content = $"Ranger les CMR reconnues ({aRanger})";
    }
}
