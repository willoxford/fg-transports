using Dapper;
using FgTransports.Documents;

namespace FgTransports.Donnees.Depots;

/// <summary>Mouvement de palettes Europe : la grille d'un dossier (retour de CMR) ou une régularisation sans dossier.</summary>
public sealed class MouvementPalettes
{
    public long Id { get; set; }
    public int Version { get; set; }
    public long TiersId { get; set; }
    public long? DossierId { get; set; }
    public string? DossierNumero { get; set; }
    public DateTime DateMouvement { get; set; } = DateTime.Today;
    public int Chargees { get; set; }
    public int Rendues { get; set; }
    public int Livrees { get; set; }
    public int Recues { get; set; }
    public string? Commentaire { get; set; }
    /// <summary>Solde de ce mouvement avec le donneur d'ordre : chargées − rendues.</summary>
    public int Solde => Chargees - Rendues;
    /// <summary>Solde cumulé après ce mouvement (rempli par l'historique).</summary>
    public int SoldeCumule { get; set; }
    public string Libelle => DossierId is null ? "Régularisation" + (string.IsNullOrWhiteSpace(Commentaire) ? "" : " : " + Commentaire) : "Dossier " + DossierNumero;
}

public sealed class SoldePalettes
{
    public long TiersId { get; set; }
    public string Code { get; set; } = "";
    public string RaisonSociale { get; set; } = "";
    public string? Email { get; set; }
    public int Chargees { get; set; }
    public int Rendues { get; set; }
    public int Livrees { get; set; }
    public int Recues { get; set; }
    public int Solde { get; set; }
    public DateTime? DernierMouvement { get; set; }
    public string SoldeTexte => Solde switch { > 0 => $"Nous lui devons {Solde}", < 0 => $"Il nous doit {-Solde}", _ => "Soldé" };
}

public sealed class PaletteNonApuree
{
    public long DossierId { get; set; }
    public string Numero { get; set; } = "";
    public DateTime? DateEnlevement { get; set; }
    public long? TiersId { get; set; }
    public string? DonneurCode { get; set; }
    public string? DonneurNom { get; set; }
    public int? PalettesNombre { get; set; }
    public int? Chargees { get; set; }
    public int? Rendues { get; set; }
    public int? Livrees { get; set; }
    public int? Recues { get; set; }
    public int? Solde { get; set; }
    public string Motif { get; set; } = "";
}

/// <summary>Retour de debug n°33 : un lot dont les palettes lues sur la CMR scannée sont à vérifier à la main.</summary>
public sealed class PalettesAVerifier
{
    public long Id { get; set; }
    public int Version { get; set; }
    public long DossierId { get; set; }
    public string Numero { get; set; } = "";
    public string? DonneurCode { get; set; }
    public string? DonneurNom { get; set; }
    public DateTime? DateLivraison { get; set; }
    public string Doute { get; set; } = "";
    public byte[]? Image { get; set; }
    public DateTime CreeLe { get; set; }
    /// <summary>Proposition de la lecture (null : illisible) ; modifiée à l'écran avant validation.</summary>
    public int? Chargees { get; set; }
    public int? Rendues { get; set; }
    public int? Livrees { get; set; }
    public int? Recues { get; set; }
    /// <summary>Grille déjà saisie au dossier (version null : pas de grille).</summary>
    public int? VersionGrille { get; set; }
    public int? GrilleChargees { get; set; }
    public int? GrilleRendues { get; set; }
    public int? GrilleLivrees { get; set; }
    public int? GrilleRecues { get; set; }
    public string? Grille => VersionGrille is null ? null : $"{GrilleChargees} / {GrilleRendues} / {GrilleLivrees} / {GrilleRecues}";
}

/// <summary>Palettes Europe (§13) : saisie au retour de la CMR, soldes par donneur d'ordre, non apurées, récapitulatif.</summary>
public sealed class DepotPalettes(Base b)
{
    private const string Selection = """
        select m.*, d.numero as dossier_numero from fg.palettes_mouvements m left join fg.dossiers d on d.id = m.dossier_id
        """;

    public Task<MouvementPalettes?> DuDossierAsync(long dossierId)
        => b.AvecConnexionAsync(c => c.QuerySingleOrDefaultAsync<MouvementPalettes?>($"{Selection} where m.dossier_id = @dossierId", new { dossierId }));

