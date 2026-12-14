using Dapper;

namespace FgTransports.Donnees.Depots;

public sealed class OperationGasoil
{
    public long Id { get; set; }
    public int Version { get; set; }
    public DateTime PeriodeDebut { get; set; }
    public DateTime PeriodeFin { get; set; }
    public decimal Pourcentage { get; set; }
    public long ArticleBaseId { get; set; }
    public string? ArticleBase { get; set; }
    public bool Annulee { get; set; }
    public int NbDossiers { get; set; }
    public decimal MontantTotal { get; set; }
    public string? Clients { get; set; }
    public string? Par { get; set; }
    public DateTime CreeLe { get; set; }
    public string? AnnuleePar { get; set; }
    public DateTime? AnnuleeLe { get; set; }
    public string Etat => Annulee ? $"Annulée le {AnnuleeLe?.ToLocalTime():dd/MM/yyyy} par {AnnuleePar}" : "Active";
    public string Periode => $"du {PeriodeDebut:dd/MM/yyyy} au {PeriodeFin:dd/MM/yyyy}";
}

public sealed class DossierGasoil
{
    public long DossierId { get; set; }
    public string Numero { get; set; } = "";
    public DateTime? DateEnlevement { get; set; }
    public long TiersId { get; set; }
    public string TiersCode { get; set; } = "";
    public string TiersNom { get; set; } = "";
    public decimal Base { get; set; }
    public decimal Montant { get; set; }
    public bool DejaSoumis { get; set; }
}

public sealed class TiersGasoil
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string RaisonSociale { get; set; } = "";
    public string? Ville { get; set; }
    public bool SoumisHausseGasoil { get; set; }
}

/// <summary>Hausse gasoil (§14) : aperçu, application, modification du %, annulation. Les règles sont dans la base.</summary>
public sealed class DepotGasoil(Base b)
{
    public async Task<IReadOnlyList<TiersGasoil>> DonneursOrdreAsync()
        => (await b.AvecConnexionAsync(c => c.QueryAsync<TiersGasoil>(
            "select id, code, raison_sociale, ville, soumis_hausse_gasoil from fg.tiers where est_donneur_ordre and actif and fusionne_dans_id is null order by soumis_hausse_gasoil desc, code"))).AsList();

    public async Task<long?> ArticleAsync(string parametre, string defaut)
        => await b.AvecConnexionAsync(c => c.ExecuteScalarAsync<long?>(
            "select id from fg.articles where code = coalesce((select valeur from fg.parametres where cle = @parametre), @defaut)", new { parametre, defaut }));

    public async Task<IReadOnlyList<DossierGasoil>> ApercuAsync(IReadOnlyCollection<long> tiers, DateTime debut, DateTime fin, decimal pourcentage, long articleBase)
        => (await b.AvecConnexionAsync(c => c.QueryAsync<DossierGasoil>(
            "select * from fg.gasoil_dossiers_concernes(@tiers, @debut::date, @fin::date, @pourcentage, @articleBase)",
            new { tiers = tiers.ToArray(), debut, fin, pourcentage, articleBase }))).AsList();

    public Task<long> AppliquerAsync(IReadOnlyCollection<long> tiers, DateTime debut, DateTime fin, decimal pourcentage, long articleBase, long articleHausse)
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>(
            "select fg.appliquer_hausse_gasoil(@tiers, @debut::date, @fin::date, @pourcentage, @articleBase, @articleHausse)",
            new { tiers = tiers.ToArray(), debut, fin, pourcentage, articleBase, articleHausse }));

    /// <summary>Nouveau pourcentage. Avec la version lue à l'écran : refusé si un collègue a modifié la hausse entre-temps.</summary>
    public Task ModifierPourcentageAsync(long hausseId, decimal pourcentage, int? version = null)
        => b.EnTransactionAsync(async (c, tx) =>
        {
            await c.ExecuteAsync("select fg.exiger_version('hausses_gasoil', @hausseId, @version)", new { hausseId, version }, tx);
            await c.ExecuteAsync("select fg.modifier_hausse_gasoil(@hausseId, @pourcentage)", new { hausseId, pourcentage }, tx);
        });

    /// <summary>Clients d'une hausse déjà appliquée.</summary>
    public async Task<IReadOnlyList<long>> ClientsAsync(long hausseId)
        => (await b.AvecConnexionAsync(c => c.QueryAsync<long>("select tiers_id from fg.hausses_gasoil_tiers where hausse_id = @hausseId", new { hausseId }))).AsList();

    /// <summary>Nouvelle liste de clients pour une hausse : ajoutés et retirés sont recalculés, jamais les dossiers facturés.</summary>
    public Task ModifierClientsAsync(long hausseId, IReadOnlyCollection<long> tiers, int? version = null)
        => b.EnTransactionAsync(async (c, tx) =>
        {
            await c.ExecuteAsync("select fg.exiger_version('hausses_gasoil', @hausseId, @version)", new { hausseId, version }, tx);
            await c.ExecuteAsync("select fg.modifier_clients_hausse_gasoil(@hausseId, @tiers)", new { hausseId, tiers = tiers.ToArray() }, tx);
        });

    public Task<int> AnnulerAsync(long hausseId)
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<int>("select fg.annuler_hausse_gasoil(@hausseId)", new { hausseId }));

    public async Task<IReadOnlyList<OperationGasoil>> OperationsAsync()
        => (await b.AvecConnexionAsync(c => c.QueryAsync<OperationGasoil>(
            """
            select h.*, a.code || ' ' || a.libelle as article_base,
                   (select string_agg(t.code, ', ' order by t.code) from fg.hausses_gasoil_tiers ht join fg.tiers t on t.id = ht.tiers_id where ht.hausse_id = h.id) as clients,
                   (select login from fg.utilisateurs where id = h.cree_par) as par,
                   (select login from fg.utilisateurs where id = h.annulee_par) as annulee_par
            from fg.hausses_gasoil h join fg.articles a on a.id = h.article_base_id
            order by h.periode_debut desc, h.id desc
            """))).AsList();

    /// <summary>Dossiers portant la ligne d'une hausse (pour le détail).</summary>
    public async Task<IReadOnlyList<DossierGasoil>> DossiersAsync(long hausseId)
        => (await b.AvecConnexionAsync(c => c.QueryAsync<DossierGasoil>(
            """
            select d.id as dossier_id, d.numero, d.date_enlevement, t.id as tiers_id, t.code as tiers_code, t.raison_sociale as tiers_nom,
                   round(p.quantite * p.prix_vente, 2) as montant, fg.gasoil_base(d.id, h.article_base_id) as base, d.facture_le is not null as deja_soumis
            from fg.dossiers_prefacturation p join fg.dossiers d on d.id = p.dossier_id join fg.hausses_gasoil h on h.id = p.hausse_gasoil_id
            join fg.tiers t on t.id = d.donneur_ordre_id
            where p.hausse_gasoil_id = @hausseId order by t.code, d.date_enlevement, d.numero
            """, new { hausseId }))).AsList();
}
