using System.Text.Json;
using FgTransports.Sauvegarde;

namespace FgTransports.Poste;

/// <summary>
/// Sauvegardes programmées sur le PC de test : tourne en arrière-plan tant que la session Windows est ouverte
/// (lancé par « Lancer FG Transports »). Fait le même travail que le service de sauvegarde du serveur.
/// </summary>
public static class PlanificateurLocal
{
    public static async Task ExecuterAsync(InstallationLocale inst, CancellationToken ct)
    {
        var config = JsonSerializer.Deserialize<ConfigurationService>(await File.ReadAllTextAsync(inst.FichierConfigSauvegarde, ct))
                     ?? throw new InvalidDataException("Configuration des sauvegardes illisible.");
        var moteur = new MoteurSauvegarde(config);
        var serveur = new ServeurLocal(inst);
        inst.Noter("Planificateur des sauvegardes démarré.");
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (!inst.EstInstallee) break; // désinstallé entre-temps
                if (inst.LireEtat().ModeServeur) break; // passé au serveur : les sauvegardes sont faites par le service du serveur
                await serveur.DemarrerAsync(ct);
                foreach (var id in await moteur.DemandesEnAttenteAsync(ct))
                    Noter(inst, await moteur.ExecuterAsync("MANUELLE", id, ct));
                if (await moteur.SauvegardePlanifieeDueAsync(DateTime.Now, ct))
                    Noter(inst, await moteur.ExecuterAsync("PLANIFIEE", null, ct));
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { inst.Noter("Planificateur : " + ex.Message); }
            try { await Task.Delay(TimeSpan.FromSeconds(30), ct); } catch (OperationCanceledException) { break; }
        }
    }

    private static void Noter(InstallationLocale inst, ResultatSauvegarde r)
        => inst.Noter(r.Reussie ? $"Sauvegarde programmée réussie : {r.Fichier}" : $"ÉCHEC de la sauvegarde programmée : {r.Message}");
}
