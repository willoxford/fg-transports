using FgTransports.Donnees;

namespace FgTransports.Reprise;

/// <summary>Résumé d'une reprise : ce qui a été lu, intégré, et les requêtes à adapter.</summary>
public sealed record ResultatReprise(long ExecutionId, bool Reussie, IReadOnlyDictionary<string, int> Lues,
                                     IReadOnlyDictionary<string, (int Crees, int Maj, int Ignores)> Integrees,
                                     IReadOnlyList<string> RequetesEnEchec, string? Erreur);

/// <summary>
/// La reprise, du début à la fin : vérifie le compte (lecture seule), lit chaque sorte de données,
/// la range dans les tables de travail, puis l'intègre dans FG Transports. Rejouable autant de fois qu'on veut.
/// </summary>
public sealed class ImportWinfret(Base b)
{
    private readonly DepotReprise _depot = new(b);

    public async Task<ResultatReprise> ExecuterAsync(ISourceReprise source, IProgress<string>? progression = null, CancellationToken ct = default)
    {
        void Dire(string m) => progression?.Report(m);
        Dire("Vérification du compte de connexion…");
        var v = await source.VerifierAsync(ct);
        if (!v.LectureSeule)
            throw new ErreurMetier("Reprise refusée : le compte de connexion à Winfret n'est pas en lecture seule.\n" + string.Join("\n", v.Refus));

        var adaptees = source.UtiliseRequetes ? await _depot.RequetesAdapteesAsync() : new Dictionary<string, string>();
        var exec = await _depot.DemarrerAsync(source.Nom);
        var lues = new Dictionary<string, int>();
        var integrees = new Dictionary<string, (int, int, int)>();
        var echecs = new List<string>();
        try
        {
            foreach (var e in source.EntitesLues)
            {
                ct.ThrowIfCancellationRequested();
                var requete = adaptees.TryGetValue(e.Code, out var a) ? a : e.RequeteParDefaut;
                Dire($"Lecture : {e.Libelle}…");
                try
                {
                    if (source.UtiliseRequetes && GardeLecture.Verifier(requete) is { } refus) throw new InvalidOperationException($"Requête refusée : {refus}");
                    var colonnes = await source.ColonnesAsync(e, requete, ct);
                    var manquants = Entites.Manquants(e, colonnes);
                    if (manquants.Count > 0)
                        throw new InvalidOperationException($"Champs indispensables absents de la requête : {string.Join(", ", manquants)}.");
                    var n = 0L;
                    var lot = new List<(string, string)>(DepotReprise.TailleLot);
                    await foreach (var l in source.LireAsync(e, requete, ct))
                    {
                        lot.Add(DepotReprise.VersJson(l, ++n));
                        if (lot.Count == DepotReprise.TailleLot)
                        {
                            await _depot.ChargerAsync(exec, e.Code, lot, ct);
                            lot.Clear();
                            Dire($"Lecture : {e.Libelle}… {n:N0}");
                        }
                    }
                    if (lot.Count > 0) await _depot.ChargerAsync(exec, e.Code, lot, ct);
                    lues[e.Code] = (int)n;
                }
                catch (Exception ex) when (ex is not OperationCanceledException and not ErreurMetier)
                {
                    echecs.Add(e.Code);
                    await _depot.SignalerAsync(exec, e.Code, "ERREUR", $"{e.Libelle} : lecture impossible, requête à adapter. {ex.Message}");
                    Dire($"Lecture : {e.Libelle} — requête à adapter.");
                }
            }

            var sautees = Entites.EtapesASauter(source.EtapesIntegration, echecs);
            foreach (var code in source.EtapesIntegration)
            {
                ct.ThrowIfCancellationRequested();
                if (sautees.Contains(code))
                {
                    await _depot.SignalerAsync(exec, code, "ERREUR",
                        $"{Entites.LibelleEtape(code)} : étape non faite, car une lecture dont elle a besoin a échoué. Adaptez la requête puis relancez la reprise.");
                    Dire(Entites.LibelleEtape(code) + " — non faite (lecture à adapter).");
                    continue;
                }
                Dire(Entites.LibelleEtape(code) + "…");
                integrees[code] = await _depot.IntegrerAsync(exec, code, ct);
            }
            var message = echecs.Count == 0 ? null
                : $"{echecs.Count} requête(s) à adapter : {string.Join(", ", echecs)}"
                  + (sautees.Count == 0 ? "" : $". Étapes non faites : {string.Join(", ", sautees)}");
            await _depot.TerminerAsync(exec, "TERMINEE", message);
            Dire("Reprise terminée.");
            return new ResultatReprise(exec, true, lues, integrees, echecs, null);
        }
        catch (Exception ex)
        {
            try { await _depot.TerminerAsync(exec, "ECHEC", ex.Message); } catch { /* on remonte l'erreur d'origine */ }
            if (ex is OperationCanceledException) return new ResultatReprise(exec, false, lues, integrees, echecs, "Reprise interrompue.");
            throw;
        }
    }
}
