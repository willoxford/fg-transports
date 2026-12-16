using Dapper;
using Npgsql;

namespace FgTransports.Donnees.Depots;

public sealed class FicheGroupage
{
    public long Id { get; set; }
    public int Version { get; set; }
    public string Numero { get; set; } = "";
    public string Nature { get; set; } = "RAMASSE";
    public long? AgenceId { get; set; }
    public long? SensId { get; set; }
    public long? ExpediteurId { get; set; }
    public long? DestinataireId { get; set; }
    public long? CorrespondantId { get; set; }
    public long? ChauffeurId { get; set; }
    public long? TracteurId { get; set; }
    public long? RemorqueId { get; set; }
    public DateTime? DateDepart { get; set; }
    public DateTime? DateArrivee { get; set; }
    public decimal? Km { get; set; }
    public string? Reference { get; set; }
    public string? Commentaires { get; set; }
    public bool Cloture { get; set; }
    public DateTime CreeLe { get; set; }
    public long? CreePar { get; set; }
}

public sealed class GroupageLigne
{
    public long Id { get; set; }
    public string Numero { get; set; } = "";
    public string Nature { get; set; } = "";
    public string? Sens { get; set; }
    public string? Chauffeur { get; set; }
    public string? ChauffeurNom { get; set; }
    public string? Correspondant { get; set; }
    public string? Expediteur { get; set; }
    public string? Destinataire { get; set; }
    public string? Tracteur { get; set; }
    public string? Remorque { get; set; }
    public DateTime? DateDepart { get; set; }
    public DateTime? DateArrivee { get; set; }
    public string? Reference { get; set; }
    public bool Cloture { get; set; }
    public string? Poste { get; set; }
    public DateTime CreeLe { get; set; }
    public long? AgenceId { get; set; }
    public int Lots { get; set; }
    public decimal Colis { get; set; }
    public decimal Poids { get; set; }
    public decimal Ml { get; set; }
    public decimal Ca { get; set; }

    public DateTime? DateDepartLocal => DateDepart?.ToLocalTime();
    public DateTime? DateArriveeLocal => DateArrivee?.ToLocalTime();
    public DateTime CreeLeLocal => CreeLe.ToLocalTime();
    public string NatureLibelle => Nature switch { "RAMASSE" => "Ramasse", "TRACTION" => "Traction", "LIVRAISON" => "Livraison", _ => "Distribution" };
    public bool SemiManquante => Nature == "TRACTION" && string.IsNullOrEmpty(Remorque);
    public override string ToString() => $"{Numero} — {NatureLibelle} — {Chauffeur ?? "sans chauffeur"} — {DateDepartLocal:dd/MM}";
}

public sealed record FiltreGroupages(DateTime? Du, DateTime? Au, string? Nature = null, long? AgenceId = null);

public sealed class LigneArrivage
{
    public long GroupageId { get; set; }
    public string Groupage { get; set; } = "";
    public string? Chauffeur { get; set; }
    public string? Remorque { get; set; }
    public DateTime? DateArrivee { get; set; }
    public string Numero { get; set; } = "";
    public string? DoCode { get; set; }
    public string? DesNom { get; set; }
    public string? DesVille { get; set; }
    public decimal Quantite { get; set; }
    public decimal? PoidsKg { get; set; }
    public decimal Ml { get; set; }
    public string? Commentaires { get; set; }
    public string Semi => string.IsNullOrEmpty(Remorque) ? "Semi non renseignée" : Remorque;
    public DateTime? DateArriveeLocal => DateArrivee?.ToLocalTime();
}

/// <summary>Une étape d'un dossier et son groupage (onglet « Groupages » de la fiche dossier, retour de test n°13).</summary>
public sealed class EtapeGroupageDossier
{
    public long EtapeId { get; set; }
    public int Ordre { get; set; }
    public string Nature { get; set; } = "";
    public string? Planning { get; set; }
    public long? GroupageId { get; set; }
    public string? Groupage { get; set; }
    public string? NatureGroupage { get; set; }
    public DateTime? DateDepart { get; set; }
    public DateTime? DateArrivee { get; set; }
    public string? Chauffeur { get; set; }
    public string? ChauffeurNom { get; set; }
    public bool Cloture { get; set; }

