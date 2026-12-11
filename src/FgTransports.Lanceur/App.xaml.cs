using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using FgTransports.MiseAJour;

namespace FgTransports.Lanceur;

/// <summary>
/// FgTransports.exe, installé sur chaque poste : met le logiciel à jour depuis le serveur, puis le lance.
/// Réglage : lanceur.json à côté du programme, avec le dossier partagé du serveur.
/// </summary>
public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var attente = new FenetreAttente();
        try
        {
            var cheminConfig = Path.Combine(AppContext.BaseDirectory, "lanceur.json");
            if (!File.Exists(cheminConfig))
                throw new InvalidOperationException($"Réglage absent : {cheminConfig}. Réinstallez le poste avec Installer-Poste.cmd.");
            var config = JsonSerializer.Deserialize<ConfigurationLanceur>(File.ReadAllText(cheminConfig))
                         ?? throw new InvalidDataException("lanceur.json illisible.");
            attente.Show();
            var resultat = await Task.Run(() => GestionnaireVersions.Preparer(config.Partage, ConfigurationLanceur.DossierLocalParDefaut,
                m => Dispatcher.Invoke(() => attente.Message.Text = m)));
            if (resultat.Avertissement is not null)
                MessageBox.Show(resultat.Avertissement, "FG Transports", MessageBoxButton.OK, MessageBoxImage.Warning);

            var psi = new ProcessStartInfo(resultat.Programme) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(resultat.Programme)! };
            psi.ArgumentList.Add("--connexion");
            psi.ArgumentList.Add(Path.Combine(config.Partage, "connexion.json"));
            if (Environment.ProcessPath is { } lanceur)
            {
                // Le logiciel saura se faire relancer par ce lanceur quand une mise à jour sera publiée.
                psi.ArgumentList.Add("--lanceur");
                psi.ArgumentList.Add(lanceur);
            }
            foreach (var a in e.Args) psi.ArgumentList.Add(a);
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            attente.Hide();
            MessageBox.Show("Le logiciel n'a pas pu démarrer.\n\n" + ex.Message, "FG Transports", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            attente.Close();
            Shutdown();
        }
    }
}
