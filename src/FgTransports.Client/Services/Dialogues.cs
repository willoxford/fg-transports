using System.Windows;
using FgTransports.Donnees;

namespace FgTransports.Client.Services;

/// <summary>Messages à l'utilisateur, en français clair.</summary>
public static class Dialogues
{
    private const string Titre = "FG Transports";

    /// <summary>Essai automatique : aucune fenêtre de message, tout est noté ici.</summary>
    public static List<string>? JournalAutomatique { get; set; }

    private static Window? Proprietaire => Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive)
                                          ?? Application.Current?.MainWindow;

    public static void Info(string message)
        => Afficher(message, MessageBoxButton.OK, MessageBoxImage.Information);

    public static void Erreur(string message)
        => Afficher(message, MessageBoxButton.OK, MessageBoxImage.Warning);

    /// <summary>Le texte compréhensible d'une erreur (erreurs de la base traduites), pour une liste d'erreurs par exemple.</summary>
    public static string Texte(Exception ex)
    {
        ex = ex is AggregateException { InnerException: { } i } ? i : ex;
        return TraductionErreurs.Traduire(ex).Message;
    }

    public static void Erreur(Exception ex)
    {
        ex = ex is AggregateException { InnerException: { } i } ? i : ex;
        ex = TraductionErreurs.Traduire(ex);
        switch (ex)
        {
            case ConflitModificationException c:
                Afficher(c.Message, MessageBoxButton.OK, MessageBoxImage.Warning, "Modification simultanée");
                break;
            case SessionExpireeException or VersionTropAncienneException:
                Afficher(ex.Message, MessageBoxButton.OK, MessageBoxImage.Warning, "Session");
                break;
            case ErreurMetier m:
                Afficher(m.Message, MessageBoxButton.OK, MessageBoxImage.Warning);
                break;
            default:
                // Audit complet : le détail technique va dans le journal du poste, pas à l'écran.
                JournalTechnique.Noter("Erreur inattendue affichée à l'utilisateur", ex);
                Afficher("Une erreur inattendue s'est produite. Rien n'a été enregistré pour l'opération en cours.\n\n" +
                         "Si cela se répète, transmettez le fichier du journal technique :\n" + JournalTechnique.FichierDuMois(DateTime.Now),
                         MessageBoxButton.OK, MessageBoxImage.Error);
                break;
        }
    }

    /// <summary>Demande une confirmation. La réponse par défaut est « Non » (on ne supprime pas par erreur).</summary>
    public static bool Confirmer(string question, string titre = "Confirmation")
    {
        if (JournalAutomatique is not null) { JournalAutomatique.Add("QUESTION : " + question); return false; }
        var p = Proprietaire;
        var r = p is null
            ? MessageBox.Show(question, titre, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No)
            : MessageBox.Show(p, question, titre, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        return r == MessageBoxResult.Yes;
    }

    /// <summary>Oui / Non / Annuler (null = Annuler).</summary>
    public static bool? Choisir(string question, string titre = "Question")
    {
        if (JournalAutomatique is not null) { JournalAutomatique.Add("QUESTION : " + question); return false; }
        var p = Proprietaire;
        var r = p is null
            ? MessageBox.Show(question, titre, MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel)
            : MessageBox.Show(p, question, titre, MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
        return r switch { MessageBoxResult.Yes => true, MessageBoxResult.No => false, _ => null };
    }

    private static void Afficher(string message, MessageBoxButton b, MessageBoxImage i, string? titre = null)
    {
        if (JournalAutomatique is not null)
        {
            JournalAutomatique.Add((i == MessageBoxImage.Information ? "INFO : " : "ERREUR : ") + message);
            return;
        }
        var p = Proprietaire;
        if (p is null) MessageBox.Show(message, titre ?? Titre, b, i);
        else MessageBox.Show(p, message, titre ?? Titre, b, i);
    }

    /// <summary>Exécute une action et affiche l'erreur éventuelle. Retourne vrai si tout s'est bien passé.</summary>
    public static async Task<bool> EssayerAsync(Func<Task> action)
    {
        try
        {
            await action();
            return true;
        }
        catch (Exception ex)
        {
            Erreur(ex);
            return false;
        }
    }
}
