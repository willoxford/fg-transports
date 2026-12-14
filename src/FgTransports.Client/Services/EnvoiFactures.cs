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

    /// <summary>Un brouillon prévu : destinataire, objet, texte et pièces jointes.</summary>
    public sealed record MailPrevu(string? Destinataire, string Objet, string Texte, IReadOnlyList<string> Pieces);

    /// <summary>Ce qui sera préparé, avec le bilan montré avant (idée reprise de l'outil « Envoi CMR » de Ludovic).</summary>
    public sealed record PlanMails(IReadOnlyList<MailPrevu> Mails, IReadOnlyList<long> Factures, int Clients, int Cmr,
        IReadOnlyList<string> Problemes)
    {
        public string Bilan =>
            $"{Factures.Count} facture(s) pour {Clients} client(s), {Cmr} CMR signée(s) jointe(s), {Mails.Count} mail(s) à préparer."
            + (Problemes.Count == 0 ? "" : "\n\nÀ vérifier :\n• " + string.Join("\n• ", Problemes.Take(20))
                                           + (Problemes.Count > 20 ? $"\n… et {Problemes.Count - 20} autre(s)" : ""));
    }

    /// <summary>
    /// Prépare les brouillons Outlook (un par client, plus un pour les CMR s'il les veut à part ; découpés en
    /// « (1/2) », « (2/2) » au-delà de la taille maximale), après un bilan. Note la date d'envoi des factures.
    /// Renvoie le nombre de brouillons (0 si l'utilisateur renonce).
    /// </summary>
    public static async Task<int> PreparerMailsAsync(Contexte ctx, IReadOnlyList<LigneSuiviFacture> factures)
    {
        var plan = await PlanifierAsync(ctx, factures);
        if (plan.Mails.Count == 0) { Dialogues.Info("Aucun mail à préparer."); return 0; }
        if (!Dialogues.Confirmer(plan.Bilan + "\n\nPréparer les brouillons dans Outlook ?", "Bilan avant l'envoi")) return 0;
        foreach (var m in plan.Mails) Impression.BrouillonOutlook(m.Destinataire, m.Objet, m.Texte, m.Pieces);
        await ctx.Facturation.NoterSuiviAsync(plan.Factures, "ENVOI");
        return plan.Mails.Count;
    }

    public static async Task<PlanMails> PlanifierAsync(Contexte ctx, IReadOnlyList<LigneSuiviFacture> factures)
    {
        var imp = new DepotImpressions(ctx.Base);
        var objet = await imp.ParametreAsync("facture.objet_mail", "Facture");
        var texte = await imp.ParametreAsync("facture.texte_mail", "Bonjour,\n\nVeuillez trouver ci-joint notre facture.\n\nCordialement,");
        var objetCmr = await imp.ParametreAsync("facture.objet_mail_cmr", "CMR signées");
        var texteCmr = await imp.ParametreAsync("facture.texte_mail_cmr", "Bonjour,\n\nVeuillez trouver ci-joint les CMR signées.\n\nCordialement,");
        var limite = decimal.TryParse((await imp.ParametreAsync("facture.taille_max_mail_mo", "15")).Replace(',', '.'),
            System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var mo)
            ? RepartitionMails.Octets(mo) : RepartitionMails.Octets(RepartitionMails.TailleMaxMoParDefaut);

        var mails = new List<MailPrevu>();
        var problemes = new List<string>();
        var nbCmr = 0;
        foreach (var client in factures.GroupBy(f => f.TiersId))
        {
            var premiere = client.First();
            var plan = PlanEnvoi.Calculer(premiere.EmailFacturation ?? premiere.Email, premiere.EmailContact, premiere.CmrMailSepare);
            if (string.IsNullOrWhiteSpace(plan.AdresseFacture)) problemes.Add($"{premiere.TiersNom} : pas d'e-mail de facturation sur la fiche");
            var piecesFactures = new List<PiecesFacture>();
            var piecesCmr = new List<PiecesFacture>();
            foreach (var f in client.OrderBy(f => f.Numero))
            {
                var pdf = await PdfAsync(ctx, f.Id, f.Numero, f.EstAvoir);
                var cmrs = new List<PieceMail>();
                if (f.CmrJointes)
                {
                    foreach (var cmr in await ctx.Facturation.CmrSigneesAsync(f.Id))
                    {
                        var chemin = await ctx.Documents.CheminAsync(cmr);
                        cmrs.Add(new PieceMail(chemin, Taille(chemin)));
                    }
                    var sans = await ctx.Facturation.DossiersSansCmrAsync(f.Id);
                    if (sans.Count > 0) problemes.Add($"Facture {f.Numero} ({premiere.TiersNom}) : CMR manquante pour {string.Join(", ", sans)}");
                }
                cmrs = cmrs.DistinctBy(c => c.Chemin).ToList();
                nbCmr += cmrs.Count;
                var piece = new PieceMail(pdf, Taille(pdf));
                if (plan.CmrAPart)
                {
                    piecesFactures.Add(new PiecesFacture(f.Numero, [piece]));
                    if (cmrs.Count > 0) piecesCmr.Add(new PiecesFacture(f.Numero, cmrs));
                }
                else piecesFactures.Add(new PiecesFacture(f.Numero, [piece, .. cmrs]));
            }
            Ajouter(mails, plan.AdresseFacture, RepartitionMails.Repartir(piecesFactures, limite),
                numeros => $"{objet} {numeros} — {premiere.TiersNom}", texte);
            if (piecesCmr.Count > 0)
                Ajouter(mails, plan.AdresseCmr, RepartitionMails.Repartir(piecesCmr, limite),
                    numeros => $"{objetCmr} — factures {numeros} — {premiere.TiersNom}", texteCmr);
        }
        return new PlanMails(mails, factures.Select(f => f.Id).Distinct().ToList(), factures.Select(f => f.TiersId).Distinct().Count(), nbCmr, problemes);
    }

    private static void Ajouter(List<MailPrevu> mails, string? a, IReadOnlyList<LotMail> lots, Func<string, string> objet, string texte)
    {
        for (var i = 0; i < lots.Count; i++)
            mails.Add(new MailPrevu(a, RepartitionMails.Objet(objet(string.Join(", ", lots[i].Factures)), i + 1, lots.Count), texte,
                lots[i].Pieces.Select(p => p.Chemin).Distinct().ToList()));
    }

    private static long Taille(string chemin)
    {
        try { return new System.IO.FileInfo(chemin).Length; } catch { return 0; }
    }
}
