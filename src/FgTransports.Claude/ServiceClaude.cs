using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using FgTransports.Domaine.Dossiers;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees;
using FgTransports.Donnees.Depots;

namespace FgTransports.Claude;

/// <summary>Une ligne de marchandise telle que Claude la donne.</summary>
public sealed record MarchandiseClaude(decimal Quantite, string? Emballage = null, string? Description = null);

/// <summary>Adresse ponctuelle (sans fiche tiers) telle que Claude la donne.</summary>
public sealed record AdresseClaude(string Nom, string? Adresse = null, string CodePostal = "", string Ville = "", string Pays = "FR",
                                   string? Telephone = null, string? Contact = null);

/// <summary>Champs d'un dossier que Claude peut renseigner. Ce qui est null n'est pas touché.</summary>
public sealed class ChampsDossier
{
    public string? Expediteur { get; set; }
    public AdresseClaude? ExpediteurPonctuel { get; set; }
    public string? Destinataire { get; set; }
    public AdresseClaude? DestinatairePonctuel { get; set; }
    public string? DateEnlevement { get; set; }
    public string? DateLivraison { get; set; }
    public string? RefEnlevement { get; set; }
    public string? RefLivraison { get; set; }
    public string? ImperatifEnlevement { get; set; }
    public string? ImperatifLivraison { get; set; }
    public string? Sens { get; set; }
    public string? Service { get; set; }
    public IReadOnlyList<MarchandiseClaude>? Marchandises { get; set; }
    public decimal? PoidsKg { get; set; }
    public string? Commentaires { get; set; }
}

