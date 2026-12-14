using System.Globalization;
using Dapper;
using FgTransports.Documents;
using FgTransports.Domaine.Tiers;

namespace FgTransports.Donnees.Depots;

public sealed class LigneImpression
{
    public DateTime CreeLe { get; set; }
    public string Document { get; set; } = "";
    public string Mode { get; set; } = "";
    public string? Imprimante { get; set; }
    public int? Exemplaires { get; set; }
    public string? Destinataire { get; set; }
    public string? Par { get; set; }
    public DateTime CreeLeLocal => CreeLe.ToLocalTime();
}

/// <summary>Prépare les données des documents (CMR, manifeste, étiquettes, confirmation d'affrètement) et note les impressions.</summary>
public sealed class DepotImpressions(Base b)
{
    // ------------------------------------------------------------------ éléments communs

    private sealed class LigneSociete
    {
        public string RaisonSociale { get; set; } = "";
        public string? FormeJuridique { get; set; }
        public string? Adresse1 { get; set; }
        public string? CodePostal { get; set; }
        public string? Ville { get; set; }
        public string? PaysCode { get; set; }
        public string? Telephone { get; set; }
        public string? Email { get; set; }
        public string? Capital { get; set; }
        public string? Ape { get; set; }
        public string? TvaIntra { get; set; }
        public string? Siret { get; set; }
        public byte[]? Logo { get; set; }
    }

    public Task<SocieteDoc> SocieteAsync()
        => b.AvecConnexionAsync(async c =>
        {
            var s = await c.QueryFirstAsync<LigneSociete>("select * from fg.societes order by par_defaut desc, id limit 1");
            return new SocieteDoc(s.RaisonSociale, s.FormeJuridique, s.Adresse1, s.CodePostal, s.Ville, s.PaysCode, s.Telephone, s.Email, s.Capital,
                s.Ape, s.TvaIntra, s.Siret, s.Logo);
        });

    public async Task<string> ParametreAsync(string cle, string defaut = "")
        => await b.AvecConnexionAsync(c => c.ExecuteScalarAsync<string?>("select valeur from fg.parametres where cle = @cle", new { cle })) ?? defaut;

