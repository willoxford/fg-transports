using System.Globalization;

namespace FgTransports.Documents;

public sealed record LigneFactureDoc(string? Dossier, string? Detail, string? ArticleCode, string Libelle, decimal Quantite,
    decimal PrixUnitaire, decimal MontantHt, decimal TauxTva);

public sealed record TvaFactureDoc(decimal Taux, decimal Base, decimal Montant);

public sealed record ClientFactureDoc(string Code, AdresseDoc Adresse, string? Siren, string? Tva, string? ReferenceLibelle);

/// <summary>Facture ou avoir tel qu'émis (données figées en base).</summary>
public sealed record FactureDoc(
    string Numero, bool Avoir, DateTime DateFacture, DateTime DateEcheance, ClientFactureDoc Client,
    IReadOnlyList<LigneFactureDoc> Lignes, IReadOnlyList<TvaFactureDoc> Tva, decimal TotalHt, decimal TotalTva, decimal TotalTtc,
    string RegimeTva, string? MentionTva, string? Conditions, string? FactureOrigine, DateTime? DateFactureOrigine, string? Motif,
    SocieteDoc Societe, string? Iban, string? Bic, bool Apercu = false, string? Reglement = null, string? CodePaiement = null)
{
    public string Titre => Avoir ? "AVOIR" : "FACTURE";
    /// <summary>Phrase de règlement imprimée (mode de règlement du client) ; à défaut, le virement sur notre IBAN.</summary>
    public string? ReglementImprime => Reglement ?? Reglements.Virement(Iban, Bic);
    /// <summary>Code Factur-X du moyen de paiement ; à défaut, virement SEPA (58) si notre IBAN est connu.</summary>
    public string? CodePaiementFacturX => CodePaiement ?? (string.IsNullOrWhiteSpace(Iban) ? null : "58");
    public string Echeance => DateEcheance <= DateFacture ? "À réception de facture" : DateEcheance.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("fr-FR"));
}

/// <summary>Facture / avoir : A4 portrait. Lignes regroupées par dossier, récapitulatif de TVA, mentions légales.
/// Version 1.47.0 (maquettes validées par Ludovic) : « Net à payer » mis en évidence, totaux alignés en colonnes,
/// adresse du client placée pour l'enveloppe à fenêtre.</summary>
public sealed class GabaritFacture(FactureDoc d) : IGabarit
{
    public string Titre => $"{(d.Avoir ? "Avoir" : "Facture")} {d.Numero}";

    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
    private static string M(decimal v) => v.ToString("N2", Fr);

    /// <summary>Une ligne imprimée : soit un titre de dossier, soit une ligne d'article.</summary>
    private sealed record Imprimee(string? Dossier, string? Detail, LigneFactureDoc? Ligne);

    private static readonly string[] Entetes = ["Désignation", "Qté", "P.U. HT", "Montant HT", "TVA"];
    private static readonly double[] Xs = [10, 120, 138, 163, 186];
    private static readonly double[] Ls = [110, 18, 25, 23, 14];

