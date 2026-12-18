using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FgTransports.Poste;
using Microsoft.Win32;

namespace FgTransports.PosteWindows;

/// <summary>Une seule fenêtre, qui s'adapte à l'action demandée : explication, choix éventuel, progression, résultat.</summary>
public partial class FenetreAction : Window
{
    private readonly ModeAction _mode;
    private readonly InstallationLocale? _inst = App.Installation;
    private bool _termine;
    private bool _enCours;
    private Func<Task>? _actionPrincipale;
    private Action? _actionSecondaire;
    private VersionPubliee? _enLigne;
    private string? _fichierLocal;

    public FenetreAction(ModeAction mode)
    {
        _mode = mode;
        InitializeComponent();
        Loaded += async (_, _) => await PreparerAsync();
    }

    // ------------------------------------------------------------------ présentation de chaque action

    private async Task PreparerAsync()
    {
        try
        {
            if (_mode != ModeAction.Installer && _inst is not { EstInstallee: true })
            {
                Configurer("Escale TMS", "Escale TMS n'est pas installé sur ce PC (ou le dossier a été déplacé).", null);
                return;
            }
            // Mode serveur : les actions de la base de test ne se font plus depuis ce PC.
            if (_mode != ModeAction.Installer && _inst!.LireEtat() is { ModeServeur: true } etatServeur
                && _mode is ModeAction.Sauvegarder or ModeAction.Restaurer or ModeAction.Reinitialiser or ModeAction.Revenir)
            {
                var action = _mode switch
                {
                    ModeAction.Sauvegarder => "Sauvegarder",
                    ModeAction.Restaurer => "Restaurer une sauvegarde",
                    ModeAction.Reinitialiser => "Réinitialiser les données de test",
                    _ => "Revenir à la version précédente",
                };
                Configurer(action, PassageServeur.MessageRefus(action, etatServeur.PartageServeur!), null);
                return;
            }
            switch (_mode)
            {
                case ModeAction.Installer: PreparerInstallation(); break;
                case ModeAction.PasserAuServeur: PreparerPassageServeur(); break;
                case ModeAction.MettreAJour: await PreparerMiseAJourAsync(); break;
                case ModeAction.AppliquerMiseAJour: PreparerApplication(); break;
                case ModeAction.Revenir: PreparerRetour(); break;
                case ModeAction.Sauvegarder: PreparerSauvegarde(); break;
                case ModeAction.Restaurer: PreparerRestauration(); break;
                case ModeAction.Reinitialiser: PreparerReinitialisation(); break;
                case ModeAction.Desinstaller: PreparerDesinstallation(); break;
                default: Configurer("Escale TMS", "Utilisez le raccourci « Lancer Escale TMS ».", null); break;
            }
        }
        catch (Exception ex) { Erreur(ex.Message); }
    }

    private void Configurer(string titre, string explication, string? boutonPrincipal, Func<Task>? action = null)
    {
        Titre.Text = titre;
        Title = "Escale TMS — " + titre;
        Explication.Text = explication;
        BoutonPrincipal.Content = boutonPrincipal;
        BoutonPrincipal.Visibility = boutonPrincipal is null ? Visibility.Collapsed : Visibility.Visible;
        BoutonFermer.Content = boutonPrincipal is null ? "Fermer" : "Annuler";
        _actionPrincipale = action;
    }

    private void PreparerInstallation()
    {
        var version = Operations.VersionDuKit;
        Configurer($"Installer Escale TMS {version}",
            "Ce programme installe Escale TMS pour les essais, sur ce PC uniquement :\n" +
            "• le logiciel et sa base de données (rien à installer d'autre) ;\n" +
            "• des données d'exemple (tiers, véhicules, utilisateurs) ;\n" +
            "• un raccourci « Escale TMS » sur le bureau ;\n" +
            "• dans le dossier ci-dessous, les fichiers à double-cliquer : mettre à jour, sauvegarder, restaurer, réinitialiser, désinstaller.\n\n" +
            "Rien n'est installé sur le serveur de l'entreprise.",
            "Installer", InstallerAsync);
        PanneauDossier.Visibility = Visibility.Visible;
        Dossier.Text = OutilsWindows.DossierParDefaut();
    }