    /// <summary>Enregistre la grille (création ou modification, avec contrôle de version).</summary>
    public async Task EnregistrerAsync(MouvementPalettes m)
    {
        if (m.Chargees < 0 || m.Rendues < 0 || m.Livrees < 0 || m.Recues < 0)
            throw new ErreurMetier("Les nombres de palettes ne peuvent pas être négatifs.");
        if (m.DossierId is null && m.TiersId == 0) throw new ErreurMetier("Choisissez le donneur d'ordre de la régularisation.");
        if (m.Id == 0)
        {
            var r = await b.AvecConnexionAsync(c => c.QuerySingleAsync<(long, int, long)>(
                """
                insert into fg.palettes_mouvements (tiers_id, dossier_id, date_mouvement, chargees, rendues, livrees, recues, commentaire)
                values (@TiersId, @DossierId, @DateMouvement, @Chargees, @Rendues, @Livrees, @Recues, @Commentaire)
                returning id, version, tiers_id
                """, m));
            (m.Id, m.Version, m.TiersId) = r;
        }
        else
        {
            var v = await b.AvecConnexionAsync(c => c.QuerySingleOrDefaultAsync<int?>(
                """
                update fg.palettes_mouvements set date_mouvement = @DateMouvement, chargees = @Chargees, rendues = @Rendues,
                  livrees = @Livrees, recues = @Recues, commentaire = @Commentaire
                where id = @Id and version = @Version returning version
                """, m));
            m.Version = v ?? throw new ConflitModificationException("Ces palettes Europe", null, null);
        }
    }

    public async Task SupprimerAsync(MouvementPalettes m)
    {
        if (await b.AvecConnexionAsync(c => c.ExecuteAsync("delete from fg.palettes_mouvements where id = @Id and version = @Version", m)) == 0)
            throw new ConflitModificationException("Ces palettes Europe", null, null);
    }

    /// <summary>Vrai si joindre un document de cette catégorie marque le dossier livré (la CMR signée) et que la grille doit s'ouvrir.</summary>
    public Task<bool> OuvrirGrilleApresJointAsync(long? categorieId)
        => categorieId is null ? Task.FromResult(false) : b.AvecConnexionAsync(c => c.ExecuteScalarAsync<bool>(
            """
            select exists (select 1 from fg.statuts where categorie_document_id = @categorieId and marque_livre and actif)
               and coalesce((select lower(valeur) from fg.parametres where cle = 'palettes.grille_auto'), 'oui') in ('oui', 'o', 'true', '1')
            """, new { categorieId }));

    // ------------------------------------------------------------------ retour de debug n°33 : CMR scannées

    /// <summary>
    /// Nombres imprimés dans les 4 cases de la CMR du dossier (même règle que l'impression : la grille si elle existe,
    /// sinon, en palettes consignées, autant de chargées que de livrées). Null : case vide.
    /// </summary>
    public async Task<int?[]> ImprimeesAsync(long dossierId)
    {
        var r = await b.AvecConnexionAsync(c => c.QuerySingleOrDefaultAsync<(bool Grille, int? C, int? R, int? L, int? Rc, bool Consignees, int? Nombre)>(
            """
            select m.id is not null, m.chargees, m.rendues, m.livrees, m.recues, d.palettes_consignees, d.palettes_nombre
            from fg.dossiers d left join fg.palettes_mouvements m on m.dossier_id = d.id where d.id = @dossierId
            """, new { dossierId }));
        static int? P(int? v) => v is > 0 ? v : null;
        if (r.Grille) return [P(r.C), P(r.R), P(r.L), P(r.Rc)];
        return r.Consignees && r.Nombre is > 0 ? [r.Nombre, null, r.Nombre, null] : [null, null, null, null];
    }

