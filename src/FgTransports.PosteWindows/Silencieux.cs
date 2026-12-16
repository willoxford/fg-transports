using System.IO;
using FgTransports.Poste;

namespace FgTransports.PosteWindows;

/// <summary>
/// Mode sans fenêtre, pour les essais automatiques (intégration continue) : même action qu'un double-clic,
/// réponses « oui » à toutes les questions. Résultat dans %TEMP%\fgposte-resultat.txt.
/// </summary>
public static class Silencieux
{
    public static async Task<int> ExecuterAsync()
    {
        var journal = new List<string>();
        var p = new Progress<string>(m => journal.Add(m));
        int code;
        try
        {
            var mode = App.Mode();
            var inst = App.Installation;
            // Essai « catastrophe » : empreinte des données, à comparer avant la perte et après la restauration.
            if (App.A("--empreinte"))
                journal.AddRange(await new GestionnaireLocal(Exiger(inst)).EmpreinteDonneesAsync());
            else switch (mode)
                {
                    case ModeAction.Installer:
                        await Operations.InstallerAsync(App.Option("--dossier") ?? OutilsWindows.DossierParDefaut(), p);
                        break;
                    case ModeAction.AppliquerMiseAJour when Exiger(inst).LireEtat().ModeServeur:
                        journal.Add(await Operations.PublierSurServeurAsync(inst!, App.Option("--admin") ?? "postgres",
                            Environment.GetEnvironmentVariable("FG_PG_ADMIN_MDP") ?? throw new InvalidOperationException("FG_PG_ADMIN_MDP absent."),
                            App.A("--malgre-connectes"), p));
                        break;
                    case ModeAction.AppliquerMiseAJour:
                        await Operations.AppliquerMiseAJourAsync(Exiger(inst), p);
                        break;
                    case ModeAction.PasserAuServeur when App.A("--revenir-en-local"):
                        await Operations.RevenirEnLocalAsync(Exiger(inst), p);
                        break;
                    case ModeAction.PasserAuServeur:
                        // Jamais par défaut : le partage doit être indiqué explicitement.
                        await Operations.PasserAuServeurAsync(Exiger(inst), App.Option("--partage")
                            ?? throw new InvalidOperationException("Indiquez --partage <dossier partagé du serveur>."), p);
                        break;
                    case ModeAction.Revenir:
                        OutilsWindows.FermerLogiciels();
                        await Operations.RevenirAsync(Exiger(inst), p);
                        break;
                    case ModeAction.Sauvegarder:
                        journal.Add(await new GestionnaireLocal(Exiger(inst)).SauvegarderAsync("manuelle"));
                        break;
                    case ModeAction.Restaurer:
                        OutilsWindows.FermerLogiciels();
                        var g = new GestionnaireLocal(Exiger(inst));
                        await Operations.RestaurerAsync(g.Installation, App.Option("--fichier") ?? g.ListerSauvegardes()[0].Fichier, p);
                        break;
                    case ModeAction.Reinitialiser:
                        OutilsWindows.FermerLogiciels();
                        await Operations.ReinitialiserAsync(Exiger(inst), p);
                        break;
                    case ModeAction.Desinstaller:
                        OutilsWindows.FermerLogiciels();
                        journal.Add("Copie : " + await Operations.DesinstallerAsync(Exiger(inst), true, p));
                        break;
                    default:
                        throw new InvalidOperationException("Action inconnue.");
                }
            await Task.Delay(200); // laisse passer les derniers messages de progression
            journal.Insert(0, "RESULTAT: OK");
            code = 0;
        }
        catch (Exception ex)
        {
            journal.Insert(0, "RESULTAT: ECHEC");
            journal.Add(ex.ToString());
            code = 1;
        }
        await File.WriteAllLinesAsync(Path.Combine(Path.GetTempPath(), "fgposte-resultat.txt"), journal);
        return code;
    }

    private static InstallationLocale Exiger(InstallationLocale? i)
        => i is { EstInstallee: true } ? i : throw new InvalidOperationException("FG Transports n'est pas installé.");
}