    private void ChangerDossier_Click(object sender, RoutedEventArgs e)
    {
        if (_mode == ModeAction.PasserAuServeur)
        {
            var s = new OpenFolderDialog { Title = "Dossier partagé du serveur Escale TMS" };
            if (s.ShowDialog(this) == true) Dossier.Text = s.FolderName;
            return;
        }
        var d = new OpenFolderDialog { Title = "Dossier d'installation d'Escale TMS" };
        if (d.ShowDialog(this) == true) Dossier.Text = Path.Combine(d.FolderName, "FG-Transports-Test");
    }

    private async Task PreparerMiseAJourAsync()
    {
        var etatPoste = _inst!.LireEtat();
        var serveur = etatPoste.ModeServeur;
        var installee = serveur
            ? FgTransports.MiseAJour.GestionnaireVersions.LireEtat(etatPoste.PartageServeur!)?.Actuelle
              ?? throw new InvalidOperationException($"Le dossier du serveur {etatPoste.PartageServeur} est injoignable. Vérifiez le réseau, puis recommencez.")
            : etatPoste.VersionActuelle;
        Configurer("Mettre à jour", $"Version {(serveur ? "du serveur" : "installée")} : {installee}.\nRecherche d'une nouvelle version…", null);
        DebutProgression("Recherche en cours…");
        string? erreurReseau = null;
        try { _enLigne = await new MisesAJourEnLigne().DerniereEnLigneAsync(); }
        catch (Exception ex) { erreurReseau = ex is OperationCanceledException ? "le site des mises à jour ne répond pas (plus de 20 secondes)" : ex.Message; }
        if (_enLigne?.Erreur is { } erreurSite) erreurReseau = erreurSite;
        var local = MisesAJourEnLigne.DansDossier(OutilsWindows.Telechargements);
        FinProgression();

        var enLigneOk = _enLigne is not null && (_enLigne.UrlMiseAJour ?? _enLigne.UrlComplet) is not null
                        && MisesAJourEnLigne.EstPlusRecente(_enLigne.Version, installee);
        var localOk = local is { } l && MisesAJourEnLigne.FichierLocalAcceptable(l.Version, installee, _enLigne);
        if (localOk) _fichierLocal = local!.Value.Fichier;

        if (enLigneOk || localOk)
        {
            var version = localOk ? local!.Value.Version : _enLigne!.Version;
            Configurer($"Mettre à jour vers {version}",
                serveur
                    ? $"Version du serveur : {installee}.\nNouvelle version : {version}.\n\n" +
                      "La nouvelle version sera publiée sur le serveur, pour tous les postes : à faire le soir, quand plus personne ne travaille. " +
                      "Avant la mise à jour, la base du serveur est sauvegardée par le serveur ; les données sont conservées."
                    : $"Version installée : {installee}.\nNouvelle version : {version}.\n\n" +
                      "Avant la mise à jour, vos données sont sauvegardées. Elles sont conservées par la mise à jour, " +
                      "et vous pourrez revenir à la version actuelle avec « Revenir à la version précédente ».",
                "Mettre à jour", MettreAJourAsync);
            if (_enLigne is not null && !string.IsNullOrWhiteSpace(_enLigne.Notes) && (!localOk || _enLigne.Version == version))
            {
                Notes.Text = _enLigne.Notes.Replace("\r", "");
                PanneauNotes.Visibility = Visibility.Visible;
            }
        }
        else
        {
            Configurer("Mettre à jour",
                erreurReseau is null && _enLigne is { Erreur: null }
                    ? $"Vous avez déjà la dernière version ({installee})."
                    : _enLigne?.Erreur is not null
                    ? $"Version installée : {installee}.\n\nLa page des versions ne répond pas correctement ({erreurReseau}).\n" +
                      "Par sécurité, rien n'est installé tant qu'elle ne peut pas vérifier le fichier : réessayez « Mettre à jour » dans une heure."
                    : $"Version installée : {installee}.\n\nImpossible de consulter la liste des versions sur internet" +
                      (erreurReseau is null ? "." : $" ({erreurReseau}).") +
                      "\nVous pouvez télécharger le fichier « FG-Transports-MiseAJour-….zip » depuis la page des versions, " +
                      "le laisser dans le dossier Téléchargements, puis relancer « Mettre à jour ».",
                null);
            Secondaire("Ouvrir la page des versions", () => Process.Start(new ProcessStartInfo(
                $"https://github.com/{MisesAJourEnLigne.Depot}/releases")
            { UseShellExecute = true }));
        }
    }

