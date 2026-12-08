using System.Globalization;
using System.Text.Json;
using Dapper;
using FgTransports.Donnees;
using FgTransports.Donnees.Installation;
using FgTransports.Sauvegarde;
using Npgsql;

namespace FgTransports.Poste;

/// <summary>Une sauvegarde de la base de test, telle qu'on la présente à l'utilisateur.</summary>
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
        if (inst.EstInstallee) throw new InvalidOperationException($"FG Transports est déjà installé dans {inst.Racine}.");
        if (Directory.Exists(inst.DossierDonnees))
            throw new InvalidOperationException($"Le dossier {inst.Racine} contient déjà une base. Choisissez un autre dossier, ou désinstallez d'abord.");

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
            Hote = "localhost", Port = etat.Port, Base = InstallationLocale.NomBase, Utilisateur = Migrateur.RoleApplication,
            MotDePasse = etat.MotDePasseApp, Ssl = "Disable", DossierDocuments = inst.DossierDocuments,
        }.Ecrire(inst.FichierConnexion);
        var service = new ConfigurationService
        {
            Connexion = new ParametresConnexion
            {
                Hote = "localhost", Port = etat.Port, Base = InstallationLocale.NomBase, Utilisateur = Migrateur.RoleSauvegarde,
                MotDePasse = etat.MotDePasseSauvegarde, Ssl = "Disable",
            },
            DossierBinPostgres = inst.DossierBinPostgres,
            DossierDocuments = inst.DossierDocuments,
            RattrapageHeures = 6,
        };
        File.WriteAllText(inst.FichierConfigSauvegarde, JsonSerializer.Serialize(service, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Démarre la base si besoin et donne le programme à lancer.</summary>
    public async Task<string> PreparerLancementAsync(CancellationToken ct = default)
    {
        var etat = inst.LireEtat();
        await Serveur.DemarrerAsync(ct);
        var programme = inst.ProgrammeClient(etat.VersionActuelle);
        if (!File.Exists(programme)) throw new InvalidOperationException($"Le logiciel est introuvable ({programme}). Réinstallez-le.");
        return programme;
    }

    // ================================================================ sauvegardes

    /// <summary>Copie de sécurité de la base de test. Personne n'est bloqué pendant ce temps.</summary>
    public async Task<string> SauvegarderAsync(string libelle, string? dossier = null, CancellationToken ct = default)
    {
        var etat = inst.LireEtat();
        await Serveur.DemarrerAsync(ct);
        dossier ??= inst.DossierSauvegardes;
        Directory.CreateDirectory(dossier);
        var nom = $"{MoteurSauvegarde.PrefixeFichier}{DateTime.Now:yyyyMMdd_HHmmss}_{NettoyerLibelle(libelle)}.dump";
        var fichier = Path.Combine(dossier, nom);
        var tmp = fichier + ".encours";
        var (code, sortie) = await Serveur.ExecuterAsync("pg_dump",
            ["--format=custom", "--host", "localhost", "--port", ServeurLocal.Port(etat.Port), "--username", "postgres",
             "--dbname", InstallationLocale.NomBase, "--file", tmp, "--no-password"], etat.MotDePasseAdmin, ct);
        if (code != 0) { TryDelete(tmp); throw new InvalidOperationException("La sauvegarde a échoué : " + sortie); }
        var (codeListe, liste) = await Serveur.ExecuterAsync("pg_restore", ["--list", tmp], ct: ct);
        if (codeListe != 0 || !liste.Contains("TABLE DATA fg tiers", StringComparison.Ordinal))
        {
            TryDelete(tmp);
            throw new InvalidOperationException("La sauvegarde est illisible : " + liste);
        }
        File.Move(tmp, fichier);
        // Les documents joints sont recopiés à côté.
        if (Directory.Exists(inst.DossierDocuments))
            MoteurSauvegarde.CopierNouveauxFichiers(inst.DossierDocuments, Path.Combine(inst.DossierSauvegardes, "documents"));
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

    /// <summary>
    /// Remet la base dans l'état d'une sauvegarde. Une copie de l'état actuel est faite avant, au cas où.
    /// Le logiciel doit être fermé.
    /// </summary>
    public async Task<string> RestaurerAsync(string fichier, IProgress<string>? p = null, CancellationToken ct = default,
        bool copieAvant = true)
    {
        if (!File.Exists(fichier)) throw new FileNotFoundException("Sauvegarde introuvable.", fichier);
        string? securite = null;
        if (copieAvant)
        {
            p?.Report("Copie de sécurité de l'état actuel…");
            securite = await SauvegarderAsync("avant restauration", ct: ct);
        }
        p?.Report("Restauration…");
        var etat = inst.LireEtat();
        await RecreerBaseVideAsync(etat, ct);
        var (code, sortie) = await Serveur.ExecuterAsync("pg_restore",
            ["--exit-on-error", "--host", "localhost", "--port", ServeurLocal.Port(etat.Port), "--username", "postgres",
             "--dbname", InstallationLocale.NomBase, "--no-password", fichier], etat.MotDePasseAdmin, ct);
        if (code != 0) throw new InvalidOperationException("La restauration a échoué : " + sortie +
            (securite is null ? "" : $"\nL'état d'avant est conservé dans {Path.GetFileName(securite)}."));
        // Les comptes du logiciel gardent leurs mots de passe (ils sont propres au PC, pas à la sauvegarde).
        inst.Noter($"Restauration de {fichier}");
        p?.Report("Restauration terminée.");
        return securite ?? "";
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
        p?.Report("Copie de sécurité des données actuelles…");
        var securite = await SauvegarderAsync("avant reinitialisation", ct: ct);
        var etat = inst.LireEtat();
        p?.Report("Effacement des données…");
        await RecreerBaseVideAsync(etat, ct);
        p?.Report("Remise des données d'exemple…");
        await PreparerBaseAsync(etat, ct);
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
        var etat = inst.LireEtat();
        if (etat.VersionActuelle == version) throw new InvalidOperationException($"La version {version} est déjà installée.");

        p?.Report("Sauvegarde des données avant la mise à jour…");
        var sauvegarde = await SauvegarderAsync($"avant mise a jour {version}", inst.DossierSauvegardesMisesAJour, ct);

        p?.Report($"Installation de la version {version}…");
        var cible = inst.DossierVersion(version);
        if (Directory.Exists(cible)) Directory.Delete(cible, true);
        CopierDossier(Path.Combine(dossierContenu, "logiciel"), cible);

        p?.Report("Mise à jour de la base de données (vos données sont conservées)…");
        try
        {
            await Migrateur.MigrerAsync(Serveur.ChaineAdmin(etat), ct);
        }
        catch (Exception ex)
        {
            inst.Noter("Échec de la mise à jour de la base : " + ex);
            p?.Report("Problème : retour à l'état d'avant la mise à jour…");
            await RestaurerAsync(sauvegarde, ct: ct, copieAvant: false);
            try { Directory.Delete(cible, true); } catch { }
            throw new InvalidOperationException($"La mise à jour vers {version} a échoué. Rien n'est perdu : tout a été remis comme avant.\n\nDétail : {ex.Message}", ex);
        }

        if (programmeOutils is not null && Path.GetFullPath(programmeOutils) != Path.GetFullPath(ProgrammeOutils))
        {
            Directory.CreateDirectory(inst.DossierOutilsPrecedents);
            if (File.Exists(ProgrammeOutils)) File.Copy(ProgrammeOutils, Path.Combine(inst.DossierOutilsPrecedents, NomOutils), overwrite: true);
            File.Copy(programmeOutils, ProgrammeOutils, overwrite: true);
        }

        etat.VersionPrecedente = etat.VersionActuelle;
        etat.VersionActuelle = version;
        etat.SauvegardeAvantMiseAJour = sauvegarde;
        etat.DateMiseAJour = DateTime.Now;
        inst.EcrireEtat(etat);
        NettoyerVersions(etat);
        inst.Noter($"Mise à jour vers {version} terminée.");
        p?.Report($"Version {version} installée.");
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
        var etat = inst.LireEtat();
        if (RetourPossible() is not { } retour) throw new InvalidOperationException("Il n'y a pas de version précédente à remettre.");
        p?.Report("Copie de sécurité des données actuelles…");
        var securite = await SauvegarderAsync($"avant retour a la version {retour.Version}", ct: ct);
        p?.Report("Remise des données d'avant la mise à jour…");
        await RestaurerAsync(etat.SauvegardeAvantMiseAJour!, ct: ct, copieAvant: false);
        var precedent = Path.Combine(inst.DossierOutilsPrecedents, NomOutils);
        if (File.Exists(precedent)) File.Copy(precedent, ProgrammeOutils, overwrite: true);
        var abandonnee = etat.VersionActuelle;
        etat.VersionActuelle = retour.Version;
        etat.VersionPrecedente = null;
        etat.SauvegardeAvantMiseAJour = null;
        inst.EcrireEtat(etat);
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
            copie = await SauvegarderAsync("avant desinstallation", garderCopieDans, ct);
        }
        p?.Report("Arrêt de la base de test…");
        try { await Serveur.ArreterAsync(ct); } catch { }
        NpgsqlConnection.ClearAllPools();
        p?.Report("Suppression des fichiers…");
        for (var essai = 0; essai < 10 && Directory.Exists(inst.Racine); essai++)
        {
            try { Directory.Delete(inst.Racine, true); }
            catch (Exception) when (essai < 9) { await Task.Delay(1000, ct); }
        }
        p?.Report("FG Transports est désinstallé.");
        return copie;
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
