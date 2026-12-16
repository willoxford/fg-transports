using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using FgTransports.Client.Services;
using FgTransports.Documents;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>Un document proposé à l'impression, avec ses réglages.</summary>
public sealed class LigneDocument
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public bool Imprimer { get; set; }
    public bool Visualiser { get; set; }
    public bool Mail { get; set; }
    public string? Destinataire { get; set; }
    public int Exemplaires { get; set; } = 1;
    public string? Imprimante { get; set; }
    public string? DerniereUtilisation { get; set; }
}

/// <summary>
/// Gestion des impressions d'un groupage ou d'un dossier (comme dans Winfret) : documents à imprimer, visualiser ou envoyer.
/// </summary>
public partial class FenetreImpressions : Window
{
    private readonly Contexte? _ctx;
    private readonly string _objetType = "";
    private readonly long _objetId;
    private readonly List<LigneDocument> _lignes = [];

    private FenetreImpressions() { InitializeComponent(); }

    private FenetreImpressions(Contexte ctx, string objetType, long objetId, string titre) : this()
    {
        _ctx = ctx;
        _objetType = objetType;
        _objetId = objetId;
        Titre.Text = titre;
        Title = "Impressions — " + titre;
        ColonneImprimante.ItemsSource = Impression.Imprimantes();
        Loaded += async (_, _) => await ChargerAsync();
    }

    public static void Groupage(Contexte ctx, long groupageId, string numero, Window? proprietaire)
        => new FenetreImpressions(ctx, "groupages", groupageId, $"Groupage {numero}") { Owner = proprietaire }.Show();

    public static void Dossier(Contexte ctx, long dossierId, string numero, Window? proprietaire)
        => new FenetreImpressions(ctx, "dossiers", dossierId, $"Dossier {numero}") { Owner = proprietaire }.Show();

    private string ClePreferences => $"impressions.{_objetType}";

    private async Task ChargerAsync()
    {
        if (_ctx is null) return;
        var defaut = Impression.ImprimanteParDefaut();
        var cmrExemplaires = int.TryParse(await new DepotImpressions(_ctx.Base).ParametreAsync("cmr.exemplaires", "1"), out var n) ? n : 1;
        var docs = _objetType == "groupages"
            ? new[] { ("MANIFESTE", "Manifeste de groupage"), ("CMR", "CMR de tous les lots"), ("ETIQUETTES", "Étiquettes de tous les lots") }
            : new[] { ("CMR", "CMR"), ("ETIQUETTES", "Étiquettes (une par colis)"), ("CONFIRMATION", "Confirmation d'affrètement") };
        Dictionary<string, LigneDocument> memo = new();
        try
        {
            var json = await _ctx.Systeme.LirePreferenceAsync(ClePreferences);
            if (json is not null) memo = JsonSerializer.Deserialize<List<LigneDocument>>(json)!.ToDictionary(l => l.Code);
        }
        catch { }
        var historique = await new DepotImpressions(_ctx.Base).HistoriqueAsync(_objetType, _objetId);
        // Retour de test n°21 : pour un dossier, le mail part au contact du donneur d'ordre (la confirmation
        // d'affrètement, elle, va au sous-traitant) ; pour un groupage, aucun destinataire n'est proposé.
        string? email = null, emailDonneur = null;
        if (_objetType == "dossiers")
        {
            try { email = (await new DepotImpressions(_ctx.Base).ConfirmationAsync(_objetId)).Email; } catch { }
            try { emailDonneur = await new DepotImpressions(_ctx.Base).EmailDonneurOrdreAsync(_objetId); } catch { }
        }
        foreach (var (code, libelle) in docs)
        {
            var m = memo.GetValueOrDefault(code);
            var dernier = historique.FirstOrDefault(h => h.Document == code);
            _lignes.Add(new LigneDocument
            {
                Code = code,
                Libelle = libelle,
                Imprimer = m?.Imprimer ?? (code is "MANIFESTE" or "CMR"),
                Visualiser = m?.Visualiser ?? false,
                Mail = code == "CONFIRMATION" && email is not null,
                Destinataire = code == "CONFIRMATION" ? email : emailDonneur,
                Exemplaires = m?.Exemplaires ?? (code == "CMR" ? cmrExemplaires : 1),
                Imprimante = m?.Imprimante ?? defaut,
                DerniereUtilisation = dernier is null ? "" : $"{dernier.CreeLeLocal:dd/MM HH:mm} ({dernier.Par})",
            });
        }
        Grille.ItemsSource = _lignes;
    }

