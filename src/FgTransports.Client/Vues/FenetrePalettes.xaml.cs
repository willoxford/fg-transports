using System.Windows;
using System.Windows.Controls;
using FgTransports.Client.Services;
using FgTransports.Domaine.Securite;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>
/// Grille palettes Europe : ce qui s'est passé à l'enlèvement et à la livraison (lu sur la CMR signée),
/// ou une régularisation sans dossier (palettes rendues plus tard, par exemple).
/// </summary>
public partial class FenetrePalettes : Window
{
    private readonly Contexte? _ctx;
    private readonly MouvementPalettes _m = new();
    private int _soldeAvant;

    private FenetrePalettes() { InitializeComponent(); }

    private FenetrePalettes(Contexte ctx, MouvementPalettes m, string titre, string? donneur, int soldeAvant) : this()
    {
        _ctx = ctx;
        _m = m;
        _soldeAvant = soldeAvant;
        Titre.Text = titre;
        Donneur.Text = donneur ?? "(à choisir)";
        Date.SelectedDate = m.DateMouvement;
        Chargees.Text = m.Id == 0 && m.Chargees == 0 ? "" : $"{m.Chargees}";
        Rendues.Text = m.Id == 0 && m.Rendues == 0 ? "" : $"{m.Rendues}";
        Livrees.Text = m.Id == 0 && m.Livrees == 0 ? "" : $"{m.Livrees}";
        Recues.Text = m.Id == 0 && m.Recues == 0 ? "" : $"{m.Recues}";
        Commentaire.Text = m.Commentaire;
        BoutonSupprimer.Visibility = m.Id != 0 ? Visibility.Visible : Visibility.Collapsed;
        BoutonDonneur.Visibility = m.DossierId is null && m.Id == 0 ? Visibility.Visible : Visibility.Collapsed;
        Explication.Text = m.DossierId is null
            ? "Régularisation sans dossier : par exemple des palettes rendues plus tard au donneur d'ordre (« Rendues »), ou reprises chez lui (« Chargées »)."
            : "Recopiez ce qui est écrit sur la CMR signée. Le solde avec le donneur d'ordre = chargées − rendues à l'expéditeur.";
        if (!ctx.Droits.A(Droits.PalettesSaisir))
        {
            foreach (var t in new Control[] { Chargees, Rendues, Livrees, Recues, Commentaire, Date, BoutonSupprimer, BoutonDonneur }) t.IsEnabled = false;
            Explication.Text += "\nVous pouvez consulter ces palettes mais pas les modifier (droit « Saisir les palettes Europe »).";
        }
        Loaded += (_, _) => { Chargees.Focus(); Chargees.SelectAll(); MettreAJourSolde(); };
    }

    /// <summary>Ouvre la grille d'un dossier. Renvoie vrai si quelque chose a été enregistré.</summary>
    public static async Task<bool> DossierAsync(Contexte ctx, long dossierId, string numero, Window? proprietaire, int? nombreConsignees = null)
    {
        MouvementPalettes? m = null; long? donneurId = null; string? donneur = null; var solde = 0;
        if (!await Dialogues.EssayerAsync(async () =>
            {
                m = await ctx.Palettes.DuDossierAsync(dossierId);
                var d = await ctx.Dossiers.LireAsync(dossierId) ?? throw new Donnees.ErreurMetier("Ce dossier n'existe plus.");
                donneurId = d.DonneurOrdreId;
                if (donneurId is { } id)
                {
                    var t = await ctx.Tiers.LireAsync(id);
                    donneur = t is null ? null : $"{t.Code} — {t.RaisonSociale}";
                    solde = await ctx.Palettes.SoldeAsync(id) - (m?.Solde ?? 0);
                }
                m ??= new MouvementPalettes
                {
                    DossierId = dossierId,
                    DateMouvement = d.LivreLe?.ToLocalTime().Date ?? DateTime.Today,
                    Chargees = nombreConsignees ?? d.PalettesNombre ?? 0,
                    Livrees = nombreConsignees ?? d.PalettesNombre ?? 0
                };
            })) return false;
        if (donneurId is null)
        {
            Dialogues.Info("Ce dossier n'a pas de donneur d'ordre : indiquez-le d'abord, puis saisissez les palettes.");
            return false;
        }
        var f = new FenetrePalettes(ctx, m!, $"Palettes Europe du dossier {numero}", donneur, solde) { Owner = proprietaire };
        return f.ShowDialog() == true;
    }