    private void PreparerApplication()
    {
        var version = Operations.VersionDuKit;
        if (_inst!.LireEtat() is { ModeServeur: true } etat)
        {
            PreparerPublicationServeur(version, etat.PartageServeur!);
            return;
        }
        Configurer($"Installation de la version {version}", "Mise à jour en cours. Ne fermez pas cette fenêtre.", null);
        Dispatcher.BeginInvoke(async () => await Executer(async p =>
        {
            await Operations.AppliquerMiseAJourAsync(_inst!, p);
            return $"Escale TMS est à jour (version {version}). Vos données sont conservées.";
        }, () => Notes.Text = Operations.NotesDuKit, fermerLogiciel: true, lancerApres: true));   // rouvert entre-temps : on le ferme aussi
    }

    /// <summary>Mode serveur : la nouvelle version est publiée sur le serveur, avec le mot de passe de l'administrateur de la base (jamais enregistré).</summary>
    private void PreparerPublicationServeur(string version, string partage)
    {
        Configurer($"Publier la version {version} sur le serveur",
            $"Ce PC utilise la base du serveur ({partage}).\n\n" +
            "La nouvelle version va être publiée pour tous les postes : la base du serveur est d'abord sauvegardée par le serveur, " +
            "puis mise à jour (les données sont conservées). Demain matin, chaque poste proposera « Mettre à jour » à la connexion.\n\n" +
            "Indiquez le mot de passe de l'administrateur de la base du serveur (donné par le prestataire informatique ; il n'est pas enregistré).",
            "Publier sur le serveur", () => PublierServeurAsync(version, false));
        PanneauMotDePasse.Visibility = Visibility.Visible;
        MotDePasseAdmin.Focus();
    }