    public async Task<FormatsDoc> FormatsAsync()
    {
        static double Lire(string v, double d) => double.TryParse(v.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && x > 20 ? x : d;
        return new FormatsDoc(Lire(await ParametreAsync("etiquette.largeur_mm"), 100), Lire(await ParametreAsync("etiquette.hauteur_mm"), 150));
    }

    internal static AdresseDoc Adresse(FicheTiers? t, AdressePonctuelle? p)
    {
        if (p is not null)
            return new AdresseDoc(p.Nom, new[] { p.Adresse1, p.Adresse2, p.Adresse3 }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!).ToList(),
                p.CodePostal, p.Ville, p.PaysCode, p.Telephone, p.Contact);
        if (t is null) return AdresseDoc.Vide;
        return new AdresseDoc(t.RaisonSociale, new[] { t.Adresse1, t.Adresse2, t.Adresse3 }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!).ToList(),
            t.CodePostal, t.Ville, t.PaysCode, t.Telephone ?? t.Portable, string.Join(" / ", new[] { t.Horaires, t.InfoDocuments }.Where(x => !string.IsNullOrWhiteSpace(x))),
            t.Email, t.Code);
    }

    private async Task<FicheTiers?> Tiers(long? id) => id is { } i ? await new DepotTiers(b).LireAsync(i) : null;

    private async Task<Dictionary<long, string>> EmballagesAsync()
        => (await b.AvecConnexionAsync(c => c.QueryAsync<(long, string)>("select id, libelle from fg.emballages"))).ToDictionary(x => x.Item1, x => x.Item2);

    private static string Detail(Domaine.Dossiers.FicheDossier d, Dictionary<long, string> emballages, bool complet = true)
    {
        var colis = string.Join(" + ", d.Marchandises.Where(m => m.Quantite != 0 || m.EmballageId is not null)
            .Select(m => $"{m.Quantite.ToString("0.##", CultureInfo.GetCultureInfo("fr-FR"))} {(m.EmballageId is { } e ? emballages.GetValueOrDefault(e) : "colis")}"));
        return complet
            ? $"{colis}\n{d.PoidsKg?.ToString("N0", CultureInfo.GetCultureInfo("fr-FR"))} kg / {d.VolumeM3?.ToString("N2", CultureInfo.GetCultureInfo("fr-FR")) ?? "0,00"} m3 / {d.Ml.ToString("N2", CultureInfo.GetCultureInfo("fr-FR"))} ml"
            : colis;
    }

    /// <summary>
    /// Instructions imprimées : l'ADR en premier (sauf sur la CMR, qui l'imprime à part, en rouge), puis les lignes des
    /// cases cochées, puis le texte libre (même règle que fg.texte_instructions).
    /// </summary>
    private async Task<string> InstructionsAsync(Domaine.Dossiers.FicheDossier d, bool avecAdr = true)
    {
        var texte = await b.AvecConnexionAsync(c => c.ExecuteScalarAsync<string?>("select fg.texte_instructions(@cochees, @date::date, @libre)",
            new { cochees = d.InstructionsCochees, date = d.DateLivraison, libre = d.Commentaires }));
        var lignes = new List<string>();
        if (avecAdr && d.Adr) lignes.Add(LigneAdr(d));
        if (!string.IsNullOrWhiteSpace(texte)) lignes.Add(texte!);
        if (d.Hayon && !(texte ?? "").Contains("HAY", StringComparison.OrdinalIgnoreCase)) lignes.Add("HAYON");
        return string.Join("\n", lignes);
    }

    internal static string LigneAdr(Domaine.Dossiers.FicheDossier d) => $"ADR : UN {d.AdrOnu} {d.AdrDesignation} classe {d.AdrClasse}";

    // ------------------------------------------------------------------ CMR

    public async Task<CmrDoc> CmrAsync(long dossierId)
    {
        var d = await new DepotDossiers(b).LireAsync(dossierId) ?? throw new ErreurMetier("Ce dossier n'existe plus.");
        var emb = await EmballagesAsync();
        var donneur = await Tiers(d.DonneurOrdreId);
        var m = await new DepotPalettes(b).DuDossierAsync(dossierId);
        return new CmrDoc(d.Numero, donneur?.RaisonSociale, Adresse(await Tiers(d.ExpediteurId), d.ExpediteurPonctuel),
            Adresse(await Tiers(d.DestinataireId), d.DestinatairePonctuel), d.DateEnlevement, d.DateLivraison, d.RefEnlevement, d.RefLivraison,
            d.Marchandises.Where(m => m.Quantite != 0 || m.EmballageId is not null)
                .Select(m => new LigneColisDoc(m.Quantite, m.EmballageId is { } e ? emb.GetValueOrDefault(e) ?? "" : "colis", m.Description)).ToList(),
            d.Quantite, d.PoidsKg, d.VolumeM3, d.Ml, await InstructionsAsync(d, avecAdr: false), d.PalettesConsignees,
            // Retour de test n°45 : tant que la grille n'a pas été enregistrée, la CMR imprime ce qui est prévu au dossier
            // (palettes consignées : autant de chargées chez l'expéditeur que de livrées au destinataire), comme la grille le propose.
            m is not null ? new PalettesEuropeDoc(m.Chargees, m.Rendues, m.Livrees, m.Recues)
                : d.PalettesConsignees && d.PalettesNombre is > 0 ? new PalettesEuropeDoc(d.PalettesNombre, null, d.PalettesNombre, null) : null,
            d.Adr ? new AdrDoc(d.AdrOnu, d.AdrClasse, d.AdrGroupe, d.AdrDesignation, d.AdrQuantite) : null,
            await SocieteAsync());
    }

    // ------------------------------------------------------------------ étiquettes (une par colis / palette)

    public async Task<IReadOnlyList<EtiquetteDoc>> EtiquettesAsync(IEnumerable<long> dossiers)
    {
        var societe = await SocieteAsync();
        var liste = new List<EtiquetteDoc>();
        foreach (var id in dossiers)
        {
            var d = await new DepotDossiers(b).LireAsync(id);
            if (d is null) continue;
            var dest = await Tiers(d.DestinataireId);
            var destAdr = Adresse(dest, d.DestinatairePonctuel);
            var exp = Adresse(await Tiers(d.ExpediteurId), d.ExpediteurPonctuel);
            var total = Math.Max(1, (int)Math.Ceiling(d.Quantite));
            var dep = GrosNumeroEtiquette(destAdr.Pays, destAdr.CodePostal);
            for (var i = 1; i <= total; i++)
                liste.Add(new EtiquetteDoc(d.Numero, dest?.Code ?? "PONCTUEL", dep, exp, d.RefLivraison, destAdr, d.RefEnlevement, i, total, societe));
        }
        return liste;
    }

    /// <summary>
    /// Gros numéro de l'étiquette (tri des colis) : le département en France (2A/2B en Corse, 971… outre-mer),
    /// le code du pays à l'étranger (une adresse belge « 1000 » ne part pas dans l'Aube).
    /// </summary>
    public static string? GrosNumeroEtiquette(string? pays, string? codePostal)
    {
        var p = string.IsNullOrWhiteSpace(pays) ? "FR" : pays.Trim().ToUpperInvariant();
        if (p != "FR") return p;
        return Domaine.Tarifs.GrilleTarifaire.Departement("FR", codePostal)
               ?? ((codePostal ?? "").Length >= 2 ? codePostal![..2] : codePostal);
    }

    /// <summary>
    /// Sous-traitant d'une ligne d'achat, comme pour les factures fournisseurs attendues (fg.v_achats_attendus) :
    /// le sien, sinon « Livraison par », sinon « Enlèvement par » (ces deux-là seulement s'ils sont sous-traitants,
    /// pas nos chauffeurs ni nos agences).
    /// </summary>
    public static long? SousTraitantDeLaLigne(long? sousTraitantLigne, long? livraisonPar, long? enlevementPar)
        => sousTraitantLigne ?? livraisonPar ?? enlevementPar;

    /// <summary>
    /// Destinataire proposé pour le mail des documents d'un dossier (CMR, étiquettes) : l'e-mail du contact
    /// du donneur d'ordre (retour de test n°21). Null s'il n'y en a pas.
    /// </summary>
    public async Task<string?> EmailDonneurOrdreAsync(long dossierId)
    {
        var d = await new DepotDossiers(b).LireAsync(dossierId);
        var t = await Tiers(d?.DonneurOrdreId);
        return string.IsNullOrWhiteSpace(t?.Email) ? null : t.Email.Trim();
    }

    // ------------------------------------------------------------------ confirmation d'affrètement

    /// <summary>
    /// Confirmation pour le sous-traitant d'un dossier. Le mode suit « Enlèvement par » / « Livraison par » :
    /// s'il fait les deux, confirmation complète.
    /// </summary>
    public async Task<(ConfirmationDoc Doc, string? Email)> ConfirmationAsync(long dossierId, long? sousTraitantId = null)
    {
        var d = await new DepotDossiers(b).LireAsync(dossierId) ?? throw new ErreurMetier("Ce dossier n'existe plus.");
        var stId = sousTraitantId ?? d.LivraisonParId ?? d.EnlevementParId
                   ?? throw new ErreurMetier("Aucun sous-traitant dans « Enlèvement par » ou « Livraison par » : la confirmation d'affrètement n'a pas de destinataire.");
        var st = await Tiers(stId);
        var mode = d.EnlevementParId == stId && d.LivraisonParId == stId ? ModeConfirmation.Complet
            : d.EnlevementParId == stId ? ModeConfirmation.Enlevement
            : d.LivraisonParId == stId ? ModeConfirmation.Livraison : ModeConfirmation.Complet;
        // Seulement les achats de CE sous-traitant (même règle que les factures fournisseurs attendues) : jamais le prix d'un autre.
        static bool Affrete(FicheTiers? t) => t is { EstSousTraitant: true, EstChauffeur: false, EstAgence: false };
        var livraison = Affrete(await Tiers(d.LivraisonParId)) ? d.LivraisonParId : null;
        var enlevement = Affrete(await Tiers(d.EnlevementParId)) ? d.EnlevementParId : null;
        var prixAchat = d.Prefacturation.Where(p => SousTraitantDeLaLigne(p.SousTraitantId, livraison, enlevement) == stId).Sum(p => p.Achat);
        var exploitant = await b.AvecConnexionAsync(c => c.QuerySingleAsync<(string Nom, string? Tel, string? Mail)>(
            "select btrim(coalesce(prenom, '') || ' ' || nom), telephone, email from fg.utilisateurs where id = @id", new { id = b.Session.UtilisateurId }));
        var societe = await SocieteAsync();
        var emb = await EmballagesAsync();
        var stAdr = Adresse(st, null);
        var doc = new ConfirmationDoc(d.Numero, mode, exploitant.Nom.ToUpperInvariant(), exploitant.Tel ?? societe.Telephone, exploitant.Mail ?? societe.Email,
            stAdr with { Info = st?.Email }, d.PalettesConsignees ? d.PalettesNombre ?? (int)d.Quantite : null,
            Adresse(await Tiers(d.ExpediteurId), d.ExpediteurPonctuel), d.DateEnlevement, d.RefLivraison, d.RefEnlevement,
            Adresse(await Tiers(d.DestinataireId), d.DestinatairePonctuel), d.DateLivraison, null, Detail(d, emb, false), d.PoidsKg, d.Ml,
            await InstructionsAsync(d), prixAchat > 0 ? prixAchat : null,
            await ParametreAsync("affretement.conditions"), await ParametreAsync("affretement.consignes"), societe);
        return (doc, st?.Email);
    }

    public async Task<(string Objet, string Texte)> MailConfirmationAsync(string numero)
    {
        string Remplacer(string s) => s.Replace("{numero}", numero).Replace("{utilisateur}", b.Session.NomComplet);
        return (Remplacer(await ParametreAsync("outlook.objet_confirmation", "Confirmation d'affrètement n° {numero}")),
                Remplacer(await ParametreAsync("outlook.texte_confirmation", "Bonjour,\n\nVeuillez trouver ci-joint notre confirmation d'affrètement n° {numero}.\n\nCordialement,\n{utilisateur}")));
    }

    // ------------------------------------------------------------------ manifeste et documents d'un groupage

    public async Task<ManifesteDoc> ManifesteAsync(long groupageId)
    {
        var g = await new DepotGroupages(b).LireAsync(groupageId) ?? throw new ErreurMetier("Ce groupage n'existe plus.");
        var contenu = await new DepotGroupages(b).ContenuAsync(groupageId);
        var emb = await EmballagesAsync();
        var lignes = new List<LigneManifesteDoc>();
        decimal colis = 0, poids = 0, ml = 0;
        foreach (var dossierId in contenu.Select(c => c.DossierId).Distinct())
        {
            var d = await new DepotDossiers(b).LireAsync(dossierId);
            if (d is null) continue;
            var donneur = await Tiers(d.DonneurOrdreId);
            lignes.Add(new LigneManifesteDoc(donneur?.RaisonSociale ?? "", d.Numero, Adresse(await Tiers(d.ExpediteurId), d.ExpediteurPonctuel),
                Adresse(await Tiers(d.DestinataireId), d.DestinatairePonctuel), Detail(d, emb), await InstructionsAsync(d)));
            colis += d.Quantite; poids += d.PoidsKg ?? 0; ml += d.Ml;
        }
        var chauffeur = await Tiers(g.ChauffeurId);
        var semi = g.RemorqueId is { } r ? await b.AvecConnexionAsync(c => c.ExecuteScalarAsync<string?>("select immatriculation from fg.vehicules where id = @r", new { r })) : null;
        return new ManifesteDoc(g.Numero, chauffeur?.Code, g.Nature, g.DateDepart, g.DateArrivee,
            colis, poids, ml, semi, lignes, await SocieteAsync());
    }

    public async Task<IReadOnlyList<long>> DossiersDuGroupageAsync(long groupageId)
        => (await new DepotGroupages(b).ContenuAsync(groupageId)).Select(c => c.DossierId).Distinct().ToList();

    // ------------------------------------------------------------------ historique

    public Task NoterAsync(string objetType, long objetId, string document, string mode, string? imprimante = null, int? exemplaires = null, string? destinataire = null)
        => b.AvecConnexionAsync(c => c.ExecuteAsync(
            "insert into fg.impressions (objet_type, objet_id, document, mode, imprimante, exemplaires, destinataire) values (@objetType, @objetId, @document, @mode, @imprimante, @exemplaires, @destinataire)",
            new { objetType, objetId, document, mode, imprimante, exemplaires, destinataire }));

    public Task<IReadOnlyList<LigneImpression>> HistoriqueAsync(string objetType, long objetId)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<LigneImpression>)(await c.QueryAsync<LigneImpression>(
            """
            select i.cree_le, i.document, i.mode, i.imprimante, i.exemplaires, i.destinataire, u.login as par
              from fg.impressions i left join fg.utilisateurs u on u.id = i.cree_par
             where i.objet_type = @objetType and i.objet_id = @objetId order by i.id desc
            """, new { objetType, objetId })).AsList());

    public Task DefinirLogoAsync(byte[]? logo)
        => b.AvecConnexionAsync(c => c.ExecuteAsync("select fg.definir_logo((select id from fg.societes order by par_defaut desc, id limit 1), @logo)", new { logo }));
}
