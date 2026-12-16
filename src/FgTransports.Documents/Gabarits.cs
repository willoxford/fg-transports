using System.Globalization;

namespace FgTransports.Documents;

internal static class Fmt
{
    public static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
    public static string Date(DateTime? d) => d?.ToString("dd/MM/yyyy", Fr) ?? "";
    public static string DateHeure(DateTime? d) => d?.ToLocalTime().ToString("dd/MM/yyyy HH:mm", Fr) ?? "";
    /// <summary>Groupages (1.31.0) : un jour sans heure (minuit) s'imprime en date seule ; une heure saisie avant reste imprimée.</summary>
    public static string JourOuDateHeure(DateTime? d) => d?.ToLocalTime() is { } l ? l.ToString(l.TimeOfDay == TimeSpan.Zero ? "dd/MM/yyyy" : "dd/MM/yyyy HH:mm", Fr) : "";
    public static string N(decimal? v, string f = "N2") => v?.ToString(f, Fr) ?? "";
    public static string Adresse(AdresseDoc a, bool pays = true)
        => string.Join("\n", new[] { a.Nom }.Concat(a.Lignes).Append(a.CpVille).Concat(pays ? [a.PaysLibelle] : Array.Empty<string>())
            .Where(l => !string.IsNullOrWhiteSpace(l)));
}

/// <summary>CMR (lettre de voiture) : reprend la mise en page Winfret, A4 portrait.</summary>
public sealed class GabaritCmr(CmrDoc d) : IGabarit
{
    public string Titre => $"CMR {d.Numero}";

