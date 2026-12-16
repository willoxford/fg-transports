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

/// <summary>Facture / avoir : A4 portrait. Lignes regroupées par dossier, récapitulatif de TVA, mentions légales.</summary>
public sealed class GabaritFacture(FactureDoc d) : IGabarit
{
    public string Titre => $"{(d.Avoir ? "Avoir" : "Facture")} {d.Numero}";

    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
    private static string M(decimal v) => v.ToString("N2", Fr);

    /// <summary>Une ligne imprimée : soit un titre de dossier, soit une ligne d'article.</summary>
    private sealed record Imprimee(string? Dossier, string? Detail, LigneFactureDoc? Ligne);

    public void Dessiner(ITraceur t)
    {
        var lignes = new List<Imprimee>();
        foreach (var g in d.Lignes.GroupBy(l => l.Dossier))
        {
            if (g.Key is not null) lignes.Add(new Imprimee(g.Key, g.First().Detail, null));
            lignes.AddRange(g.Select(l => new Imprimee(null, null, l)));
        }
        const double hautLigne = 4.6;
        const double debut = 112, fin = 232;   // la place des totaux reste libre en bas de chaque page
        var pages = new List<List<Imprimee>>();
        var courante = new List<Imprimee>();
        var y = debut;
        foreach (var l in lignes)
        {
            if (y + hautLigne > fin) { pages.Add(courante); courante = []; y = 30; }
            courante.Add(l); y += hautLigne;
        }
        pages.Add(courante);

        for (var p = 0; p < pages.Count; p++)
        {
            t.NouvellePage(210, 297);
            if (d.Apercu) t.Texte(20, 140, 170, 20, "APERÇU — NON ÉMIS", Police.Sans(36, true), Alignement.Centre, "#E5E7EB");
            y = p == 0 ? debut : 30;
            if (p == 0) EnTete(t);
            else t.Texte(12, 12, 186, 6, $"{d.Titre} N° {d.Numero} du {d.DateFacture:dd/MM/yyyy} — suite", Police.Sans(10, true));

            t.Cadre(12, y - 7, 186, 6, remplissage: "#1F3A5F", trait: null);
            string[] ent = ["Désignation", "Qté", "P.U. HT", "Montant HT", "TVA"];
            double[] xs = [14, 128, 143, 163, 186];
            double[] ls = [112, 14, 19, 22, 11];
            for (var i = 0; i < ent.Length; i++)
                t.Texte(xs[i], y - 6, ls[i], 4, ent[i], Police.Sans(7.5, true), i == 0 ? Alignement.Gauche : Alignement.Droite, "#FFFFFF");
            foreach (var l in pages[p])
            {
                if (l.Ligne is null)
                {
                    t.Texte(14, y, 50, 4, $"Dossier {l.Dossier}", Police.Sans(7.5, true));
                    t.Texte(44, y, 154, 4, l.Detail, Police.Sans(7.5, false, true));
                }
                else
                {
                    var x = l.Ligne;
                    t.Texte(18, y, 108, 4, $"{x.ArticleCode} {x.Libelle}".Trim(), Police.Sans(7.5));
                    t.Texte(xs[1], y, ls[1], 4, x.Quantite.ToString("0.###", Fr), Police.Sans(7.5), Alignement.Droite);
                    t.Texte(xs[2], y, ls[2], 4, M(x.PrixUnitaire), Police.Sans(7.5), Alignement.Droite);
                    t.Texte(xs[3], y, ls[3], 4, M(x.MontantHt), Police.Sans(7.5), Alignement.Droite);
                    t.Texte(xs[4], y, ls[4], 4, x.TauxTva.ToString("0.##", Fr) + " %", Police.Sans(7.5), Alignement.Droite);
                }
                y += hautLigne;
            }
            if (p == pages.Count - 1) Totaux(t, y + 3);
            t.Texte(12, 283, 186, 8, d.Societe.PiedDePage, Police.Sans(6.5), Alignement.Centre);
            t.Texte(165, 291, 33, 4, $"Page {p + 1} / {pages.Count}", Police.Sans(6.5), Alignement.Droite);
        }
    }

