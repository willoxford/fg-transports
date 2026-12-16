using System.Text;

namespace FgTransports.Donnees;

/// <summary>
/// Journal technique du poste (audit complet du 16/12/2026) : l'utilisateur voit un message clair,
/// les détails techniques (type d'erreur, pile d'appels) sont notés ici pour le dépannage.
/// Un fichier par mois dans %LOCALAPPDATA%\FgTransports\journaux, les 6 derniers mois sont gardés.
/// Ne lève jamais d'erreur : un journal impossible à écrire ne doit pas bloquer le travail.
/// </summary>
public static class JournalTechnique
{
    public const int MoisGardes = 6;
    private static readonly object Verrou = new();

    /// <summary>Dossier des journaux ; modifiable pour les tests.</summary>
    public static string Dossier { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FgTransports", "journaux");

    public static string FichierDuMois(DateTime quand) => Path.Combine(Dossier, $"client-{quand:yyyy-MM}.log");

    public static void Noter(string contexte, Exception? ex = null, DateTime? quand = null)
    {
        try
        {
            var t = quand ?? DateTime.Now;
            var texte = new StringBuilder()
                .Append(t.ToString("yyyy-MM-dd HH:mm:ss")).Append(" | ").Append(Environment.MachineName)
                .Append(" | ").Append(typeof(JournalTechnique).Assembly.GetName().Version)
                .Append(" | ").AppendLine(contexte);
            if (ex is not null) texte.AppendLine(ex.ToString());
            lock (Verrou)
            {
                Directory.CreateDirectory(Dossier);
                File.AppendAllText(FichierDuMois(t), texte.ToString(), Encoding.UTF8);
                Purger(t);
            }
        }
        catch
        {
            // Volontairement silencieux : voir le résumé de la classe.
        }
    }

    /// <summary>Supprime les journaux de plus de <see cref="MoisGardes"/> mois.</summary>
    public static void Purger(DateTime maintenant)
    {
        var limite = $"client-{maintenant.AddMonths(-MoisGardes + 1):yyyy-MM}.log";
        foreach (var f in Directory.EnumerateFiles(Dossier, "client-????-??.log"))
            if (string.CompareOrdinal(Path.GetFileName(f), limite) < 0) File.Delete(f);
    }
}