    /// <summary>
    /// Enregistre la lecture d'une CMR rangée : grille créée si la lecture est sûre, sinon lot mis à vérifier.
    /// <paramref name="valeurs"/> null : CMR d'un autre modèle (cases non lues). Retourne RIEN, IDENTIQUE, ENREGISTRE ou A_VERIFIER.
    /// </summary>
    public Task<string> DepuisCmrAsync(long dossierId, int?[]? valeurs, bool sure, string? doute, byte[]? image)
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<string>(
            "select fg.palettes_depuis_cmr(@dossierId, @lue, @sure, @c, @r, @l, @rc, @doute, @image)",
            new { dossierId, lue = valeurs is not null, sure, c = valeurs?[0], r = valeurs?[1], l = valeurs?[2], rc = valeurs?[3], doute, image }))!;

    public async Task<IReadOnlyList<PalettesAVerifier>> AVerifierAsync()
        => (await b.AvecConnexionAsync(c => c.QueryAsync<PalettesAVerifier>(
            """
            select a.id, a.version, a.dossier_id, d.numero, t.code as donneur_code, t.raison_sociale as donneur_nom,
                   d.date_livraison, a.doute, a.image, a.cree_le, a.chargees, a.rendues, a.livrees, a.recues,
                   m.version as version_grille, m.chargees as grille_chargees, m.rendues as grille_rendues,
                   m.livrees as grille_livrees, m.recues as grille_recues
            from fg.palettes_a_verifier a
            join fg.dossiers d on d.id = a.dossier_id
            left join fg.tiers t on t.id = d.donneur_ordre_id
            left join fg.palettes_mouvements m on m.dossier_id = a.dossier_id
            -- Retour de debug n°37 : un dossier archivé n'apparaît plus nulle part, sauf dans la liste des dossiers.
            where not exists (select 1 from fg.dossiers_archives x where x.dossier_id = a.dossier_id)
            order by a.cree_le, d.numero
            """))).AsList();

    public Task<int> NombreAVerifierAsync()
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<int>("select count(*)::int from fg.palettes_a_verifier a where not exists (select 1 from fg.dossiers_archives x where x.dossier_id = a.dossier_id)"));

    /// <summary>Valide un lot vérifié à la main : la grille du dossier prend ces valeurs, le lot sort de la liste.</summary>
    public Task ValiderAVerifierAsync(PalettesAVerifier a, int chargees, int rendues, int livrees, int recues)
        => b.AvecConnexionAsync(c => c.ExecuteAsync(
            "select fg.valider_palettes_cmr(@Id, @Version, @chargees, @rendues, @livrees, @recues, @VersionGrille)",
            new { a.Id, a.Version, chargees, rendues, livrees, recues, a.VersionGrille }));

    public async Task<IReadOnlyList<SoldePalettes>> SoldesAsync()
        => (await b.AvecConnexionAsync(c => c.QueryAsync<SoldePalettes>("select * from fg.v_palettes_soldes order by code"))).AsList();

    public async Task<int> SoldeAsync(long tiersId, DateTime? avant = null)
        => await b.AvecConnexionAsync(c => c.ExecuteScalarAsync<int>(
            "select coalesce(sum(chargees - rendues), 0)::int from fg.palettes_mouvements where tiers_id = @tiersId and (@avant::date is null or date_mouvement < @avant::date)",
            new { tiersId, avant }));

    /// <summary>Historique des mouvements d'un donneur d'ordre, avec le solde cumulé.</summary>
    public async Task<IReadOnlyList<MouvementPalettes>> HistoriqueAsync(long tiersId, DateTime? du = null, DateTime? au = null)
    {
        var liste = (await b.AvecConnexionAsync(c => c.QueryAsync<MouvementPalettes>(
            $"{Selection} where m.tiers_id = @tiersId and (@du::date is null or m.date_mouvement >= @du::date) and (@au::date is null or m.date_mouvement <= @au::date) order by m.date_mouvement, m.id",
            new { tiersId, du, au }))).AsList();
        var cumul = du is null ? 0 : await SoldeAsync(tiersId, du);
        foreach (var m in liste) m.SoldeCumule = cumul += m.Solde;
        return liste;
    }

    public async Task<IReadOnlyList<PaletteNonApuree>> NonApureesAsync()
        => (await b.AvecConnexionAsync(c => c.QueryAsync<PaletteNonApuree>("select * from fg.v_palettes_non_apurees order by donneur_code, date_enlevement, numero"))).AsList();

    /// <summary>Récapitulatif pour un donneur d'ordre et une période : solde de départ, mouvements, solde final.</summary>
    public async Task<(RecapPalettesDoc Doc, string? Email)> RecapAsync(long tiersId, DateTime du, DateTime au)
    {
        var imp = new DepotImpressions(b);
        var t = await new DepotTiers(b).LireAsync(tiersId) ?? throw new ErreurMetier("Ce tiers n'existe plus.");
        var initial = await SoldeAsync(tiersId, du);
        var lignes = await b.AvecConnexionAsync(c => c.QueryAsync<LigneRecapSql>(
            """
            select m.date_mouvement, d.numero, d.ref_enlevement, d.ref_livraison, m.commentaire,
                   coalesce(e.raison_sociale, d.expediteur_ponctuel->>'Nom') as expediteur,
                   coalesce(x.raison_sociale, d.destinataire_ponctuel->>'Nom') as destinataire,
                   coalesce(x.ville, d.destinataire_ponctuel->>'Ville') as ville,
                   m.chargees, m.rendues, m.livrees, m.recues
            from fg.palettes_mouvements m
            left join fg.dossiers d on d.id = m.dossier_id
            left join fg.tiers e on e.id = d.expediteur_id
            left join fg.tiers x on x.id = d.destinataire_id
            where m.tiers_id = @tiersId and m.date_mouvement between @du::date and @au::date
            order by m.date_mouvement, m.id
            """, new { tiersId, du, au }));
        var docLignes = lignes.Select(l => new LigneRecapPalettesDoc(l.DateMouvement, l.Numero ?? "Régul.",
            l.Numero is null ? l.Commentaire : $"{l.Expediteur} → {l.Destinataire}{(string.IsNullOrEmpty(l.Ville) ? "" : " (" + l.Ville + ")")}",
            l.RefEnlevement ?? l.RefLivraison, l.Chargees, l.Rendues, l.Livrees, l.Recues)).ToList();
        var doc = new RecapPalettesDoc(DepotImpressions.Adresse(t, null),
            t.Code, du, au, initial, docLignes, await imp.SocieteAsync());
        return (doc, t.Email);
    }

    private sealed class LigneRecapSql
    {
        public DateTime DateMouvement { get; set; }
        public string? Numero { get; set; }
        public string? RefEnlevement { get; set; }
        public string? RefLivraison { get; set; }
        public string? Commentaire { get; set; }
        public string? Expediteur { get; set; }
        public string? Destinataire { get; set; }
        public string? Ville { get; set; }
        public int Chargees { get; set; }
        public int Rendues { get; set; }
        public int Livrees { get; set; }
        public int Recues { get; set; }
    }
}