/// <summary>
/// Ce que Claude peut faire dans FG Transports, au nom de la personne connectée. Tout passe par les mêmes règles
/// que le logiciel (droits, verrou des fiches, dossier facturé…), contrôlées par la base. Pas de facturation.
/// Chaque méthode renvoie un texte (JSON lisible) destiné à Claude.
/// </summary>
public sealed class ServiceClaude(Base b)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    private static string Texte(object o) => JsonSerializer.Serialize(o, Json);
    private static string? Date(DateTime? d) => d?.ToString("dd/MM/yyyy", CultureInfo.GetCultureInfo("fr-FR"));

    // ------------------------------------------------------------------ lecture

    public async Task<string> RechercherAsync(string texte)
    {
        if (string.IsNullOrWhiteSpace(texte)) throw new ErreurMetier("Indiquez ce qu'il faut chercher.");
        var r = await new DepotDossiers(b).RechercherAsync(texte, 30);
        return Texte(r.Select(x => new { type = x.Type, titre = x.Titre, detail = x.Detail }));
    }

    public async Task<string> ListerDossiersAsync(string? du, string? au, string? client, string? ville)
    {
        long? tiers = string.IsNullOrWhiteSpace(client) ? null : (await TrouverTiersAsync(client)).Id;
        var debut = LireDate(du, "du") ?? DateTime.Today;
        var fin = LireDate(au, "au") ?? debut;
        var lignes = await new DepotDossiers(b).ListerAsync(new FiltreDossiers(debut, fin, TiersId: tiers,
            CpOuVille: string.IsNullOrWhiteSpace(ville) ? null : ville.Trim(), Limite: 200));
        return Texte(new
        {
            periode = $"du {Date(debut)} au {Date(fin)} (date d'enlèvement)",
            nombre = lignes.Count,
            dossiers = lignes.Select(d => new
            {
                numero = d.Numero,
                statut = d.StatutLibelle,
                client = d.DoCode,
                enlevement = Date(d.DateEnlevement),
                ref_enlevement = d.EnlRef,
                expediteur = $"{d.ExpNom} ({d.ExpCp} {d.ExpVille})",
                destinataire = $"{d.DesNom} ({d.DesCp} {d.DesVille})",
                livraison = Date(d.DateLivraison),
                quantite = d.Quantite,
                poids_kg = d.PoidsKg,
                transporteur = d.Transporteur,
            }),
        });
    }

    public async Task<string> LireDossierAsync(string numero)
    {
        var (d, ligne) = await DossierAsync(numero);
        var dep = new DepotDossiers(b);
        var emballages = (await dep.EmballagesAsync()).ToDictionary(e => e.Id, e => e.Code);
        return Texte(new
        {
            numero = d.Numero,
            statut = ligne.StatutLibelle,
            sens = ligne.Sens,
            service = ligne.Service,
            client = $"{ligne.DoCode} — {ligne.DoNom}",
            expediteur = $"{ligne.ExpCode ?? "(adresse ponctuelle)"} — {ligne.ExpNom}, {ligne.ExpCp} {ligne.ExpVille} {ligne.ExpPays}",
            destinataire = $"{ligne.DesCode ?? "(adresse ponctuelle)"} — {ligne.DesNom}, {ligne.DesCp} {ligne.DesVille} {ligne.DesPays}",
            date_enlevement = Date(d.DateEnlevement),
            imperatif_enlevement = d.ImperatifEnlevement,
            ref_enlevement = d.RefEnlevement,
            date_livraison = Date(d.DateLivraison),
            imperatif_livraison = d.ImperatifLivraison,
            ref_livraison = d.RefLivraison,
            marchandises = d.Marchandises.Select(m => new
            {
                quantite = m.Quantite,
                emballage = m.EmballageId is { } e ? emballages.GetValueOrDefault(e) : null,
                description = m.Description,
            }),
            quantite = d.Quantite,
            poids_kg = d.PoidsKg,
            ml = d.Ml,
            palettes_europe = d.PalettesConsignees ? d.PalettesNombre : null,
            adr = d.Adr,
            enlevement_par = ligne.EnlevementPar,
            livraison_par = ligne.LivraisonPar,
            commentaires = d.Commentaires,
            chiffre_affaires_ht = d.TotalVente,
            facture = d.Verrouille ? "oui (client, préfacturation et marchandises bloqués)" : "non",
            cree_le = Date(d.CreeLe.ToLocalTime()),
        });
    }

    public async Task<string> LireTiersAsync(string code)
    {
        var t = await new DepotTiers(b).LireAsync((await TrouverTiersAsync(code)).Id)
                ?? throw new ErreurMetier($"Tiers {code} introuvable.");
        return Texte(new
        {
            code = t.Code,
            raison_sociale = t.RaisonSociale,
            adresse = string.Join(", ", new[] { t.Adresse1, t.Adresse2, t.Adresse3, $"{t.CodePostal} {t.Ville}", t.PaysCode }.Where(x => !string.IsNullOrWhiteSpace(x))),
            telephone = t.Telephone,
            portable = t.Portable,
            email = t.Email,
            contact = t.Contact,
            horaires = t.Horaires,
            informations = t.InfoDocuments,
            a_savoir = t.InfoInfobulle,
            roles = string.Join(", ", new[] { t.EstDonneurOrdre ? "client" : null, t.EstSousTraitant ? "sous-traitant" : null,
                t.EstChauffeur ? "chauffeur" : null, t.EstCorrespondant ? "correspondant" : null }.Where(x => x is not null)),
            actif = t.Actif,
            bloque = t.Bloque ? t.MotifBlocage ?? "oui" : null,
        });
    }

    public async Task<string> ListesDeChoixAsync()
    {
        var dep = new DepotDossiers(b);
        return Texte(new
        {
            sens = (await dep.SensAsync()).Select(x => new { code = x.Code, libelle = x.Libelle }),
            services = (await dep.ServicesAsync()).Select(x => new { code = x.Code, libelle = x.Libelle }),
            emballages = (await dep.EmballagesAsync()).Select(x => new { code = x.Code, libelle = x.Libelle }),
            statuts_manuels = (await dep.StatutsAsync()).Where(s => s.Manuel && !s.MarqueLivre).Select(x => new { code = x.Code, libelle = x.Libelle }),
        });
    }

    // ------------------------------------------------------------------ écriture

    public async Task<string> CreerDossierAsync(string donneurOrdre, ChampsDossier c)
    {
        var dep = new DepotDossiers(b);
        var d = await dep.NouveauAsync();
        d.DonneurOrdreId = (await TrouverTiersAsync(donneurOrdre, RoleTiers.DonneurOrdre)).Id;
        await dep.AppliquerDefautsDonneurOrdreAsync(d, d.DonneurOrdreId.Value);
        await AppliquerAsync(d, c);
        if (d.ExpediteurId is null && d.ExpediteurPonctuel is null)
            throw new ErreurMetier("Indiquez l'expéditeur (code tiers ou adresse ponctuelle).");
        if (d.DestinataireId is null && d.DestinatairePonctuel is null)
            throw new ErreurMetier("Indiquez le destinataire (code tiers ou adresse ponctuelle).");
        await dep.CreerAsync(d);
        return $"Dossier {d.Numero} créé. " + await LireDossierAsync(d.Numero);
    }

    public async Task<string> ModifierDossierAsync(string numero, ChampsDossier c)
    {
        var (d, _) = await DossierAsync(numero);
        await AppliquerAsync(d, c);
        await new DepotDossiers(b).ModifierAsync(d);
        return $"Dossier {d.Numero} modifié. " + await LireDossierAsync(d.Numero);
    }

    public async Task<string> ChangerStatutAsync(string numero, string statut)
    {
        var (d, _) = await DossierAsync(numero);
        var s = (await new DepotDossiers(b).StatutsAsync()).Where(x => x.Manuel)
                    .FirstOrDefault(x => Egal(x.Code, statut) || Egal(x.Libelle, statut))
                ?? throw new ErreurMetier($"Statut « {statut} » inconnu ou non modifiable à la main. Voir listes_de_choix.");
        // Passer un dossier en livré reste manuel (décision du 16/12/2026) : la base le refuse aussi.
        if (s.MarqueLivre) throw new ErreurMetier($"Claude ne passe pas un dossier en « {s.Libelle} » : c'est à faire à la main dans FG Transports.");
        await new DepotDossiers(b).PoserStatutAsync(d.Id, s.Id);
        return $"Dossier {d.Numero} : statut « {s.Libelle} ».";
    }

    // ------------------------------------------------------------------ outils

    private async Task AppliquerAsync(FicheDossier d, ChampsDossier c)
    {
        var dep = new DepotDossiers(b);
        if (c.Expediteur is not null) { d.ExpediteurId = (await TrouverTiersAsync(c.Expediteur)).Id; d.ExpediteurPonctuel = null; }
        if (c.ExpediteurPonctuel is { } ep) { d.ExpediteurPonctuel = Ponctuelle(ep); d.ExpediteurId = null; }
        if (c.Destinataire is not null) { d.DestinataireId = (await TrouverTiersAsync(c.Destinataire)).Id; d.DestinatairePonctuel = null; }
        if (c.DestinatairePonctuel is { } dp) { d.DestinatairePonctuel = Ponctuelle(dp); d.DestinataireId = null; }
        if (c.DateEnlevement is not null) d.DateEnlevement = LireDate(c.DateEnlevement, "date d'enlèvement");
        if (c.DateLivraison is not null) d.DateLivraison = LireDate(c.DateLivraison, "date de livraison");
        if (c.RefEnlevement is not null) d.RefEnlevement = c.RefEnlevement.Trim();
        if (c.RefLivraison is not null) d.RefLivraison = c.RefLivraison.Trim();
        if (c.ImperatifEnlevement is not null) d.ImperatifEnlevement = c.ImperatifEnlevement.Trim();
        if (c.ImperatifLivraison is not null) d.ImperatifLivraison = c.ImperatifLivraison.Trim();
        if (c.Sens is not null) d.SensId = Choisir(await dep.SensAsync(), c.Sens, "sens");
        if (c.Service is not null) d.ServiceId = Choisir(await dep.ServicesAsync(), c.Service, "service");
        if (c.PoidsKg is not null) d.PoidsKg = c.PoidsKg;
        if (c.Commentaires is not null) d.Commentaires = c.Commentaires;
        if (c.Marchandises is not null)
        {
            var emballages = await dep.EmballagesAsync();
            d.Marchandises = c.Marchandises.Select((m, i) => new MarchandiseDossier
            {
                Ordre = i + 1,
                Quantite = m.Quantite,
                Description = m.Description,
                EmballageId = string.IsNullOrWhiteSpace(m.Emballage) ? null
                    : (emballages.FirstOrDefault(e => Egal(e.Code, m.Emballage) || Egal(e.Libelle, m.Emballage))
                       ?? throw new ErreurMetier($"Emballage « {m.Emballage} » inconnu. Voir listes_de_choix.")).Id,
            }).ToList();
        }
    }

    private static AdressePonctuelle Ponctuelle(AdresseClaude a)
    {
        if (string.IsNullOrWhiteSpace(a.Nom) || string.IsNullOrWhiteSpace(a.Ville))
            throw new ErreurMetier("Une adresse ponctuelle doit avoir au moins un nom et une ville.");
        return new AdressePonctuelle(a.Nom.Trim(), a.Adresse?.Trim(), null, null, (a.CodePostal ?? "").Trim(), a.Ville.Trim(),
            string.IsNullOrWhiteSpace(a.Pays) ? "FR" : a.Pays.Trim().ToUpperInvariant(), a.Telephone, a.Contact);
    }

    private async Task<(FicheDossier Fiche, DossierLigne Ligne)> DossierAsync(string numero)
    {
        var dep = new DepotDossiers(b);
        var id = await dep.IdParNumeroAsync(numero.Trim()) ?? throw new ErreurMetier($"Dossier {numero} introuvable.");
        return ((await dep.LireAsync(id))!, (await dep.LireLigneAsync(id))!);
    }

    /// <summary>Un tiers par son code exact, sinon par recherche s'il n'y en a qu'un. Sinon on demande de préciser.</summary>
    private async Task<TiersLigne> TrouverTiersAsync(string saisie, RoleTiers role = RoleTiers.Tous)
    {
        var dep = new DepotTiers(b);
        if (await dep.LireParCodeAsync(saisie.Trim().ToUpperInvariant()) is { } exact && exact.FusionneDansId is null)
            return (await dep.LireLigneAsync(exact.Id))!;
        var r = await dep.RechercherAsync(saisie, role, 8);
        return r.Count switch
        {
            1 => r[0],
            0 => throw new ErreurMetier($"Aucun tiers ne correspond à « {saisie} »."),
            _ => throw new ErreurMetier($"Plusieurs tiers correspondent à « {saisie} » : " +
                                        string.Join(" ; ", r.Select(t => $"{t.Code} ({t.RaisonSociale}, {t.Ville})")) + ". Précisez le code."),
        };
    }

    private static long Choisir(IReadOnlyList<ElementCode> liste, string saisie, string quoi)
        => (liste.FirstOrDefault(x => Egal(x.Code, saisie) || Egal(x.Libelle, saisie))
            ?? throw new ErreurMetier($"{quoi} « {saisie} » inconnu. Choix possibles : {string.Join(", ", liste.Select(x => x.Code))}.")).Id;

    private static bool Egal(string a, string? b) => string.Equals(a.Trim(), b?.Trim(), StringComparison.OrdinalIgnoreCase);

    public static DateTime? LireDate(string? s, string quoi)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var fr = CultureInfo.GetCultureInfo("fr-FR");
        if (DateTime.TryParseExact(s.Trim(), ["dd/MM/yyyy", "d/M/yyyy", "yyyy-MM-dd", "dd/MM/yy"], fr, DateTimeStyles.None, out var d)) return d.Date;
        throw new ErreurMetier($"{quoi} illisible : « {s} » (attendu : jj/mm/aaaa).");
    }
}