    private async Task PublierServeurAsync(string version, bool malgreConnectes)
    {
        var compte = CompteAdmin.Text.Trim();
        var mdp = MotDePasseAdmin.Password;
        if (mdp.Length == 0) { Erreur("Indiquez le mot de passe de l'administrateur de la base du serveur."); return; }
        PanneauMotDePasse.IsEnabled = false;
        string? refusConnectes = null;
        await Executer(async p =>
        {
            try { return await Operations.PublierSurServeurAsync(_inst!, compte, mdp, malgreConnectes, p); }
            catch (PersonnesConnecteesException ex) { refusConnectes = ex.Message; throw; }
        }, () => Notes.Text = Operations.NotesDuKit, fermerLogiciel: true, lancerApres: true);
        PanneauMotDePasse.IsEnabled = !_termine;
        if (refusConnectes is not null && !_termine
            && MessageBox.Show(this, refusConnectes + "\n\nPublier quand même maintenant ? Les personnes connectées seront déconnectées " +
                                     "et devront se mettre à jour.", "Personnes connectées",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
            await PublierServeurAsync(version, true);
    }

    /// <summary>« Passer au serveur » : le seul réglage du passage au serveur, et son retour arrière.</summary>
    private void PreparerPassageServeur()
    {
        var etat = _inst!.LireEtat();
        if (etat.ModeServeur)
        {
            Configurer("Base du serveur",
                $"Ce PC utilise la base du serveur : {etat.PartageServeur}" +
                (etat.ServeurDepuis is { } d ? $" (depuis le {d:dd/MM/yyyy à HH:mm})" : "") + ".\n\n" +
                "Vous pouvez revenir à la base de test de ce PC : vous retrouverez les données de test telles qu'elles étaient " +
                "au moment du passage au serveur. Les données saisies sur le serveur restent sur le serveur.",
                "Revenir à la base de test", async () =>
                {
                    if (MessageBox.Show(this, "Revenir à la base de test de ce PC ?", "Passer au serveur",
                            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    await Executer(async p =>
                    {
                        await Operations.RevenirEnLocalAsync(_inst!, p);
                        return "Ce PC utilise de nouveau sa base de test.";
                    }, fermerLogiciel: true, lancerApres: true);
                });
            return;
        }
        Configurer("Passer au serveur",
            "À faire seulement quand le serveur de l'entreprise a été installé par le prestataire informatique.\n\n" +
            "Indiquez ci-dessous le dossier partagé du serveur (le prestataire vous le donne, par exemple \\\\serveur\\FgTransports). " +
            "C'est le seul réglage. Ensuite, sur ce PC :\n" +
            "• « Lancer Escale TMS » ouvre la base du serveur ;\n" +
            "• « Mettre à jour » publie les nouvelles versions sur le serveur, pour tous les postes ;\n" +
            "• sauvegarder, restaurer et réinitialiser se font sur le serveur, plus ici.\n\n" +
            "Vos données de test restent sur ce PC, sans être copiées : vous pourrez y revenir avec ce même fichier.",
            "Passer au serveur", PasserAuServeurAsync);
        PanneauDossier.Visibility = Visibility.Visible;
        Dossier.Text = "";
        Dossier.Focus();
    }

    private async Task PasserAuServeurAsync()
    {
        var partage = Dossier.Text;
        var verification = PassageServeur.VerifierPartage(partage, _inst!);
        if (!verification.Valide)
        {
            Erreur("Ce dossier ne convient pas :\n• " + string.Join("\n• ", verification.Problemes));
            return;
        }
        if (MessageBox.Show(this, $"Utiliser désormais la base du serveur ({verification.Chemin}, version {verification.VersionServeur}) sur ce PC ?\n\n" +
                                  "Vos données de test restent sur ce PC ; vous pourrez y revenir.", "Passer au serveur",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        PanneauDossier.IsEnabled = false;
        await Executer(async p =>
        {
            var v = await Operations.PasserAuServeurAsync(_inst!, partage, p);
            return $"Ce PC utilise maintenant la base du serveur ({v.Chemin}).\n" +
                   "Connectez-vous avec votre compte du serveur (les comptes d'essai de la base de test n'y existent pas forcément).";
        }, fermerLogiciel: true, lancerApres: true);
        PanneauDossier.IsEnabled = !_termine;
    }

    private void PreparerRetour()
    {
        var g = new GestionnaireLocal(_inst!);
        var etat = _inst!.LireEtat();
        if (g.RetourPossible() is not { } r)
        {
            Configurer("Revenir à la version précédente",
                $"Version installée : {etat.VersionActuelle}.\n\nIl n'y a pas de version précédente à remettre " +
                "(aucune mise à jour depuis l'installation, ou retour déjà fait).", null);
            return;
        }
        Configurer($"Revenir à la version {r.Version}",
            $"Version installée : {etat.VersionActuelle}, mise en place le {r.Depuis:dd/MM/yyyy à HH:mm}.\n\n" +
            $"Le logiciel et les données vont revenir à leur état du {r.Depuis:dd/MM/yyyy à HH:mm}, juste avant la mise à jour.\n" +
            "Les saisies faites depuis ne seront plus visibles, mais elles ne sont pas perdues : une copie de sécurité de l'état " +
            "actuel est faite avant. Pour la retrouver, il faudra d'abord remettre la mise à jour (« Mettre à jour »), " +
            "puis utiliser « Restaurer une sauvegarde ».",
            $"Revenir à la version {r.Version}", async () => await Executer(async p =>
            {
                await Operations.RevenirAsync(_inst!, p);
                return $"La version {r.Version} est remise, avec les données d'avant la mise à jour.";
            }, fermerLogiciel: true, lancerApres: true));
    }

    private void PreparerSauvegarde()
    {
        Configurer("Sauvegarder",
            "Fait une copie de sécurité de la base de test, dans le dossier « Sauvegardes ».\n" +
            "Vous pouvez continuer à travailler dans Escale TMS pendant ce temps.\n\n" +
            "Rappel : des sauvegardes sont aussi faites automatiquement aux heures réglées dans Escale TMS " +
            "(Paramètres > Sauvegardes), tant que le PC est allumé.",
            "Sauvegarder maintenant", async () => await Executer(async p =>
            {
                p.Report("Sauvegarde en cours…");
                var f = await new GestionnaireLocal(_inst!).SauvegarderAsync("manuelle");
                return $"Sauvegarde faite : {Path.GetFileName(f)}.";
            }));
        Secondaire("Ouvrir le dossier des sauvegardes", () => OutilsWindows.OuvrirDossier(_inst!.DossierSauvegardes));
    }

    private void PreparerRestauration()
    {
        var liste = new GestionnaireLocal(_inst!).ListerSauvegardes();
        // Une sauvegarde gardée ailleurs (copie faite en désinstallant, clé USB…) se choisit avec ce bouton.
        Secondaire("Choisir un autre fichier…", async () => await RestaurerAutreFichierAsync());
        if (liste.Count == 0)
        {
            Configurer("Restaurer une sauvegarde", "Il n'y a encore aucune sauvegarde dans le dossier des sauvegardes.\n\n" +
                "Si vous avez gardé une copie ailleurs (par exemple « Escale TMS - copie des données de test », ou « FG Transports - copie des données de test » pour une copie plus ancienne, dans Documents, " +
                "après une désinstallation), choisissez-la avec « Choisir un autre fichier… ».", null);
            return;
        }
        Configurer("Restaurer une sauvegarde",
            "Choisissez la sauvegarde à remettre. Les données actuelles seront remplacées par celles de cette sauvegarde.\n" +
            "Une copie de l'état actuel est faite avant, au cas où. Une copie gardée ailleurs se choisit avec « Choisir un autre fichier… ».",
            "Restaurer", RestaurerAsync);
        ListeSauvegardes.ItemsSource = liste;
        ListeSauvegardes.Visibility = Visibility.Visible;
        ListeSauvegardes.SelectedIndex = 0;
    }

    private async Task RestaurerAutreFichierAsync()
    {
        if (_enCours || _termine) return;
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var copie = Path.Combine(documents, "Escale TMS - copie des données de test");
        // Copie gardée avant le changement de nom (version 1.58 et avant).
        if (!Directory.Exists(copie)) copie = Path.Combine(documents, "FG Transports - copie des données de test");
        var choix = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choisir une sauvegarde d'Escale TMS",
            Filter = "Sauvegardes Escale TMS (*.dump)|*.dump",
            InitialDirectory = Directory.Exists(copie) ? copie : _inst!.DossierSauvegardes,
        };
        if (choix.ShowDialog(this) != true) return;
        var f = new FileInfo(choix.FileName);
        if (MessageBox.Show(this, $"Remettre les données de la sauvegarde « {f.Name} » ({f.LastWriteTime:dd/MM/yyyy à HH:mm}) ?\n\n" +
                                  "Les données actuelles seront remplacées (une copie en est faite avant).",
                "Restaurer", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await RestaurerFichierAsync(f.FullName, $"Les données de la sauvegarde « {f.Name} » sont remises.");
    }

    private void ListeSauvegardes_SelectionChanged(object sender, SelectionChangedEventArgs e)
        => BoutonPrincipal.IsEnabled = ListeSauvegardes.SelectedItem is not null && !_enCours;

    private async void ListeSauvegardes_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (!_enCours && !_termine && ListeSauvegardes.SelectedItem is not null) await RestaurerAsync();
    }

    private async Task RestaurerAsync()
    {
        if (ListeSauvegardes.SelectedItem is not SauvegardeLocale s) return;
        if (MessageBox.Show(this, $"Remettre les données du {s.Date:dd/MM/yyyy à HH:mm} ({s.Libelle}) ?\n\n" +
                                  "Les données actuelles seront remplacées (une copie en est faite avant).",
                "Restaurer", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await RestaurerFichierAsync(s.Fichier, $"Les données du {s.Date:dd/MM/yyyy à HH:mm} sont remises.");
    }

    /// <summary>
    /// Restaure un fichier. Si la copie de l'état actuel est impossible (base absente ou abîmée, justement le cas où l'on
    /// a besoin de restaurer), on demande si l'on restaure quand même.
    /// </summary>
    private Task RestaurerFichierAsync(string fichier, string message)
        => Executer(async p =>
        {
            try { await Operations.RestaurerAsync(_inst!, fichier, p); }
            catch (CopieAvantImpossibleException ex)
            {
                // Le travail tourne hors de la fenêtre (Task.Run) : la question est posée par la fenêtre elle-même.
                var reponse = Dispatcher.Invoke(() => MessageBox.Show(this,
                    ex.Message + "\n\nRestaurer quand même cette sauvegarde, sans copie des données actuelles ?",
                    "Restaurer", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No));
                if (reponse != MessageBoxResult.Yes) throw;
                await Operations.RestaurerAsync(_inst!, fichier, p, sansCopieAvant: true);
            }
            return message;
        }, fermerLogiciel: true, lancerApres: true);

    private void PreparerReinitialisation()
    {
        Configurer("Réinitialiser les données de test",
            "Efface TOUTES les données de test (tiers créés, paramètres modifiés, journal…) et remet les données d'exemple " +
            "du départ, avec les comptes d'essai.\n\nUne copie de sécurité des données actuelles est faite avant : " +
            "vous pourrez la retrouver avec « Restaurer une sauvegarde ».",
            "Tout effacer et remettre les données d'exemple", async () =>
            {
                if (MessageBox.Show(this, "Confirmez-vous l'effacement de toutes les données de test ?", "Réinitialiser",
                        MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                await Executer(async p =>
                {
                    await Operations.ReinitialiserAsync(_inst!, p);
                    return "Les données de test sont remises à neuf.";
                }, fermerLogiciel: true, lancerApres: true);
            });
    }

    private void PreparerDesinstallation()
    {
        Configurer("Désinstaller Escale TMS",
            $"Retire de ce PC le logiciel, sa base de test et le dossier {_inst!.Racine} (sauvegardes comprises), " +
            "ainsi que le raccourci du bureau.",
            "Désinstaller", async () =>
            {
                if (MessageBox.Show(this, "Désinstaller Escale TMS de ce PC ?", "Désinstaller",
                        MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                var garder = CaseOption.IsChecked == true;
                await Executer(async p =>
                {
                    var copie = await Operations.DesinstallerAsync(_inst!, garder, p);
                    return "Escale TMS est désinstallé." + (copie is null ? "" : $"\nVos données de test sont gardées dans :\n{copie}");
                }, fermerLogiciel: true);
            });
        CaseOption.Content = "Garder une copie de mes données de test dans « Documents »";
        CaseOption.Visibility = Visibility.Visible;
    }

    // ------------------------------------------------------------------ installation et mise à jour

    private async Task InstallerAsync()
    {
        var dossier = Dossier.Text.Trim();
        if (dossier.Length == 0) return;
        if (new InstallationLocale(dossier).EstInstallee)
        {
            Erreur($"Escale TMS est déjà installé dans {dossier}. Pour une nouvelle version, double-cliquez sur « Mettre à jour » dans ce dossier.");
            Secondaire("Ouvrir le dossier", () => OutilsWindows.OuvrirDossier(dossier));
            return;
        }
        // Une autre installation existe déjà : la nouvelle prendrait le raccourci du bureau, et on croirait ses données perdues.
        if (OutilsWindows.InstallationDuBureau() is { } autre && !OutilsWindows.MemeDossier(autre, dossier)
            && MessageBox.Show(this, $"Escale TMS est déjà installé dans {autre}, avec ses propres données.\n\n" +
                               $"Si vous installez aussi dans {dossier}, le raccourci « Escale TMS » du bureau ouvrira la NOUVELLE " +
                               "installation, avec seulement les données d'exemple. Les données actuelles resteront dans " + autre + ".\n\n" +
                               "Pour une nouvelle version, utilisez plutôt « Mettre à jour » dans " + autre + ".\n\n" +
                               "Installer quand même une deuxième fois ?", "Escale TMS",
                               MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        PanneauDossier.IsEnabled = false;
        await Executer(async p =>
        {
            var inst = await Operations.InstallerAsync(dossier, p);
            return "Escale TMS est installé.\n\n" +
                   "• Pour l'ouvrir : raccourci « Escale TMS » sur le bureau.\n" +
                   $"• Les autres actions (mettre à jour, sauvegarder…) sont dans le dossier {inst.Racine}.\n" +
                   "• Comptes d'essai : LUDOVIC (administrateur), COLINE (compta), FREDDY (secrétariat), JORDAN et FLORIAN (exploitation).\n" +
                   "• Mot de passe pour tous : essai2026\n" +
                   "• La notice de test est dans le dossier (« Notice de test.txt »).";
        }, lancerApres: true, installationApres: () => new InstallationLocale(dossier), ouvrirDossierApres: dossier);
    }

    private async Task MettreAJourAsync()
    {
        if (!DemanderFermetureLogiciel()) return;
        BoutonPrincipal.IsEnabled = false;
        BoutonFermer.IsEnabled = false;
        _enCours = true;
        try
        {
            var zip = _fichierLocal;
            if (zip is null)
            {
                var url = _enLigne!.UrlMiseAJour ?? _enLigne.UrlComplet!;
                zip = Path.Combine(Path.GetTempPath(), Path.GetFileName(new Uri(url).LocalPath));
                DebutProgression("Téléchargement de la nouvelle version…", indetermine: false);
                await new MisesAJourEnLigne().TelechargerAsync(url, zip,
                    new Progress<double>(x => { Progression.Value = x * 100; Etat.Text = $"Téléchargement… {x:P0}"; }));
            }
            DebutProgression("Vérification du fichier…");
            if (!await VerifierFichierAsync(zip, telecharge: _fichierLocal is null))
            {
                _enCours = false;
                FinProgression();
                BoutonPrincipal.IsEnabled = true;
                BoutonFermer.IsEnabled = true;
                return;
            }
            DebutProgression("Préparation…");
            var dossier = await Task.Run(() => MisesAJourEnLigne.Decompresser(zip));
            var installateur = Directory.GetFiles(dossier, "*.exe").FirstOrDefault()
                               ?? throw new InvalidDataException("Programme d'installation absent de la nouvelle version.");
            OutilsWindows.RetirerMarqueInternet(dossier);
            var psi = new ProcessStartInfo(installateur) { UseShellExecute = false, WorkingDirectory = dossier };
            psi.ArgumentList.Add("--appliquer-mise-a-jour");
            psi.ArgumentList.Add("--racine");
            psi.ArgumentList.Add(_inst!.Racine);
            Process.Start(psi);
            _termine = true;
            Application.Current.Shutdown(0);
        }
        catch (Exception ex)
        {
            _enCours = false;
            FinProgression();
            BoutonFermer.IsEnabled = true;
            Erreur("La mise à jour n'a pas pu être téléchargée : " + ex.Message);
        }
    }

    /// <summary>
    /// Le fichier de mise à jour doit être exactement celui publié sur la page des versions (même empreinte SHA-256).
    /// Un fichier de Téléchargements que la page des versions ne connaît pas est refusé. Seul le cas « pas d'internet »
    /// demande une confirmation (SEC-014).
    /// </summary>
    private async Task<bool> VerifierFichierAsync(string zip, bool telecharge)
    {
        var controle = await Task.Run(() => MisesAJourEnLigne.Controler(zip, _enLigne, telecharge));
        switch (controle)
        {
            case ControleFichier.Intact:
                return true;
            case ControleFichier.AConfirmer:
                return MessageBox.Show(this,
                    $"Pas d'accès à internet : le fichier « {Path.GetFileName(zip)} » (dossier Téléchargements) ne peut pas être comparé à la version publiée.\n\n" +
                    "Ne continuez que si vous l'avez téléchargé vous-même depuis la page des versions d'Escale TMS.\n\nInstaller ce fichier ?",
                    "Fichier non vérifié", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
        }
        if (telecharge) try { File.Delete(zip); } catch { /* fichier temporaire */ }
        Erreur(controle == ControleFichier.Different
            ? (telecharge
                ? "Le fichier téléchargé est abîmé ou ne correspond pas à la version publiée. Rien n'a été installé.\nRéessayez « Mettre à jour » dans un moment."
                : $"Le fichier « {Path.GetFileName(zip)} » du dossier Téléchargements ne correspond pas à la version publiée. Rien n'a été installé.\n" +
                  "Supprimez-le, puis relancez « Mettre à jour ».")
            : (telecharge
                ? "La page des versions n'a pas donné l'empreinte du fichier : par sécurité, rien n'a été installé."
                : $"Le fichier « {Path.GetFileName(zip)} » du dossier Téléchargements ne fait pas partie des versions publiées d'Escale TMS. " +
                  "Par sécurité, rien n'a été installé.\nSupprimez-le, puis relancez « Mettre à jour »."));
        return false;
    }

    // ------------------------------------------------------------------ exécution commune

    private bool DemanderFermetureLogiciel()
    {
        if (OutilsWindows.LogicielsOuverts().Count == 0) return true;
        if (MessageBox.Show(this, "Escale TMS est ouvert sur ce PC. Il doit être fermé pour continuer.\n\n" +
                                  "Enregistrez votre travail en cours, puis cliquez sur Oui pour le fermer.",
                "Escale TMS est ouvert", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return false;
        OutilsWindows.FermerLogiciels();
        return true;
    }

    private async Task Executer(Func<IProgress<string>, Task<string>> travail, Action? apres = null, bool fermerLogiciel = false,
        bool lancerApres = false, Func<InstallationLocale>? installationApres = null, string? ouvrirDossierApres = null)
    {
        if (fermerLogiciel && !DemanderFermetureLogiciel()) return;
        _enCours = true;
        BoutonPrincipal.IsEnabled = false;
        BoutonFermer.IsEnabled = false;
        ListeSauvegardes.IsEnabled = false;
        CaseOption.IsEnabled = false;
        PanneauMessage.Visibility = Visibility.Collapsed;
        DebutProgression("En cours…");
        var p = new Progress<string>(m => Etat.Text = m);
        try
        {
            var message = await Task.Run(() => travail(p));
            FinProgression();
            Succes(message);
            apres?.Invoke();
            if (!string.IsNullOrWhiteSpace(Notes.Text)) PanneauNotes.Visibility = Visibility.Visible;
            _termine = true;
            BoutonFermer.Content = "Fermer";
            BoutonPrincipal.Visibility = Visibility.Collapsed;
            var inst = installationApres?.Invoke() ?? _inst;
            if (lancerApres && inst is { EstInstallee: true })
            {
                BoutonPrincipal.Content = "Lancer Escale TMS";
                BoutonPrincipal.Visibility = Visibility.Visible;
                BoutonPrincipal.IsEnabled = true;
                _actionPrincipale = () =>
                {
                    var outil = Path.Combine(inst.DossierOutils, GestionnaireLocal.NomOutils);
                    Process.Start(new ProcessStartInfo(outil, "--lancer") { UseShellExecute = false, WorkingDirectory = inst.Racine });
                    Application.Current.Shutdown(0);
                    return Task.CompletedTask;
                };
            }
            if (ouvrirDossierApres is not null) Secondaire("Ouvrir le dossier", () => OutilsWindows.OuvrirDossier(ouvrirDossierApres));
        }
        catch (Exception ex)
        {
            FinProgression();
            (_inst ?? installationApres?.Invoke())?.Noter("Échec : " + ex);
            Erreur(ex.Message);
            BoutonPrincipal.IsEnabled = true;
        }
        finally
        {
            _enCours = false;
            BoutonFermer.IsEnabled = true;
        }
    }

    private void DebutProgression(string texte, bool indetermine = true)
    {
        PanneauProgression.Visibility = Visibility.Visible;
        Progression.IsIndeterminate = indetermine;
        Progression.Value = 0;
        Etat.Text = texte;
    }

    private void FinProgression() => PanneauProgression.Visibility = Visibility.Collapsed;

    private void Succes(string message)
    {
        PanneauMessage.Background = new SolidColorBrush(Color.FromRgb(0xE7, 0xF5, 0xEA));
        Message.Foreground = new SolidColorBrush(Color.FromRgb(0x1E, 0x7B, 0x34));
        Message.Text = message;
        PanneauMessage.Visibility = Visibility.Visible;
    }

    private void Erreur(string message)
    {
        PanneauMessage.Background = new SolidColorBrush(Color.FromRgb(0xFD, 0xEC, 0xEA));
        Message.Foreground = new SolidColorBrush(Color.FromRgb(0xB4, 0x23, 0x18));
        Message.Text = message;
        PanneauMessage.Visibility = Visibility.Visible;
    }

    private void Secondaire(string texte, Func<Task> action) => Secondaire(texte, () => { _ = action(); });

    private void Secondaire(string texte, Action action)
    {
        BoutonSecondaire.Content = texte;
        BoutonSecondaire.Visibility = Visibility.Visible;
        _actionSecondaire = action;
    }

    private async void Principal_Click(object sender, RoutedEventArgs e)
    {
        if (_actionPrincipale is not null && !_enCours) await _actionPrincipale();
    }

    private void Secondaire_Click(object sender, RoutedEventArgs e) => _actionSecondaire?.Invoke();

    private void Fermer_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (_enCours) { e.Cancel = true; return; }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        Application.Current.Shutdown(0);
    }
}
