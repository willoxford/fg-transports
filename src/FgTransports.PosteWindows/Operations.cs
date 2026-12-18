using System.IO;
using FgTransports.Poste;

namespace FgTransports.PosteWindows;

/// <summary>Les actions elles-mêmes, utilisées par les fenêtres et par le mode silencieux (essais automatiques).</summary>
public static class Operations
{
    /// <summary>Dossier « contenu » livré à côté de ce programme (dans le kit ou dans une mise à jour décompressée).</summary>
    public static string ContenuDuKit => Path.Combine(Path.GetDirectoryName(App.Programme)!, "contenu");

    public static string VersionDuKit => File.ReadAllText(Path.Combine(ContenuDuKit, "VERSION.txt")).Trim();

    public static string NotesDuKit
    {
        get
        {
            var f = Path.Combine(ContenuDuKit, "NOTES.txt");
            return File.Exists(f) ? File.ReadAllText(f) : "";
        }
    }

    private static void CopierNotice(InstallationLocale inst)
    {
        foreach (var nom in new[] { "Notice de test.txt", "NOTES.txt" })
        {
            var source = Path.Combine(ContenuDuKit, nom);
            if (File.Exists(source))
                File.Copy(source, Path.Combine(inst.Racine, nom == "NOTES.txt" ? "Nouveautés de la version.txt" : nom), overwrite: true);
        }
    }

    public static async Task<InstallationLocale> InstallerAsync(string racine, IProgress<string> p)
    {
        var inst = new InstallationLocale(racine);
        await new GestionnaireLocal(inst).InstallerAsync(ContenuDuKit, VersionDuKit, App.Programme, p);
        p.Report("Création des raccourcis…");
        CopierNotice(inst);
        OutilsWindows.CreerRaccourcis(inst, bureau: true);
        OutilsWindows.RetirerMarqueInternet(inst.Racine);
        return inst;
    }

    public static async Task AppliquerMiseAJourAsync(InstallationLocale inst, IProgress<string> p)
    {
        OutilsWindows.ArreterPlanificateur(inst);
        await new GestionnaireLocal(inst).AppliquerMiseAJourAsync(ContenuDuKit, VersionDuKit, App.Programme, p);
        CopierNotice(inst);
        OutilsWindows.CreerRaccourcis(inst, bureau: false);
        OutilsWindows.RetirerMarqueInternet(inst.Racine);
    }

    /// <summary>Mode serveur : publie la nouvelle version sur le serveur (le soir), puis met à jour les raccourcis de ce PC.</summary>
    public static async Task<string> PublierSurServeurAsync(InstallationLocale inst, string utilisateurAdmin, string motDePasseAdmin,
        bool malgreConnectes, IProgress<string> p)
    {
        var message = await new GestionnaireLocal(inst).PublierSurServeurAsync(ContenuDuKit, VersionDuKit, App.Programme,
            utilisateurAdmin, motDePasseAdmin, malgreConnectes, p);
        CopierNotice(inst);
        OutilsWindows.CreerRaccourcis(inst, bureau: false);
        OutilsWindows.RetirerMarqueInternet(inst.Racine);
        return message;
    }

    /// <summary>« Passer au serveur » : le planificateur local s'arrête (le serveur fait ses propres sauvegardes).</summary>
    public static async Task<VerificationPartage> PasserAuServeurAsync(InstallationLocale inst, string partage, IProgress<string> p)
    {
        OutilsWindows.ArreterPlanificateur(inst);
        return await new GestionnaireLocal(inst).PasserAuServeurAsync(partage, testerBase: true, p);
    }

    public static Task RevenirEnLocalAsync(InstallationLocale inst, IProgress<string> p)
        => new GestionnaireLocal(inst).RevenirEnLocalAsync(p);

    public static async Task<string> RevenirAsync(InstallationLocale inst, IProgress<string> p)
    {
        OutilsWindows.ArreterPlanificateur(inst);
        return await new GestionnaireLocal(inst).RevenirAsync(p);
    }

    /// <summary>Les sauvegardes programmées sont suspendues pendant une restauration ou une réinitialisation.</summary>
    public static async Task RestaurerAsync(InstallationLocale inst, string fichier, IProgress<string> p, bool sansCopieAvant = false)
    {
        var relancer = OutilsWindows.ArreterPlanificateur(inst);
        try { await new GestionnaireLocal(inst).RestaurerAsync(fichier, p, sansCopieAvant: sansCopieAvant); }
        finally { if (relancer) OutilsWindows.DemarrerPlanificateur(inst); }
    }

    public static async Task ReinitialiserAsync(InstallationLocale inst, IProgress<string> p)
    {
        var relancer = OutilsWindows.ArreterPlanificateur(inst);
        try { await new GestionnaireLocal(inst).ReinitialiserAsync(p); }
        finally { if (relancer) OutilsWindows.DemarrerPlanificateur(inst); }
    }

    public static async Task<string?> DesinstallerAsync(InstallationLocale inst, bool garderCopie, IProgress<string> p)
    {
        OutilsWindows.ArreterPlanificateur(inst);
        var copie = garderCopie
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Escale TMS - copie des données de test")
            : null;
        var fichier = await new GestionnaireLocal(inst).DesinstallerAsync(copie, p);
        OutilsWindows.SupprimerRaccourciBureau(inst);
        return fichier;
    }
}
