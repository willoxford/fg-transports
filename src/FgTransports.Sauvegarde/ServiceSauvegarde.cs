namespace FgTransports.Sauvegarde;

/// <summary>
/// Service installé sur le serveur. Toutes les 30 secondes, il regarde s'il faut lancer une sauvegarde planifiée
/// (horaires réglés dans le logiciel) ou une sauvegarde demandée à la main.
/// </summary>
public sealed class ServiceSauvegarde(MoteurSauvegarde moteur, ILogger<ServiceSauvegarde> journal) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        journal.LogInformation("Service de sauvegarde FG Transports démarré.");
        while (!ct.IsCancellationRequested)
        {
            try
            {
                foreach (var id in await moteur.DemandesEnAttenteAsync(ct))
                    Noter(await moteur.ExecuterAsync("MANUELLE", id, ct));
                if (await moteur.SauvegardePlanifieeDueAsync(DateTime.Now, ct))
                    Noter(await moteur.ExecuterAsync("PLANIFIEE", null, ct));
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                journal.LogError(ex, "Erreur du service de sauvegarde (base injoignable ?). Nouvel essai dans 30 secondes.");
            }
            try { await Task.Delay(TimeSpan.FromSeconds(30), ct); } catch (OperationCanceledException) { break; }
        }
    }

    private void Noter(ResultatSauvegarde r)
    {
        if (r.Reussie) journal.LogInformation("Sauvegarde réussie : {Fichier} ({Message})", r.Fichier, r.Message);
        else journal.LogError("ÉCHEC de la sauvegarde : {Message}", r.Message);
    }
}
