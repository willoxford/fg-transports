using System.Globalization;
using System.Text.Json;
using Dapper;
using FgTransports.Donnees;
using FgTransports.Domaine.Tiers;

namespace FgTransports.Reprise;

public sealed class ExecutionReprise
{
    public long Id { get; set; }
    public DateTime Debut { get; set; }
    public DateTime? Fin { get; set; }
    public string Statut { get; set; } = "";
    public string? Source { get; set; }
    public string? Message { get; set; }
    public string StatutLibelle => Statut switch { "TERMINEE" => "Terminée", "ECHEC" => "Échec", _ => "En cours" };
}

public sealed class LigneControle
{
    public int Ordre { get; set; }
    public string Rubrique { get; set; } = "";
    public string Libelle { get; set; } = "";
    public decimal? Winfret { get; set; }
    public decimal? Fg { get; set; }
    public decimal? Ecart { get; set; }
    public bool EnEcart => Ecart is { } e && e != 0 || Winfret is null || Fg is null;
}

public sealed class AnomalieReprise
{
    public long Id { get; set; }
    public string Entite { get; set; } = "";
    public string? Cle { get; set; }
    public string Gravite { get; set; } = "";
    public string Message { get; set; } = "";
    public string GraviteLibelle => Gravite switch { "ERREUR" => "Erreur", "ALERTE" => "Alerte", _ => "Info" };
}

public sealed class RequeteAdaptee
{
    public string Entite { get; set; } = "";
    public string? Requete { get; set; }
    public bool Actif { get; set; }
}

/// <summary>Accès à la base FG Transports pour la reprise (réservé à l'administrateur : droit « reprise.executer »).</summary>
public sealed class DepotReprise(Base b)
{
    public const int TailleLot = 1000;

