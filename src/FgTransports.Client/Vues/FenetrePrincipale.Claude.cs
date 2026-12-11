using System.IO;
using System.Windows;
using FgTransports.Client.Services;
using FgTransports.Donnees;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>
/// Branchement de Claude (application de bureau) sur le compte de la personne connectée, sur ce PC.
/// FG Transports crée un jeton personnel, le range chiffré dans le profil Windows et déclare FgClaude.exe à Claude.
/// </summary>
public partial class FenetrePrincipale
{
    private static string ProgrammeClaude => Path.Combine(AppContext.BaseDirectory, LiaisonClaude.Programme);

    private static bool ClaudeBranche()
    {
        try { return LiaisonClaude.LireJeton() is not null; } catch { return false; }
    }

    /// <summary>
    /// Au démarrage : si Claude est branché sur ce PC, on remet à jour le chemin du programme
    /// (il change de dossier à chaque mise à jour du logiciel).
    /// </summary>
    private void ActualiserClaude()
    {
        MenuClaude.Header = ClaudeBranche() ? "Débrancher Claude de mon compte…" : "Brancher Claude sur mon compte…";
        if (!ClaudeBranche() || MiseAJourPoste.CheminConnexion is null || !File.Exists(ProgrammeClaude)) return;
        try { LiaisonClaude.Declarer(ProgrammeClaude, Path.GetFullPath(MiseAJourPoste.CheminConnexion)); }
        catch { /* Claude n'est peut-être plus installé : sans importance pour le logiciel */ }
    }

    private async void Claude_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        var systeme = new DepotSysteme(_ctx.Base);
        if (ClaudeBranche())
        {
            if (!Dialogues.Confirmer("Claude est branché sur votre compte sur ce PC.\n\nLe débrancher ? Il ne pourra plus rien lire ni modifier dans FG Transports.",
                    "Débrancher Claude")) return;
            if (!await Dialogues.EssayerAsync(() => systeme.RevoquerJetonsClaudeAsync(Environment.MachineName))) return;
            LiaisonClaude.EffacerJeton();
            try { LiaisonClaude.Retirer(); } catch { /* configuration de Claude absente ou illisible */ }
            ActualiserClaude();
            Dialogues.Info("Claude est débranché. Vous pouvez fermer et rouvrir Claude pour qu'il ne propose plus FG Transports.");
            return;
        }

        if (!File.Exists(ProgrammeClaude))
        {
            Dialogues.Erreur($"Le programme de liaison ({LiaisonClaude.Programme}) est absent du dossier du logiciel. Faites une mise à jour de FG Transports.");
            return;
        }
        if (MiseAJourPoste.CheminConnexion is null) return;
        if (!Dialogues.Confirmer(
                "Brancher Claude sur votre compte, sur ce PC ?\n\n" +
                "• Claude pourra chercher, créer et modifier des dossiers et des tiers en votre nom, avec vos droits.\n" +
                "• Il ne pourra jamais toucher à la facturation (factures, règlements, RIB).\n" +
                "• Tout ce qu'il fait est noté dans l'historique avec la mention « via Claude ».\n\n" +
                "Il faut que l'application Claude (Claude Desktop) soit installée sur ce PC.", "Brancher Claude")) return;

        string? jeton = null;
        if (!await Dialogues.EssayerAsync(async () => jeton = await systeme.CreerJetonClaudeAsync(Environment.MachineName)) || jeton is null) return;
        try
        {
            LiaisonClaude.EcrireJeton(jeton);
            LiaisonClaude.Declarer(ProgrammeClaude, Path.GetFullPath(MiseAJourPoste.CheminConnexion));
        }
        catch (Exception ex)
        {
            await Dialogues.EssayerAsync(() => systeme.RevoquerJetonsClaudeAsync(Environment.MachineName));
            LiaisonClaude.EffacerJeton();
            Dialogues.Erreur("Le branchement n'a pas pu se faire : " + ex.Message);
            return;
        }
        ActualiserClaude();
        Dialogues.Info("Claude est branché sur votre compte.\n\n" +
                       "Fermez complètement Claude (clic droit sur son icône près de l'horloge, puis « Quitter »), puis rouvrez-le.\n" +
                       "Vous pourrez ensuite lui demander par exemple : « Crée un dossier pour … » ou « Où en est le dossier 12345 ? ».");
    }
}
