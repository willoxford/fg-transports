using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Services;

/// <summary>
/// Envoi des factures par mail : un brouillon Outlook par client, avec la ou les factures (PDF Factur-X tel qu'émis)
/// et, si demandé, les CMR signées des dossiers. Le mail n'est jamais envoyé tout seul : l'utilisateur clique sur Envoyer.
/// </summary>
public static class EnvoiFactures
{
    public static async Task<string> PdfAsync(Contexte ctx, long factureId, string numero, bool avoir)
        => Impression.EnregistrerOctets($"{(avoir ? "Avoir" : "Facture")} {numero}", await ctx.Facturation.PdfAsync(factureId));

    /// <summary>Visualiser une facture émise (le PDF exact qui a été envoyé au client).</summary>
    public static async Task VisualiserAsync(Contexte ctx, LigneSuiviFacture f)
        => Impression.Ouvrir(await PdfAsync(ctx, f.Id, f.Numero, f.EstAvoir));

    /// <summary>Prépare les brouillons (un par client) et note la date d'envoi des factures.</summary>
    public static async Task<int> PreparerMailsAsync(Contexte ctx, IReadOnlyList<LigneSuiviFacture> factures)
    {
        var imp = new DepotImpressions(ctx.Base);
        var objet = await imp.ParametreAsync("facture.objet_mail", "Facture");
        var texte = await imp.ParametreAsync("facture.texte_mail", "Bonjour,\n\nVeuillez trouver ci-joint notre facture.\n\nCordialement,");
        var n = 0;
        foreach (var client in factures.GroupBy(f => f.TiersId))
        {
            var pieces = new List<string>();
            foreach (var f in client.OrderBy(f => f.Numero))
            {
                pieces.Add(await PdfAsync(ctx, f.Id, f.Numero, f.EstAvoir));
                if (f.CmrJointes)
                    foreach (var cmr in await ctx.Facturation.CmrSigneesAsync(f.Id))
                        pieces.Add(await ctx.Documents.CheminAsync(cmr));
            }
            var premiere = client.First();
            var numeros = string.Join(", ", client.Select(f => f.Numero));
            Impression.BrouillonOutlook(premiere.Email, $"{objet} {numeros} — {premiere.TiersNom}", texte, pieces.Distinct());
            await ctx.Facturation.NoterSuiviAsync(client.Select(f => f.Id).ToList(), "ENVOI");
            n++;
        }
        return n;
    }
}