    public Task<long> DemarrerAsync(string source)
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>("select fg.reprise_demarrer(@source)", new { source }));

    public Task TerminerAsync(long execution, string statut, string? message)
        => b.AvecConnexionAsync(c => c.ExecuteAsync("select fg.reprise_terminer(@execution, @statut, @message)", new { execution, statut, message }));

    public Task SignalerAsync(long execution, string entite, string gravite, string message)
        => b.AvecConnexionAsync(c => c.ExecuteAsync("select fg.reprise_signaler(@execution, @entite, @gravite, @message)", new { execution, entite, gravite, message }));

    /// <summary>Range un lot de lignes lues dans les tables de travail.</summary>
    public Task ChargerAsync(long execution, string entite, IReadOnlyList<(string Cle, string Json)> lignes, CancellationToken ct = default)
        => b.AvecConnexionAsync(c => c.ExecuteAsync(new CommandDefinition(
            """
            insert into fg.reprise_lignes (execution_id, entite, cle, donnees)
            select @execution, @entite, x.c, x.d::jsonb from unnest(@cles, @donnees) as x(c, d)
            """, new { execution, entite, cles = lignes.Select(l => l.Cle).ToArray(), donnees = lignes.Select(l => l.Json).ToArray() },
            commandTimeout: 300, cancellationToken: ct)), ct);

    public async Task<(int Crees, int Maj, int Ignores)> IntegrerAsync(long execution, string entite, CancellationToken ct = default)
    {
        // Statistiques fraîches : l'étape précédente a pu créer des dizaines de milliers de lignes.
        await b.AvecConnexionAsync(c => c.ExecuteAsync(new CommandDefinition("select fg.reprise_analyser()", commandTimeout: 0, cancellationToken: ct)), ct);
        // Les tables grossissent pendant l'étape : chaque recherche passe par les index, même si les statistiques
        // les décrivent encore petites (sinon chaque ligne relit toute la table : des heures au lieu de minutes).
        var json = await b.AvecConnexionAsync(async c =>
        {
            // (la compilation à la volée est coupée : avec ce réglage, chaque requête paraîtrait assez « grosse » pour être compilée)
            await c.ExecuteAsync("set enable_seqscan = off; set jit = off");
            try
            {
                return await c.ExecuteScalarAsync<string>(new CommandDefinition(
                    entite == "tiers_complements" ? "select fg.reprise_tiers_complements(@execution)::text"
                    : Entites.EtapeExports(entite) ? "select fg.reprise_integrer_exports(@execution, @entite)::text" : "select fg.reprise_integrer(@execution, @entite)::text",
                    new { execution, entite }, commandTimeout: 0, cancellationToken: ct));
            }
            finally { await c.ExecuteAsync("reset enable_seqscan; reset jit"); }
        }, ct);
        using var d = JsonDocument.Parse(json ?? "{}");
        int V(string k) => d.RootElement.TryGetProperty(k, out var v) ? v.GetInt32() : 0;
        return (V("crees"), V("maj"), V("ignores"));
    }

    public async Task<IReadOnlyList<ExecutionReprise>> ExecutionsAsync()
        => (await b.AvecConnexionAsync(c => c.QueryAsync<ExecutionReprise>(
            "select id, debut, fin, statut, source, message from fg.reprise_executions order by id desc limit 20"))).AsList();

    public async Task<IReadOnlyList<LigneControle>> ControleAsync(long execution)
        => (await b.AvecConnexionAsync(c => c.QueryAsync<LigneControle>(new CommandDefinition(
            "select * from fg.reprise_controle(@execution)", new { execution }, commandTimeout: 600)))).AsList();

    public async Task<IReadOnlyList<AnomalieReprise>> AnomaliesAsync(long execution)
        => (await b.AvecConnexionAsync(c => c.QueryAsync<AnomalieReprise>(
            """
            select id, entite, cle, gravite, message from fg.reprise_anomalies where execution_id = @execution
            order by case gravite when 'ERREUR' then 0 when 'ALERTE' then 1 else 2 end, entite, id
            """, new { execution }))).AsList();

    /// <summary>Requêtes adaptées à la base Winfret, réglées dans le paramétrage (une par sorte de données).</summary>
    public async Task<IReadOnlyDictionary<string, string>> RequetesAdapteesAsync()
        => (await b.AvecConnexionAsync(c => c.QueryAsync<RequeteAdaptee>(
            "select entite, requete, actif from fg.reprise_requetes where actif and nullif(btrim(requete), '') is not null")))
            .ToDictionary(r => r.Entite, r => r.Requete!);

    public Task<string?> RequeteAdapteeAsync(string entite)
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<string?>("select requete from fg.reprise_requetes where entite = @entite", new { entite }));

    /// <summary>Enregistre la requête adaptée (vide = revenir à la requête prévue dans le logiciel).</summary>
    public Task EnregistrerRequeteAsync(string entite, string? requete)
    {
        if (!string.IsNullOrWhiteSpace(requete) && GardeLecture.Verifier(requete) is { } refus) throw new ErreurMetier("Requête refusée : " + refus);
        return b.AvecConnexionAsync(c => c.ExecuteAsync(
            """
            insert into fg.reprise_requetes (entite, requete, actif) values (@entite, nullif(btrim(@requete), ''), true)
            on conflict (entite) do update set requete = excluded.requete, actif = true
            """, new { entite, requete }));
    }

    // ------------------------------------------------------------------ doublons de tiers

    /// <summary>Groupes de tiers qui se ressemblent (même SIREN ou TVA, nom proche dans la même ville, même adresse), sauf ceux déjà écartés.</summary>
    public async Task<IReadOnlyList<IReadOnlyList<EmpreinteTiers>>> GroupesDoublonsAsync()
    {
        var tiers = (await b.AvecConnexionAsync(c => c.QueryAsync<EmpreinteTiers>(
            """
            select id, code, raison_sociale as raisonsociale, adresse1, code_postal as codepostal, ville, pays_code as payscode, siren, tva_intra as tva
              from fg.tiers where fusionne_dans_id is null and not est_agence order by code
            """))).AsList();
        var ignores = (await b.AvecConnexionAsync(c => c.QueryAsync<long[]>("select tiers_ids from fg.reprise_doublons_ignores")))
            .Select(a => string.Join(',', a.OrderBy(x => x))).ToHashSet();
        return DetectionDoublons.Regrouper(tiers)
            .Where(g => !ignores.Contains(string.Join(',', g.Select(t => t.Id).OrderBy(x => x))))
            .ToList();
    }

    /// <summary>Les groupes de doublons du plus sûr au moins sûr, la fiche proposée à garder en premier.</summary>
    public async Task<IReadOnlyList<GroupeDoublonsEvalue>> GroupesDoublonsClassesAsync()
    {
        var groupes = await GroupesDoublonsAsync();
        if (groupes.Count == 0) return [];
        var ids = groupes.SelectMany(g => g.Select(t => t.Id)).Distinct().ToArray();
        var activite = (await b.AvecConnexionAsync(c => c.QueryAsync<(long Id, int Dossiers, DateTime? Dernier)>(
            """
            select id, count(distinct dossier)::int, max(dt)::timestamp
              from (select donneur_ordre_id as id, id as dossier, date_enlevement as dt from fg.dossiers where donneur_ordre_id = any(@ids)
                    union all select expediteur_id, id, date_enlevement from fg.dossiers where expediteur_id = any(@ids)
                    union all select destinataire_id, id, date_enlevement from fg.dossiers where destinataire_id = any(@ids)) x
             group by id
            """, new { ids }))).ToDictionary(x => x.Id, x => new ActiviteTiers(x.Dossiers, x.Dernier));
        return ClassementDoublons.Classer(groupes, id => activite.GetValueOrDefault(id) ?? ActiviteTiers.Aucune);
    }

    public Task IgnorerGroupeAsync(IEnumerable<long> ids)
        => b.AvecConnexionAsync(c => c.ExecuteAsync(
            "insert into fg.reprise_doublons_ignores (tiers_ids) values (@ids) on conflict (tiers_ids) do nothing",
            new { ids = ids.OrderBy(x => x).ToArray() }));

    // ------------------------------------------------------------------ conversion d'une ligne lue

    /// <summary>Clé et contenu JSON (toutes valeurs en texte, dates en AAAA-MM-JJ, nombres avec un point).</summary>
    public static (string Cle, string Json) VersJson(LigneSource l, long numero)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            foreach (var (k, v) in l)
            {
                var t = Texte(v);
                if (t is null) w.WriteNull(k.ToLowerInvariant()); else w.WriteString(k.ToLowerInvariant(), t);
            }
            w.WriteEndObject();
        }
        var cle = Texte(l.TryGetValue("cle", out var c) ? c : null)?.Trim();
        return (string.IsNullOrEmpty(cle) ? numero.ToString(CultureInfo.InvariantCulture) : cle, System.Text.Encoding.UTF8.GetString(ms.ToArray()));
    }

    public static string? Texte(object? v) => v switch
    {
        null or DBNull => null,
        string s => s.Replace("\0", ""),
        DateTime d => d.TimeOfDay == TimeSpan.Zero ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        DateTimeOffset d => d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        bool b => b ? "1" : "0",
        byte[] => null,
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => v.ToString(),
    };
}
