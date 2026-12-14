using System.Windows;
using FgTransports.Client.Services;
using FgTransports.Documents;
using FgTransports.Domaine.Facturation;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>
/// Étapes de recouvrement à faire aujourd'hui (réglées dans Paramètres › Étapes de recouvrement), une ligne par client et par étape :
/// lettre PDF, impression ou brouillon Outlook avec la lettre et les factures.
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
        var etapes = Recouvrement.Ordonner(await _ctx.Facturation.EtapesRecouvrementAsync());
        var liste = await _ctx.Facturation.RelancesAsync(DateTime.Today);
        Grille.ItemsSource = liste;
        Explication.Text = $"{liste.Count} relance(s) à faire aujourd'hui. Procédure : "
                           + string.Join(" › ", etapes.Select(e => e.Jours is int j ? $"{e.Libelle} (+{j} j)" : $"{e.Libelle} (à la main)"))
                           + " — réglable dans Paramètres › Étapes de recouvrement. Une étape est notée faite quand vous préparez le mail ou imprimez la lettre.";
    });

    private List<RelanceProposee> Selection()
    {
        var s = Grille.SelectedItems.OfType<RelanceProposee>().ToList();
        if (s.Count == 0) Dialogues.Info("Choisissez une ou plusieurs relances dans la liste.");
        return s;
    }

    private async Task NoterAsync(RelanceProposee r)
        => await _ctx!.Facturation.NoterRecouvrementAsync(r.Factures.Select(f => f.Id).ToList(), r.Etape.Id);

    private async void Visualiser_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var sel = Selection();
        if (sel.Any(r => !r.Etape.AvecLettre)) Dialogues.Info("Certaines étapes choisies n'ont pas de lettre (texte vide dans les paramètres).");
        foreach (var r in sel.Where(r => r.Etape.AvecLettre))
            await Dialogues.EssayerAsync(async () => Impression.Apercu(new GabaritRelance(await _ctx.Facturation.LettreRelanceAsync(r, DateTime.Today))));
    }

    private async void Imprimer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var sel = Selection();
        var n = 0;
        if (sel.Any(r => !r.Etape.AvecLettre)) Dialogues.Info("Certaines étapes choisies n'ont pas de lettre : notez-les avec « Noter comme faite ».");
        foreach (var r in sel.Where(r => r.Etape.AvecLettre))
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
                var pieces = new List<string>();
                if (r.Etape.AvecLettre)
                    pieces.Add(Impression.EnregistrerPdf(new GabaritRelance(await _ctx.Facturation.LettreRelanceAsync(r, DateTime.Today))));
                foreach (var f in r.Factures) pieces.Add(await EnvoiFactures.PdfAsync(_ctx, f.Id, f.Numero, f.EstAvoir));
                var texte = (r.Etape.Texte ?? "") + "\n\nVous trouverez ci-joint "
                            + (r.Etape.AvecLettre ? "notre courrier et les factures concernées" : "les factures concernées") + ".\n\nCordialement,";
                Impression.BrouillonOutlook(r.Email, $"{objet} — {r.Etape.Libelle} — {r.Liste}", "Bonjour,\n\n" + texte, pieces);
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