    public void Dessiner(ITraceur t)
    {
        var lignes = new List<Imprimee>();
        foreach (var g in d.Lignes.GroupBy(l => l.Dossier))
        {
            if (g.Key is not null) lignes.Add(new Imprimee(g.Key, g.First().Detail, null));
            lignes.AddRange(g.Select(l => new Imprimee(null, null, l)));
        }
        const double hautLigne = 5;
        const double debut = 107, fin = 226, debutSuite = 30;   // la place des totaux reste libre en bas de chaque page
        var pages = new List<List<Imprimee>>();
        var courante = new List<Imprimee>();
        var y = debut;
        foreach (var l in lignes)
        {
            if (y + hautLigne > fin) { pages.Add(courante); courante = []; y = debutSuite; }
            courante.Add(l); y += hautLigne;
        }
        pages.Add(courante);

        for (var p = 0; p < pages.Count; p++)
        {
            t.NouvellePage(210, 297);
            if (d.Apercu) t.Texte(20, 140, 170, 20, "APERÇU — NON ÉMIS", Police.Sans(36, true), Alignement.Centre, "#E5E7EB");
            y = p == 0 ? debut : debutSuite;
            if (p == 0) EnTete(t);
            else t.Texte(10, 12, 190, 6, $"{d.Titre} N° {d.Numero} du {d.DateFacture:dd/MM/yyyy} — suite", Police.Sans(10, true));

            for (var i = 0; i < Entetes.Length; i++)
                Habillage.CaseEntete(t, Xs[i], y - 8, Ls[i], 7, Entetes[i], i == 0 ? Alignement.Gauche : Alignement.Droite);
            foreach (var l in pages[p])
            {
                if (l.Ligne is null)
                {
                    t.Cadre(10, y, 190, hautLigne, trait: null, remplissage: "#F6F6F6");
                    t.Texte(11, y + 0.6, 32, 4, $"Dossier {l.Dossier}", Police.Sans(8, true));
                    t.Texte(43, y + 0.6, 156, 4, l.Detail, Police.Sans(8));
                }
                else
                {
                    var x = l.Ligne;
                    t.Texte(15, y + 0.6, 104, 4, $"{x.ArticleCode} {x.Libelle}".Trim(), Police.Sans(8));
                    t.Texte(Xs[1] + 1, y + 0.6, Ls[1] - 2, 4, x.Quantite.ToString("0.###", Fr), Police.Sans(8), Alignement.Droite);
                    t.Texte(Xs[2] + 1, y + 0.6, Ls[2] - 2, 4, M(x.PrixUnitaire), Police.Sans(8), Alignement.Droite);
                    t.Texte(Xs[3] + 1, y + 0.6, Ls[3] - 2, 4, M(x.MontantHt), Police.Sans(8), Alignement.Droite);
                    t.Texte(Xs[4] + 1, y + 0.6, Ls[4] - 2, 4, x.TauxTva.ToString("0.##", Fr) + " %", Police.Sans(8), Alignement.Droite);
                }
                y += hautLigne;
            }
            t.Ligne(10, y + 0.5, 200, y + 0.5, 0.25);
            if (p == pages.Count - 1) Totaux(t, y + 5);
            t.Texte(10, 283, 190, 8, d.Societe.PiedDePage, Police.Sans(6.8), Alignement.Centre);
            t.Texte(167, 291, 33, 4, $"Page {p + 1} / {pages.Count}", Police.Sans(6.8), Alignement.Droite);
        }
    }

    private void EnTete(ITraceur t)
    {
        var refs = $"N° {d.Numero}   |   Date : {d.DateFacture:dd/MM/yyyy}";
        if (!d.Avoir) refs += $"   |   Échéance : {d.Echeance}";
        else if (d.FactureOrigine is not null)
            refs += $"   |   Sur facture N° {d.FactureOrigine}{(d.DateFactureOrigine is { } o ? $" du {o:dd/MM/yyyy}" : "")}";
        Habillage.EnTete(t, d.Societe, d.Titre, refs);
        Habillage.Coordonnees(t, d.Societe);

        t.Texte(112, 43, 88, 4.5, $"Client : {d.Client.Code}", Police.Sans(9, true));
        t.Texte(112, 48.5, 88, 26, Fmt.Adresse(d.Client.Adresse), Police.Sans(10));
        var ids = new List<string>();
        if (!string.IsNullOrWhiteSpace(d.Client.Siren)) ids.Add($"SIREN client : {d.Client.Siren}");
        if (!string.IsNullOrWhiteSpace(d.Client.Tva)) ids.Add($"N° TVA client : {d.Client.Tva}");
        t.Texte(112, 76, 88, 8, string.Join("   ", ids), Police.Sans(7.5));
        if (d.Avoir && d.Motif is not null) t.Texte(10, 70, 95, 12, $"Motif : {d.Motif}", Police.Sans(9, true));
        t.Texte(10, 88, 190, 4.5, "Prestations de transport routier de marchandises (date de prestation : date d'enlèvement de chaque dossier). Montants en euros.", Police.Sans(8.5));
    }