    private void EnTete(ITraceur t)
    {
        var s = d.Societe;
        if (s.Logo is { Length: > 0 } logo) t.Image(12, 10, 55, 22, logo);
        else t.Texte(12, 12, 100, 9, s.NomComplet, Police.Sans(16, true), couleur: "#1F3A5F");
        t.Texte(12, 34, 90, 20, $"{s.NomComplet}\n{s.Adresse1}\n{s.CodePostal} {s.Ville}\nTél. : {s.Telephone}\n{s.Email}", Police.Sans(8));
        t.Texte(115, 12, 83, 10, d.Titre, Police.Sans(22, true), Alignement.Droite, "#1F3A5F");
        t.Texte(115, 23, 83, 5, $"N° {d.Numero}", Police.Sans(11, true), Alignement.Droite);
        t.Texte(115, 29, 83, 4, $"Date : {d.DateFacture:dd/MM/yyyy}", Police.Sans(9), Alignement.Droite);
        if (!d.Avoir) t.Texte(115, 34, 83, 4, $"Échéance : {d.Echeance}", Police.Sans(9, true), Alignement.Droite);
        else if (d.FactureOrigine is not null)
            t.Texte(115, 34, 83, 4, $"Sur facture N° {d.FactureOrigine}{(d.DateFactureOrigine is { } o ? $" du {o:dd/MM/yyyy}" : "")}", Police.Sans(9, true), Alignement.Droite);

        t.Cadre(110, 46, 88, 42, 0.3);
        t.Texte(114, 48, 80, 4, $"Client : {d.Client.Code}", Police.Sans(7.5, false, true));
        t.Texte(114, 54, 82, 30, Fmt.Adresse(d.Client.Adresse), Police.Sans(10));
        var ids = new List<string>();
        if (!string.IsNullOrWhiteSpace(d.Client.Siren)) ids.Add($"SIREN client : {d.Client.Siren}");
        if (!string.IsNullOrWhiteSpace(d.Client.Tva)) ids.Add($"N° TVA client : {d.Client.Tva}");
        t.Texte(110, 90, 88, 8, string.Join("   ", ids), Police.Sans(7.5));
        if (d.Avoir && d.Motif is not null) t.Texte(12, 92, 95, 8, $"Motif : {d.Motif}", Police.Sans(8, true));
        t.Texte(12, 99, 186, 4, "Prestations de transport routier de marchandises (date de prestation : date d'enlèvement de chaque dossier). Montants en euros.", Police.Sans(7.5, false, true));
    }

