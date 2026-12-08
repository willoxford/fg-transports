using System.Text;
using System.Text.RegularExpressions;

namespace FgTransports.Reprise;

/// <summary>
/// Deuxième sécurité, après le compte en lecture seule : le logiciel n'envoie à Winfret que des lectures (SELECT).
/// Toute requête qui pourrait écrire, créer, exécuter une procédure… est refusée avant d'être envoyée.
/// </summary>
public static partial class GardeLecture
{
    private static readonly HashSet<string> MotsInterdits = new(StringComparer.OrdinalIgnoreCase)
    {
        "INSERT", "UPDATE", "DELETE", "MERGE", "DROP", "ALTER", "CREATE", "EXEC", "EXECUTE", "TRUNCATE", "GRANT", "REVOKE", "DENY",
        "INTO", "BACKUP", "RESTORE", "DBCC", "SHUTDOWN", "KILL", "OPENROWSET", "OPENQUERY", "OPENDATASOURCE", "BULK", "WRITETEXT",
        "UPDATETEXT", "USE", "DECLARE", "SET", "RECONFIGURE", "WAITFOR", "COMMIT", "ROLLBACK", "BEGIN", "TRAN", "TRANSACTION", "GO",
    };

    /// <summary>Null si la requête est une simple lecture, sinon la raison du refus.</summary>
    public static string? Verifier(string? requete)
    {
        if (string.IsNullOrWhiteSpace(requete)) return "La requête est vide.";
        var nue = SansCommentairesNiTextes(requete).Trim();
        if (nue.EndsWith(';')) nue = nue[..^1].TrimEnd();
        if (nue.Length == 0) return "La requête est vide.";
        if (nue.Contains(';')) return "Une seule requête à la fois.";
        var mots = Mots().Matches(nue).Select(m => m.Value).ToList();
        if (mots.Count == 0 || !(mots[0].Equals("SELECT", StringComparison.OrdinalIgnoreCase) || mots[0].Equals("WITH", StringComparison.OrdinalIgnoreCase)))
            return "Seules les lectures (SELECT) sont permises.";
        var interdit = mots.FirstOrDefault(m => MotsInterdits.Contains(m) || m.StartsWith("SP_", StringComparison.OrdinalIgnoreCase)
                                                 || m.StartsWith("XP_", StringComparison.OrdinalIgnoreCase));
        return interdit is null ? null : $"Mot interdit dans une lecture : {interdit.ToUpperInvariant()}.";
    }

    /// <summary>La requête sans commentaires ni textes entre apostrophes ou crochets (qui ne sont pas des ordres).</summary>
    internal static string SansCommentairesNiTextes(string s)
    {
        var sb = new StringBuilder(s.Length);
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (c == '-' && i + 1 < s.Length && s[i + 1] == '-') { while (i < s.Length && s[i] != '\n') i++; sb.Append(' '); continue; }
            if (c == '/' && i + 1 < s.Length && s[i + 1] == '*')
            {
                var fin = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = fin < 0 ? s.Length : fin + 1; sb.Append(' '); continue;
            }
            if (c == '\'' || c == '[' || c == '"')
            {
                var ferme = c == '[' ? ']' : c;
                i++;
                while (i < s.Length)
                {
                    if (s[i] == ferme)
                    {
                        if (i + 1 < s.Length && s[i + 1] == ferme) { i += 2; continue; }
                        break;
                    }
                    i++;
                }
                sb.Append(" x "); continue;
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    [GeneratedRegex(@"[A-Za-z_][A-Za-z0-9_]*")]
    private static partial Regex Mots();
}