    private void Totaux(ITraceur t, double y)
    {
        // Récapitulatif de TVA (à gauche)
        Habillage.CaseEntete(t, 10, y, 25, 6.5, "Taux TVA");
        Habillage.CaseEntete(t, 35, y, 32, 6.5, "Base HT", Alignement.Droite);
        Habillage.CaseEntete(t, 67, y, 32, 6.5, "Montant TVA", Alignement.Droite);
        var yt = y + 6.5;
        foreach (var v in d.Tva)
        {
            t.Cadre(10, yt, 25, 5.5); t.Cadre(35, yt, 32, 5.5); t.Cadre(67, yt, 32, 5.5);
            t.Texte(11, yt + 0.8, 23, 4, v.Taux.ToString("0.##", Fr) + " %", Police.Sans(8));
            t.Texte(36, yt + 0.8, 30, 4, M(v.Base), Police.Sans(8), Alignement.Droite);
            t.Texte(68, yt + 0.8, 30, 4, M(v.Montant), Police.Sans(8), Alignement.Droite);
            yt += 5.5;
        }
        // Totaux (à droite) : libellés et montants alignés en colonnes, net à payer encadré.
        t.Texte(118, y + 0.5, 40, 4.5, "Total HT", Police.Sans(9.5));
        t.Texte(160, y + 0.5, 38, 4.5, M(d.TotalHt), Police.Sans(9.5), Alignement.Droite);
        t.Texte(118, y + 6, 40, 4.5, "Total TVA", Police.Sans(9.5));
        t.Texte(160, y + 6, 38, 4.5, M(d.TotalTva), Police.Sans(9.5), Alignement.Droite);
        t.Cadre(115, y + 12, 85, 13, remplissage: Habillage.Gris);
        t.Texte(118, y + 15.5, 45, 6, d.Avoir ? "Total TTC (avoir)" : "Net à payer TTC", Police.Sans(12, true));
        t.Texte(150, y + 14.8, 47, 7, M(d.TotalTtc) + " €", Police.Sans(14, true), Alignement.Droite);
        y = Math.Max(yt, y + 25) + 5;
        if (!string.IsNullOrWhiteSpace(d.MentionTva)) { t.Texte(10, y, 190, 8, d.MentionTva, Police.Sans(8.5, true)); y += 6; }
        if (!d.Avoir && !string.IsNullOrWhiteSpace(d.Conditions)) { t.Texte(10, y, 190, 12, d.Conditions, Police.Sans(8)); y += 11; }
        if (!d.Avoir && !string.IsNullOrWhiteSpace(d.ReglementImprime))
            t.Texte(10, y, 190, 5, d.ReglementImprime, Police.Sans(9, true));
    }
}

internal static class Reglements
{
    public static string? Virement(string? iban, string? bic)
        => string.IsNullOrWhiteSpace(iban) ? null : $"Règlement par virement — IBAN : {iban}{(string.IsNullOrWhiteSpace(bic) ? "" : "   BIC : " + bic)}";
}

/// <summary>Une facture qui reste due, citée dans une lettre de relance.</summary>
public sealed record LigneRelanceDoc(string Numero, DateTime Date, DateTime Echeance, decimal Ttc, decimal Reste);

/// <summary>Lettre d'une étape de recouvrement (relance, mise en demeure…) : nom et objet réglés dans les paramètres.</summary>
public sealed record RelanceDoc(string Etape, string? Objet, ClientFactureDoc Client, DateTime Date, string Texte, IReadOnlyList<LigneRelanceDoc> Factures,
    string? Conditions, SocieteDoc Societe, string? Iban, string? Bic, string? Reglement = null)
{
    public decimal Total => Factures.Sum(f => f.Reste);
    public string? ReglementImprime => Reglement ?? Reglements.Virement(Iban, Bic);
}

