using Dapper;
using FgTransports.Domaine.Tiers;
using Npgsql;

namespace FgTransports.Donnees.Depots;

/// <summary>Ligne de la liste des tiers.</summary>
public sealed class TiersLigne
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string RaisonSociale { get; set; } = "";
    public string? Adresse1 { get; set; }
    public string CodePostal { get; set; } = "";
    public string Ville { get; set; } = "";
    public string PaysCode { get; set; } = "";
    public string? Telephone { get; set; }
    public string? Email { get; set; }
    public string? Siren { get; set; }
    public string? TvaIntra { get; set; }
    public bool EstDonneurOrdre { get; set; }
    public bool EstSousTraitant { get; set; }
    public bool EstChauffeur { get; set; }
    public bool EstCorrespondant { get; set; }
    public bool EstAgence { get; set; }
    public bool Actif { get; set; }
    public bool Bloque { get; set; }
    public string? MotifBlocage { get; set; }
    public string? InfoInfobulle { get; set; }
    public string? FusionneDansCode { get; set; }
    public DateTime CreeLe { get; set; }

    public string Roles => string.Join(", ", new[]
    {
        EstDonneurOrdre ? "Donneur d'ordre" : null, EstSousTraitant ? "Sous-traitant" : null, EstChauffeur ? "Chauffeur" : null,
        EstCorrespondant ? "Correspondant" : null, EstAgence ? "Agence" : null,
    }.Where(x => x is not null));

    public string Etat => FusionneDansCode is not null ? $"Fusionné dans {FusionneDansCode}" : Bloque ? "Bloqué" : Actif ? "Actif" : "Inactif";

    public DateTime CreeLeLocal => CreeLe.ToLocalTime();
}

public sealed class ResultatFusion
{
    public string Table { get; set; } = "";
    public long Lignes { get; set; }
}

/// <summary>Rôle recherché dans le choix d'un tiers.</summary>
public enum RoleTiers { Tous, DonneurOrdre, SousTraitant, Chauffeur, Correspondant, Agence, SousTraitantOuChauffeur }


