using System.Windows;
using FgTransports.Client.Services;
using FgTransports.Documents;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>Récapitulatif palettes Europe d'un donneur d'ordre sur une période : aperçu, impression ou brouillon de mail.</summary>
public partial class FenetreRecapPalettes : Window
{
    private readonly Contexte? _ctx;

    private FenetreRecapPalettes() { InitializeComponent(); }

    public FenetreRecapPalettes(Contexte ctx, long? tiersId) : this()
    {
        _ctx = ctx;
        var debut = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        Du.SelectedDate = debut.AddMonths(-1);
        Au.SelectedDate = DateTime.Today;
        Imprimante.ItemsSource = Impression.Imprimantes();
        Imprimante.SelectedItem = Impression.ImprimanteParDefaut();
        Loaded += async (_, _) => await Dialogues.EssayerAsync(async () =>
        {
            var donneurs = await ctx.Gasoil.DonneursOrdreAsync();
            var soldes = (await ctx.Palettes.SoldesAsync()).Select(s => s.TiersId).ToHashSet();
            var liste = donneurs.OrderByDescending(d => soldes.Contains(d.Id)).ThenBy(d => d.Code)
                .Select(d => new ElementTiers(d.Id, d.Code, $"{d.Code} — {d.RaisonSociale}")).ToList();
            Donneur.ItemsSource = liste;
            Donneur.DisplayMemberPath = nameof(ElementTiers.Affichage);
            Donneur.SelectedItem = liste.FirstOrDefault(x => x.Id == tiersId) ?? liste.FirstOrDefault();
        });
    }

    public sealed record ElementTiers(long Id, string Code, string Affichage)
    {
        public override string ToString() => Affichage;
    }

    /// <summary>Le document demandé, ou null si la saisie est incomplète (message affiché).</summary>
    private async Task<(RecapPalettesDoc Doc, string? Email, long TiersId)?> PreparerAsync()
    {
        if (_ctx is null) return null;
        if (Donneur.SelectedItem is not ElementTiers t) { Dialogues.Info("Choisissez le donneur d'ordre."); return null; }
        if (Du.SelectedDate is not { } du || Au.SelectedDate is not { } au || au < du) { Dialogues.Info("Indiquez une période valide."); return null; }
        (RecapPalettesDoc, string?)? r = null;
        if (!await Dialogues.EssayerAsync(async () => r = await _ctx.Palettes.RecapAsync(t.Id, du, au))) return null;
        return (r!.Value.Item1, r.Value.Item2, t.Id);
    }

    private async void Visualiser_Click(object sender, RoutedEventArgs e)
    {
        if (await PreparerAsync() is not { } p) return;
        if (await Dialogues.EssayerAsync(() => { Impression.Apercu(new GabaritRecapPalettes(p.Doc)); return Task.CompletedTask; }))
            await Noter(p.TiersId, "APERCU");
    }

    private async void Imprimer_Click(object sender, RoutedEventArgs e)
    {
        if (await PreparerAsync() is not { } p) return;
        string? imp = null;
        if (await Dialogues.EssayerAsync(() => { imp = Impression.Imprimer(new GabaritRecapPalettes(p.Doc), Imprimante.SelectedItem as string); return Task.CompletedTask; }) && imp is not null)
        {
            await Noter(p.TiersId, "IMPRESSION", imp);
            Notifications.Afficher("Récapitulatif envoyé à l'imprimante.");
        }
    }

    private async void Mail_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || await PreparerAsync() is not { } p) return;
        var imp = new DepotImpressions(_ctx.Base);
        await Dialogues.EssayerAsync(async () =>
        {
            var pdf = Impression.EnregistrerPdf(new GabaritRecapPalettes(p.Doc));
            var objet = await imp.ParametreAsync("palettes.objet_recap", "Récapitulatif palettes Europe");
            var texte = await imp.ParametreAsync("palettes.texte_recap", "Bonjour,\n\nVeuillez trouver ci-joint le récapitulatif de vos palettes Europe.\n\nCordialement,");
            Impression.BrouillonOutlook(p.Email, $"{objet} — {p.Doc.Du:dd/MM/yyyy} au {p.Doc.Au:dd/MM/yyyy}", texte, [pdf]);
            await imp.NoterAsync("tiers", p.TiersId, "RECAP_PALETTES", "MAIL", destinataire: p.Email);
        });
    }

    private async Task Noter(long tiersId, string mode, string? imprimante = null)
    {
        if (_ctx is null) return;
        try { await new DepotImpressions(_ctx.Base).NoterAsync("tiers", tiersId, "RECAP_PALETTES", mode, imprimante, 1); } catch { /* l'historique ne bloque pas */ }
    }
}