/// <summary>Lettre de relance : A4 portrait. Version 1.47.0 (maquettes validées par Ludovic) : total dû mis en évidence.</summary>
public sealed class GabaritRelance(RelanceDoc d) : IGabarit
{
    public string Titre => $"{d.Etape} {d.Client.Code} {d.Date:yyyy-MM-dd}";
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    public void Dessiner(ITraceur t)
    {
        t.NouvellePage(210, 297);
        var s = d.Societe;
        Habillage.EnTete(t, s, d.Etape.ToUpper(Fr), $"Compte client : {d.Client.Code}");
        Habillage.Coordonnees(t, s);
        t.Texte(112, 48, 88, 26, Fmt.Adresse(d.Client.Adresse), Police.Sans(10.5));
        t.Texte(112, 78, 88, 5, $"{s.Ville}, le {d.Date.ToString("d MMMM yyyy", Fr)}", Police.Sans(9.5));
        var objet = "Objet : " + (string.IsNullOrWhiteSpace(d.Objet) ? d.Etape : d.Objet);
        t.Texte(10, 92, 190, 6, objet, Police.Sans(11, true));
        t.Texte(10, 98, 190, 4.5, $"Votre compte client : {d.Client.Code}", Police.Sans(9));
        t.Texte(10, 108, 190, 6, "Madame, Monsieur,", Police.Sans(10));
        t.Texte(10, 115, 190, 22, d.Texte, Police.Sans(10));
        var y = 139.0;
        string[] ent = ["Facture", "Date", "Échéance", "Montant TTC", "Reste dû"];
        double[] xs = [10, 48, 86, 124, 162];
        const double l = 38;
        void Entete()
        {
            for (var i = 0; i < ent.Length; i++) Habillage.CaseEntete(t, xs[i], y, l, 7, ent[i], i >= 3 ? Alignement.Droite : Alignement.Gauche);
            y += 8.5;
        }
        void PageSuivante()
        {
            t.Texte(10, 283, 190, 8, s.PiedDePage, Police.Sans(6.8), Alignement.Centre);
            t.NouvellePage(210, 297);
            t.Texte(10, 12, 190, 5, $"{objet} — compte {d.Client.Code} (suite)", Police.Sans(9, true));
            y = 22;
        }
        Entete();
        // Toutes les factures sont listées (sur plusieurs pages s'il le faut) : le total dû correspond toujours à la liste.
        foreach (var f in d.Factures)
        {
            if (y > 262)
            {
                t.Texte(10, y + 1, 190, 4, "Suite page suivante…", Police.Sans(8, false, true));
                PageSuivante();
                Entete();
            }
            t.Texte(xs[0] + 1, y, l - 2, 4, f.Numero, Police.Sans(9));
            t.Texte(xs[1] + 1, y, l - 2, 4, f.Date.ToString("dd/MM/yyyy"), Police.Sans(9));
            t.Texte(xs[2] + 1, y, l - 2, 4, f.Echeance.ToString("dd/MM/yyyy"), Police.Sans(9));
            t.Texte(xs[3] + 1, y, l - 2, 4, f.Ttc.ToString("N2", Fr), Police.Sans(9), Alignement.Droite);
            t.Texte(xs[4] + 1, y, l - 2, 4, f.Reste.ToString("N2", Fr), Police.Sans(9, true), Alignement.Droite);
            t.Ligne(10, y + 4.6, 200, y + 4.6, 0.1);
            y += 5.6;
        }
        if (y > 212) PageSuivante();   // total, règlement et formule de fin restent ensemble
        y += 3;
        t.Cadre(110, y, 90, 13, remplissage: Habillage.Gris);
        t.Texte(113, y + 3.5, 40, 6, "Total dû", Police.Sans(12, true));
        t.Texte(145, y + 2.8, 52, 7, d.Total.ToString("N2", Fr) + " €", Police.Sans(15, true), Alignement.Droite);
        y += 19;
        if (!string.IsNullOrWhiteSpace(d.ReglementImprime))
        { t.Texte(10, y, 190, 5, d.ReglementImprime, Police.Sans(9, true)); y += 7; }
        if (!string.IsNullOrWhiteSpace(d.Conditions)) { t.Texte(10, y, 190, 12, d.Conditions, Police.Sans(8)); y += 13; }
        t.Texte(10, y, 190, 14, "Si votre règlement nous est parvenu entre-temps, merci de ne pas tenir compte de ce courrier.\n\nVeuillez agréer, Madame, Monsieur, nos salutations distinguées.", Police.Sans(10));
        t.Texte(110, y + 22, 90, 5, "Le service comptabilité", Police.Sans(10, true));
        t.Texte(10, 283, 190, 8, s.PiedDePage, Police.Sans(6.8), Alignement.Centre);
    }
}