    public string EtapeLibelle => Nature switch { "RAMASSE" => "Ramasse", "TRACTION" => "Traction", "LIVRAISON" => "Livraison", "AFFRETEMENT" => "Affrètement", _ => Nature };
    public string GroupageAffiche => GroupageId is null ? "pas encore groupée" : Groupage + (Cloture ? " (clôturé)" : "");
    public string? TypeGroupage => NatureGroupage switch { null => null, "RAMASSE" => "Ramasse", "TRACTION" => "Traction", "LIVRAISON" => "Livraison", _ => "Distribution" };
    public string? ChauffeurAffiche => Chauffeur is null ? null : $"{Chauffeur} — {ChauffeurNom}";
    public DateTime? DateDepartLocal => DateDepart?.ToLocalTime();
    public DateTime? DateArriveeLocal => DateArrivee?.ToLocalTime();
}

/// <summary>Groupages (G-ROUTE) = voyages : ramasse, traction, livraison.</summary>
public sealed class DepotGroupages(Base b)
{
    /// <summary>Les étapes d'un dossier (ramasse, traction, livraison) avec le groupage où chacune se trouve.</summary>
    public Task<IReadOnlyList<EtapeGroupageDossier>> GroupagesDuDossierAsync(long dossierId)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<EtapeGroupageDossier>)(await c.QueryAsync<EtapeGroupageDossier>("""
            select e.id as etape_id, e.ordre, e.nature, tp.libelle as planning, g.id as groupage_id, g.numero as groupage,
                   g.nature as nature_groupage, g.date_depart, g.date_arrivee, ch.code as chauffeur, ch.raison_sociale as chauffeur_nom,
                   coalesce(g.cloture, false) as cloture
              from fg.etapes e
              left join fg.types_planning tp on tp.id = e.type_planning_id
              left join fg.groupages g on g.id = e.groupage_id
              left join fg.tiers ch on ch.id = g.chauffeur_id
             where e.dossier_id = @dossierId
             order by e.ordre, e.id
            """, new { dossierId })).AsList());

    private static readonly (string Col, string Prop)[] Colonnes =
    [
        ("nature", nameof(FicheGroupage.Nature)), ("agence_id", nameof(FicheGroupage.AgenceId)), ("sens_id", nameof(FicheGroupage.SensId)),
        ("expediteur_id", nameof(FicheGroupage.ExpediteurId)), ("destinataire_id", nameof(FicheGroupage.DestinataireId)),
        ("correspondant_id", nameof(FicheGroupage.CorrespondantId)), ("chauffeur_id", nameof(FicheGroupage.ChauffeurId)),
        ("tracteur_id", nameof(FicheGroupage.TracteurId)), ("remorque_id", nameof(FicheGroupage.RemorqueId)),
        ("date_depart", nameof(FicheGroupage.DateDepart)), ("date_arrivee", nameof(FicheGroupage.DateArrivee)), ("km", nameof(FicheGroupage.Km)),
        ("reference", nameof(FicheGroupage.Reference)), ("commentaires", nameof(FicheGroupage.Commentaires)), ("cloture", nameof(FicheGroupage.Cloture)),
    ];

    private const string SqlListe = """
        select g.id, g.numero, g.nature, s.code as sens, c.code as chauffeur, c.raison_sociale as chauffeur_nom, r.code as correspondant,
               e.raison_sociale as expediteur, d.raison_sociale as destinataire, t.immatriculation as tracteur, m.immatriculation as remorque,
               g.date_depart, g.date_arrivee, g.reference, g.cloture, u.login as poste, g.cree_le, g.agence_id,
               coalesce(x.lots, 0) as lots, coalesce(x.colis, 0) as colis, coalesce(x.poids, 0) as poids, coalesce(x.ml, 0) as ml, coalesce(x.ca, 0) as ca
          from fg.groupages g
          left join fg.sens s on s.id = g.sens_id
          left join fg.tiers c on c.id = g.chauffeur_id
          left join fg.tiers r on r.id = g.correspondant_id
          left join fg.tiers e on e.id = g.expediteur_id
          left join fg.tiers d on d.id = g.destinataire_id
          left join fg.vehicules t on t.id = g.tracteur_id
          left join fg.vehicules m on m.id = g.remorque_id
          left join fg.utilisateurs u on u.id = g.cree_par
          left join lateral (
              -- Chaque dossier compte une fois, même si deux de ses étapes sont dans le groupage (ramasse et livraison).
              select count(*) as lots, sum(ds.quantite) as colis, sum(coalesce(ds.poids_kg, 0)) as poids, sum(ds.ml) as ml, sum(ds.total_vente) as ca
                from fg.dossiers ds where ds.id in (select et.dossier_id from fg.etapes et where et.groupage_id = g.id)
                 and not exists (select 1 from fg.dossiers_archives ar where ar.dossier_id = ds.id)) x on true
        """;

    public Task<IReadOnlyList<GroupageLigne>> ListerAsync(FiltreGroupages f)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<GroupageLigne>)(await c.QueryAsync<GroupageLigne>(SqlListe + """
             where (@Du::date is null or coalesce(g.date_depart, g.cree_le)::date >= @Du)
               and (@Au::date is null or coalesce(g.date_depart, g.cree_le)::date <= @Au)
               and (@Nature::text is null or g.nature = @Nature)
               and (@AgenceId::bigint is null or g.agence_id = @AgenceId)
             order by g.numero desc
            """, new { Du = f.Du?.Date, Au = f.Au?.Date, f.Nature, f.AgenceId })).AsList());

    public Task<GroupageLigne?> LireLigneAsync(long id)
        => b.AvecConnexionAsync(c => c.QuerySingleOrDefaultAsync<GroupageLigne>(SqlListe + " where g.id = @id", new { id }));

    /// <summary>Derniers groupages ouverts, pour « Insérer dans un groupage existant ».</summary>
    public Task<IReadOnlyList<GroupageLigne>> DerniersOuvertsAsync(int limite = 40)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<GroupageLigne>)(await c.QueryAsync<GroupageLigne>(
            SqlListe + " order by g.id desc limit @limite", new { limite })).AsList());

    public Task<FicheGroupage?> LireAsync(long id)
        => b.AvecConnexionAsync(c => c.QuerySingleOrDefaultAsync<FicheGroupage>("select * from fg.groupages where id = @id", new { id }));

    /// <summary>Contenu d'un groupage, dans l'ordre d'enlèvement (ou de livraison pour une livraison).</summary>
    public Task<IReadOnlyList<LignePlanning>> ContenuAsync(long groupageId)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<LignePlanning>)(await c.QueryAsync<LignePlanning>(
            "select * from fg.v_etapes where groupage_id = @groupageId order by coalesce(ordre_enlevement, ordre_livraison), numero",
            new { groupageId })).AsList());

    public Task<IReadOnlyList<ElementCode>> VehiculesAsync(bool remorques)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<ElementCode>)(await c.QueryAsync<ElementCode>(
            """
            select v.id, v.immatriculation as code, v.immatriculation || coalesce(' — ' || v.libelle, '') as libelle
              from fg.vehicules v join fg.types_vehicule t on t.id = v.type_vehicule_id
             where v.actif and t.est_remorque = @remorques order by v.immatriculation
            """, new { remorques })).AsList());

    /// <summary>Étapes pas encore groupées d'un dossier (par n° ou référence d'enlèvement), du type du groupage.</summary>
    private const string SqlAGrouper = """
        select * from fg.v_planning
         where groupage_id is null
           and (nature = @n or (@n = 'DISTRIBUTION' and nature in ('RAMASSE', 'LIVRAISON')))
        """;

    public Task<IReadOnlyList<LignePlanning>> EtapesAGrouperAsync(string texte, string natureGroupage)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<LignePlanning>)(await c.QueryAsync<LignePlanning>(
            SqlAGrouper + " and (numero = @t or ref_enlevement ilike @t)", new { t = texte.Trim(), n = natureGroupage })).AsList());

    /// <summary>
    /// Retour de test n°35 : toutes les étapes encore à grouper pour la nature du groupage (celles du planning
    /// correspondant), à cocher dans une liste. Les dossiers archivés n'y sont pas (n°40).
    /// </summary>
    public Task<IReadOnlyList<LignePlanning>> EtapesAGrouperAsync(string natureGroupage)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<LignePlanning>)(await c.QueryAsync<LignePlanning>(
            SqlAGrouper + " order by date_enlevement nulls last, numero", new { n = natureGroupage })).AsList());

    /// <summary>Retour de test n°31 : étapes à grouper des dossiers choisis dans la liste des dossiers.</summary>
    public Task<IReadOnlyList<LignePlanning>> EtapesAGrouperDesDossiersAsync(IReadOnlyCollection<long> dossiers, string natureGroupage)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<LignePlanning>)(await c.QueryAsync<LignePlanning>(
            SqlAGrouper + " and dossier_id = any(@d) order by numero", new { d = dossiers.ToArray(), n = natureGroupage })).AsList());

    /// <summary>Crée un groupage et y met les étapes choisies. Le chauffeur s'inscrit dans « Enlèvement / Livraison par ».</summary>
    public async Task<FicheGroupage> CreerAsync(FicheGroupage g, IReadOnlyCollection<long> etapes)
    {
        await b.EnTransactionAsync(async (c, tx) =>
        {
            g.Numero = await c.ExecuteScalarAsync<string>("select fg.prochain_numero('GROUPAGE')", transaction: tx) ?? throw new ErreurMetier("Numérotation impossible.");
            g.Id = await c.ExecuteScalarAsync<long>(
                $"insert into fg.groupages (numero, {string.Join(", ", Colonnes.Select(x => x.Col))}) values (@Numero, {string.Join(", ", Colonnes.Select(x => "@" + x.Prop))}) returning id",
                g, tx);
            if (etapes.Count > 0) await c.ExecuteAsync("select fg.grouper(@id, @etapes)", new { id = g.Id, etapes = etapes.ToArray() }, tx);
        });
        return await LireAsync(g.Id) ?? g;
    }

    public async Task ModifierAsync(FicheGroupage g)
    {
        var v = await b.AvecConnexionAsync(c => c.QuerySingleOrDefaultAsync<int?>(
            $"update fg.groupages set {string.Join(", ", Colonnes.Select(x => $"{x.Col} = @{x.Prop}"))} where id = @Id and version = @Version returning version", g));
        g.Version = v ?? throw new ConflitModificationException($"Le groupage {g.Numero}", null, null);
    }

    public async Task SupprimerAsync(FicheGroupage g)
    {
        await b.EnTransactionAsync(async (c, tx) =>
        {
            var etapes = (await c.QueryAsync<long>("select id from fg.etapes where groupage_id = @Id", g, tx)).ToArray();
            if (etapes.Length > 0) await c.ExecuteAsync("select fg.degrouper(@etapes)", new { etapes }, tx);
            if (await c.ExecuteAsync("delete from fg.groupages where id = @Id and version = @Version", g, tx) == 0)
                throw new ConflitModificationException($"Le groupage {g.Numero}", null, null);
        });
    }

    public Task InsererAsync(long groupageId, IReadOnlyCollection<long> etapes)
        => b.AvecConnexionAsync(c => c.ExecuteAsync("select fg.grouper(@groupageId, @etapes)", new { groupageId, etapes = etapes.ToArray() }));

    public Task RetirerAsync(IReadOnlyCollection<long> etapes)
        => b.AvecConnexionAsync(c => c.ExecuteAsync("select fg.degrouper(@etapes)", new { etapes = etapes.ToArray() }));

    /// <summary>
    /// Retour de debug n°36 : enlève un dossier de tous ses groupages d'un coup. Renvoie le nombre d'étapes retirées
    /// (0 : le dossier n'était dans aucun groupage).
    /// </summary>
    public Task<int> RetirerDossierAsync(long dossierId, IReadOnlyCollection<long>? etapesConfirmees = null)
        => etapesConfirmees is null
            ? b.AvecConnexionAsync(c => c.ExecuteScalarAsync<int>("select fg.degrouper_dossier(@dossierId)", new { dossierId }))
            // Audit n°7 : refusé si les groupages du dossier ne sont plus ceux montrés dans la confirmation.
            : b.AvecConnexionAsync(c => c.ExecuteScalarAsync<int>("select fg.degrouper_dossier(@dossierId, @etapes)",
                new { dossierId, etapes = etapesConfirmees.ToArray() }));

    /// <summary>Enregistre l'ordre d'enlèvement et l'ordre de livraison des étapes (après glisser-déposer).</summary>
    public Task OrdonnerAsync(IReadOnlyList<long> etapesDansLOrdre, bool livraison)
        => b.EnTransactionAsync(async (c, tx) =>
        {
            for (var i = 0; i < etapesDansLOrdre.Count; i++)
                await c.ExecuteAsync(livraison ? "update fg.etapes set ordre_livraison = @o where id = @id" : "update fg.etapes set ordre_enlevement = @o, ordre_livraison = coalesce(ordre_livraison, @o) where id = @id",
                    new { o = i + 1, id = etapesDansLOrdre[i] }, tx);
        });

    /// <summary>
    /// Arrivages du matin : tractions arrivées (ou attendues) à une agence sur une période, avec la semi et les lots de chaque semi.
    /// </summary>
    public Task<IReadOnlyList<LigneArrivage>> ArrivagesAsync(long? agenceId, DateTime du, DateTime au)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<LigneArrivage>)(await c.QueryAsync<LigneArrivage>(
            """
            select g.id as groupage_id, g.numero as groupage, ch.code as chauffeur, m.immatriculation as remorque, g.date_arrivee,
                   d.numero, o.code as do_code, coalesce(x.raison_sociale, d.destinataire_ponctuel->>'Nom') as des_nom,
                   coalesce(x.ville, d.destinataire_ponctuel->>'Ville') as des_ville, d.quantite, d.poids_kg, d.ml, fg.texte_instructions(d.instructions_cochees, d.date_livraison, d.commentaires) as commentaires
              from fg.groupages g
              join fg.etapes e on e.groupage_id = g.id and e.nature = 'TRACTION'
              join fg.dossiers d on d.id = e.dossier_id
              left join fg.tiers ch on ch.id = g.chauffeur_id
              left join fg.vehicules m on m.id = g.remorque_id
              left join fg.tiers o on o.id = d.donneur_ordre_id
              left join fg.tiers x on x.id = d.destinataire_id
              left join fg.sens s on s.id = g.sens_id
             where g.nature = 'TRACTION'
               -- Retour de debug n°37 : un dossier archivé n'apparaît plus nulle part, sauf dans la liste des dossiers.
               and not exists (select 1 from fg.dossiers_archives a where a.dossier_id = d.id)
               and coalesce(g.date_arrivee, g.date_depart, g.cree_le) >= @du and coalesce(g.date_arrivee, g.date_depart, g.cree_le) < @au
               and (@agenceId::bigint is null or s.agence_livraison_id = @agenceId
                    or g.destinataire_id = (select tiers_id from fg.agences where id = @agenceId))
             order by m.immatriculation nulls last, g.numero, e.ordre_livraison, d.numero
            """, new { agenceId, du = du.ToUniversalTime(), au = au.ToUniversalTime() })).AsList());
}