public sealed class DepotTiers(Base b)
{
    // Colonnes modifiables : nom de colonne → nom de propriété de FicheTiers.
    private static readonly (string Col, string Prop)[] Colonnes =
    [
        ("code", nameof(FicheTiers.Code)), ("raison_sociale", nameof(FicheTiers.RaisonSociale)),
        ("adresse1", nameof(FicheTiers.Adresse1)), ("adresse2", nameof(FicheTiers.Adresse2)), ("adresse3", nameof(FicheTiers.Adresse3)),
        ("code_postal", nameof(FicheTiers.CodePostal)), ("ville", nameof(FicheTiers.Ville)), ("pays_code", nameof(FicheTiers.PaysCode)),
        ("fact_raison_sociale", nameof(FicheTiers.FactRaisonSociale)), ("fact_adresse1", nameof(FicheTiers.FactAdresse1)),
        ("fact_adresse2", nameof(FicheTiers.FactAdresse2)), ("fact_adresse3", nameof(FicheTiers.FactAdresse3)),
        ("fact_code_postal", nameof(FicheTiers.FactCodePostal)), ("fact_ville", nameof(FicheTiers.FactVille)),
        ("fact_pays_code", nameof(FicheTiers.FactPaysCode)),
        ("telephone", nameof(FicheTiers.Telephone)), ("portable", nameof(FicheTiers.Portable)), ("fax", nameof(FicheTiers.Fax)),
        ("email", nameof(FicheTiers.Email)), ("email_facturation", nameof(FicheTiers.EmailFacturation)), ("site_web", nameof(FicheTiers.SiteWeb)),
        ("siren", nameof(FicheTiers.Siren)), ("tva_intra", nameof(FicheTiers.TvaIntra)), ("ape", nameof(FicheTiers.Ape)),
        ("horaires", nameof(FicheTiers.Horaires)), ("contact", nameof(FicheTiers.Contact)),
        ("info_documents", nameof(FicheTiers.InfoDocuments)), ("info_infobulle", nameof(FicheTiers.InfoInfobulle)),
        ("memo_interne", nameof(FicheTiers.MemoInterne)),
        ("demat_adresse_vente", nameof(FicheTiers.DematAdresseVente)), ("demat_adresse_achat", nameof(FicheTiers.DematAdresseAchat)),
        ("hors_reforme", nameof(FicheTiers.HorsReforme)), ("hors_reforme_motif", nameof(FicheTiers.HorsReformeMotif)),
        ("est_donneur_ordre", nameof(FicheTiers.EstDonneurOrdre)), ("est_sous_traitant", nameof(FicheTiers.EstSousTraitant)),
        ("est_chauffeur", nameof(FicheTiers.EstChauffeur)), ("est_correspondant", nameof(FicheTiers.EstCorrespondant)),
        ("est_agence", nameof(FicheTiers.EstAgence)),
        ("actif", nameof(FicheTiers.Actif)), ("bloque", nameof(FicheTiers.Bloque)), ("pas_doublon", nameof(FicheTiers.PasDoublon)), ("motif_blocage", nameof(FicheTiers.MotifBlocage)),
        ("facturable_defaut", nameof(FicheTiers.FacturableDefaut)), ("service_defaut_id", nameof(FicheTiers.ServiceDefautId)), ("langue", nameof(FicheTiers.Langue)),
        ("ref_facture_obligatoire", nameof(FicheTiers.RefFactureObligatoire)), ("ref_facture_libelle", nameof(FicheTiers.RefFactureLibelle)),
        ("hayon_defaut", nameof(FicheTiers.HayonDefaut)), ("palettes_europe_defaut", nameof(FicheTiers.PalettesEuropeDefaut)),
        ("adr_defaut", nameof(FicheTiers.AdrDefaut)), ("description_marchandises", nameof(FicheTiers.DescriptionMarchandises)), ("cmr_jointes_facture_defaut", nameof(FicheTiers.CmrJointesFactureDefaut)), ("cmr_mail_separe", nameof(FicheTiers.CmrMailSepare)),
        ("delai_paiement_jours", nameof(FicheTiers.DelaiPaiementJours)), ("fin_de_mois", nameof(FicheTiers.FinDeMois)), ("regime_tva", nameof(FicheTiers.RegimeTva)),
        ("mode_reglement_id", nameof(FicheTiers.ModeReglementId)),
        ("compte_general_client", nameof(FicheTiers.CompteGeneralClient)), ("compte_auxiliaire_client", nameof(FicheTiers.CompteAuxiliaireClient)),
        ("delai_paiement_fournisseur_jours", nameof(FicheTiers.DelaiPaiementFournisseurJours)),
        ("mode_reglement_fournisseur_id", nameof(FicheTiers.ModeReglementFournisseurId)),
        ("compte_general_fournisseur", nameof(FicheTiers.CompteGeneralFournisseur)),
        ("compte_auxiliaire_fournisseur", nameof(FicheTiers.CompteAuxiliaireFournisseur)),
        ("latitude", nameof(FicheTiers.Latitude)), ("longitude", nameof(FicheTiers.Longitude)),
    ];

    private static readonly string SqlInsert =
        $"insert into fg.tiers ({string.Join(", ", Colonnes.Select(c => c.Col))}) values ({string.Join(", ", Colonnes.Select(c => "@" + c.Prop))}) returning id, version";

    private static readonly string SqlUpdate =
        $"update fg.tiers set {string.Join(", ", Colonnes.Select(c => $"{c.Col} = @{c.Prop}"))} where id = @Id and version = @Version returning version";

    private const string SqlListe = """
        select t.id, t.code, t.raison_sociale, t.adresse1, t.code_postal, t.ville, t.pays_code, t.telephone, t.email, t.siren, t.tva_intra,
               t.est_donneur_ordre, t.est_sous_traitant, t.est_chauffeur, t.est_correspondant, t.est_agence,
               t.actif, t.bloque, t.motif_blocage, t.info_infobulle, f.code as fusionne_dans_code, t.cree_le
          from fg.tiers t left join fg.tiers f on f.id = t.fusionne_dans_id
        """;

