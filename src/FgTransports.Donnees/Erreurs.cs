using Npgsql;

namespace FgTransports.Donnees;

/// <summary>Erreur à montrer telle quelle à l'utilisateur (message en français clair).</summary>
public class ErreurMetier(string message, string? code = null, Exception? interne = null) : Exception(message, interne)
{
    public string? Code { get; } = code;
}

public sealed class SessionExpireeException(string message) : ErreurMetier(message, "FG004");

public sealed class VersionTropAncienneException(string message, string versionMinimale) : ErreurMetier(message, "FG002")
{
    public string VersionMinimale { get; } = versionMinimale;
}

public sealed class DroitManquantException(string message, string? droit) : ErreurMetier(message, "FG005")
{
    public string? Droit { get; } = droit;
}

/// <summary>
/// La fiche a été modifiée par quelqu'un d'autre depuis qu'on l'a ouverte. Rien n'a été écrasé.
/// </summary>
public sealed class ConflitModificationException(string objet, string? auteur, DateTime? quand)
    : ErreurMetier(Construire(objet, auteur, quand), "CONFLIT")
{
    public string? Auteur { get; } = auteur;
    public DateTime? Quand { get; } = quand;

    private static string Construire(string objet, string? auteur, DateTime? quand)
    {
        if (auteur is null && quand is null)
            return $"{objet} a été supprimé(e) par quelqu'un d'autre. Vos modifications n'ont pas été enregistrées.";
        var qui = auteur ?? "un autre utilisateur";
        var heure = quand is null ? "" : $" le {quand.Value.ToLocalTime():dd/MM/yyyy à HH:mm}";
        return $"{objet} a été modifié(e) par {qui}{heure} pendant que vous l'aviez ouvert(e). " +
               "Vos modifications n'ont pas été enregistrées : rechargez la fiche pour voir la dernière version, puis refaites vos changements.";
    }
}

public static class TraductionErreurs
{
    /// <summary>Transforme une erreur de la base en message compréhensible.</summary>
    public static Exception Traduire(Exception ex)
    {
        if (ex is ErreurMetier) return ex;
        // Audit complet : connexion perdue ou délai dépassé pendant une opération (VPN coupé…) → message clair.
        if (ex is NpgsqlException { InnerException: not PostgresException } and not PostgresException)
        {
            JournalTechnique.Noter("Connexion perdue pendant une opération", ex);
            return new ErreurMetier("La connexion au serveur a été perdue pendant l'opération. Vérifiez le réseau (ou le VPN pour l'agence Nord), " +
                                    "puis vérifiez si votre modification a été enregistrée avant de recommencer.", "RESEAU", ex);
        }
        if (ex is not PostgresException pg) return ex;
        return pg.SqlState switch
        {
            "FG002" => new VersionTropAncienneException(pg.MessageText, pg.Detail ?? ""),
            "FG004" => new SessionExpireeException(pg.MessageText),
            "FG005" => new DroitManquantException(pg.MessageText, pg.Detail),
            var s when s.StartsWith("FG", StringComparison.Ordinal) => new ErreurMetier(pg.MessageText, s, pg),
            PostgresErrorCodes.UniqueViolation => new ErreurMetier(MessageUnicite(pg), pg.SqlState, pg),
            // « insert or update … » : la fiche choisie n'existe plus (supprimée par un collègue entre-temps) ;
            // « update or delete … » : la fiche à supprimer est utilisée ailleurs.
            PostgresErrorCodes.ForeignKeyViolation when pg.MessageText.Contains("insert", StringComparison.OrdinalIgnoreCase)
                => new ErreurMetier("Enregistrement impossible : un élément choisi n'existe plus (un collègue l'a peut-être supprimé). Rechargez puis choisissez-en un autre.", pg.SqlState, pg),
            PostgresErrorCodes.ForeignKeyViolation
                => new ErreurMetier("Impossible de supprimer : cette fiche est utilisée ailleurs. Vous pouvez la désactiver à la place.", pg.SqlState, pg),
            PostgresErrorCodes.CheckViolation => Noter(new ErreurMetier("Valeur refusée par un contrôle de la base : vérifiez les champs saisis.", pg.SqlState, pg)),
            // Audit complet : deux opérations en même temps sur les mêmes lignes ; la base en a annulé une.
            PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.LockNotAvailable
                => Noter(new ErreurMetier("Un collègue modifiait les mêmes informations au même moment : rien n'a été enregistré. Recommencez.", pg.SqlState, pg)),
            PostgresErrorCodes.NotNullViolation => new ErreurMetier($"Le champ « {pg.ColumnName} » est obligatoire.", pg.SqlState, pg),
            PostgresErrorCodes.InsufficientPrivilege => new DroitManquantException("Vous n'avez pas le droit de faire cette opération.", null),
            _ => ex,
        };
    }

    private static ErreurMetier Noter(ErreurMetier e)
    {
        JournalTechnique.Noter(e.Message, e.InnerException);
        return e;
    }

    private static string MessageUnicite(PostgresException pg)
    {
        var c = pg.ConstraintName ?? "";
        if (c.Contains("code", StringComparison.OrdinalIgnoreCase)) return "Ce code existe déjà : choisissez-en un autre.";
        if (c.Contains("login", StringComparison.OrdinalIgnoreCase)) return "Cet identifiant de connexion existe déjà.";
        if (c.Contains("immatriculation", StringComparison.OrdinalIgnoreCase)) return "Cette immatriculation existe déjà.";
        if (c.Contains("par_defaut", StringComparison.OrdinalIgnoreCase)) return "Il ne peut y avoir qu'un seul élément « par défaut ».";
        return "Cette valeur existe déjà : elle doit être unique.";
    }
}
