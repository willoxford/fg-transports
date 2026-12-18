using System.Globalization;
using System.Text.Json;
using Dapper;
using FgTransports.Donnees;
using FgTransports.Donnees.Installation;
using FgTransports.MiseAJour;
using FgTransports.Sauvegarde;
using Npgsql;

namespace FgTransports.Poste;

/// <summary>Une sauvegarde de la base de test, telle qu'on la présente à l'utilisateur.</summary>
/// <summary>La copie de l'état actuel, faite avant une restauration, est impossible (base absente ou abîmée).</summary>
public sealed class CopieAvantImpossibleException(string detail, Exception interne)
    : InvalidOperationException("La copie de sécurité des données actuelles est impossible : la base est peut-être absente ou abîmée.\n\nDétail : " + detail, interne);

public sealed record SauvegardeLocale(string Fichier, DateTime Date, long Taille, string Libelle)
{
    public string TailleLisible => Taille < 1024 * 1024 ? $"{Taille / 1024.0:0} Ko" : $"{Taille / 1024.0 / 1024.0:0.0} Mo";
}

/// <summary>
/// Toutes les opérations de l'installation de test : installer, mettre à jour, revenir en arrière,
/// sauvegarder, restaurer, réinitialiser, désinstaller. Les écrans (FgPoste) ne font qu'appeler ces méthodes.
/// </summary>
public sealed class GestionnaireLocal(InstallationLocale inst, ServeurLocal? serveur = null)
{
    public InstallationLocale Installation => inst;
    public ServeurLocal Serveur { get; } = serveur ?? new ServeurLocal(inst);

    // ================================================================ installation

    /// <summary>
    /// Première installation à partir du contenu du kit (dossiers « pgsql » et « logiciel »).
    /// </summary>
    public async Task InstallerAsync(string dossierContenu, string version, string? programmeOutils, IProgress<string>? p = null,
        CancellationToken ct = default)
    {
        if (inst.EstInstallee) throw new InvalidOperationException($"Escale TMS est déjà installé dans {inst.Racine}.");
        if (Directory.Exists(inst.DossierDonnees))
        {
            // Reste d'une installation interrompue (pas d'état d'installation) : on l'arrête et on le met de côté, sans rien effacer.
            try { await Serveur.ArreterAsync(ct); } catch { /* déjà arrêtée */ }
            var cote = Path.Combine(Path.GetDirectoryName(inst.DossierDonnees)!, $"base_abandonnee_{DateTime.Now:yyyyMMdd_HHmmss}");
            try { Directory.Move(inst.DossierDonnees, cote); inst.Noter($"Base d'une installation interrompue mise de côté dans {cote} (rien n'est effacé)."); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new InvalidOperationException($"Le dossier {inst.Racine} contient la base d'une installation interrompue, encore utilisée. " +
                                                    "Redémarrez le PC, puis relancez l'installation.");
            }
        }
        if (!DossierInstallable(inst.Racine))
            throw new InvalidOperationException($"Le dossier {inst.Racine} contient déjà d'autres fichiers. Choisissez un dossier vide " +
                                                "(par exemple « FG-Transports-Test ») : la désinstallation supprime tout ce qu'il contient.");

        try
        {
            p?.Report("Copie des fichiers…");
            Directory.CreateDirectory(inst.Racine);
            foreach (var d in new[] { inst.DossierJournaux, inst.DossierVersions, inst.DossierOutils, inst.DossierConfig, inst.DossierSauvegardes, inst.DossierDocuments })
                Directory.CreateDirectory(d);
            var pgSource = Path.Combine(dossierContenu, "pgsql");
            if (Directory.Exists(pgSource)) CopierDossier(pgSource, inst.DossierPostgres);
            CopierDossier(Path.Combine(dossierContenu, "logiciel"), inst.DossierVersion(version));
            if (programmeOutils is not null) File.Copy(programmeOutils, Path.Combine(inst.DossierOutils, NomOutils), overwrite: true);

            var etat = new EtatInstallation
            {
                Port = ServeurLocal.TrouverPortLibre(),
                MotDePasseAdmin = InstallationLocale.MotDePasseAleatoire(),
                MotDePasseApp = InstallationLocale.MotDePasseAleatoire(),
                MotDePasseSauvegarde = InstallationLocale.MotDePasseAleatoire(),
                VersionActuelle = version,
                InstalleeLe = DateTime.Now,
            };

            p?.Report("Création de la base de données de test…");
            await Serveur.InitialiserAsync(etat.Port, etat.MotDePasseAdmin, ct);
            p?.Report("Démarrage de la base de données…");
            await Serveur.DemarrerAsync(ct);
            p?.Report("Préparation des données d'exemple…");
            await PreparerBaseAsync(etat, ct);
            EcrireFichiersConnexion(etat);
            inst.EcrireEtat(etat);
            inst.Noter($"Installation de la version {version} terminée (port {etat.Port}).");
            p?.Report("Installation terminée.");
        }
        catch (Exception ex)
        {
            // Rien de bancal ne doit rester : on retire ce qui a été créé, pour pouvoir relancer l'installation.
            inst.Noter("Échec de l'installation, retrait de ce qui a été créé : " + ex);
            try { await Serveur.ArreterAsync(CancellationToken.None); } catch { /* déjà arrêtée */ }
            NpgsqlConnection.ClearAllPools();
            foreach (var d in new[] { inst.DossierDonnees, inst.DossierConfig, inst.DossierVersions, inst.DossierOutils, inst.DossierDocuments })
                try { if (Directory.Exists(d)) Directory.Delete(d, true); } catch { /* fichier verrouillé : le dossier sera nettoyé à la réinstallation */ }
            try { if (Directory.Exists(inst.DossierSauvegardes) && !Directory.EnumerateFileSystemEntries(inst.DossierSauvegardes).Any()) Directory.Delete(inst.DossierSauvegardes); } catch { }
            throw;
        }
    }

    /// <summary>
    /// On n'installe que dans un dossier neuf (ou qui ne contient que le dossier « systeme » d'une installation
    /// interrompue) : la désinstallation supprime ce dossier.
    /// </summary>
    public static bool DossierInstallable(string racine)
        => !Directory.Exists(racine)
           || Directory.EnumerateFileSystemEntries(racine).All(e => Path.GetFileName(e).Equals("systeme", StringComparison.OrdinalIgnoreCase)
                                                                   || Path.GetFileName(e).Equals("Sauvegardes", StringComparison.OrdinalIgnoreCase)
                                                                      && !Directory.EnumerateFileSystemEntries(e).Any());

    public const string NomOutils = "FgPoste.exe";
    public string ProgrammeOutils => Path.Combine(inst.DossierOutils, NomOutils);

