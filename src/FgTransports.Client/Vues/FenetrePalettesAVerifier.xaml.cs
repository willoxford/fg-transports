using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using FgTransports.Client.Services;
using FgTransports.Domaine.Securite;
using FgTransports.Donnees;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>
/// Retour de debug n°33 : les lots dont les palettes Europe lues sur la CMR scannée sont douteuses, triés à la main lot
/// par lot. Valider enregistre la grille palettes du dossier et passe au lot suivant.
/// </summary>
public partial class FenetrePalettesAVerifier : Window
{
    private readonly Contexte? _ctx;
    private IReadOnlyList<PalettesAVerifier> _lots = [];

    private FenetrePalettesAVerifier() { InitializeComponent(); }

    public FenetrePalettesAVerifier(Contexte ctx) : this()
    {
        _ctx = ctx;
        Grille.Contexte = ctx;
        BoutonValider.IsEnabled = ctx.Droits.A(Droits.PalettesSaisir);
        Loaded += async (_, _) => await ChargerAsync();
    }

    /// <summary>Ouvre la liste (ou la ramène devant si elle est déjà ouverte).</summary>
    public static void Ouvrir(Contexte ctx, Window? proprietaire)
    {
        var deja = Application.Current.Windows.OfType<FenetrePalettesAVerifier>().FirstOrDefault();
        if (deja is not null) { deja.Activate(); _ = deja.ChargerAsync(); return; }
        new FenetrePalettesAVerifier(ctx) { Owner = proprietaire }.Show();
    }

    private async Task ChargerAsync(long? garder = null)
    {
        if (_ctx is null) return;
        await Dialogues.EssayerAsync(async () =>
        {
            _lots = await _ctx.Palettes.AVerifierAsync();
            Grille.ItemsSource = _lots;
            Resume.Text = _lots.Count == 0 ? "Aucun lot à vérifier." : $"{_lots.Count} lot(s) à vérifier";
            Grille.SelectedItem = _lots.FirstOrDefault(l => l.Id == garder) ?? _lots.FirstOrDefault();
            if (_lots.Count == 0) Afficher(null);
        });
    }

    private PalettesAVerifier? Lot => Grille.SelectedItem as PalettesAVerifier;

    private void Grille_SelectionChanged(object sender, SelectionChangedEventArgs e) => Afficher(Lot);

    private void Afficher(PalettesAVerifier? a)
    {
        Detail.IsEnabled = a is not null;
        TitreDetail.Text = a is null ? "Choisissez un lot" : $"Dossier {a.Numero} — {a.DonneurNom}";
        DouteDetail.Text = a?.Doute ?? "";
        ImageCases.Source = a?.Image is { Length: > 0 } png ? Image(png) : null;
        SansImage.Visibility = a is not null && ImageCases.Source is null ? Visibility.Visible : Visibility.Collapsed;
        // Proposition de la lecture ; à défaut, la grille déjà saisie ; sinon vide (à taper).
        Chargees.Text = Texte(a?.Chargees ?? a?.GrilleChargees);
        Rendues.Text = Texte(a?.Rendues ?? a?.GrilleRendues);
        Livrees.Text = Texte(a?.Livrees ?? a?.GrilleLivrees);
        Recues.Text = Texte(a?.Recues ?? a?.GrilleRecues);
        GrilleExistante.Text = a?.Grille is { } g ? $"Grille déjà saisie : {g}" : "";
        if (a is not null) { Chargees.Focus(); Chargees.SelectAll(); }
    }

    private static string Texte(int? v) => v?.ToString(System.Globalization.CultureInfo.CurrentCulture) ?? "";

    private static BitmapImage Image(byte[] png)
    {
        var i = new BitmapImage();
        i.BeginInit();
        i.CacheOption = BitmapCacheOption.OnLoad;
        i.StreamSource = new MemoryStream(png);
        i.EndInit();
        i.Freeze();
        return i;
    }

    private static int? Lire(TextBox t, string nom)
    {
        var s = t.Text.Trim();
        // Audit n°7 : une case laissée vide n'est pas prise pour 0 (case illisible validée trop vite) : on tape le nombre.
        if (int.TryParse(s, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.CurrentCulture, out var v) && v <= 999) return v;
        Dialogues.Info($"« {nom} » : tapez un nombre entier de palettes (0 si la case est vide).");
        t.Focus(); t.SelectAll();
        return null;
    }

    private async void Valider_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || Lot is not { } a) return;
        if (Lire(Chargees, "Chargées") is not { } c || Lire(Rendues, "Rendues à l'expéditeur") is not { } r
            || Lire(Livrees, "Livrées") is not { } l || Lire(Recues, "Reçues du destinataire") is not { } rc) return;
        var index = _lots.ToList().IndexOf(a);
        if (!await Dialogues.EssayerAsync(() => _ctx.Palettes.ValiderAVerifierAsync(a, c, r, l, rc))) { await ChargerAsync(a.Id); return; }
        Notifications.Afficher($"Palettes du dossier {a.Numero} enregistrées.");
        // Lot suivant : celui qui était juste après dans la liste.
        var suivant = _lots.Skip(index + 1).FirstOrDefault() ?? _lots.Take(index).LastOrDefault();
        await ChargerAsync(suivant?.Id);
    }

    private async void VoirCmr_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || Lot is not { } a) return;
        await Dialogues.EssayerAsync(async () =>
        {
            var docs = new DepotDocuments(_ctx.Base);
            var categorie = await new DepotScansCmr(_ctx.Base).CategorieCmrAsync();
            var liste = await docs.ListerAsync("dossiers", a.DossierId);
            var cmr = liste.Where(d => d.CategorieId == categorie).OrderByDescending(d => d.CreeLe).FirstOrDefault()
                      ?? throw new ErreurMetier($"Aucune CMR signée jointe au dossier {a.Numero}.");
            Impression.Ouvrir(await docs.CopieAOuvrirAsync(cmr));
        });
    }

    private void OuvrirDossier_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || Lot is not { } a) return;
        FenetreDossier.Ouvrir(_ctx, a.DossierId, this, _ => Recharger(a.Id));
    }

    private async void Recharger(long id) => await ChargerAsync(id);

    private async void Actualiser_Click(object sender, RoutedEventArgs e) => await ChargerAsync(Lot?.Id);
}