    public void Dessiner(ITraceur t)
    {
        t.NouvellePage(210, 297);
        var s = Police.Mono(8);
        var p = Police.Sans(6.5);
        var b = Police.Sans(7, true);
        // En-tête
        t.Texte(10, 8, 100, 7, d.DonneurOrdre?.ToUpperInvariant(), Police.Mono(12));
        t.Texte(110, 8, 45, 6, $"CMR N° : {d.Numero}", Police.Mono(9, true));
        t.CodeBarres(155, 7, 45, 7, d.Numero);

        // 1 Expéditeur / 2 Destinataire / 3 Prise en charge / 4 Livraison (colonne gauche).
        // Retour de test n°44 : cases 3 et 4 inversées (prise en charge en 3, livraison en 4), chaque référence
        // dans sa case (plus de doublon sous le destinataire ni sous les réserves), libellés « Enlèvement le » /
        // « Livraison le », cases resserrées.
        t.Cadre(10, 15, 105, 23);
        t.Texte(11, 15.5, 100, 4, "1- Expéditeur / Sender", b);
        t.Texte(12, 19.5, 100, 18, Fmt.Adresse(d.Expediteur), s);
        t.Cadre(10, 38, 105, 23);
        t.Texte(11, 38.5, 100, 4, "2- Destinataire / Consignee", b);
        t.Texte(12, 42.5, 100, 18, Fmt.Adresse(d.Destinataire), s);
        CaseLieu(t, 61, "3- Lieu et date de prise en charge de la marchandise\n    Place and date of taking over the goods",
            d.Expediteur.Ville, "Enlèvement le", d.DateEnlevement, "Réf. enlèvement", d.RefEnlevement);
        CaseLieu(t, 78, "4- Lieu prévu pour la livraison de la marchandise\n    Place of delivery of the goods (place, country)",
            d.Destinataire.Ville, "Livraison le", d.DateLivraison, "Réf. livraison", d.RefBl);

        // Transporteur (colonne droite)
        t.Cadre(115, 15, 85, 23);
        t.Texte(116, 15.5, 83, 7, "LETTRE DE VOITURE INTERNATIONALE\nINTERNATIONAL CONSIGNMENT NOTE", b);
        t.Texte(116, 22, 83, 16, $"{d.Societe.NomComplet}\n{d.Societe.Adresse1}\n{d.Societe.CodePostal} {d.Societe.Ville}\nTél. : {d.Societe.Telephone}  —  TVA {d.Societe.Tva}",
            Police.Mono(7.5), Alignement.Centre);

        // 18 Réserves au chargement (cases à cocher alignées sur une même grille)
        t.Cadre(115, 38, 85, 57);
        t.Texte(116, 38.5, 83, 4, "18- RÉSERVES AU CHARGEMENT", b);
        string[] gauche = ["Emballage insuffisant", "Emballage abîmé", "Marchandises abîmées", "Carton(s) ouvert(s)", "Carton(s) mouillé(s)",
            "Palette(s) instable(s)", "Points de sanglage non protégés", "Conditionnement non adapté"];
        string[] droite = ["Palettes cassées ou non conformes", "Accès au quai interdit pour contrôle", "Espace entre les palettes (risque d'affaissement)",
            "Qualité et quantité non contrôlable", "Chargé par exp."];
        for (var i = 0; i < gauche.Length; i++) { t.Texte(116, 43.5 + i * 6.3, 33, 6, gauche[i], p); t.Cadre(151, 43.8 + i * 6.3, 3, 3); }
        for (var i = 0; i < droite.Length; i++) { t.Texte(157, 43.5 + i * 10, 36, 8, droite[i], p); t.Cadre(195, 43.8 + i * 10, 3, 3); }

        // Marchandises
        t.Cadre(10, 95, 190, 51);
        t.Texte(11, 95.5, 30, 6, "6- Marques et Nos\n    Mark and Nos", p);
        t.Texte(42, 95.5, 25, 6, "7- Nombre de colis\n    Nber of packages", p);
        t.Texte(68, 95.5, 30, 6, "8- Mode d'emballage\n    Method of packing", p);
        t.Texte(100, 95.5, 40, 6, "9- Nature de la marchandise\n    Nature of goods", p);
        t.Texte(142, 95.5, 18, 6, "11- Poids brut\n    Gross weight", p);
        t.Texte(161, 95.5, 18, 6, "12- Cubage\n    Volume", p);
        t.Texte(180, 95.5, 20, 6, "Mètres linéaires\n    Linear meters", p);
        t.Ligne(10, 102, 200, 102, 0.2);
        var detail = string.Join(" + ", d.Colis.Select(c => $"{c.Quantite.ToString("0.##", Fmt.Fr)} {c.Emballage}"));
        t.Texte(42, 103, 96, 8, detail, s);
        t.Texte(142, 103, 18, 5, Fmt.N(d.PoidsKg), s, Alignement.Droite);
        t.Texte(161, 103, 18, 5, Fmt.N(d.VolumeM3), s, Alignement.Droite);
        t.Texte(180, 103, 19, 5, Fmt.N(d.Ml), s, Alignement.Droite);
        // Détail du colisage (retour de test n°22) : la nature de chaque ligne, sans répéter les quantités déjà
        // imprimées en case 7 ; puis le détail ADR complet, centré et en rouge.
        t.Ligne(10, 112, 200, 112, 0.2);
        t.Texte(10, 113, 190, 5, "DÉTAIL DU COLISAGE", Police.Sans(9, true), Alignement.Centre);
        var natures = DetailColisage(d.Colis);
        var y = 119.0;
        var basListe = d.Adr is null ? 145.0 : 139.0;
        foreach (var n in natures)
        {
            if (y + 4 > basListe) break;
            t.Texte(12, y, 186, 4, n, Police.Mono(7.5), Alignement.Centre);
            y += 4;
        }
        if (d.Adr is not null) t.Texte(12, 140, 186, 6, d.Adr.Texte, Police.Sans(8.5, true), Alignement.Centre, couleur: "#B42318");

        // Palettes Europe (retour de test n°45 : cases plus hautes, chiffres plus gros)
        t.Cadre(10, 146, 190, 12, remplissage: "#E3E3E3");
        t.Texte(10, 146.4, 190, 4, "PALETTES EUROPE" + (d.PalettesConsignees ? " (consignées)" : ""), Police.Sans(7.5, true), Alignement.Centre);
        string[] colonnes = ["Chargées", "Rendues à l'expéditeur", "Livrées", "Reçues du destinataire"];
        int?[] valeurs = [d.Palettes?.Chargees, d.Palettes?.Rendues, d.Palettes?.Livrees, d.Palettes?.Recues];
        for (var i = 0; i < 4; i++)
        {
            t.Cadre(10 + i * 47.5, 150.5, 47.5, 7.5, remplissage: "#FFFFFF");
            t.Texte(11.5 + i * 47.5, 152.3, 32, 4, colonnes[i], Police.Sans(7.5, true));
            t.Texte(43 + i * 47.5, 151.6, 13, 5, valeurs[i] is > 0 ? valeurs[i]!.Value.ToString(Fmt.Fr) : null, Police.Sans(11, true), Alignement.Droite);
        }

        // Réserves et instructions (la place gagnée en haut va aux zones écrites à la main)
        t.Cadre(10, 159, 105, 37);
        t.Texte(11, 160, 100, 5, "Réserves de chargement supplémentaires :", Police.Sans(8, true, true));
        t.Texte(11, 177.5, 100, 5, "Réserves de déchargement :", Police.Sans(8, true, true));
        t.Cadre(115, 159, 85, 37);
        t.Texte(116, 159.5, 83, 7, "13- Instructions de l'expéditeur\n      Sender's instructions", p);
        // Retour de test n°22 : l'ADR passe en premier, en rouge (UN + classe), avant les autres instructions.
        var hautInstructions = 167.0;
        if (d.Adr is not null)
        {
            t.Texte(117, 167, 81, 4, LigneAdr(d.Adr), Police.Sans(8, true), couleur: "#B42318");
            hautInstructions = 171.5;
        }
        t.Texte(117, hautInstructions, 81, 195 - hautInstructions, d.Instructions, Police.Mono(8));

        // Heures
        t.Cadre(10, 197, 190, 9);
        t.Texte(11, 197.5, 90, 8, "14- Enlèvement le          à          h\n      Loading on              at         h", p);
        t.Texte(110, 197.5, 89, 8, "Camion chargé libéré le          à          h\nTruck loaded and released on   at        h", p);
        t.Cadre(10, 206, 190, 9);
        t.Texte(11, 206.5, 90, 8, "21- Livraison le          à          h\n      Delivery on           at         h", p);
        t.Texte(110, 206.5, 89, 8, "Camion livré libéré le          à          h\nTruck delivered and released on   at      h", p);

        // Signatures
        t.Cadre(10, 216, 63, 50);
        t.Texte(11, 216.5, 61, 7, "22- Signature et timbre de l'expéditeur\n      Signature and stamp of the sender", p);
        t.Cadre(73, 216, 64, 50);
        t.Texte(74, 216.5, 62, 7, "23- Signature et timbre du transporteur\n      Signature and stamp of the carrier", p);
        t.Texte(75, 225, 60, 25, $"{d.Societe.NomComplet}\n{d.Societe.Adresse1}\n\n{d.Societe.CodePostal} {d.Societe.Ville}\nFRANCE (FR)", Police.Mono(7.5));
        t.Cadre(137, 216, 63, 50);
        t.Texte(138, 216.5, 61, 7, "24- Marchandises reçues / Goods received", p);
        t.Texte(138, 225, 61, 4, "Le / On :", Police.Sans(7));
        t.Texte(138, 231, 61, 10, "Signature et nom lisible du\ndestinataire + tampon", Police.Sans(8, true), Alignement.Centre);
    }

    /// <summary>Cases 3 et 4 : titre, ville, puis date (« Enlèvement le » / « Livraison le ») et référence sur la même ligne.</summary>
    private static void CaseLieu(ITraceur t, double y, string titre, string? ville, string libelleDate, DateTime? date, string libelleRef, string? reference)
    {
        t.Cadre(10, y, 105, 17);
        t.Texte(11, y + 0.5, 100, 7, titre, Police.Sans(7, true));
        t.Texte(12, y + 7.5, 100, 4, ville?.ToUpperInvariant(), Police.Mono(8));
        t.Texte(12, y + 12, 50, 4, $"{libelleDate} : {Fmt.Date(date)}", Police.Mono(8, true));
        if (!string.IsNullOrWhiteSpace(reference)) t.Texte(62, y + 12, 52, 4, $"{libelleRef} : {reference}", Police.Mono(8, true));
    }

    /// <summary>Ligne ADR courte de la case 13 : « ADR : UN 1203 — classe 3 ».</summary>
    public static string LigneAdr(AdrDoc a)
        => "ADR : " + string.Join(" — ", new[]
        {
            string.IsNullOrWhiteSpace(a.Onu) ? null : $"UN {a.Onu.Trim()}",
            string.IsNullOrWhiteSpace(a.Classe) ? null : $"classe {a.Classe.Trim()}",
        }.Where(x => x is not null));

    /// <summary>Détail du colisage : la nature de chaque ligne de marchandise, une fois chacune, dans l'ordre de saisie.</summary>
    public static IReadOnlyList<string> DetailColisage(IEnumerable<LigneColisDoc> colis)
        => colis.Select(c => c.Description?.Trim()).Where(x => !string.IsNullOrEmpty(x))
            .Distinct(StringComparer.OrdinalIgnoreCase).Select(x => x!).ToList();
}

/// <summary>Manifeste de groupage : A4 paysage, une ligne par dossier.</summary>
public sealed class GabaritManifeste(ManifesteDoc d) : IGabarit
{
    public string Titre => $"Manifeste {d.Numero}";

    public void Dessiner(ITraceur t)
    {
        var parPage = 9;
        var pages = Math.Max(1, (int)Math.Ceiling(d.Lignes.Count / (double)parPage));
        for (var p = 0; p < pages; p++)
        {
            t.NouvellePage(297, 210);
            t.Texte(15, 10, 110, 14, d.Chauffeur ?? "", Police.Sans(22));
            t.Texte(125, 11, 95, 6, $"Manifeste groupage n° {d.Numero}", Police.Sans(10, true));
            t.CodeBarres(232, 10, 50, 7, d.Numero);
            // Pas de cadre « Destinataire » : le groupage n'a plus de destinataire (Ludovic, 14/12/2026).
            t.Cadre(215, 19, 70, 5, remplissage: "#D9D9D9", trait: null);
            t.Texte(217, 19.5, 66, 4, "Détails du chargement", Police.Sans(8, true));
            string[] lib = ["ETD :", "ETA :", "Nb colis :", "Poids :", "Mètres linéaires :", "Semi :"];
            string[] val = [Fmt.JourOuDateHeure(d.Etd), Fmt.JourOuDateHeure(d.Eta), d.Colis.ToString("0.##", Fmt.Fr), Fmt.N(d.Poids, "N3"), Fmt.N(d.Ml), d.Semi ?? ""];
            for (var i = 0; i < lib.Length; i++)
            {
                t.Texte(217, 26 + i * 4.2, 35, 4, lib[i], Police.Sans(8));
                t.Texte(250, 26 + i * 4.2, 35, 4, val[i], Police.Sans(8, i == 4), Alignement.Droite);
            }
            var y = 54.0;
            string[] entetes = ["Client", "Expéditeur", "Destinataire", "Détail", "Instructions", "Livré", "Reprise"];
            double[] xs = [15, 58, 106, 154, 200, 252, 268];
            double[] ls = [42, 47, 47, 45, 50, 15, 15];
            for (var i = 0; i < entetes.Length; i++) t.Texte(xs[i], y, ls[i], 4, entetes[i], Police.Sans(8, true));
            t.Ligne(15, y + 4.5, 283, y + 4.5, 0.4);
            y += 6;
            foreach (var l in d.Lignes.Skip(p * parPage).Take(parPage))
            {
                t.Texte(xs[0], y, ls[0], 15, $"{l.Client}\n{l.Dossier}", Police.Sans(7.5));
                t.Texte(xs[1], y, ls[1], 15, $"{l.Expediteur.Nom}\n{l.Expediteur.CpVille}", Police.Sans(7.5));
                t.Texte(xs[2], y, ls[2], 15, $"{l.Destinataire.Nom}\n{l.Destinataire.CpVille}", Police.Sans(7.5));
                t.Texte(xs[3], y, ls[3], 15, l.Detail, Police.Mono(7));
                t.Texte(xs[4], y, ls[4], 15, l.Instructions, Police.Sans(7.5, true));
                t.Cadre(xs[5] + 2, y, 10, 10);
                t.Cadre(xs[6] + 2, y, 10, 10);
                y += 15;
            }
            t.Texte(15, 196, 268, 8, d.Societe.PiedDePage, Police.Sans(7), Alignement.Centre);
            if (pages > 1) t.Texte(250, 202, 33, 4, $"Page {p + 1} / {pages}", Police.Sans(7), Alignement.Droite);
        }
    }
}

/// <summary>Étiquette palette / colis, numérotée « 1 / n ». Format réglable (imprimante à étiquettes, 100 × 150 mm par défaut).
/// Version 1.47.0 (maquettes validées par Ludovic) : département et numéro de dossier en très gros, lisibles de loin.</summary>
public sealed class GabaritEtiquette(EtiquetteDoc d, FormatsDoc format) : IGabarit
{
    public string Titre => $"Étiquette {d.Dossier} {d.Rang}/{d.Total}";

    public void Dessiner(ITraceur t)
    {
        var L = format.EtiquetteLargeurMm;
        var H = format.EtiquetteHauteurMm;
        var k = Math.Min(L / 100.0, H / 150.0); // tout est dessiné pour 100 × 150 puis mis à l'échelle
        double X(double v) => v * k;
        Police P(double taille, bool gras = false) => Police.Sans(taille * k, gras);
        t.NouvellePage(L, H);
        t.Texte(X(8), X(8), X(32), X(16), d.Departement, P(36, true));
        t.Texte(X(40), X(10), X(52), X(10), d.Societe.NomComplet, P(10, true));
        t.Texte(X(40), X(21), X(52), X(5), d.Societe.Telephone, P(10));
        // Le code-barres garde sa valeur « dossier / code destinataire » (lecture par les douchettes inchangée).
        t.CodeBarres(X(10), X(29), X(80), X(15), $"{d.Dossier} / {d.CodeDestinataire}");
        t.Texte(X(8), X(45), X(84), X(11), d.Dossier, P(24, true), Alignement.Centre);
        t.Texte(X(8), X(55.5), X(84), X(4.5), d.CodeDestinataire, P(9, true), Alignement.Centre);
        t.Texte(X(8), X(62), X(84), X(4.5), "EXPÉDITEUR :", P(9, true));
        var exp = string.Join("\n", new[] { d.Expediteur.Nom, d.Expediteur.CpVille, string.IsNullOrWhiteSpace(d.RefBl) ? null : $"BL {d.RefBl}" }
            .Where(x => !string.IsNullOrWhiteSpace(x)));
        t.Texte(X(8), X(66.5), X(84), X(12), exp, P(9));
        t.Cadre(X(8), X(80), X(84), X(7), remplissage: Habillage.Gris);
        t.Texte(X(10), X(81.3), X(80), X(5), "DESTINATAIRE :", P(9, true));
        t.Cadre(X(8), X(87), X(84), X(28));
        var dest = string.Join("\n", new[] { d.Destinataire.Nom }.Concat(d.Destinataire.Lignes).Append(d.Destinataire.CpVille)
            .Where(x => !string.IsNullOrWhiteSpace(x)));
        t.Texte(X(10), X(88.5), X(80), X(20.5), dest, P(9.5));
        t.Texte(X(10), X(109.5), X(80), X(5), string.IsNullOrWhiteSpace(d.Commande) ? null : $"COMMANDE N° : {d.Commande}", P(8.5, true));
        t.Texte(X(8), X(118), X(60), X(11), d.Destinataire.Ville?.ToUpperInvariant(), P(22, true));
        t.Texte(X(66), X(118.5), X(26), X(10), $"{d.Rang} / {d.Total}", P(19, true), Alignement.Droite);
        t.Ligne(X(8), X(131), X(92), X(131));
        t.Texte(X(8), X(132.5), X(84), X(9), $"{d.Societe.NomComplet}\nTÉL. : {d.Societe.Telephone}", P(8));
    }
}

/// <summary>Confirmation d'affrètement envoyée au sous-traitant : A4 portrait, version enlèvement, livraison ou complète.
/// Version 1.47.0 (maquettes validées par Ludovic) : blocs encadrés, prix et instructions à part, clauses en pleine largeur.</summary>
public sealed class GabaritConfirmation(ConfirmationDoc d) : IGabarit
{
    public string Titre => $"Confirmation d'affrètement {d.Numero}";

    public void Dessiner(ITraceur t)
    {
        t.NouvellePage(210, 297);
        var s = d.Societe;
        var mode = d.Mode switch { ModeConfirmation.Enlevement => "(ENLÈVEMENT) ", ModeConfirmation.Livraison => "(LIVRAISON) ", _ => "" };
        Habillage.EnTete(t, s, "CONFIRMATION D'AFFRÈTEMENT", $"{mode}N° {d.Numero}");
        t.Texte(10, 39, 120, 17, $"{s.Adresse1}\n{s.CodePostal} {s.Ville}\nTél. : {s.Telephone}\n{s.Email}", Police.Sans(8));

        Habillage.Bloc(t, 10, 58, 95, 24, "FM :", $"{d.ExploitantNom}\n{d.ExploitantTel}\n{d.ExploitantMail}");
        Habillage.Bloc(t, 105, 58, 95, 24, "TO :", string.Join("\n", new[]
        {
            d.SousTraitant.Nom, string.IsNullOrWhiteSpace(d.SousTraitant.Telephone) ? null : $"Tél. : {d.SousTraitant.Telephone}", d.SousTraitant.Info,
        }.Where(x => !string.IsNullOrWhiteSpace(x))));

        t.Cadre(10, 84, 190, 7, remplissage: Habillage.Gris);
        t.Texte(12, 85.5, 186, 4.5, d.PalettesEurope is > 0
            ? $"ATTENTION {d.PalettesEurope} PALETTES EUROPE — RE-AFFRÈTEMENT INTERDIT" : "RE-AFFRÈTEMENT INTERDIT", Police.Sans(9.5, true));

        var avecEnl = d.Mode != ModeConfirmation.Livraison;
        var avecLiv = d.Mode != ModeConfirmation.Enlevement;
        Lieu(t, 10, "Expéditeur / Shipper / Ladestelle", d.Expediteur, avecEnl, "Enlèvement le / Collection date :", d.DateEnlevement,
            string.IsNullOrWhiteSpace(d.RefBl) ? null : $"BL {d.RefBl}", d.RefEnlevement);
        Lieu(t, 105, "Destinataire / Consignee / Empfänger", d.Destinataire, avecLiv, "Livraison le / Delivery on :", d.DateLivraison, null, d.RefLivraison);

        // Détail
        Habillage.Bloc(t, 10, 135, 190, 15, "Détail expédition - Detail of Shipment - Sendung", null);
        t.Texte(12, 144, 110, 5, d.Detail, Police.Sans(9, true));
        t.Texte(122, 144, 36, 5, $"{Fmt.N(d.PoidsKg)} kg", Police.Sans(9, true), Alignement.Droite);
        t.Texte(160, 144, 38, 5, $"{Fmt.N(d.Ml)} mètre L.", Police.Sans(9, true), Alignement.Droite);

        // Instructions
        Habillage.Bloc(t, 10, 152, 190, 26, "INSTRUCTIONS", null);
        t.Texte(12, 160.5, 186, 17, d.Instructions, Police.Sans(11));

        // Prix
        t.Cadre(10, 180, 190, 7, remplissage: Habillage.Gris);
        t.Texte(12, 181.3, 186, 5, d.PrixAchat is { } prix ? $"PRIX CONVENU : {prix.ToString("N2", Fmt.Fr)} € HT" : "PRIX CONVENU :", Police.Sans(10, true));
        t.Texte(10, 188.5, 190, 4.5, "PRIX DE GRÉ À GRÉ INCLUANT L'INDEXATION GASOIL - PRICE AGREED", Police.Sans(9, true));

        // Clauses et consignes de facturation, en pleine largeur
        t.Texte(10, 194.5, 190, 50, d.Conditions, Police.Sans(7.8));
        t.Texte(10, 248, 190, 30, d.ConsignesFacturation, Police.Sans(7.8));

        Habillage.Pied(t, s, 280);
    }

    /// <summary>Bloc expéditeur ou destinataire : adresse à gauche, date, références et horaires à droite.</summary>
    private static void Lieu(ITraceur t, double x, string titre, AdresseDoc a, bool avecDate, string libelleDate, DateTime? date, string? bl, string? reference)
    {
        Habillage.Bloc(t, x, 93, 95, 40, titre, null);
        var adresse = Fmt.Adresse(a) + (string.IsNullOrWhiteSpace(a.Telephone) ? "" : $"\nTél. : {a.Telephone}");
        t.Texte(x + 2, 101.5, 51, 30, adresse, Police.Sans(8.5));
        var y = 101.5;
        if (avecDate)
        {
            t.Texte(x + 54, y, 40, 4, libelleDate, Police.Sans(7, true));
            t.Texte(x + 54, y + 4, 40, 5, Fmt.Date(date), Police.Sans(10, true));
            y += 10;
            if (bl is not null) { t.Texte(x + 54, y, 40, 4.5, bl, Police.Sans(8, true)); y += 4.5; }
            t.Texte(x + 54, y, 40, 4.5, $"Réf. : {reference}", Police.Sans(8));
            y += 5.5;
        }
        t.Texte(x + 54, y, 40, 132 - y, $"Horaires d'ouverture :\n{a.Horaires}", Police.Sans(7.5));
    }
}

/// <summary>Récapitulatif palettes Europe : A4 portrait, liste des dossiers de la période et solde final mis en évidence.</summary>
public sealed class GabaritRecapPalettes(RecapPalettesDoc d) : IGabarit
{
    public string Titre => $"Récapitulatif palettes Europe {d.CodeTiers}";

    public void Dessiner(ITraceur t)
    {
        const int parPage = 32;
        const int avecTotaux = 23;   // la dernière page garde la place des totaux et du solde final
        var pages = Math.Max(1, (int)Math.Ceiling(d.Lignes.Count / (double)parPage));
        if (d.Lignes.Count - (pages - 1) * parPage > avecTotaux) pages++;   // totaux seuls sur une page de plus
        var cumul = d.SoldeInitial;
        string[] entetes = ["Date", "Dossier", "Expéditeur → destinataire", "Réf.", "Chargées", "Rendues", "Livrées", "Reçues", "Solde"];
        double[] xs = [10, 28, 46, 106, 124, 140, 156, 171, 186];
        double[] ls = [18, 18, 60, 18, 16, 16, 15, 15, 14];
        Alignement A(int i) => i >= 4 ? Alignement.Droite : Alignement.Gauche;
        for (var p = 0; p < pages; p++)
        {
            t.NouvellePage(210, 297);
            Habillage.EnTete(t, d.Societe, "RÉCAPITULATIF PALETTES EUROPE", $"Période du {d.Du:dd/MM/yyyy} au {d.Au:dd/MM/yyyy} — compte {d.CodeTiers}");
            Habillage.Coordonnees(t, d.Societe);
            t.Texte(112, 45, 88, 30, Fmt.Adresse(d.DonneurOrdre), Police.Sans(10));

            var y = 82.0;
            for (var i = 0; i < entetes.Length; i++) Habillage.CaseEntete(t, xs[i], y, ls[i], 7, entetes[i], A(i));
            y += 8.5;
            if (p == 0)
            {
                t.Texte(xs[2] + 1, y, 58, 4, $"Solde au {d.Du:dd/MM/yyyy}", Police.Sans(8, false, true));
                t.Texte(xs[8] + 1, y, ls[8] - 2, 4, d.SoldeInitial.ToString(Fmt.Fr), Police.Sans(8, true), Alignement.Droite);
                t.Ligne(10, y + 4.6, 200, y + 4.6, 0.1);
                y += 5.6;
            }
            foreach (var l in d.Lignes.Skip(p * parPage).Take(parPage))
            {
                cumul += l.Solde;
                string[] v = [l.Date.ToString("dd/MM/yyyy"), l.Dossier, l.Libelle ?? "", l.Reference ?? "",
                    $"{l.Chargees}", $"{l.Rendues}", $"{l.Livrees}", $"{l.Recues}", $"{cumul}"];
                for (var i = 0; i < v.Length; i++)
                    t.Texte(xs[i] + 1, y, ls[i] - 2, 4, v[i], Police.Sans(7.5, i == 8), A(i));
                t.Ligne(10, y + 4.6, 200, y + 4.6, 0.1);
                y += 5.6;
            }
            if (p == pages - 1)
            {
                y += 2;
                t.Ligne(10, y, 200, y, 0.4);
                t.Texte(xs[2] + 1, y + 1.5, 58, 4, "Totaux de la période", Police.Sans(8, true));
                int[] tot = [d.Lignes.Sum(l => l.Chargees), d.Lignes.Sum(l => l.Rendues), d.Lignes.Sum(l => l.Livrees), d.Lignes.Sum(l => l.Recues)];
                for (var i = 0; i < 4; i++) t.Texte(xs[4 + i] + 1, y + 1.5, ls[4 + i] - 2, 4, $"{tot[i]}", Police.Sans(8, true), Alignement.Droite);
                y += 9;
                t.Cadre(105, y, 95, 20, remplissage: Habillage.Gris);
                t.Texte(108, y + 3, 89, 7, $"SOLDE AU {d.Au:dd/MM/yyyy} : {d.SoldeFinal}", Police.Sans(14, true));
                t.Texte(108, y + 12, 89, 5, RecapPalettesDoc.Sens(d.SoldeFinal), Police.Sans(9.5));
                t.Texte(10, y + 24, 190, 9, "Solde = palettes chargées chez l'expéditeur − palettes rendues à l'expéditeur. " +
                    "Les palettes livrées et reçues du destinataire sont indiquées pour information.", Police.Sans(8.5));
            }
            Habillage.Pied(t, d.Societe, 280);
            if (pages > 1) t.Texte(167, 289, 33, 4, $"Page {p + 1} / {pages}", Police.Sans(7), Alignement.Droite);
        }
    }
}

/// <summary>Habillage commun des documents A4 (maquettes de la version 1.47.0) : en-tête, blocs encadrés à titre gris, pied de page.</summary>
internal static class Habillage
{
    /// <summary>Trame grise des titres de blocs et des en-têtes de tableaux (lisible en noir et blanc).</summary>
    public const string Gris = "#EEEEEE";

    /// <summary>Logo (ou raison sociale), titre du document et ligne de références.</summary>
    public static void EnTete(ITraceur t, SocieteDoc s, string titre, string? sousTitre)
    {
        if (s.Logo is { Length: > 0 } logo) t.Image(10, 7, 60, 14, logo);
        else t.Texte(10, 10, 190, 8, s.NomComplet, Police.Sans(17, true));
        t.Texte(10, 23, 190, 9, titre, Police.Sans(19, true));
        t.Texte(10, 33, 190, 5, sousTitre, Police.Sans(10, true));
    }

    /// <summary>Coordonnées de la société, colonne de gauche (l'adresse du client va dans la fenêtre de l'enveloppe, à droite).</summary>
    public static void Coordonnees(ITraceur t, SocieteDoc s)
        => t.Texte(10, 45, 95, 20, $"{s.NomComplet}\n{s.Adresse1}\n{s.CodePostal} {s.Ville}\nTél. : {s.Telephone}\n{s.Email}", Police.Sans(9));

    /// <summary>Bloc encadré avec une barre de titre grise.</summary>
    public static void Bloc(ITraceur t, double x, double y, double l, double h, string titre, string? texte)
    {
        t.Cadre(x, y, l, h);
        t.Cadre(x, y, l, 7, remplissage: Gris);
        t.Texte(x + 2, y + 1.5, l - 4, 4.5, titre, Police.Sans(9, true));
        t.Texte(x + 2, y + 8.5, l - 4, h - 9.5, texte, Police.Sans(8.5));
    }

    /// <summary>Case d'en-tête de tableau (trame grise, texte gras).</summary>
    public static void CaseEntete(ITraceur t, double x, double y, double l, double h, string texte, Alignement a = Alignement.Gauche)
    {
        t.Cadre(x, y, l, h, remplissage: Gris);
        t.Texte(x + 1, y + (h - 3.5) / 2, l - 2, 4, texte, Police.Sans(8, true), a);
    }

    public static void Pied(ITraceur t, SocieteDoc s, double y)
    {
        t.Ligne(10, y, 200, y, 0.25);
        t.Texte(10, y + 1, 190, 8, s.PiedDePage, Police.Sans(7), Alignement.Centre);
    }
}
