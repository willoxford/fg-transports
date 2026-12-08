using System.Windows;
using FgTransports.Client.Services;
using FgTransports.Documents;
using FgTransports.Domaine.Facturation;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>
/// Relances proposées à la date du jour (échéance + 7, 15, 30, 45 jours, paramétrable), une ligne par client et par niveau :
/// lettre PDF (la 4ᵉ est une mise en demeure), impression ou brouillon Outlook avec la lettre et les factures.
/// </summary>
public partial class FenetreRelances : Window
{
    private readonly Contexte? _ctx;

    private FenetreRelances() { InitializeComponent(); }

    public FenetreRelances(Contexte ctx) : this()
    {
        _ctx = ctx;
        Grille.Contexte = ctx;
        Loaded += async (_, _) => await ChargerAsync();
    }

    private async Task ChargerAsync() => await Dialogues.EssayerAsync(async () =>
    {
        if (_ctx is null) return;
        var jours = RegleFacturation.DelaisRelances(await new DepotImpressions(_ctx.Base).ParametreAsync("relance.jours", "7;15;30;45"));
        var liste = await _ctx.Facturation.RelancesAsync(DateTime.Today);
        Grille.ItemsSource = liste;
        Explication.Text = $"{liste.Count} relance(s) à faire aujourd'hui. Une facture non réglée est relancée {string.Join(", ", jours.Select(j => $"+{j}"))} jours après son échéance "
                           + "(réglage « relance.jours » dans Paramètres). Une relance est notée faite quand vous préparez le mail ou imprimez la lettre.";
    });

    private List<RelanceProposee> Selection()
    {
        var s = Grille.SelectedItems.OfType<RelanceProposee>().ToList();
        if (s.Count == 0) Dialogues.Info("Choisissez une ou plusieurs relances dans la liste.");
        return s;
    }

    private async Task NoterAsync(RelanceProposee r)
        => await _ctx!.Facturation.NoterSuiviAsync(r.Factures.Select(f => f.Id).ToList(), $"RELANCE{r.Niveau}");

    private async void Visualiser_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        foreach (var r in Selection())
            await Dialogues.EssayerAsync(async () => Impression.Apercu(new GabaritRelance(await _ctx.Facturation.LettreRelanceAsync(r, DateTime.Today))));
    }

    private async void Imprimer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var sel = Selection();
        var n = 0;
        foreach (var r in sel)
            await Dialogues.EssayerAsync(async () =>
            {
                if (Impression.Imprimer(new GabaritRelance(await _ctx.Facturation.LettreRelanceAsync(r, DateTime.Today)), null) is not null)
                { await NoterAsync(r); n++; }
            });
        if (n > 0) { Notifications.Afficher($"{n} lettre(s) de relance imprimée(s)."); await ChargerAsync(); }
    }

    private async void Mail_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var sel = Selection();
        if (sel.Count == 0) return;
        var imp = new DepotImpressions(_ctx.Base);
        var n = 0;
        await Dialogues.EssayerAsync(async () =>
        {
            var objet = await imp.ParametreAsync("relance.objet_mail", "Relance : facture(s) impayée(s)");
            foreach (var r in sel)
            {
                var lettre = Impression.EnregistrerPdf(new GabaritRelance(await _ctx.Facturation.LettreRelanceAsync(r, DateTime.Today)));
                var pieces = new List<string> { lettre };
                foreach (var f in r.Factures) pieces.Add(await EnvoiFactures.PdfAsync(_ctx, f.Id, f.Numero, f.EstAvoir));
                var texte = (await imp.ParametreAsync($"relance.texte{r.Niveau}")) + "\n\nVous trouverez ci-joint notre courrier et les factures concernées.\n\nCordialement,";
                Impression.BrouillonOutlook(r.Email, $"{objet} — {r.Liste}", "Bonjour,\n\n" + texte, pieces);
                await NoterAsync(r);
                n++;
            }
        });
        if (n > 0) { Notifications.Afficher($"{n} brouillon(s) de relance préparé(s) dans Outlook."); await ChargerAsync(); }
    }

    private async void Noter_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var sel = Selection();
        if (sel.Count == 0 || !Dialogues.Confirmer($"Noter {sel.Count} relance(s) comme faite(s) (par téléphone, courrier…) ?")) return;
        if (await Dialogues.EssayerAsync(async () => { foreach (var r in sel) await NoterAsync(r); }))
            await ChargerAsync();
    }
}