    public Task<IReadOnlyList<TiersLigne>> ListerAsync(bool inclureInactifs = false)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<TiersLigne>)(await c.QueryAsync<TiersLigne>(
            SqlListe + (inclureInactifs ? "" : " where t.actif and t.fusionne_dans_id is null") + " order by t.code")).AsList());

    /// <summary>Nombre de tiers actifs (accueil) : compté par la base, sans charger la liste (audit du 18/12/2026).</summary>
    public Task<long> CompterActifsAsync()
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>("select count(*) from fg.tiers t where t.actif and t.fusionne_dans_id is null"));

    public Task<TiersLigne?> LireLigneAsync(long id)
        => b.AvecConnexionAsync(c => c.QuerySingleOrDefaultAsync<TiersLigne>(SqlListe + " where t.id = @id", new { id }));

    /// <summary>
    /// Nouveauté Winfret V.6 n°06 (« DEMAT : ANOMALIE SIREN ») : clients et sous-traitants actifs dont le SIREN manque ou
    /// est faux pour la facture électronique (règle dans <see cref="Domaine.Tiers.Dematerialisation"/>).
    /// </summary>
    public async Task<IReadOnlyList<AnomalieSiren>> AnomaliesSirenAsync()
    {
        var l = await b.AvecConnexionAsync(c => c.QueryAsync<AnomalieSiren>(
            """
            select id, code, raison_sociale, pays_code, siren, tva_intra, hors_reforme,
                   coalesce(nullif(btrim(demat_adresse_vente), ''), nullif(btrim(demat_adresse_achat), '')) as adresse_electronique,
                   concat_ws(' / ', case when est_donneur_ordre then 'Client' end,
                             case when est_sous_traitant and not est_chauffeur and not est_agence then 'Sous-traitant' end) as role
              from fg.tiers
             where actif and fusionne_dans_id is null
               and (est_donneur_ordre or (est_sous_traitant and not est_chauffeur and not est_agence))
             order by code
            """));
        var r = new List<AnomalieSiren>();
        foreach (var t in l)
        {
            t.Anomalie = Domaine.Tiers.Dematerialisation.Anomalie(t.PaysCode, t.Siren, t.TvaIntra, t.HorsReforme, t.AdresseElectronique) ?? "";
            if (t.Anomalie.Length > 0) r.Add(t);
        }
        return r;
    }

    public Task<FicheTiers?> LireAsync(long id)
        => b.AvecConnexionAsync(c => c.QuerySingleOrDefaultAsync<FicheTiers>("select * from fg.tiers where id = @id", new { id }));

    public Task<FicheTiers?> LireParCodeAsync(string code)
        => b.AvecConnexionAsync(c => c.QuerySingleOrDefaultAsync<FicheTiers>("select * from fg.tiers where code = upper(@code)", new { code }));

    /// <summary>Codes déjà pris qui commencent par <paramref name="prefixe"/> (pour proposer un code libre).</summary>
    public Task<IReadOnlySet<string>> CodesCommencantParAsync(string prefixe)
        => b.AvecConnexionAsync(async c => (IReadOnlySet<string>)(await c.QueryAsync<string>(
            "select code from fg.tiers where code like @p", new { p = prefixe.Replace("_", "\\_").Replace("%", "\\%") + "%" })).ToHashSet());

    private static void NormaliserCodesPostaux(FicheTiers t)
    {
        t.CodePostal = CodesPostaux.Normaliser(t.PaysCode, t.CodePostal) ?? "";
        t.FactCodePostal = CodesPostaux.Normaliser(string.IsNullOrWhiteSpace(t.FactPaysCode) ? t.PaysCode : t.FactPaysCode, t.FactCodePostal);
    }

    public async Task<FicheTiers> CreerAsync(FicheTiers t)
    {
        VerifierObligatoires(t);
        t.Code = GenerateurCodeTiers.MettreEnForme(t.Code);
        NormaliserCodesPostaux(t);
        var (id, version) = await b.AvecConnexionAsync(c => c.QuerySingleAsync<(long, int)>(SqlInsert, t));
        t.Id = id;
        t.Version = version;
        return t;
    }

    /// <summary>Enregistre les modifications. Si quelqu'un d'autre a modifié la fiche entre-temps, rien n'est écrasé.</summary>
    public async Task ModifierAsync(FicheTiers t)
    {
        VerifierObligatoires(t);
        t.Code = GenerateurCodeTiers.MettreEnForme(t.Code);
        NormaliserCodesPostaux(t);
        var nouvelleVersion = await b.AvecConnexionAsync(c => c.QuerySingleOrDefaultAsync<int?>(SqlUpdate, t));
        if (nouvelleVersion is null) throw await ConflitAsync(t.Id, $"Le tiers {t.Code}");
        t.Version = nouvelleVersion.Value;
    }

    public async Task SupprimerAsync(long id, int version)
    {
        var n = await b.AvecConnexionAsync(c => c.ExecuteAsync("delete from fg.tiers where id = @id and version = @version", new { id, version }));
        if (n == 0) throw await ConflitAsync(id, "Ce tiers");
    }

    private async Task<ConflitModificationException> ConflitAsync(long id, string objet)
    {
        var info = await b.AvecConnexionAsync(c => c.QuerySingleOrDefaultAsync<(string? Login, DateTime? Quand)?>(
            """
            select coalesce(btrim(coalesce(u.prenom, '') || ' ' || u.nom), 'quelqu''un'), coalesce(t.modifie_le, t.cree_le)
              from fg.tiers t left join fg.utilisateurs u on u.id = coalesce(t.modifie_par, t.cree_par) where t.id = @id
            """, new { id }));
        return new ConflitModificationException(objet, info?.Login, info?.Quand);
    }

    private static void VerifierObligatoires(FicheTiers t)
    {
        var manquants = t.ChampsObligatoiresManquants();
        if (manquants.Count > 0) throw new ErreurMetier($"À compléter : {string.Join(", ", manquants)}.");
        if (GenerateurCodeTiers.VerifierCodeSaisi(GenerateurCodeTiers.MettreEnForme(t.Code)) is { } err) throw new ErreurMetier(err);
    }

    /// <summary>
    /// Tiers qui ressemblent à <paramref name="t"/> (même SIREN ou TVA, nom proche dans la même ville, même adresse).
    /// La base fait un premier tri rapide, puis la règle métier décide et explique.
    /// </summary>
    public async Task<IReadOnlyList<DoublonProbable>> RechercherDoublonsAsync(FicheTiers t)
    {
        var siren = Identifiants.NormaliserSiren(t.Siren);
        if (siren.Length != 9) siren = Identifiants.SirenDepuisTva(t.TvaIntra);
        var candidats = await b.AvecConnexionAsync(c => c.QueryAsync<EmpreinteTiers>(
            """
            select id, code, raison_sociale as raisonsociale, adresse1, code_postal as codepostal, ville, pays_code as payscode,
                   siren, tva_intra as tva
              from fg.tiers
             where fusionne_dans_id is null and id <> @Id
               and ((@siren <> '' and siren_norm = @siren)
                 or (@tva <> '' and tva_norm = fg.compacter(@tva))
                 or (adresse_norm is not null and adresse_norm = fg.normaliser(@adresse1) || '|' || coalesce(fg.compacter(@cp), ''))
                 or (ville_norm = fg.compacter(@ville) and ext.similarity(raison_sociale_norm, fg.normaliser(@nom)) > 0.25))
             limit 50
            """,
            new { t.Id, siren, tva = Identifiants.NormaliserTva(t.TvaIntra), adresse1 = t.Adresse1, cp = t.CodePostal, ville = t.Ville, nom = t.RaisonSociale }));
        return DetectionDoublons.Rechercher(t.Empreinte(), candidats);
    }

    /// <summary>
    /// Retour de test n°41 : doublons possibles parmi les tiers actifs (non fusionnés), sauf ceux cochés
    /// « Vérifié : pas un doublon ».
    /// </summary>
    public async Task<IReadOnlyList<PaireDoublon>> ChercherDoublonsAsync()
    {
        var tiers = (await b.AvecConnexionAsync(c => c.QueryAsync<EmpreinteTiers>(
            """
            select id, code, raison_sociale as raisonsociale, adresse1, code_postal as codepostal, ville, pays_code as payscode,
                   siren, tva_intra as tva
              from fg.tiers
             where actif and fusionne_dans_id is null and not pas_doublon
            """))).AsList();
        return await Task.Run(() => RechercheDoublonsTiers.Chercher(tiers));
    }

    /// <summary>Coche « Vérifié : pas un doublon » sur ces tiers.</summary>
    public Task MarquerPasDoublonAsync(IReadOnlyCollection<long> ids)
        => b.AvecConnexionAsync(c => c.ExecuteAsync(
            "update fg.tiers set pas_doublon = true where id = any(@ids) and not pas_doublon", new { ids = ids.ToArray() }));

    /// <summary>
    /// Recherche pour le choix d'un tiers dans un dossier : code exact d'abord, puis début de code, puis nom ou ville.
    /// Les tiers inactifs, bloqués ou fusionnés ne sont pas proposés.
    /// </summary>
    public Task<IReadOnlyList<TiersLigne>> RechercherAsync(string saisie, RoleTiers role = RoleTiers.Tous, int limite = 30)
    {
        var filtreRole = role switch
        {
            RoleTiers.DonneurOrdre => " and t.est_donneur_ordre",
            RoleTiers.SousTraitant => " and t.est_sous_traitant",
            RoleTiers.Chauffeur => " and t.est_chauffeur",
            RoleTiers.Correspondant => " and t.est_correspondant",
            RoleTiers.Agence => " and t.est_agence",
            RoleTiers.SousTraitantOuChauffeur => " and (t.est_sous_traitant or t.est_chauffeur)",
            _ => "",
        };
        var s = (saisie ?? "").Trim();
        return b.AvecConnexionAsync(async c => (IReadOnlyList<TiersLigne>)(await c.QueryAsync<TiersLigne>(
            SqlListe + $"""
             where t.actif and t.fusionne_dans_id is null {filtreRole}
               and (t.code like upper(@s) || '%' or t.raison_sociale_norm like '%' || fg.normaliser(@s) || '%'
                    or t.ville_norm like fg.compacter(@s) || '%' or t.code_postal like @s || '%')
             order by (t.code = upper(@s)) desc, (t.code like upper(@s) || '%') desc, t.code
             limit @limite
            """, new { s, limite })).AsList());
    }

    /// <summary>Fusionne deux tiers : tout ce qui pointe vers <paramref name="absorbeId"/> est rattaché à <paramref name="conserveId"/>.</summary>
    public Task<IReadOnlyList<ResultatFusion>> FusionnerAsync(long conserveId, long absorbeId)
        => b.EnTransactionAsync(async (c, tx) => (IReadOnlyList<ResultatFusion>)(await c.QueryAsync<ResultatFusion>(
            "select table_nom as table, lignes from fg.fusionner_tiers(@conserveId, @absorbeId)", new { conserveId, absorbeId }, tx)).AsList());

    /// <summary>Codes des fiches bloquées parmi celles données (avertissement avant une fusion).</summary>
    public Task<IReadOnlyList<string>> CodesBloquesAsync(IReadOnlyCollection<long> ids)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<string>)(await c.QueryAsync<string>(
            "select code from fg.tiers where bloque and id = any(@ids) order by code", new { ids = ids.ToArray() })).AsList());

    /// <summary>
    /// Fusionne un groupe de doublons en une seule opération : soit toutes les fiches sont rattachées à la fiche gardée,
    /// soit aucune (un groupe ne reste jamais fusionné à moitié).
    /// </summary>
    public Task FusionnerGroupeAsync(long conserveId, IReadOnlyList<long> absorbes)
        => b.EnTransactionAsync(async (c, tx) =>
        {
            foreach (var absorbeId in absorbes)
                await c.ExecuteAsync("select count(*) from fg.fusionner_tiers(@conserveId, @absorbeId)", new { conserveId, absorbeId }, tx);
        });

    // ----- RIB (réservés aux droits « tiers.rib » : Compta et Secrétariat) -----

    public Task<IReadOnlyList<RibTiers>> ListerRibAsync(long tiersId)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<RibTiers>)(await c.QueryAsync<RibTiers>(
            "select * from fg.tiers_rib where tiers_id = @tiersId order by par_defaut desc, id", new { tiersId })).AsList());

    public async Task EnregistrerRibAsync(RibTiers r)
    {
        r.Iban = Identifiants.NormaliserIban(r.Iban);
        if (r.Iban.Length == 0) throw new ErreurMetier("L'IBAN est obligatoire.");
        await b.EnTransactionAsync(async (c, tx) =>
        {
            if (r.ParDefaut)
                await c.ExecuteAsync("update fg.tiers_rib set par_defaut = false where tiers_id = @TiersId and id <> @Id and par_defaut", r, tx);
            if (r.Id == 0)
            {
                (r.Id, r.Version) = await c.QuerySingleAsync<(long, int)>(
                    "insert into fg.tiers_rib (tiers_id, titulaire, iban, bic, banque, par_defaut) values (@TiersId, @Titulaire, @Iban, @Bic, @Banque, @ParDefaut) returning id, version", r, tx);
            }
            else
            {
                var v = await c.QuerySingleOrDefaultAsync<int?>(
                    "update fg.tiers_rib set titulaire = @Titulaire, iban = @Iban, bic = @Bic, banque = @Banque, par_defaut = @ParDefaut where id = @Id and version = @Version returning version", r, tx);
                r.Version = v ?? throw new ConflitModificationException("Ce RIB", null, null);
            }
        });
    }

    public async Task SupprimerRibAsync(RibTiers r)
    {
        var n = await b.AvecConnexionAsync(c => c.ExecuteAsync("delete from fg.tiers_rib where id = @Id and version = @Version", r));
        if (n == 0) throw new ConflitModificationException("Ce RIB", null, null);
    }

    // ----- Lignes de préfacturation par défaut -----

    public Task<IReadOnlyList<LignePrefacturationDefaut>> ListerPrefacturationAsync(long tiersId)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<LignePrefacturationDefaut>)(await c.QueryAsync<LignePrefacturationDefaut>(
            "select * from fg.tiers_prefacturation_defaut where tiers_id = @tiersId order by ordre, id", new { tiersId })).AsList());

    /// <summary>Remplace les lignes par défaut d'un tiers par <paramref name="lignes"/>.</summary>
    public Task EnregistrerPrefacturationAsync(long tiersId, IReadOnlyList<LignePrefacturationDefaut> lignes)
        => b.EnTransactionAsync(async (c, tx) =>
        {
            var gardees = lignes.Where(l => l.Id != 0).Select(l => l.Id).ToArray();
            await c.ExecuteAsync("delete from fg.tiers_prefacturation_defaut where tiers_id = @tiersId and not (id = any(@gardees))",
                new { tiersId, gardees }, tx);
            var ordre = 0;
            foreach (var l in lignes)
            {
                l.TiersId = tiersId;
                l.Ordre = ++ordre;
                if (l.Id == 0)
                    (l.Id, l.Version) = await c.QuerySingleAsync<(long, int)>(
                        "insert into fg.tiers_prefacturation_defaut (tiers_id, article_id, ordre, libelle, quantite, prix_vente, prix_achat) values (@TiersId, @ArticleId, @Ordre, @Libelle, @Quantite, @PrixVente, @PrixAchat) returning id, version", l, tx);
                else
                    l.Version = await c.QuerySingleOrDefaultAsync<int?>(
                        "update fg.tiers_prefacturation_defaut set article_id = @ArticleId, ordre = @Ordre, libelle = @Libelle, quantite = @Quantite, prix_vente = @PrixVente, prix_achat = @PrixAchat where id = @Id and version = @Version returning version", l, tx)
                        ?? throw new ConflitModificationException("Les lignes de préfacturation de ce tiers", null, null);
            }
        });
}

/// <summary>Un tiers à corriger avant la facture électronique.</summary>
public sealed class AnomalieSiren
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string? RaisonSociale { get; set; }
    public string? PaysCode { get; set; }
    public string? Siren { get; set; }
    public string? TvaIntra { get; set; }
    public bool HorsReforme { get; set; }
    public string? AdresseElectronique { get; set; }
    public string? Role { get; set; }
    public string Anomalie { get; set; } = "";
}
