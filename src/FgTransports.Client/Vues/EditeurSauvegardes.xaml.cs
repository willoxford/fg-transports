using System.Windows;
using System.Windows.Controls;
using FgTransports.Client.Services;
using FgTransports.Domaine.Systeme;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

public partial class EditeurSauvegardes : UserControl
{
    private readonly Contexte? _ctx;
    private ParametresSauvegarde? _p;

    private EditeurSauvegardes() { InitializeComponent(); }

    public EditeurSauvegardes(Contexte ctx) : this()
    {
        _ctx = ctx;
        var abonnement = ctx.AbonnerTable("sauvegardes", ch => { _ = ChargerHistoriqueAsync(); });
        Unloaded += (_, _) => abonnement.Dispose();
        Loaded += async (_, _) => await ChargerAsync();
    }

    private async Task ChargerAsync()
    {
        if (_ctx is null) return;
        await Dialogues.EssayerAsync(async () =>
        {
            _p = await _ctx.Sauvegardes.ParametresAsync();
            Horaires.Text = _p.Horaires;
            Dossier.Text = _p.Dossier ?? "";
            DossierCopie.Text = _p.DossierCopie ?? "";
            Retention.Text = _p.RetentionJours.ToString();
            AlerteHeures.Text = _p.AlerteHeures.ToString();
            Actif.IsChecked = _p.Actif;
            AfficherProchaine();
            await ChargerHistoriqueAsync();
        });
    }

    private async Task ChargerHistoriqueAsync()
    {
        if (_ctx is null) return;
        try { Historique.ItemsSource = await _ctx.Sauvegardes.HistoriqueAsync(); } catch { }
    }

    private void AfficherProchaine()
    {
        var planning = PlanningSauvegarde.Lire(Horaires.Text, out var erreurs);
        Prochaine.Text = erreurs.Count > 0 ? string.Join(" ", erreurs)
            : Actif.IsChecked != true ? "Sauvegardes planifiées désactivées."
            : planning.Prochaine(DateTime.Now) is { } p ? $"Prochaine sauvegarde planifiée : {p:dddd dd/MM/yyyy à HH:mm}." : "Aucun horaire.";
    }

    private async void Enregistrer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || _p is null) return;
        var planning = PlanningSauvegarde.Lire(Horaires.Text, out var erreurs);
        if (erreurs.Count > 0) { Dialogues.Erreur(string.Join("\n", erreurs)); return; }
        if (!int.TryParse(Retention.Text, out var jours) || jours is < 1 or > 3650) { Dialogues.Erreur("Durée de conservation : un nombre de jours entre 1 et 3650."); return; }
        if (!int.TryParse(AlerteHeures.Text, out var heures) || heures is < 0 or > 720) { Dialogues.Erreur("Alerte : un nombre d'heures entre 0 et 720 (0 pour ne pas alerter)."); return; }
        if (string.IsNullOrWhiteSpace(Dossier.Text)) { Dialogues.Erreur("Indiquez le dossier des sauvegardes sur le serveur."); return; }
        _p.Horaires = planning.ToString();
        _p.Dossier = Dossier.Text.Trim();
        _p.DossierCopie = string.IsNullOrWhiteSpace(DossierCopie.Text) ? null : DossierCopie.Text.Trim();
        _p.RetentionJours = jours;
        _p.AlerteHeures = heures;
        _p.Actif = Actif.IsChecked == true;
        if (await Dialogues.EssayerAsync(() => _ctx.Sauvegardes.EnregistrerParametresAsync(_p)))
        {
            Horaires.Text = _p.Horaires;
            AfficherProchaine();
            Notifications.Afficher("Réglages des sauvegardes enregistrés.");
        }
    }

    private async void Maintenant_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        if (await Dialogues.EssayerAsync(_ctx.Sauvegardes.DemanderMaintenantAsync))
        {
            Notifications.Afficher("Sauvegarde demandée : le serveur la lance dans la minute, sans interrompre personne.");
            await ChargerHistoriqueAsync();
        }
    }

    private async void Actualiser_Click(object sender, RoutedEventArgs e) => await ChargerAsync();
}
