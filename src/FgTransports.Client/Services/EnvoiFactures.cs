using FgTransports.Domaine.Facturation;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Services;

/// <summary>
/// Envoi des factures par mail : un brouillon Outlook par client, à son e-mail de facturation, avec la ou les factures
/// (PDF Factur-X tel qu'émis). Les CMR signées, si le client les veut, partent dans le même mail
/// ou dans un mail à part à l'e-mail du contact, selon sa fiche.
/// Le mail n'est jamais envoyé tout seul : l'utilisateur clique sur Envoyer.
/// </summary>
public static class EnvoiFactures
{
    public static async Task<string> PdfAsync(Contexte ctx, long factureId, string numero, bool avoir)
        => Impression.EnregistrerOctets($"{(avoir ? "Avoir" : "Facture")} {numero}", await ctx.Facturation.PdfAsync(factureId));

    /// <summary>Visualiser une facture émise (le PDF exact qui a été envoyé au client).</summary>
    public static async Task VisualiserAsync(Contexte ctx, LigneSuiviFacture f)
        => Impression.Ouvrir(await PdfAsync(ctx, f.Id, f.Numero, f.EstAvoir));

    /// <summary>Prépare les brouillons (un par client, plus un pour les CMR s'il les veut à part) et note la date d'envoi des factures.</summary>
    public static async Task<int> PreparerMailsAsync(Contexte ctx, IReadOnlyList<LigneSuiviFacture> factures)
    {
        var imp = new DepotImpressions(ctx.Base);
        var objet = await imp.ParametreAsync("facture.objet_mail", "Facture");
        var texte = await imp.ParametreAsync("facture.texte_mail", "Bonjour,\n\nVeuillez trouver ci-joint notre facture.\n\nCordialement,");
        var objetCmr = await imp.ParametreAsync("facture.objet_mail_cmr", "CMR signées");
        var texteCmr = await imp.ParametreAsync("facture.texte_mail_cmr", "Bonjour,\n\nVeuillez trouver ci-joint les CMR signées.\n\nCordialement,");
        var n = 0;
        foreach (var client in factures.GroupBy(f => f.TiersId))
        {
            var premiere = client.First();
            var plan = PlanEnvoi.Calculer(premiere.EmailFacturation ?? premiere.Email, premiere.EmailContact, premiere.CmrMailSepare);
            var pieces = new List<string>();
            var cmrs = new List<string>();
            foreach (var f in client.OrderBy(f => f.Numero))
            {
                pieces.Add(await PdfAsync(ctx, f.Id, f.Numero, f.EstAvoir));
                if (f.CmrJointes)
                    foreach (var cmr in await ctx.Facturation.CmrSigneesAsync(f.Id))
                        cmrs.Add(await ctx.Documents.CheminAsync(cmr));
            }
            var numeros = string.Join(", ", client.Select(f => f.Numero));
            if (plan.CmrAPart && cmrs.Count > 0)
            {
                Impression.BrouillonOutlook(plan.AdresseFacture, $"{objet} {numeros} — {premiere.TiersNom}", texte, pieces.Distinct());
                Impression.BrouillonOutlook(plan.AdresseCmr, $"{objetCmr} — factures {numeros} — {premiere.TiersNom}", texteCmr, cmrs.Distinct());
                n += 2;
            }
            else
            {
                Impression.BrouillonOutlook(plan.AdresseFacture, $"{objet} {numeros} — {premiere.TiersNom}", texte, pieces.Concat(cmrs).Distinct());
                n++;
            }
            await ctx.Facturation.NoterSuiviAsync(client.Select(f => f.Id).ToList(), "ENVOI");
        }
        return n;
    }
}