    private void Totaux(ITraceur t, double y)
    {
        // récapitulatif de TVA
        t.Ligne(12, y, 198, y, 0.4);
        y += 2;
        t.Texte(14, y, 30, 4, "Taux TVA", Police.Sans(7.5, true));
        t.Texte(44, y, 30, 4, "Base HT", Police.Sans(7.5, true), Alignement.Droite);
        t.Texte(76, y, 30, 4, "Montant TVA", Police.Sans(7.5, true), Alignement.Droite);
        var yt = y + 5;
        foreach (var v in d.Tva)
        {
            t.Texte(14, yt, 30, 4, v.Taux.ToString("0.##", Fr) + " %", Police.Sans(7.5));
            t.Texte(44, yt, 30, 4, M(v.Base), Police.Sans(7.5), Alignement.Droite);
            t.Texte(76, yt, 30, 4, M(v.Montant), Police.Sans(7.5), Alignement.Droite);
            yt += 4.5;
        }
        // totaux
        t.Cadre(128, y, 70, 22, 0.3, "#F3F4F6");
        t.Texte(131, y + 2, 35, 4, "Total HT", Police.Sans(9));
        t.Texte(160, y + 2, 35, 4, M(d.TotalHt), Police.Sans(9), Alignement.Droite);
        t.Texte(131, y + 8, 35, 4, "Total TVA", Police.Sans(9));
        t.Texte(160, y + 8, 35, 4, M(d.TotalTva), Police.Sans(9), Alignement.Droite);
        t.Texte(131, y + 15, 35, 5, d.Avoir ? "Total TTC (avoir)" : "Net à payer TTC", Police.Sans(10, true));
        t.Texte(155, y + 15, 40, 5, M(d.TotalTtc) + " €", Police.Sans(11, true), Alignement.Droite);
        y = Math.Max(yt, y + 24) + 3;
        if (!string.IsNullOrWhiteSpace(d.MentionTva)) { t.Texte(12, y, 186, 8, d.MentionTva, Police.Sans(8, true)); y += 6; }
        if (!d.Avoir && !string.IsNullOrWhiteSpace(d.Conditions)) { t.Texte(12, y, 186, 12, d.Conditions, Police.Sans(7.5)); y += 11; }
        if (!d.Avoir && !string.IsNullOrWhiteSpace(d.ReglementImprime))
            t.Texte(12, y, 186, 5, d.ReglementImprime, Police.Sans(8, true));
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

public sealed class GabaritRelance(RelanceDoc d) : IGabarit
{
    public string Titre => $"{d.Etape} {d.Client.Code} {d.Date:yyyy-MM-dd}";
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    public void Dessiner(ITraceur t)
    {
        t.NouvellePage(210, 297);
        var s = d.Societe;
        if (s.Logo is { Length: > 0 } logo) t.Image(15, 12, 55, 22, logo);
        else t.Texte(15, 14, 100, 9, s.NomComplet, Police.Sans(16, true), couleur: "#1F3A5F");
        t.Texte(15, 36, 90, 20, $"{s.NomComplet}\n{s.Adresse1}\n{s.CodePostal} {s.Ville}\nTél. : {s.Telephone}\n{s.Email}", Police.Sans(8.5));
        t.Texte(115, 50, 85, 32, Fmt.Adresse(d.Client.Adresse), Police.Sans(10.5));
        t.Texte(115, 86, 85, 5, $"{s.Ville}, le {d.Date.ToString("d MMMM yyyy", Fr)}", Police.Sans(9.5));
        var objet = "Objet : " + (string.IsNullOrWhiteSpace(d.Objet) ? d.Etape : d.Objet);
        t.Texte(15, 100, 180, 6, objet, Police.Sans(11, true));
        t.Texte(15, 106, 180, 4, $"Votre compte client : {d.Client.Code}", Police.Sans(8.5, false, true));
        t.Texte(15, 116, 180, 6, "Madame, Monsieur,", Police.Sans(10));
        t.Texte(15, 124, 180, 22, d.Texte, Police.Sans(10));
        var y = 150.0;
        string[] ent = ["Facture", "Date", "Échéance", "Montant TTC", "Reste dû"];
        double[] xs = [17, 55, 85, 120, 158];
        void Entete()
        {
            t.Cadre(15, y, 180, 6, remplissage: "#1F3A5F", trait: null);
            for (var i = 0; i < ent.Length; i++)
                t.Texte(xs[i], y + 1, 35, 4, ent[i], Police.Sans(8, true), i >= 3 ? Alignement.Droite : Alignement.Gauche, "#FFFFFF");
            y += 8;
        }
        void PageSuivante()
        {
            t.Texte(12, 283, 186, 8, s.PiedDePage, Police.Sans(6.5), Alignement.Centre);
            t.NouvellePage(210, 297);
            t.Texte(15, 12, 180, 5, $"{objet} — compte {d.Client.Code} (suite)", Police.Sans(9, true));
            y = 22;
        }
        Entete();
        // Toutes les factures sont listées (sur plusieurs pages s'il le faut) : le total dû correspond toujours à la liste.
        foreach (var f in d.Factures)
        {
            if (y > 262)
            {
                t.Texte(15, y + 1, 180, 4, "Suite page suivante…", Police.Sans(8, false, true));
                PageSuivante();
                Entete();
            }
            t.Texte(xs[0], y, 35, 4, f.Numero, Police.Sans(9));
            t.Texte(xs[1], y, 35, 4, f.Date.ToString("dd/MM/yyyy"), Police.Sans(9));
            t.Texte(xs[2], y, 35, 4, f.Echeance.ToString("dd/MM/yyyy"), Police.Sans(9));
            t.Texte(xs[3], y, 35, 4, f.Ttc.ToString("N2", Fr), Police.Sans(9), Alignement.Droite);
            t.Texte(xs[4], y, 35, 4, f.Reste.ToString("N2", Fr), Police.Sans(9, true), Alignement.Droite);
            y += 5;
        }
        if (y > 215) PageSuivante();   // total, coordonnées bancaires et formule de fin restent ensemble
        t.Ligne(15, y + 1, 195, y + 1, 0.4);
        t.Texte(110, y + 3, 50, 5, "Total dû", Police.Sans(10, true));
        t.Texte(158, y + 3, 35, 5, d.Total.ToString("N2", Fr) + " €", Police.Sans(10, true), Alignement.Droite);
        y += 12;
        if (!string.IsNullOrWhiteSpace(d.ReglementImprime))
        { t.Texte(15, y, 180, 5, d.ReglementImprime, Police.Sans(9)); y += 7; }
        if (!string.IsNullOrWhiteSpace(d.Conditions)) { t.Texte(15, y, 180, 12, d.Conditions, Police.Sans(8)); y += 13; }
        t.Texte(15, y, 180, 12, "Si votre règlement nous est parvenu entre-temps, merci de ne pas tenir compte de ce courrier.\n\nVeuillez agréer, Madame, Monsieur, nos salutations distinguées.", Police.Sans(9.5));
        t.Texte(120, y + 22, 75, 5, "Le service comptabilité", Police.Sans(9.5, true));
        t.Texte(12, 283, 186, 8, s.PiedDePage, Police.Sans(6.5), Alignement.Centre);
    }
}
