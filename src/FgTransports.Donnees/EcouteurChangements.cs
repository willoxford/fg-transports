using System.Text.Json;
using Npgsql;

namespace FgTransports.Donnees;

/// <summary>Une modification faite par un poste (le sien ou celui d'un collègue).</summary>
public sealed record Changement(string Table, long? Id, char Operation, long? UtilisateurId);

/// <summary>
/// Écoute les signaux envoyés par la base à chaque modification (LISTEN fg_changements) et prévient l'écran,
/// qui rafraîchit ses listes. Se reconnecte tout seul si le réseau coupe.
/// </summary>
public sealed class EcouteurChangements : IAsyncDisposable
{
    public const string Canal = "fg_changements";

    private readonly string _chaine;
    private readonly CancellationTokenSource _arret = new();
    private Task? _boucle;

    /// <summary>Appelé pour chaque changement, depuis un fil de fond.</summary>
    public event Action<Changement>? ChangementRecu;

    /// <summary>Appelé quand la liaison temps réel est perdue (false) ou rétablie (true).</summary>
    public event Action<bool>? EtatLiaison;

    /// <summary>
    /// Appelé quand la liaison revient après une coupure : les signaux envoyés pendant la coupure sont perdus
    /// (la base ne les garde pas), les écrans doivent donc tout relire.
    /// </summary>
    public event Action? Rattrapage;

    public EcouteurChangements(Base b) : this(b.ChaineConnexionSession) { }

    public EcouteurChangements(string chaineConnexion)
    {
        var builder = new NpgsqlConnectionStringBuilder(chaineConnexion) { Pooling = false, KeepAlive = 15 };
        _chaine = builder.ConnectionString;
    }

    public void Demarrer() => _boucle ??= Task.Run(() => BoucleAsync(_arret.Token));

    public static Changement? Lire(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            return new Changement(
                r.GetProperty("t").GetString() ?? "",
                r.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.Number ? id.GetInt64() : null,
                (r.GetProperty("op").GetString() ?? "?")[0],
                r.TryGetProperty("u", out var u) && u.ValueKind == JsonValueKind.Number ? u.GetInt64() : null);
        }
        catch (JsonException) { return null; }
    }

    private async Task BoucleAsync(CancellationToken ct)
    {
        var attente = TimeSpan.FromSeconds(1);
        var coupe = false;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var cnx = new NpgsqlConnection(_chaine);
                await cnx.OpenAsync(ct);
                cnx.Notification += (_, e) =>
                {
                    if (Lire(e.Payload) is { } c) ChangementRecu?.Invoke(c);
                };
                await using (var cmd = new NpgsqlCommand($"listen {Canal}", cnx)) await cmd.ExecuteNonQueryAsync(ct);
                EtatLiaison?.Invoke(true);
                if (coupe) { coupe = false; Rattrapage?.Invoke(); }
                attente = TimeSpan.FromSeconds(1);
                while (!ct.IsCancellationRequested) await cnx.WaitAsync(ct);
            }
            catch (OperationCanceledException) { break; }
            catch
            {
                coupe = true;
                EtatLiaison?.Invoke(false);
                try { await Task.Delay(attente, ct); } catch (OperationCanceledException) { break; }
                attente = TimeSpan.FromSeconds(Math.Min(30, attente.TotalSeconds * 2));
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _arret.Cancel();
        if (_boucle is not null) { try { await _boucle; } catch { } }
        _arret.Dispose();
    }
}