    /// <summary>Régularisation (ou modification d'un mouvement existant sans dossier).</summary>
    public static async Task<bool> RegularisationAsync(Contexte ctx, Window? proprietaire, long? tiersId, MouvementPalettes? existant = null)
    {
        var m = existant ?? new MouvementPalettes { TiersId = tiersId ?? 0 };
        string? donneur = null; var solde = 0;
        if (m.TiersId != 0 && !await Dialogues.EssayerAsync(async () =>
            {
                var t = await ctx.Tiers.LireAsync(m.TiersId);
                donneur = t is null ? null : $"{t.Code} — {t.RaisonSociale}";
                solde = await ctx.Palettes.SoldeAsync(m.TiersId) - (m.Id != 0 ? m.Solde : 0);
            })) return false;
        var f = new FenetrePalettes(ctx, m, "Régularisation de palettes Europe", donneur, solde) { Owner = proprietaire };
        return f.ShowDialog() == true;
    }

    private static int Lire(TextBox t) => int.TryParse(t.Text.Trim(), out var v) ? v : 0;

    private bool Valides()
    {
        foreach (var t in new[] { Chargees, Rendues, Livrees, Recues })
            if (t.Text.Trim() != "" && (!int.TryParse(t.Text.Trim(), out var v) || v < 0)) return false;
        return true;
    }

    private void Nombre_Changed(object sender, TextChangedEventArgs e) => MettreAJourSolde();

    private void MettreAJourSolde()
    {
        if (TexteSolde is null) return;
        if (!Valides()) { TexteSolde.Text = "Saisissez des nombres entiers positifs."; return; }
        var ici = Lire(Chargees) - Lire(Rendues);
        var apres = _soldeAvant + ici;
        string Phrase(int s) => s switch { > 0 => $"nous lui devons {s} palette(s)", < 0 => $"il nous doit {-s} palette(s)", _ => "soldé" };
        TexteSolde.Text = (_m.DossierId is null ? "Cette régularisation" : "Ce dossier") + $" : {ici:+#;-#;0}.  Solde du donneur d'ordre après enregistrement : {apres} ({Phrase(apres)})."
            + (Lire(Livrees) != Lire(Recues) && _m.DossierId is not null ? $"\nAttention : {Lire(Livrees)} livrée(s) mais {Lire(Recues)} reçue(s) du destinataire." : "");
    }

    private async void ChoisirDonneur_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var t = FenetreChoixTiers.Choisir(_ctx, this, "Donneur d'ordre", "Choisissez le donneur d'ordre concerné par la régularisation.", RoleTiers.DonneurOrdre);
        if (t is null) return;
        _m.TiersId = t.Id;
        Donneur.Text = $"{t.Code} — {t.RaisonSociale}";
        await Dialogues.EssayerAsync(async () => _soldeAvant = await _ctx.Palettes.SoldeAsync(t.Id));
        MettreAJourSolde();
    }

    private async void Enregistrer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        if (!Valides()) { Dialogues.Info("Saisissez des nombres entiers positifs (ou laissez vide pour 0)."); return; }
        _m.DateMouvement = Date.SelectedDate ?? DateTime.Today;
        _m.Chargees = Lire(Chargees); _m.Rendues = Lire(Rendues); _m.Livrees = Lire(Livrees); _m.Recues = Lire(Recues);
        _m.Commentaire = string.IsNullOrWhiteSpace(Commentaire.Text) ? null : Commentaire.Text.Trim();
        if (await Dialogues.EssayerAsync(() => _ctx.Palettes.EnregistrerAsync(_m)))
        {
            Notifications.Afficher("Palettes Europe enregistrées.");
            DialogResult = true;
        }
    }

    private async void Supprimer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || !Dialogues.Confirmer("Supprimer cette saisie de palettes Europe ? Le solde du donneur d'ordre sera recalculé.")) return;
        if (await Dialogues.EssayerAsync(() => _ctx.Palettes.SupprimerAsync(_m))) DialogResult = true;
    }
}
