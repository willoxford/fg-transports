using System.Diagnostics;
using System.IO;
using FgTransports.Poste;

namespace FgTransports.PosteWindows;

/// <summary>Raccourcis, processus et petits détails propres à Windows.</summary>
public static class OutilsWindows
{
    public const string MutexPlanificateur = @"Local\FgTransports.Planificateur";

    public sealed record Raccourci(string Nom, string Argument, string Description);

    /// <summary>Les fichiers à double-cliquer du dossier de test (§3 bis).</summary>
    public static readonly IReadOnlyList<Raccourci> Raccourcis =
    [
        new("Lancer Escale TMS", "--lancer", "Ouvre le logiciel Escale TMS"),
        new("Mettre à jour", "--mettre-a-jour", "Installe la dernière version publiée, sans perdre les données"),
        new("Revenir à la version précédente", "--revenir", "Annule la dernière mise à jour"),
        new("Sauvegarder", "--sauvegarder", "Fait une copie de sécurité de la base de test"),
        new("Restaurer une sauvegarde", "--restaurer", "Remet la base de test dans l'état d'une sauvegarde"),
        new("Réinitialiser les données de test", "--reinitialiser", "Efface tout et remet les données d'exemple"),
        new("Désinstaller", "--desinstaller", "Retire le logiciel et la base de test"),
        new("Passer au serveur", "--passer-au-serveur", "Utiliser la base du serveur de l'entreprise (seulement quand il est installé), ou revenir à la base de test"),
    ];

    public static string Bureau => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
    public static string RaccourciBureau => Path.Combine(Bureau, "Escale TMS.lnk");

    /// <summary>Raccourcis de l'ancien nom (« FG Transports », jusqu'à la version 1.58), remplacés à la mise à jour.</summary>
    public static string AncienRaccourciBureau => Path.Combine(Bureau, "FG Transports.lnk");
    public static readonly IReadOnlyList<string> AnciensRaccourcisDossier = ["Lancer FG Transports.lnk"];

    /// <param name="bureau">
    /// Vrai à l'installation : le raccourci du bureau pointe vers cette installation. Faux pour une mise à jour : il n'est
    /// refait que s'il pointe déjà ici (ou n'existe pas), pour ne jamais basculer en silence vers une autre installation.
    /// </param>
    public static void CreerRaccourcis(InstallationLocale inst, bool bureau)
    {
        var outil = Path.Combine(inst.DossierOutils, GestionnaireLocal.NomOutils);
        foreach (var r in Raccourcis)
            CreerRaccourci(Path.Combine(inst.Racine, r.Nom + ".lnk"), outil, r.Argument, r.Description, inst.Racine);
        foreach (var ancien in AnciensRaccourcisDossier)
            try { File.Delete(Path.Combine(inst.Racine, ancien)); } catch { }
        var actuelle = InstallationDuBureau();
        if (bureau || actuelle is null || MemeDossier(actuelle, inst.Racine))
        {
            CreerRaccourci(RaccourciBureau, outil, "--lancer", "Ouvre le logiciel Escale TMS", inst.Racine);
            // L'ancien raccourci « FG Transports » du bureau disparaît s'il ouvrait cette installation.
            if (DossierDuRaccourci(AncienRaccourciBureau) is { } ancienDossier && MemeDossier(ancienDossier, inst.Racine))
                try { File.Delete(AncienRaccourciBureau); } catch { }
        }
    }

    /// <summary>Dossier d'installation ouvert par le raccourci « Escale TMS » du bureau, s'il existe et est valide.</summary>
    public static string? InstallationDuBureau()
        => DossierDuRaccourci(RaccourciBureau) ?? DossierDuRaccourci(AncienRaccourciBureau);

