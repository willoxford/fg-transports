using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using FgTransports.Client.Services;
using FgTransports.Client.Vues;
using FgTransports.Donnees;

namespace FgTransports.Client;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var culture = CultureInfo.GetCultureInfo("fr-FR");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;
        // Dates jj/mm/aaaa et montants à la française dans toutes les liaisons.
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(culture.IetfLanguageTag)));

        DispatcherUnhandledException += ErreurNonPrevue;
        SaisieDates.Installer();
        TaskScheduler.UnobservedTaskException += (_, a) => a.SetObserved();

        if (e.Args.Contains("--verifier-ecrans"))
        {
            // Contrôle automatique (intégration continue) : chaque écran doit pouvoir être construit.
            var code = VerificationEcrans.Executer();
            Shutdown(code);
            return;
        }

        var cheminConnexion = LireOption(e.Args, "--connexion")
            ?? Path.Combine(AppContext.BaseDirectory, "connexion.json");
        if (!File.Exists(cheminConnexion))
        {
            Dialogues.Erreur($"Fichier de connexion introuvable :\n{cheminConnexion}\n\nLancez le logiciel avec le raccourci « FG Transports » installé sur le poste.");
            Shutdown(1);
            return;
        }

        MiseAJourPoste.CheminConnexion = cheminConnexion;
        MiseAJourPoste.Lanceur = LireOption(e.Args, "--lanceur");

        ParametresConnexion parametres;
        try { parametres = ParametresConnexion.Lire(cheminConnexion); }
        catch (Exception ex)
        {
            Dialogues.Erreur($"Fichier de connexion illisible : {ex.Message}");
            Shutdown(1);
            return;
        }

        if (e.Args.Contains("--essai-auto"))
        {
            Shutdown(await EssaiAutomatique.ExecuterAsync(parametres));
            return;
        }

        var connexion = new FenetreConnexion(parametres);
        if (connexion.ShowDialog() != true || connexion.BaseConnectee is null)
        {
            Shutdown(0);
            return;
        }

        var contexte = await Contexte.DemarrerAsync(connexion.BaseConnectee);
        var principale = new FenetrePrincipale(contexte);
        MainWindow = principale;
        principale.Closed += async (_, _) =>
        {
            try
            {
                // On prévient la base qu'on part, mais sans jamais attendre plus de 3 secondes (VPN coupé, serveur lent…).
                await Task.WhenAny(contexte.DisposeAsync().AsTask(), Task.Delay(TimeSpan.FromSeconds(3)));
                if (principale.Deconnexion && Environment.ProcessPath is { } exe)
                {
                    // Se déconnecter : on relance le logiciel sur l'écran de connexion.
                    var psi = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false };
                    foreach (var a in e.Args) psi.ArgumentList.Add(a);
                    System.Diagnostics.Process.Start(psi);
                }
            }
            catch { /* on ferme de toute façon */ }
            finally
            {
                Shutdown(0);
                // Filet de sécurité : le programme ne doit jamais rester ouvert en arrière-plan sans fenêtre.
                _ = Task.Delay(TimeSpan.FromSeconds(5)).ContinueWith(_ => Environment.Exit(0), TaskScheduler.Default);
            }
        };
        principale.Show();
    }

    private static string? LireOption(string[] args, string nom)
    {
        var i = Array.IndexOf(args, nom);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private void ErreurNonPrevue(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        if (Dialogues.JournalAutomatique is { } j) { j.Add("ERREUR : exception non prévue : " + e.Exception); return; }
        Dialogues.Erreur(e.Exception);
    }
}
