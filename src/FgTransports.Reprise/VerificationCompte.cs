namespace FgTransports.Reprise;

/// <summary>Ce que le compte de connexion à Winfret a le droit de faire, tel que le serveur le déclare.</summary>
public sealed record DroitsCompte(string Login, bool Sysadmin, bool DbOwner, bool DataWriter, bool DdlAdmin,
                                  int DroitsEcritureBase, int DroitsServeur, int DroitsEcritureTables);

/// <summary>
/// La base Winfret ne doit jamais être modifiée : on refuse de lire avec un compte qui aurait le moindre droit d'écriture
/// (et toujours le compte administrateur « sa »).
/// </summary>
public static class VerificationCompte
{
    /// <summary>Liste des raisons de refus ; vide = compte en lecture seule, on peut lire.</summary>
    public static IReadOnlyList<string> Refus(DroitsCompte d)
    {
        var r = new List<string>();
        if (string.Equals(d.Login?.Trim(), "sa", StringComparison.OrdinalIgnoreCase))
            r.Add("C'est le compte administrateur « sa » : il ne doit jamais servir. Demandez un compte en lecture seule.");
        if (d.Sysadmin) r.Add("Le compte est administrateur du serveur (sysadmin).");
        if (d.DbOwner) r.Add("Le compte est propriétaire de la base (db_owner).");
        if (d.DataWriter) r.Add("Le compte peut écrire dans la base (db_datawriter).");
        if (d.DdlAdmin) r.Add("Le compte peut modifier la structure de la base (db_ddladmin).");
        if (d.DroitsEcritureBase > 0) r.Add("Le compte a des droits d'écriture ou d'exécution sur la base.");
        if (d.DroitsServeur > 0) r.Add("Le compte a des droits d'administration du serveur.");
        if (d.DroitsEcritureTables > 0) r.Add($"Le compte peut écrire dans {d.DroitsEcritureTables} table(s).");
        return r;
    }
}