    private static string? DossierDuRaccourci(string raccourci)
    {
        try
        {
            if (!File.Exists(raccourci)) return null;
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type is null) return null;
            dynamic shell = Activator.CreateInstance(type)!;
            try
            {
                string dossier = shell.CreateShortcut(raccourci).WorkingDirectory;
                return !string.IsNullOrWhiteSpace(dossier) && new InstallationLocale(dossier).EstInstallee ? dossier : null;
            }
            finally { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); }
        }
        catch { return null; }
    }

    public static bool MemeDossier(string a, string b)
        => string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>Retire le raccourci du bureau ; l'ancien « FG Transports » seulement s'il ouvrait cette installation.</summary>
    public static void SupprimerRaccourciBureau(InstallationLocale inst)
    {
        try { if (File.Exists(RaccourciBureau)) File.Delete(RaccourciBureau); } catch { }
        if (File.Exists(AncienRaccourciBureau) && DossierDuRaccourci(AncienRaccourciBureau) is var d && (d is null || MemeDossier(d, inst.Racine)))
            try { File.Delete(AncienRaccourciBureau); } catch { }
    }

    private static void CreerRaccourci(string chemin, string cible, string arguments, string description, string dossierTravail)
    {
        var type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("Création des raccourcis impossible sur ce PC.");
        dynamic shell = Activator.CreateInstance(type)!;
        try
        {
            dynamic lien = shell.CreateShortcut(chemin);
            lien.TargetPath = cible;
            lien.Arguments = arguments;
            lien.WorkingDirectory = dossierTravail;
            lien.IconLocation = cible + ",0";
            lien.Description = description;
            lien.Save();
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        }
    }

    /// <summary>
    /// Retire la marque « téléchargé depuis internet » des fichiers installés, pour que Windows ne pose plus la question
    /// à chaque lancement (la question a déjà été posée une fois, pour le programme d'installation).
    /// </summary>
    public static void RetirerMarqueInternet(string dossier)
    {
        if (!Directory.Exists(dossier)) return;
        foreach (var f in Directory.EnumerateFiles(dossier, "*", SearchOption.AllDirectories))
        {
            try { File.Delete(f + ":Zone.Identifier"); } catch { }
        }
    }

    /// <summary>Les fenêtres du logiciel Escale TMS ouvertes sur ce PC.</summary>
    public static IReadOnlyList<Process> LogicielsOuverts() => Process.GetProcessesByName("FgTransports.Client");

    public static void FermerLogiciels()
    {
        foreach (var p in LogicielsOuverts())
        {
            try { p.Kill(true); p.WaitForExit(10_000); } catch { }
        }
    }

    /// <summary>Arrête le planificateur de sauvegardes (il utilise le programme des outils).</summary>
    /// Seul le planificateur est arrêté (son numéro de processus est noté dans la configuration) : une autre fenêtre
    /// d'Escale TMS ouverte en même temps n'est pas coupée. Rend vrai s'il tournait (pour le relancer ensuite).
    public static bool ArreterPlanificateur(InstallationLocale inst)
    {
        if (!System.Threading.Mutex.TryOpenExisting(MutexPlanificateur, out var m)) return false;
        m.Dispose();
        var fichier = FichierPlanificateur(inst);
        if (File.Exists(fichier) && int.TryParse(File.ReadAllText(fichier).Trim(), out var pid))
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                if (p.ProcessName.Equals("FgPoste", StringComparison.OrdinalIgnoreCase) && p.Id != Environment.ProcessId)
                {
                    p.Kill(entireProcessTree: true);   // et la copie pg_dump en cours, qui sinon continuerait seule
                    p.WaitForExit(10_000);
                }
            }
            catch { /* déjà arrêté */ }
        }
        else
        {
            // Planificateur d'une version précédente (qui ne notait pas son numéro) : on arrête les autres FgPoste, comme avant.
            foreach (var p in Process.GetProcessesByName("FgPoste"))
            {
                if (p.Id == Environment.ProcessId) continue;
                try { p.Kill(entireProcessTree: true); p.WaitForExit(10_000); } catch { }
            }
        }
        return true;
    }

    public static string FichierPlanificateur(InstallationLocale inst) => Path.Combine(inst.DossierConfig, "planificateur.pid");

    public static void DemarrerPlanificateur(InstallationLocale inst)
    {
        if (System.Threading.Mutex.TryOpenExisting(MutexPlanificateur, out var m)) { m.Dispose(); return; }
        var outil = Path.Combine(inst.DossierOutils, GestionnaireLocal.NomOutils);
        if (!File.Exists(outil)) return;
        var psi = new ProcessStartInfo(outil) { UseShellExecute = false, WorkingDirectory = inst.Racine };
        psi.ArgumentList.Add("--planificateur");
        psi.ArgumentList.Add("--racine");
        psi.ArgumentList.Add(inst.Racine);
        Process.Start(psi);
    }

    /// <summary>
    /// Ouvre le logiciel avec la connexion préparée (base de test, ou connexion.json du serveur en mode serveur).
    /// En mode serveur, le logiciel sait se faire relancer par FgPoste quand une mise à jour est publiée (comme le lanceur des postes).
    /// </summary>
    public static void LancerLogiciel(InstallationLocale inst, Lancement l)
    {
        var psi = new ProcessStartInfo(l.Programme) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(l.Programme)! };
        psi.ArgumentList.Add("--connexion");
        psi.ArgumentList.Add(l.FichierConnexion);
        var outil = Path.Combine(inst.DossierOutils, GestionnaireLocal.NomOutils);
        if (l.ModeServeur && File.Exists(outil))
        {
            psi.ArgumentList.Add("--lanceur");
            psi.ArgumentList.Add(outil);
        }
        Process.Start(psi);
    }

    public static void OuvrirDossier(string dossier)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dossier}\"") { UseShellExecute = true }); } catch { }
    }

    /// <summary>Dossier proposé à l'installation : C:\FG-Transports-Test, ou dans le profil si C:\ n'est pas accessible.</summary>
    public static string DossierParDefaut()
    {
        try
        {
            var essai = Path.Combine(@"C:\", ".fg-essai-" + Guid.NewGuid().ToString("N")[..6]);
            Directory.CreateDirectory(essai);
            Directory.Delete(essai);
            return InstallationLocale.DossierParDefautWindows;
        }
        catch
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "FG-Transports-Test");
        }
    }

    /// <summary>Dossier « Téléchargements » réglé dans Windows (il peut avoir été déplacé, sur D: par exemple).</summary>
    public static string Telechargements
    {
        get
        {
            try
            {
                if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out var chemin) == 0
                    && !string.IsNullOrWhiteSpace(chemin)) return chemin;
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }
    }

    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath(Guid rfid, uint dwFlags, IntPtr hToken,
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] out string pszPath);
}