    private async Task<IGabarit> GabaritAsync(string code)
    {
        var imp = new DepotImpressions(_ctx!.Base);
        var dossiers = _objetType == "groupages" ? await imp.DossiersDuGroupageAsync(_objetId) : [_objetId];
        return code switch
        {
            "MANIFESTE" => new GabaritManifeste(await imp.ManifesteAsync(_objetId)),
            "CMR" => new Recueil("CMR " + Titre.Text, await Task.WhenAll(dossiers.Select(async d => (IGabarit)new GabaritCmr(await imp.CmrAsync(d))))),
            "ETIQUETTES" => await EtiquettesAsync(imp, dossiers),
            "CONFIRMATION" => new GabaritConfirmation((await imp.ConfirmationAsync(_objetId)).Doc),
            _ => throw new InvalidOperationException(code),
        };
    }

    private async Task<IGabarit> EtiquettesAsync(DepotImpressions imp, IReadOnlyList<long> dossiers)
    {
        var format = await imp.FormatsAsync();
        return new Recueil("Étiquettes " + Titre.Text, (await imp.EtiquettesAsync(dossiers)).Select(e => (IGabarit)new GabaritEtiquette(e, format)));
    }

    private async void Valider_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        Grille.CommitEdit(DataGridEditingUnit.Row, true);
        BoutonValider.IsEnabled = false;
        var faits = 0;
        try
        {
            foreach (var l in _lignes.Where(l => l.Imprimer || l.Visualiser || l.Mail))
            {
                var ok = await Dialogues.EssayerAsync(async () =>
                {
                    var g = await GabaritAsync(l.Code);
                    var imp = new DepotImpressions(_ctx.Base);
                    if (l.Visualiser) { Impression.Apercu(g); await imp.NoterAsync(_objetType, _objetId, l.Code, "APERCU"); }
                    if (l.Imprimer)
                    {
                        var utilisee = Impression.Imprimer(g, l.Imprimante, l.Exemplaires);
                        if (utilisee is not null) { l.Imprimante = utilisee; await imp.NoterAsync(_objetType, _objetId, l.Code, "IMPRESSION", utilisee, l.Exemplaires); }
                    }
                    if (l.Mail)
                    {
                        var pdf = Impression.EnregistrerPdf(g);
                        var (objet, texte) = l.Code == "CONFIRMATION"
                            ? await imp.MailConfirmationAsync(Titre.Text.Replace("Dossier ", ""))
                            : (g.Titre, $"Bonjour,\n\nVeuillez trouver ci-joint : {g.Titre}.\n\nCordialement,\n{_ctx.Session.NomComplet}\nTransports Mazzariol");
                        Impression.BrouillonOutlook(l.Destinataire, objet, texte, [pdf]);
                        await imp.NoterAsync(_objetType, _objetId, l.Code, "MAIL", destinataire: l.Destinataire);
                    }
                });
                if (ok) faits++;
            }
            await _ctx.Systeme.EcrirePreferenceAsync(ClePreferences, JsonSerializer.Serialize(_lignes.Where(l => l.Code != "CONFIRMATION")));
            var demandes = _lignes.Count(l => l.Imprimer || l.Visualiser || l.Mail);
            Notifications.Afficher(demandes == 0 ? "Rien à faire : cochez Imprimer, Visualiser ou Mail." : $"{faits} document(s) traité(s).");
            // Retour de test n°23 : une fois tout fait sans erreur, la fenêtre se ferme d'elle-même.
            if (demandes > 0 && faits == demandes) { Close(); return; }
        }
        finally { BoutonValider.IsEnabled = true; }
    }

    private async void Historique_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var h = await new DepotImpressions(_ctx.Base).HistoriqueAsync(_objetType, _objetId);
        Dialogues.Info(h.Count == 0 ? "Aucune impression pour l'instant." :
            "Historique des impressions\n\n" + string.Join("\n", h.Take(40).Select(x =>
                $"{x.CreeLeLocal:dd/MM/yyyy HH:mm}  {x.Document,-12} {x.Mode,-10} {x.Par}  {x.Imprimante}{(x.Exemplaires > 1 ? $" ×{x.Exemplaires}" : "")}{x.Destinataire}")));
    }
}
