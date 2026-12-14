using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using FgTransports.Poste;

namespace FgTransports.PosteWindows;

/// <summary>
/// FgPoste : les actions de l'installation de test (§3 bis). Chaque raccourci du dossier de test appelle ce programme
/// avec une action. Lancé depuis le kit sans action, il installe.
/// </summary>
public partial class App : Application
{
    public static string[] Arguments { get; private set; } = [];

    public static string? Option(string nom)
    {
        var i = Array.IndexOf(Arguments, nom);
        return i >= 0 && i + 1 < Arguments.Length ? Arguments[i + 1] : null;
    }

    public static bool A(string nom) => Arguments.Contains(nom);

    public static string Programme => Environment.ProcessPath ?? throw new InvalidOperationException("Programme introuvable.");

    /// <summary>Installation concernée : indiquée par --racine, ou celle qui contient ce programme.</summary>
    public static InstallationLocale? Installation =>
        Option("--racine") is { } r ? new InstallationLocale(r) : InstallationLocale.DepuisProgramme(Programme);

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Arguments = e.Args;
        var fr = CultureInfo.GetCultureInfo("fr-FR");
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = fr;
        Thread.CurrentThread.CurrentCulture = Thread.CurrentThread.CurrentUICulture = fr;
        DispatcherUnhandledException += (_, a) =>
        {
            a.Handled = true;
            Installation?.Noter("Erreur : " + a.Exception);
            MessageBox.Show(a.Exception.Message, "FG Transports", MessageBoxButton.OK, MessageBoxImage.Warning);
        };

        try
        {
            if (A("--planificateur")) { await PlanificateurAsync(); return; }
            // Sans action, depuis le dossier installé : c'est le logiciel qui relance FgPoste après une mise à jour publiée.
            if (A("--lancer") || (Arguments.Length == 0 && Mode() == ModeAction.Lancer)) { await LancerAsync(); return; }
            if (A("--silencieux")) { Shutdown(await Silencieux.ExecuterAsync()); return; }

            var mode = Mode();
            // Revenir en arrière et désinstaller remplacent ou suppriment ce programme : on travaille depuis une copie.
            if (mode is ModeAction.Revenir or ModeAction.Desinstaller && Installation is { } inst
                && Programme.StartsWith(inst.Racine, StringComparison.OrdinalIgnoreCase))
            {
                RelancerDepuisCopie(inst);
                return;
            }
            new FenetreAction(mode).Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "FG Transports", MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown(1);
        }
    }

    public static ModeAction Mode()
    {
        if (A("--appliquer-mise-a-jour")) return ModeAction.AppliquerMiseAJour;
        if (A("--mettre-a-jour")) return ModeAction.MettreAJour;
        if (A("--revenir")) return ModeAction.Revenir;
        if (A("--sauvegarder")) return ModeAction.Sauvegarder;
        if (A("--restaurer")) return ModeAction.Restaurer;
        if (A("--reinitialiser")) return ModeAction.Reinitialiser;
        if (A("--desinstaller")) return ModeAction.Desinstaller;
        if (A("--passer-au-serveur")) return ModeAction.PasserAuServeur;
        return InstallationLocale.DepuisProgramme(Programme) is null ? ModeAction.Installer : ModeAction.Lancer;
    }

    private void RelancerDepuisCopie(InstallationLocale inst)
    {
        var copie = Path.Combine(Path.GetTempPath(), $"FgPoste-{Guid.NewGuid():N}.exe");
        File.Copy(Programme, copie);
        var psi = new ProcessStartInfo(copie) { UseShellExecute = false };
        foreach (var a in Arguments) psi.ArgumentList.Add(a);
        psi.ArgumentList.Add("--racine");
        psi.ArgumentList.Add(inst.Racine);
        Process.Start(psi);
        Shutdown(0);
    }

    /// <summary>« Lancer FG Transports » : démarre la base si besoin, les sauvegardes programmées, puis le logiciel.</summary>
    private async Task LancerAsync()
    {
        var inst = Installation ?? throw new InvalidOperationException("FG Transports n'est pas installé.");
        FenetreAttente? attente = null;
        var delai = Task.Delay(800);
        var serveur = inst.EstInstallee && inst.LireEtat().ModeServeur;
        var preparation = new GestionnaireLocal(inst).PreparerLancementCompletAsync();
        if (await Task.WhenAny(delai, preparation) == delai)
        {
            attente = new FenetreAttente(serveur ? "Préparation du logiciel (version du serveur)…" : "Démarrage de la base de données…");
            attente.Show();
        }
        try
        {
            var lancement = await preparation;
            if (lancement.Avertissement is not null)
                MessageBox.Show(lancement.Avertissement, "FG Transports", MessageBoxButton.OK, MessageBoxImage.Warning);
            // Mode serveur : les sauvegardes sont faites par le service du serveur, pas par ce PC.
            if (!lancement.ModeServeur) OutilsWindows.DemarrerPlanificateur(inst);
            OutilsWindows.LancerLogiciel(inst, lancement);
        }
        catch (Exception ex)
        {
            inst.Noter("Lancement impossible : " + ex);
            attente?.Close();
            MessageBox.Show("FG Transports n'a pas pu démarrer.\n\n" + ex.Message +
                            $"\n\nLe détail est dans {inst.JournalOutils}.", "FG Transports", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            attente?.Close();
            Shutdown(0);
        }
    }

    /// <summary>Sauvegardes programmées, en arrière-plan, sans fenêtre.</summary>
    private async Task PlanificateurAsync()
    {
        using var mutex = new Mutex(true, OutilsWindows.MutexPlanificateur, out var seul);
        if (!seul || Installation is not { } inst) { Shutdown(0); return; }
        try { File.WriteAllText(OutilsWindows.FichierPlanificateur(inst), Environment.ProcessId.ToString()); } catch { }
        await PlanificateurLocal.ExecuterAsync(inst, CancellationToken.None);
        Shutdown(0);
    }
}

public enum ModeAction { Installer, Lancer, MettreAJour, AppliquerMiseAJour, Revenir, Sauvegarder, Restaurer, Reinitialiser, Desinstaller, PasserAuServeur }
