using System.Text.Json;
using Dapper;
using FgTransports.Domaine.Tarifs;

namespace FgTransports.Donnees.Depots;

/// <summary>Une grille dans la liste.</summary>
public sealed class GrilleResume
{
    public long Id { get; set; }
    public int Version { get; set; }
    public string Nom { get; set; } = "";
    public long? ClientId { get; set; }
    public string? ClientCode { get; set; }
    public string? ClientNom { get; set; }
    public DateTime? ValableDu { get; set; }
    public DateTime? ValableAu { get; set; }
    public bool Actif { get; set; }
    public int NbDepartements { get; set; }
    public int NbTranches { get; set; }
    public string Pour => ClientId is null ? "Grille générale" : $"{ClientCode} — {ClientNom}";
    public string Validite => (ValableDu, ValableAu) switch
    {
        (null, null) => "toujours",
        ({ } d, null) => $"depuis le {d:dd/MM/yyyy}",
        (null, { } a) => $"jusqu'au {a:dd/MM/yyyy}",
        ({ } d, { } a) => $"du {d:dd/MM/yyyy} au {a:dd/MM/yyyy}",
    };
}

/// <summary>Une grille complète : en-tête, tranches (triées) et prix par (département, index de tranche).</summary>
public sealed class FicheGrille
{
    public long Id { get; set; }
    public int Version { get; set; }
    public string Nom { get; set; } = "";
    public long? ClientId { get; set; }
    public DateTime? ValableDu { get; set; }
    public DateTime? ValableAu { get; set; }
    public bool Actif { get; set; } = true;
    public string? Commentaire { get; set; }
    public List<Tranche> Tranches { get; set; } = [];
    public Dictionary<(string Departement, int Tranche), decimal> Prix { get; set; } = [];
}

/// <summary>Prix trouvé dans une grille pour un envoi.</summary>
public sealed class PrixGrille
{
    public decimal Prix { get; set; }
    public long GrilleId { get; set; }
    public string GrilleNom { get; set; } = "";
    public bool GrilleClient { get; set; }
    public int PalettesMin { get; set; }
    public int PalettesMax { get; set; }
    public Tranche Tranche => new(PalettesMin, PalettesMax);
}

/// <summary>Module « Grilles tarifaires » (lot 10) : lecture, enregistrement en une fois, prix proposé.</summary>
public sealed class DepotTarifs(Base b)
{
    public Task<IReadOnlyList<GrilleResume>> ListerAsync()
        => b.AvecConnexionAsync(async c => (IReadOnlyList<GrilleResume>)(await c.QueryAsync<GrilleResume>("""
            select g.id, g.version, g.nom, g.client_id, t.code as client_code, t.raison_sociale as client_nom, g.valable_du, g.valable_au, g.actif,
                   (select count(distinct p.departement) from fg.grilles_tarifaires_prix p where p.grille_id = g.id)::int as nb_departements,
                   (select count(*) from fg.grilles_tarifaires_tranches x where x.grille_id = g.id)::int as nb_tranches
            from fg.grilles_tarifaires g left join fg.tiers t on t.id = g.client_id
            order by g.actif desc, g.client_id is not null, t.code, g.valable_du desc nulls last, g.nom
            """)).AsList());

    public async Task<FicheGrille?> LireAsync(long id)
    {
        return await b.AvecConnexionAsync(async c =>
        {
            var g = await c.QuerySingleOrDefaultAsync<FicheGrille>(
                "select id, version, nom, client_id, valable_du, valable_au, actif, commentaire from fg.grilles_tarifaires where id = @id", new { id });
            if (g is null) return null;
            var tranches = (await c.QueryAsync<(long Id, int Min, int Max)>(
                "select id, palettes_min, palettes_max from fg.grilles_tarifaires_tranches where grille_id = @id order by palettes_min", new { id })).ToList();
            g.Tranches = tranches.Select(t => new Tranche(t.Min, t.Max)).ToList();
            var index = tranches.Select((t, i) => (t.Id, i)).ToDictionary(x => x.Id, x => x.i);
            foreach (var p in await c.QueryAsync<(long TrancheId, string Departement, decimal Prix)>(
                         "select tranche_id, departement, prix from fg.grilles_tarifaires_prix where grille_id = @id", new { id }))
                g.Prix[(p.Departement, index[p.TrancheId])] = p.Prix;
            return g;
        });
    }

    /// <summary>Enregistre toute la grille en une fois (contrôle de version : rien n'est écrasé en silence). Renvoie son id.</summary>
    public async Task<long> EnregistrerAsync(FicheGrille g)
    {
        if (g.Tranches.Count == 0) throw new ErreurMetier("Indiquez au moins une tranche de palettes.");
        if (g.Prix.Keys.Any(k => GrilleTarifaire.NormaliserDepartement(k.Departement) != k.Departement || k.Tranche < 0 || k.Tranche >= g.Tranches.Count))
            throw new ErreurMetier("La grille contient un département ou une tranche incorrects.");
        var tranches = JsonSerializer.Serialize(g.Tranches.Select(t => new { min = t.Min, max = t.Max }));
        var prix = JsonSerializer.Serialize(g.Prix.Select(p => new { departement = p.Key.Departement, tranche = p.Key.Tranche, prix = p.Value }));
        var id = await b.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>(
            "select fg.grille_enregistrer(@Id, @Version, @Nom, @ClientId, @du::date, @au::date, @Actif, @Commentaire, @tranches::jsonb, @prix::jsonb)",
            new { g.Id, g.Version, g.Nom, g.ClientId, du = g.ValableDu?.Date, au = g.ValableAu?.Date, g.Actif, g.Commentaire, tranches, prix }));
        return id;
    }

    /// <summary>Supprime la grille. Avec la version lue à l'écran : refusé si un collègue l'a modifiée entre-temps.</summary>
    public Task SupprimerAsync(long id, int? version = null)
        => b.EnTransactionAsync(async (c, tx) =>
        {
            await c.ExecuteAsync("select fg.exiger_version('grilles_tarifaires', @id, @version)", new { id, version }, tx);
            await c.ExecuteAsync("select fg.grille_supprimer(@id)", new { id }, tx);
        });

    /// <summary>Le prix de la grille pour un envoi, ou rien (module désactivé, hors grille, données manquantes).</summary>
    public async Task<PrixGrille?> ProposerAsync(long? donneurOrdreId, string? departement, int palettes, DateTime? date)
    {
        if (departement is null || palettes < 1) return null;
        return await b.AvecConnexionAsync(c => c.QuerySingleOrDefaultAsync<PrixGrille?>(
            "select prix, grille_id, grille_nom, grille_client, palettes_min, palettes_max from fg.tarif_proposer(@donneurOrdreId, @departement, @palettes, @date::date)",
            new { donneurOrdreId, departement, palettes, date = date?.Date }));
    }

    /// <summary>Code de l'article dont le prix est proposé (paramètre « tarif.article_transport », 301 par défaut).</summary>
    public Task<string> ArticleTransportAsync()
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<string>("select fg.parametre('tarif.article_transport', '301')"))!;

    /// <summary>Le module est-il activé dans les Paramètres ?</summary>
    public Task<bool> ModuleActifAsync()
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<bool>("select coalesce((select actif from fg.modules where code = 'grilles_tarifaires'), false)"));
}