    /// <summary>Crée la base, sa structure, ses comptes et les données d'exemple.</summary>
    private async Task PreparerBaseAsync(EtatInstallation etat, CancellationToken ct)
    {
        await Migrateur.CreerBaseSiAbsenteAsync(Serveur.ChaineAdmin(etat, "postgres"), InstallationLocale.NomBase, ct);
        var chaine = Serveur.ChaineAdmin(etat);
        await Migrateur.MigrerAsync(chaine, ct);
        await Migrateur.DefinirMotDePasseRoleAsync(chaine, Migrateur.RoleApplication, etat.MotDePasseApp, ct);
        await Migrateur.DefinirMotDePasseRoleAsync(chaine, Migrateur.RoleSauvegarde, etat.MotDePasseSauvegarde, ct);
        await DonneesExemple.ChargerAsync(chaine);
        await using var c = new NpgsqlConnection(chaine);
        await c.ExecuteAsync("update fg.parametres set valeur = @d where cle = 'documents.dossier'", new { d = inst.DossierDocuments });
        await c.ExecuteAsync("update fg.sauvegarde_parametres set dossier = @d", new { d = inst.DossierSauvegardes });
    }

    private void EcrireFichiersConnexion(EtatInstallation etat)
    {
        new ParametresConnexion
        {
            Hote = "localhost",
            Port = etat.Port,
            Base = InstallationLocale.NomBase,
            Utilisateur = Migrateur.RoleApplication,
            MotDePasse = etat.MotDePasseApp,
            Ssl = "Disable",
            DossierDocuments = inst.DossierDocuments,
        }.Ecrire(inst.FichierConnexion);
        var service = new ConfigurationService
        {
            Connexion = new ParametresConnexion
            {
                Hote = "localhost",
                Port = etat.Port,
                Base = InstallationLocale.NomBase,
                Utilisateur = Migrateur.RoleSauvegarde,
                MotDePasse = etat.MotDePasseSauvegarde,
                Ssl = "Disable",
            },
            DossierBinPostgres = inst.DossierBinPostgres,
            DossierDocuments = inst.DossierDocuments,
            RattrapageHeures = 6,
        };
        File.WriteAllText(inst.FichierConfigSauvegarde, JsonSerializer.Serialize(service, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Démarre la base si besoin et donne le programme à lancer (mode local).</summary>
    public async Task<string> PreparerLancementAsync(CancellationToken ct = default) => (await PreparerLancementCompletAsync(ct)).Programme;

    /// <summary>
    /// Prépare l'ouverture du logiciel. Mode local : démarre la base de test du PC. Mode serveur : ne démarre rien sur ce PC,
    /// prend la version active du serveur (comme le lanceur des autres postes) et connexion.json du partage.
    /// </summary>
    public async Task<Lancement> PreparerLancementCompletAsync(CancellationToken ct = default)
    {
        // Une mise à jour en cours sur ce PC : on ne lance pas en plein milieu. En mode local, le verrou est gardé
        // jusqu'à la fin de la remise en état éventuelle (sinon une mise à jour pourrait démarrer pendant ce temps).
        var verrou = PrendreVerrouOperation();
        var etat = inst.LireEtat();
        if (etat.ModeServeur) verrou.Dispose();
        if (etat.ModeServeur)
        {
            var partage = etat.PartageServeur!;
            var connexion = Path.Combine(partage, PassageServeur.FichierConnexion);
            Directory.CreateDirectory(inst.DossierVersionsServeur);
            var r = await Task.Run(() => GestionnaireVersions.Preparer(partage, inst.DossierVersionsServeur), ct);
            return new Lancement(r.Programme, connexion, r.Avertissement, true);
        }
        using (verrou)
        {
            await Serveur.DemarrerAsync(ct);
            await ReparerMiseAJourInterrompueAsync(null, ct);
            await RouvrirBaseAsync(ct);
        }
        etat = inst.LireEtat();
        var programme = inst.ProgrammeClient(etat.VersionActuelle);
        if (!File.Exists(programme)) throw new InvalidOperationException($"Le logiciel est introuvable ({programme}). Réinstallez-le.");
        return new Lancement(programme, inst.FichierConnexion, null, false);
    }

    // ================================================================ passage au serveur (un seul réglage)

    /// <summary>Vrai si ce PC utilise la base du serveur.</summary>
    public bool ModeServeur => inst.EstInstallee && inst.LireEtat().ModeServeur;

    /// <summary>Refuse une action propre à la base de test quand ce PC utilise la base du serveur.</summary>
    public void ExigerModeLocal(string action)
    {
        var etat = inst.LireEtat();
        if (etat.ModeServeur) throw new ModeServeurException(PassageServeur.MessageRefus(action, etat.PartageServeur!));
    }

    /// <summary>
    /// Passe ce PC sur la base du serveur. Le seul réglage changé est le chemin du partage (installation.json).
    /// Appelé uniquement par « Passer au serveur », après confirmation de l'utilisateur. Rien n'est copié vers le serveur ;
    /// la base de test reste sur ce PC (arrêtée), pour pouvoir y revenir.
    /// </summary>
    /// <param name="testerBase">Essaie une connexion à la base du serveur avant de changer quoi que ce soit.</param>
    public async Task<VerificationPartage> PasserAuServeurAsync(string partage, bool testerBase = true, IProgress<string>? p = null,
        CancellationToken ct = default)
    {
        using var verrou = PrendreVerrouOperation();
        var etat = inst.LireEtat();
        if (etat.ModeServeur) throw new InvalidOperationException($"Ce PC utilise déjà la base du serveur ({etat.PartageServeur}).");
        if (etat.MiseAJourEnCours is not null)
            throw new InvalidOperationException("Une mise à jour a été interrompue sur ce PC : lancez d'abord Escale TMS une fois (la remise en état est automatique).");

        p?.Report("Vérification du dossier partagé du serveur…");
        var v = PassageServeur.VerifierPartage(partage, inst);
        if (!v.Valide) throw new InvalidOperationException("Le passage au serveur n'est pas possible :\n• " + string.Join("\n• ", v.Problemes));
        if (testerBase)
        {
            p?.Report("Essai de connexion à la base du serveur…");
            try
            {
                await using var c = new NpgsqlConnection(v.Connexion!.Constructeur("Escale TMS - essai").ConnectionString);
                await c.OpenAsync(ct);
            }
            catch (Exception ex) when (ex is NpgsqlException or System.Net.Sockets.SocketException or TimeoutException
                                       or System.Security.Authentication.AuthenticationException)
            {
                throw new InvalidOperationException($"La base du serveur ({v.Connexion!.Hote}) ne répond pas depuis ce PC : rien n'a été changé.\n" +
                                                    "Le prestataire informatique doit autoriser ce réseau sur le serveur (voir la documentation d'exploitation).\n\n" +
                                                    $"Détail : {ex.Message}", ex);
            }
        }

        p?.Report("Arrêt de la base de test de ce PC (ses données sont gardées)…");
        try { await Serveur.ArreterAsync(ct); } catch (Exception ex) { inst.Noter("Arrêt de la base de test : " + ex.Message); }
        NpgsqlConnection.ClearAllPools();
        etat.PartageServeur = v.Chemin;
        etat.ServeurDepuis = DateTime.Now;
        inst.EcrireEtat(etat);
        inst.Noter($"Passage au serveur : {v.Chemin} (version du serveur {v.VersionServeur}).");
        p?.Report("Ce PC utilise maintenant la base du serveur.");
        return v;
    }

    /// <summary>Retour arrière : ce PC reprend sa base de test (inchangée depuis le passage au serveur).</summary>
    public Task RevenirEnLocalAsync(IProgress<string>? p = null, CancellationToken ct = default)
    {
        using var verrou = PrendreVerrouOperation();
        var etat = inst.LireEtat();
        if (!etat.ModeServeur) throw new InvalidOperationException("Ce PC utilise déjà sa base de test.");
        var ancien = etat.PartageServeur;
        etat.PartageServeur = null;
        etat.ServeurDepuis = null;
        inst.EcrireEtat(etat);
        inst.Noter($"Retour à la base de test de ce PC (le serveur {ancien} n'est plus utilisé).");
        p?.Report("Ce PC utilise de nouveau sa base de test.");
        return Task.CompletedTask;
    }

    /// <summary>
    /// « Mettre à jour » en mode serveur : publie la nouvelle version sur le serveur (circuit <see cref="PublicationServeur"/> :
    /// refus si quelqu'un travaille, sauvegarde du serveur, mise à jour de la base, activation pour tous les postes),
    /// puis remplace les outils de ce PC. La base de test de ce PC n'est pas touchée.
    /// </summary>
    /// <param name="sauvegarder">Sauvegarde du serveur avant la mise à jour ; par défaut demandée au service de sauvegarde du serveur.</param>
    public async Task<string> PublierSurServeurAsync(string dossierContenu, string version, string? programmeOutils,
        string utilisateurAdmin, string motDePasseAdmin, bool malgreConnectes, IProgress<string>? p = null, CancellationToken ct = default,
        Func<string, CancellationToken, Task<string>>? sauvegarder = null)
    {
        using var verrou = PrendreVerrouOperation();
        var etat = inst.LireEtat();
        if (!etat.ModeServeur) throw new InvalidOperationException("Ce PC n'utilise pas la base du serveur.");
        var partage = etat.PartageServeur!;
        var connexion = ParametresConnexion.Lire(Path.Combine(partage, PassageServeur.FichierConnexion));
        var chaineAdmin = PassageServeur.ChaineAdminServeur(connexion, utilisateurAdmin, motDePasseAdmin);
        sauvegarder ??= (c, t) => PassageServeur.DemanderSauvegardeServeurAsync(c, TimeSpan.FromMinutes(20), ct: t);
        var message = await new PublicationServeur(chaineAdmin, partage).PublierAsync(Path.Combine(dossierContenu, "logiciel"), version,
            malgreConnectes, t => sauvegarder(chaineAdmin, t), p, ct);
        if (programmeOutils is not null && Path.GetFullPath(programmeOutils) != Path.GetFullPath(ProgrammeOutils))
        {
            Directory.CreateDirectory(inst.DossierOutilsPrecedents);
            if (File.Exists(ProgrammeOutils)) File.Copy(ProgrammeOutils, Path.Combine(inst.DossierOutilsPrecedents, NomOutils), overwrite: true);
            File.Copy(programmeOutils, ProgrammeOutils, overwrite: true);
        }
        inst.Noter($"Version {version} publiée sur le serveur {partage}.");
        return message;
    }

    // ================================================================ sauvegardes

    /// <summary>Copie de sécurité de la base de test. Personne n'est bloqué pendant ce temps. Refusée en mode serveur.</summary>
    public Task<string> SauvegarderAsync(string libelle, string? dossier = null, CancellationToken ct = default)
    {
        ExigerModeLocal("Sauvegarder");
        return SauvegarderBaseTestAsync(libelle, dossier, ct);
    }

    private async Task<string> SauvegarderBaseTestAsync(string libelle, string? dossier = null, CancellationToken ct = default)
    {
        var etat = inst.LireEtat();
        await Serveur.DemarrerAsync(ct);
        dossier ??= inst.DossierSauvegardes;
        Directory.CreateDirectory(dossier);
        var horodatage = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var libelleNet = NettoyerLibelle(libelle);
        var fichier = Path.Combine(dossier, $"{MoteurSauvegarde.PrefixeFichier}{horodatage}_{libelleNet}.dump");
        // Deux copies dans la même seconde : la seconde prend un numéro, rien n'est écrasé.
        for (var n = 2; File.Exists(fichier) || File.Exists(fichier + ".encours"); n++)
            fichier = Path.Combine(dossier, $"{MoteurSauvegarde.PrefixeFichier}{horodatage}_{libelleNet}-{n}.dump");
        var tmp = fichier + ".encours";
        var (code, sortie) = await Serveur.ExecuterAsync("pg_dump",
            ["--format=custom", "--host", "localhost", "--port", ServeurLocal.Port(etat.Port), "--username", "postgres",
             "--dbname", InstallationLocale.NomBase, "--file", tmp, "--no-password", .. MoteurSauvegarde.TablesSansDonnees], etat.MotDePasseAdmin, ct);
        if (code != 0) { TryDelete(tmp); throw new InvalidOperationException("La sauvegarde a échoué : " + sortie); }
        var (codeListe, liste) = await Serveur.ExecuterAsync("pg_restore", ["--list", tmp], ct: ct);
        if (codeListe != 0 || !liste.Contains("TABLE DATA fg tiers", StringComparison.Ordinal))
        {
            TryDelete(tmp);
            throw new InvalidOperationException("La sauvegarde est illisible : " + liste);
        }
        File.Move(tmp, fichier);
        // Les documents joints sont recopiés à côté.
        // Une copie gardée ailleurs (désinstallation) emporte ses documents ; sinon ils sont dans Sauvegardes\documents.
        if (Directory.Exists(inst.DossierDocuments))
        {
            var dansSauvegardes = Path.GetFullPath(dossier).StartsWith(Path.GetFullPath(inst.DossierSauvegardes), StringComparison.OrdinalIgnoreCase);
            MoteurSauvegarde.CopierNouveauxFichiers(inst.DossierDocuments,
                Path.Combine(dansSauvegardes ? inst.DossierSauvegardes : dossier, "documents"));
        }
        inst.Noter($"Sauvegarde : {fichier}");
        return fichier;
    }

    public IReadOnlyList<SauvegardeLocale> ListerSauvegardes()
    {
        if (!Directory.Exists(inst.DossierSauvegardes)) return [];
        return Directory.EnumerateFiles(inst.DossierSauvegardes, MoteurSauvegarde.PrefixeFichier + "*.dump", SearchOption.AllDirectories)
            .Select(f => new FileInfo(f))
            .Select(f => new SauvegardeLocale(f.FullName, f.LastWriteTime, f.Length, Decrire(f.Name)))
            .OrderByDescending(s => s.Date)
            .ToList();
    }

    private static string Decrire(string nom)
    {
        // fgtransports_20261208_123000_avant-mise-a-jour-1.0.1.dump
        var morceaux = Path.GetFileNameWithoutExtension(nom).Split('_', 4);
        var libelle = morceaux.Length == 4 ? morceaux[3].Replace('-', ' ') : "sauvegarde programmée";
        return char.ToUpper(libelle[0], CultureInfo.CurrentCulture) + libelle[1..];
    }

    private static string NettoyerLibelle(string s)
    {
        var propre = new string(Domaine.Texte.Normalisation.SansAccents(s).ToLowerInvariant()
            .Select(c => char.IsAsciiLetterOrDigit(c) || c == '.' ? c : '-').ToArray()).Trim('-');
        while (propre.Contains("--", StringComparison.Ordinal)) propre = propre.Replace("--", "-", StringComparison.Ordinal);
        return propre.Length == 0 ? "manuelle" : propre;
    }

    /// <summary>Tables qui changent d'elles-mêmes (connexions, verrous, journal, suivi des sauvegardes) : seulement comptées à part.</summary>
    private static readonly HashSet<string> TablesVivantes =
        ["sessions", "verrous", "journal", "sauvegardes", "echecs_connexion", "facturation_transactions", "reprise_transactions", "fusion_transactions"];

    /// <summary>
    /// Empreinte des données : pour chaque table, le nombre de lignes et un contrôle de tout son contenu.
    /// Sert au test « catastrophe » (PC perdu, réinstallation, restauration) : l'empreinte doit être identique
    /// avant la perte et après la restauration.
    /// </summary>
    public async Task<IReadOnlyList<string>> EmpreinteDonneesAsync(CancellationToken ct = default)
    {
        var etat = inst.LireEtat();
        await Serveur.DemarrerAsync(ct);
        await using var c = new NpgsqlConnection(Serveur.ChaineAdmin(etat));
        await c.OpenAsync(ct);
        var tables = (await c.QueryAsync<string>(
            "select relname from pg_class where relnamespace = 'fg'::regnamespace and relkind in ('r', 'p') order by relname")).AsList();
        var lignes = new List<string>();
        foreach (var t in tables.Where(t => !TablesVivantes.Contains(t)))
        {
            // Nom venant du catalogue de la base, protégé par quote_ident.
            var r = await c.QuerySingleAsync<(long Nombre, string? Controle)>(
                $"select count(*), md5(string_agg(x::text, '|' order by x::text)) from fg.{QuoteIdent(t)} x");
            lignes.Add($"{t}={r.Nombre}:{r.Controle ?? "-"}");
        }
        return lignes;
    }

    private static string QuoteIdent(string nom) => "\"" + nom.Replace("\"", "\"\"") + "\"";

    /// <summary>
    /// Remet la base dans l'état d'une sauvegarde. Une copie de l'état actuel est faite avant, au cas où.
    /// La sauvegarde est d'abord remise dans une base à part, vérifiée, puis seulement mise à la place de l'actuelle :
    /// une sauvegarde abîmée ou d'une version plus récente du logiciel ne fait rien perdre.
    /// Une sauvegarde d'une version plus ancienne est mise à jour (<paramref name="migrer"/>). Le logiciel doit être fermé.
    /// </summary>
    /// <param name="sansCopieAvant">
    /// Vrai seulement quand l'utilisateur l'a confirmé après <see cref="CopieAvantImpossibleException"/> : la base actuelle
    /// est absente ou abîmée (c'est justement le cas où l'on a besoin de restaurer).
    /// </param>
    public async Task<string> RestaurerAsync(string fichier, IProgress<string>? p = null, CancellationToken ct = default,
        bool sansCopieAvant = false)
    {
        ExigerModeLocal("Restaurer une sauvegarde");
        using var verrou = PrendreVerrouOperation();   // jamais pendant une mise à jour ou une autre restauration
        return await RestaurerSansVerrouAsync(fichier, p, ct, copieAvant: !sansCopieAvant);
    }

    private async Task<string> RestaurerSansVerrouAsync(string fichier, IProgress<string>? p = null, CancellationToken ct = default,
        bool copieAvant = true, bool migrer = true, bool controler = true)
    {
        if (!File.Exists(fichier)) throw new FileNotFoundException("Sauvegarde introuvable.", fichier);
        string? securite = null;
        if (copieAvant)
        {
            p?.Report("Copie de sécurité de l'état actuel…");
            try { securite = await SauvegarderBaseTestAsync("avant restauration", ct: ct); }
            catch (Exception ex) when (ex is InvalidOperationException or NpgsqlException)
            {
                throw new CopieAvantImpossibleException(ex.Message, ex);
            }
        }
        p?.Report("Restauration…");
        var etat = inst.LireEtat();
        await Serveur.DemarrerAsync(ct);
        NpgsqlConnection.ClearAllPools();
        await using (var c = new NpgsqlConnection(Serveur.ChaineAdmin(etat, "postgres")))
        {
            await c.OpenAsync(ct);
            await c.ExecuteAsync($"drop database if exists {BaseTemporaire} with (force)");
            await c.ExecuteAsync($"create database {BaseTemporaire} encoding 'UTF8' template template0");
        }
        await using (var c = new NpgsqlConnection(Serveur.ChaineAdmin(etat, BaseTemporaire)))
        {
            await c.OpenAsync(ct);
            await RestaurationSure.PreparerAsync(c, ct);   // relue avec le rôle propriétaire, pas le super-administrateur (SEC-019)
        }
        var (code, sortie) = await Serveur.ExecuterAsync("pg_restore",
            ["--exit-on-error", "--host", "localhost", "--port", ServeurLocal.Port(etat.Port), "--username", "postgres",
             "--dbname", BaseTemporaire, "--no-password", .. RestaurationSure.ArgumentsPgRestore, fichier], etat.MotDePasseAdmin, ct);
        if (code != 0)
        {
            await SupprimerBaseTemporaireAsync(etat);
            throw new InvalidOperationException("Cette sauvegarde n'a pas pu être relue : vos données actuelles n'ont pas été touchées.\n\nDétail : " + sortie);
        }
        try
        {
            await using var c = new NpgsqlConnection(Serveur.ChaineAdmin(etat, BaseTemporaire));
            await c.OpenAsync(ct);
            await RestaurationSure.VerifierAsync(c, ct);
        }
        catch (InvalidOperationException ex)
        {
            await SupprimerBaseTemporaireAsync(etat);
            throw new InvalidOperationException(ex.Message + "\nVos données actuelles n'ont pas été touchées.");
        }
        if (controler && await ControlerVersionSauvegardeAsync(etat) is { } refus)
        {
            await SupprimerBaseTemporaireAsync(etat);
            throw new InvalidOperationException(refus + "\nVos données actuelles n'ont pas été touchées.");
        }

        // Mise à niveau et réglages de la base (fuseau horaire, accès) AVANT l'échange : si elle échoue,
        // les données actuelles n'ont pas bougé.
        var chaineTemporaire = Serveur.ChaineAdmin(etat, BaseTemporaire);
        try
        {
            if (migrer) await Migrateur.MigrerAsync(chaineTemporaire, ct);
            else
            {
                await using var c = new NpgsqlConnection(chaineTemporaire);
                await c.OpenAsync(ct);
                await Migrateur.AmorcerAsync(c, ct);
            }
        }
        catch (Exception ex)
        {
            await SupprimerBaseTemporaireAsync(etat);
            throw new InvalidOperationException("Cette sauvegarde n'a pas pu être mise à niveau pour cette version : vos données actuelles n'ont pas été touchées.\n\nDétail : " + ex.Message, ex);
        }

        // Échange sans moment « sans base » : l'actuelle est renommée, la restaurée prend sa place, puis l'ancienne est supprimée.
        NpgsqlConnection.ClearAllPools();
        await using (var c = new NpgsqlConnection(Serveur.ChaineAdmin(etat, "postgres")))
        {
            await c.OpenAsync(ct);
            await RecupererBaseAncienneAsync(c);
            await c.ExecuteAsync($"drop database if exists {BaseAncienne} with (force)");
            var existe = await c.ExecuteScalarAsync<bool>("select exists (select 1 from pg_database where datname = @n)", new { n = InstallationLocale.NomBase });
            if (existe)
            {
                // Plus aucune connexion possible (logiciel, sauvegarde programmée) le temps de l'échange.
                await c.ExecuteAsync($"alter database {InstallationLocale.NomBase} allow_connections false");
                await c.ExecuteAsync("select pg_terminate_backend(pid, 5000) from pg_stat_activity where datname = @n and pid <> pg_backend_pid()", new { n = InstallationLocale.NomBase });
            }
            try
            {
                // Les deux renommages dans une seule transaction : jamais de moment où la base n'a plus son nom.
                await using var tx = await c.BeginTransactionAsync(ct);
                if (existe) await c.ExecuteAsync($"alter database {InstallationLocale.NomBase} rename to {BaseAncienne}", transaction: tx);
                await c.ExecuteAsync($"alter database {BaseTemporaire} rename to {InstallationLocale.NomBase}", transaction: tx);
                await tx.CommitAsync(ct);
            }
            catch
            {
                if (existe) try { await c.ExecuteAsync($"alter database {InstallationLocale.NomBase} allow_connections true"); } catch { }
                throw;
            }
            await c.ExecuteAsync($"drop database if exists {BaseAncienne} with (force)");
        }
        if (copieAvant && inst.LireEtat() is { MiseAJourEnCours: not null } e)
            AbandonnerMiseAJourInterrompue(e);   // l'utilisateur a choisi ses données : la mise à jour interrompue est oubliée
        // Les comptes du logiciel gardent leurs mots de passe (ils sont propres au PC, pas à la sauvegarde).
        // La sauvegarde peut venir d'un autre dossier ou d'un PC perdu (réinstallation puis restauration) : un dossier des
        // documents ou des sauvegardes qui n'existe pas sur ce PC reprend celui de cette installation. Un dossier choisi
        // par l'administrateur et toujours présent (clé USB, disque réseau) est gardé.
        await using (var c = new NpgsqlConnection(Serveur.ChaineAdmin(etat)))
        {
            await c.OpenAsync(ct);
            // Audit du 18/12/2026 : jamais en super-administrateur sur des données restaurées (un déclencheur glissé dans
            // une sauvegarde fabriquée s'exécuterait avec ces droits) ; seulement avec ceux du propriétaire des tables.
            await using var tx = await c.BeginTransactionAsync(ct);
            await c.ExecuteAsync($"set local role {Migrateur.RoleProprietaire}", transaction: tx);
            var documents = await c.ExecuteScalarAsync<string?>("select valeur from fg.parametres where cle = 'documents.dossier'", transaction: tx);
            if (string.IsNullOrWhiteSpace(documents) || !Directory.Exists(documents))
                await c.ExecuteAsync("update fg.parametres set valeur = @d where cle = 'documents.dossier'", new { d = inst.DossierDocuments }, tx);
            var sauvegardes = await c.ExecuteScalarAsync<string?>("select dossier from fg.sauvegarde_parametres limit 1", transaction: tx);
            if (string.IsNullOrWhiteSpace(sauvegardes) || !Directory.Exists(sauvegardes))
                await c.ExecuteAsync("update fg.sauvegarde_parametres set dossier = @d", new { d = inst.DossierSauvegardes }, tx);
            await tx.CommitAsync(ct);
        }
        // Les documents joints (CMR scannées, PDF) sont rangés à côté des sauvegardes : ceux qui manquent reviennent.
        var dossierFichier = Path.GetDirectoryName(Path.GetFullPath(fichier))!;
        foreach (var d in new[] { Path.Combine(dossierFichier, "documents"), Path.Combine(inst.DossierSauvegardes, "documents") }
                     .Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists))
        {
            try
            {
                var n = MoteurSauvegarde.CopierNouveauxFichiers(d, inst.DossierDocuments);
                if (n > 0) p?.Report($"{n} document(s) joint(s) remis en place.");
            }
            catch (Exception ex) { p?.Report("Documents joints non recopiés : " + ex.Message); inst.Noter("Documents non recopiés : " + ex); }
        }
        inst.Noter($"Restauration de {fichier}");
        p?.Report("Restauration terminée.");
        return securite ?? "";
    }

    private const string BaseTemporaire = InstallationLocale.NomBase + "_restauration";
    private const string BaseAncienne = InstallationLocale.NomBase + "_ancienne";

    private async Task SupprimerBaseTemporaireAsync(EtatInstallation etat)
    {
        try
        {
            NpgsqlConnection.ClearAllPools();
            await using var c = new NpgsqlConnection(Serveur.ChaineAdmin(etat, "postgres"));
            await c.OpenAsync();
            await c.ExecuteAsync($"drop database if exists {BaseTemporaire} with (force)");
        }
        catch { /* sera remplacée à la prochaine restauration */ }
    }

    /// <summary>Null si la sauvegarde remise dans la base temporaire peut servir avec ce logiciel, sinon la raison.</summary>
    private async Task<string?> ControlerVersionSauvegardeAsync(EtatInstallation etat)
    {
        await using var c = new NpgsqlConnection(Serveur.ChaineAdmin(etat, BaseTemporaire));
        await c.OpenAsync();
        if (await c.ExecuteScalarAsync<string?>("select to_regclass('fg.migrations')::text") is null)
            return "Ce fichier n'est pas une sauvegarde d'Escale TMS.";
        var derniere = await c.ExecuteScalarAsync<int?>("select max(numero) from fg.migrations") ?? 0;
        var connue = Migrateur.MigrationsDisponibles().Max(m => m.Numero);
        return derniere > connue
            ? "Cette sauvegarde vient d'une version plus récente du logiciel que celle installée. Mettez d'abord le logiciel à jour, puis restaurez-la."
            : null;
    }

    private async Task RecreerBaseVideAsync(EtatInstallation etat, CancellationToken ct)
    {
        await Serveur.DemarrerAsync(ct);
        NpgsqlConnection.ClearAllPools();
        await using var c = new NpgsqlConnection(Serveur.ChaineAdmin(etat, "postgres"));
        await c.OpenAsync(ct);
        await c.ExecuteAsync($"drop database if exists {InstallationLocale.NomBase} with (force)");
        await c.ExecuteAsync($"create database {InstallationLocale.NomBase} encoding 'UTF8' template template0");
    }

    /// <summary>Efface tout et remet les données d'exemple (une copie de sécurité est faite avant).</summary>
    public async Task<string> ReinitialiserAsync(IProgress<string>? p = null, CancellationToken ct = default)
    {
        ExigerModeLocal("Réinitialiser les données de test");
        using var verrou = PrendreVerrouOperation();
        p?.Report("Copie de sécurité des données actuelles…");
        var securite = await SauvegarderBaseTestAsync("avant reinitialisation", ct: ct);
        var etat = inst.LireEtat();
        try
        {
            p?.Report("Effacement des données…");
            await RecreerBaseVideAsync(etat, ct);
            p?.Report("Remise des données d'exemple…");
            await PreparerBaseAsync(etat, ct);
        }
        catch (Exception ex)
        {
            // Jamais de base absente ou à moitié remplie : on remet les données d'avant.
            p?.Report("Échec : remise des données d'avant…");
            await RestaurerSansVerrouAsync(securite, p, CancellationToken.None, copieAvant: false, migrer: false, controler: false);
            throw new InvalidOperationException("La réinitialisation n'a pas pu se faire : vos données d'avant ont été remises.\n\nDétail : " + ex.Message, ex);
        }
        inst.Noter("Réinitialisation des données de test.");
        p?.Report("Données de test remises à neuf.");
        return securite;
    }

    // ================================================================ mises à jour

    /// <summary>
    /// Installe une nouvelle version (dossier « logiciel » du kit) : sauvegarde d'abord, met la base à jour sans perdre
    /// les données, garde la version précédente pour pouvoir revenir en arrière. En cas d'échec, tout est remis comme avant.
    /// </summary>
    public async Task AppliquerMiseAJourAsync(string dossierContenu, string version, string? programmeOutils,
        IProgress<string>? p = null, CancellationToken ct = default)
    {
        ExigerModeLocal("Mettre à jour la base de test");
        using var verrou = PrendreVerrouOperation();
        await ReparerMiseAJourInterrompueAsync(p, ct);
        var etat = inst.LireEtat();
        if (etat.VersionActuelle == version) throw new InvalidOperationException($"La version {version} est déjà installée.");

        p?.Report("Sauvegarde des données avant la mise à jour…");
        var sauvegarde = await SauvegarderBaseTestAsync($"avant mise a jour {version}", inst.DossierSauvegardesMisesAJour, ct);
        // Si le PC s'éteint pendant la suite, le prochain lancement remet tout comme avant (voir ReparerMiseAJourInterrompueAsync).
        etat.MiseAJourEnCours = version;
        etat.SauvegardeMiseAJourEnCours = sauvegarde;
        inst.EcrireEtat(etat);

        var cible = inst.DossierVersion(version);
        var outilsRemplaces = false;
        try
        {
            p?.Report($"Installation de la version {version}…");
            if (Directory.Exists(cible)) Directory.Delete(cible, true);
            CopierDossier(Path.Combine(dossierContenu, "logiciel"), cible);

            p?.Report("Mise à jour de la base de données (vos données sont conservées)…");
            await Migrateur.MigrerAsync(Serveur.ChaineAdmin(etat), ct);

            if (programmeOutils is not null && Path.GetFullPath(programmeOutils) != Path.GetFullPath(ProgrammeOutils))
            {
                Directory.CreateDirectory(inst.DossierOutilsPrecedents);
                if (File.Exists(ProgrammeOutils)) File.Copy(ProgrammeOutils, Path.Combine(inst.DossierOutilsPrecedents, NomOutils), overwrite: true);
                outilsRemplaces = true;
                etat.OutilsRemplacesMiseAJour = true;
                inst.EcrireEtat(etat);
                File.Copy(programmeOutils, ProgrammeOutils, overwrite: true);
            }
        }
        catch (Exception ex)
        {
            inst.Noter("Échec de la mise à jour : " + ex);
            p?.Report("Problème : retour à l'état d'avant la mise à jour…");
            try
            {
                await RestaurerSansVerrouAsync(sauvegarde, ct: CancellationToken.None, copieAvant: false, migrer: false, controler: false);
                var precedent = Path.Combine(inst.DossierOutilsPrecedents, NomOutils);
                if (outilsRemplaces && File.Exists(precedent)) File.Copy(precedent, ProgrammeOutils, overwrite: true);
                try { Directory.Delete(cible, true); } catch { }
                etat.MiseAJourEnCours = null;
                etat.SauvegardeMiseAJourEnCours = null;
                etat.OutilsRemplacesMiseAJour = false;
                inst.EcrireEtat(etat);
            }
            catch (Exception ex2)
            {
                inst.Noter("Échec de la remise en état : " + ex2);
                throw new InvalidOperationException(
                    $"La mise à jour vers {version} a échoué, et la remise en état aussi.\n\n" +
                    $"Vos données sont en sécurité dans la sauvegarde « {Path.GetFileName(sauvegarde)} » (dossier Sauvegardes\\Avant mises a jour).\n" +
                    "Relancez « Lancer Escale TMS » : la remise en état sera refaite automatiquement.\n\n" +
                    $"Détail : {ex.Message} / {ex2.Message}", ex);
            }
            throw new InvalidOperationException($"La mise à jour vers {version} a échoué. Rien n'est perdu : tout a été remis comme avant.\n\nDétail : {ex.Message}", ex);
        }

        etat.VersionPrecedente = etat.VersionActuelle;
        etat.VersionActuelle = version;
        etat.SauvegardeAvantMiseAJour = sauvegarde;
        etat.DateMiseAJour = DateTime.Now;
        etat.MiseAJourEnCours = null;
        etat.SauvegardeMiseAJourEnCours = null;
        etat.OutilsRemplacesMiseAJour = false;
        inst.EcrireEtat(etat);
        NettoyerVersions(etat);
        NettoyerSauvegardesMisesAJour(etat);
        inst.Noter($"Mise à jour vers {version} terminée.");
        p?.Report($"Version {version} installée.");
    }

    /// <summary>
    /// Une mise à jour a été interrompue (PC éteint, programme arrêté) : on remet les données d'avant la mise à jour
    /// et la version d'avant. Sans effet s'il n'y a rien à réparer.
    /// </summary>
    public async Task<bool> ReparerMiseAJourInterrompueAsync(IProgress<string>? p = null, CancellationToken ct = default)
    {
        var etat = inst.LireEtat();
        if (etat.MiseAJourEnCours is null) return false;
        p?.Report("Une mise à jour a été interrompue : remise en état…");
        var s = etat.SauvegardeMiseAJourEnCours;
        if (s is null || !File.Exists(s))
            throw new InvalidOperationException(
                $"Une mise à jour vers la version {etat.MiseAJourEnCours} a été interrompue, et la sauvegarde faite juste avant est introuvable.\n\n" +
                "Utilisez « Restaurer une sauvegarde » pour remettre vos données d'une sauvegarde : le logiciel repartira de là.");
        try { await RestaurerSansVerrouAsync(s, ct: ct, copieAvant: false, migrer: false, controler: false); }
        catch (Exception ex)
        {
            inst.Noter("Échec de la remise en état après une mise à jour interrompue : " + ex);
            throw new InvalidOperationException(
                $"Une mise à jour vers la version {etat.MiseAJourEnCours} a été interrompue, et la remise en état automatique a échoué.\n\n" +
                $"Vos données sont dans la sauvegarde « {Path.GetFileName(s)} » (dossier Sauvegardes\\Avant mises a jour).\n" +
                "Utilisez « Restaurer une sauvegarde » pour la remettre (ou en remettre une autre) : le logiciel repartira de là.\n\n" +
                $"Détail : {ex.Message}", ex);
        }
        AbandonnerMiseAJourInterrompue(etat);
        inst.Noter($"Mise à jour interrompue : données et version {etat.VersionActuelle} remises.");
        return true;
    }

    /// <summary>Défait ce qu'une mise à jour interrompue a laissé (version à moitié copiée, outils remplacés) et l'oublie.</summary>
    private void AbandonnerMiseAJourInterrompue(EtatInstallation etat)
    {
        if (etat.MiseAJourEnCours is { } v && v != etat.VersionActuelle)
            try { Directory.Delete(inst.DossierVersion(v), true); } catch { }
        var precedent = Path.Combine(inst.DossierOutilsPrecedents, NomOutils);
        if (etat.OutilsRemplacesMiseAJour && File.Exists(precedent))
            try { File.Copy(precedent, ProgrammeOutils, overwrite: true); } catch { /* outil en cours d'utilisation : remis à la prochaine mise à jour */ }
        etat.MiseAJourEnCours = null;
        etat.SauvegardeMiseAJourEnCours = null;
        etat.OutilsRemplacesMiseAJour = false;
        inst.EcrireEtat(etat);
    }

    /// <summary>
    /// Une seule grosse opération à la fois sur ce PC (mise à jour, retour arrière) ; un lancement attend qu'elle soit finie.
    /// Le verrou est un fichier ouvert en exclusif : il se libère tout seul si le programme s'arrête.
    /// </summary>
    /// <summary>
    /// Un échange de bases interrompu (ancienne version du logiciel) a pu laisser les vraies données sous le nom « ancienne »
    /// sans base principale : elles reprennent leur nom au lieu d'être supprimées.
    /// </summary>
    private async Task RecupererBaseAncienneAsync(NpgsqlConnection c)
    {
        var noms = (await c.QueryAsync<string>("select datname from pg_database where datname in (@a, @b)",
            new { a = InstallationLocale.NomBase, b = BaseAncienne })).ToHashSet();
        if (noms.Contains(BaseAncienne) && !noms.Contains(InstallationLocale.NomBase))
        {
            await c.ExecuteAsync($"alter database {BaseAncienne} rename to {InstallationLocale.NomBase}");
            await c.ExecuteAsync($"alter database {InstallationLocale.NomBase} allow_connections true");
            inst.Noter($"Base « {BaseAncienne} » retrouvée sans base principale (échange interrompu) : remise sous son nom.");
        }
    }

    /// <summary>
    /// Restauration coupée entre « plus aucune connexion » et l'échange des bases : la base principale refuserait
    /// toute connexion. On la rouvre au lancement (sans effet si elle l'est déjà).
    /// </summary>
    private async Task RouvrirBaseAsync(CancellationToken ct)
    {
        try
        {
            await using var c = new NpgsqlConnection(Serveur.ChaineAdmin(inst.LireEtat(), "postgres"));
            await c.OpenAsync(ct);
            if (await c.ExecuteScalarAsync<bool>("select exists (select 1 from pg_database where datname = @n and not datallowconn)", new { n = InstallationLocale.NomBase }))
            {
                await c.ExecuteAsync($"alter database {InstallationLocale.NomBase} allow_connections true");
                inst.Noter("Base principale trouvée fermée aux connexions (restauration interrompue) : rouverte.");
            }
        }
        catch (Exception ex) { inst.Noter("Contrôle de la base au lancement impossible : " + ex.Message); }
    }

    private FileStream PrendreVerrouOperation()
    {
        Directory.CreateDirectory(inst.DossierConfig);
        try
        {
            return new FileStream(Path.Combine(inst.DossierConfig, "operation.verrou"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            throw new InvalidOperationException("Une autre opération d'Escale TMS (mise à jour, sauvegarde, restauration…) est en cours sur ce PC : attendez qu'elle soit terminée, puis recommencez.");
        }
    }

    /// <summary>
    /// Garde les 5 dernières sauvegardes « avant mise à jour », celle qui sert au retour arrière, et toujours la plus grosse :
    /// si des données ont disparu (reprise effacée par erreur), c'est elle qui les contient encore.
    /// </summary>
    private void NettoyerSauvegardesMisesAJour(EtatInstallation e)
    {
        if (!Directory.Exists(inst.DossierSauvegardesMisesAJour)) return;
        var tous = new DirectoryInfo(inst.DossierSauvegardesMisesAJour).GetFiles(MoteurSauvegarde.PrefixeFichier + "*.dump");
        var plusGrosse = tous.OrderByDescending(f => f.Length).FirstOrDefault()?.FullName;
        foreach (var f in tous.OrderByDescending(f => f.Name).Skip(5))
        {
            if (e.SauvegardeAvantMiseAJour is { } garde && Path.GetFullPath(garde) == f.FullName) continue;
            if (f.FullName == plusGrosse) continue;
            try { f.Delete(); } catch { }
        }
    }

    /// <summary>Ce que l'utilisateur perdra s'il revient en arrière (pour le prévenir).</summary>
    public (string Version, DateTime? Depuis)? RetourPossible()
    {
        var e = inst.LireEtat();
        return e.VersionPrecedente is null || e.SauvegardeAvantMiseAJour is null || !File.Exists(e.SauvegardeAvantMiseAJour)
            || !Directory.Exists(inst.DossierVersion(e.VersionPrecedente))
            ? null
            : (e.VersionPrecedente, e.DateMiseAJour);
    }

    /// <summary>
    /// Annule la dernière mise à jour : remet la version précédente et les données telles qu'elles étaient juste avant.
    /// Les données actuelles sont gardées dans une sauvegarde, au cas où.
    /// </summary>
    public async Task<string> RevenirAsync(IProgress<string>? p = null, CancellationToken ct = default)
    {
        ExigerModeLocal("Revenir à la version précédente");
        using var verrou = PrendreVerrouOperation();
        await ReparerMiseAJourInterrompueAsync(p, ct);
        var etat = inst.LireEtat();
        if (RetourPossible() is not { } retour) throw new InvalidOperationException("Il n'y a pas de version précédente à remettre.");
        p?.Report("Copie de sécurité des données actuelles…");
        var securite = await SauvegarderBaseTestAsync($"avant retour a la version {retour.Version}", ct: ct);
        p?.Report("Remise des données d'avant la mise à jour…");
        try { await RestaurerSansVerrouAsync(etat.SauvegardeAvantMiseAJour!, ct: ct, copieAvant: false, migrer: false, controler: false); }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Le retour à la version {retour.Version} a échoué ; la version actuelle reste en place " +
                $"et vos données actuelles sont gardées dans « {Path.GetFileName(securite)} ».\n\nDétail : {ex.Message}", ex);
        }
        // La base est déjà celle d'avant : l'état est écrit tout de suite, pour que Lancer ouvre la bonne version même si
        // la copie de l'outil ci-dessous échoue (fichier verrouillé, antivirus).
        var abandonnee = etat.VersionActuelle;
        etat.VersionActuelle = retour.Version;
        etat.VersionPrecedente = null;
        etat.SauvegardeAvantMiseAJour = null;
        inst.EcrireEtat(etat);
        var precedent = Path.Combine(inst.DossierOutilsPrecedents, NomOutils);
        try { if (File.Exists(precedent)) File.Copy(precedent, ProgrammeOutils, overwrite: true); }
        catch (IOException ex) { inst.Noter($"Retour : copie de l'outil précédent impossible ({ex.Message})."); }
        catch (UnauthorizedAccessException ex) { inst.Noter($"Retour : copie de l'outil précédent impossible ({ex.Message})."); }
        try { Directory.Delete(inst.DossierVersion(abandonnee), true); } catch { }
        inst.Noter($"Retour à la version {retour.Version} (abandon de {abandonnee}).");
        p?.Report($"Version {retour.Version} remise.");
        return securite;
    }

    private void NettoyerVersions(EtatInstallation e)
    {
        foreach (var d in Directory.GetDirectories(inst.DossierVersions))
        {
            var v = Path.GetFileName(d);
            if (v == e.VersionActuelle || v == e.VersionPrecedente) continue;
            try { Directory.Delete(d, true); } catch { }
        }
    }

    // ================================================================ désinstallation

    /// <summary>Arrête la base et supprime le dossier. Une dernière copie des données peut être gardée ailleurs.</summary>
    public async Task<string?> DesinstallerAsync(string? garderCopieDans, IProgress<string>? p = null, CancellationToken ct = default)
    {
        string? copie = null;
        if (garderCopieDans is not null && inst.EstInstallee)
        {
            p?.Report("Copie de vos données de test…");
            copie = await SauvegarderBaseTestAsync("avant desinstallation", garderCopieDans, ct);
        }
        p?.Report("Arrêt de la base de test…");
        try { await Serveur.ArreterAsync(ct); } catch (Exception ex) { inst.Noter("Arrêt de la base : " + ex.Message); }
        if (await Serveur.EstDemarreAsync(ct))
            throw new InvalidOperationException("La base de test ne s'arrête pas : rien n'a été supprimé. Redémarrez le PC, puis relancez « Désinstaller ».");
        NpgsqlConnection.ClearAllPools();
        p?.Report("Suppression des fichiers…");
        // Seulement ce que Escale TMS a créé ; la configuration en dernier (sans elle, plus de désinstallation possible).
        var systeme = Path.Combine(inst.Racine, "systeme");
        var aSupprimer = (Directory.Exists(systeme) ? Directory.GetDirectories(systeme) : [])
            .Where(d => !Path.GetFullPath(d).Equals(Path.GetFullPath(inst.DossierConfig), StringComparison.OrdinalIgnoreCase))
            .Append(inst.DossierSauvegardes).Append(inst.DossierConfig).Append(systeme);
        foreach (var d in aSupprimer)
            await SupprimerAvecPatienceAsync(() => { if (Directory.Exists(d)) Directory.Delete(d, true); }, ct);
        foreach (var f in Directory.Exists(inst.Racine) ? Directory.GetFiles(inst.Racine) : [])
        {
            var nom = Path.GetFileName(f);
            if (nom.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || nom is "Notice de test.txt" or "Nouveautés de la version.txt")
                await SupprimerAvecPatienceAsync(() => File.Delete(f), ct);
        }
        if (Directory.Exists(inst.Racine) && !Directory.EnumerateFileSystemEntries(inst.Racine).Any()) Directory.Delete(inst.Racine);
        p?.Report("Escale TMS est désinstallé.");
        return copie;
    }

    private static async Task SupprimerAvecPatienceAsync(Action suppression, CancellationToken ct)
    {
        for (var essai = 0; ; essai++)
        {
            try { suppression(); return; }
            catch (Exception) when (essai < 9) { await Task.Delay(1000, ct); }
        }
    }

    // ================================================================ outils

    public static void CopierDossier(string source, string destination)
    {
        if (!Directory.Exists(source)) throw new DirectoryNotFoundException($"Dossier introuvable dans le kit : {source}");
        foreach (var f in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var cible = Path.Combine(destination, Path.GetRelativePath(source, f));
            Directory.CreateDirectory(Path.GetDirectoryName(cible)!);
            File.Copy(f, cible, overwrite: true);
        }
    }

    private static void TryDelete(string f) { try { File.Delete(f); } catch { } }
}
