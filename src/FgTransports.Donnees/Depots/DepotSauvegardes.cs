using Dapper;

namespace FgTransports.Donnees.Depots;

public sealed class ParametresSauvegarde
{
    public int Version { get; set; }
    public string Horaires { get; set; } = "";
    public string? Dossier { get; set; }
    public string? DossierCopie { get; set; }
    public int RetentionJours { get; set; } = 30;
    public bool Actif { get; set; } = true;
    /// <summary>Heures sans sauvegarde réussie avant l'alerte (0 : pas d'alerte de ce genre).</summary>
    public int AlerteHeures { get; set; } = 26;
    public DateTime CreeLe { get; set; }
}

public sealed class LigneSauvegarde
{
    public long Id { get; set; }
    public string Declenchement { get; set; } = "";
    public string Statut { get; set; } = "";
    public DateTime CreeLe { get; set; }
    public DateTime? Debut { get; set; }
    public DateTime? Fin { get; set; }
    public string? Fichier { get; set; }
    public long? TailleOctets { get; set; }
    public string? CopieStatut { get; set; }
    public string? Message { get; set; }

    public DateTime CreeLeLocal => CreeLe.ToLocalTime();
    public DateTime? DebutLocal => Debut?.ToLocalTime();
    public string Duree => Debut is null || Fin is null ? "" : $"{(Fin.Value - Debut.Value).TotalSeconds:0} s";
    public string Taille => TailleOctets is null ? "" : TailleOctets < 1024 * 1024 ? $"{TailleOctets / 1024.0:0.0} Ko" : $"{TailleOctets / 1024.0 / 1024.0:0.0} Mo";
    public string StatutLibelle => Statut switch
    {
        "EN_ATTENTE" => "En attente",
        "EN_COURS" => "En cours",
        "REUSSIE" => "Réussie",
        "ECHEC" => "ÉCHEC",
        _ => Statut,
    };
}

/// <summary>Réglages et historique des sauvegardes, côté logiciel (le service FgSauvegarde fait le travail sur le serveur).</summary>
public sealed class DepotSauvegardes(Base b)
{
    public Task<ParametresSauvegarde> ParametresAsync()
        => b.AvecConnexionAsync(c => c.QuerySingleAsync<ParametresSauvegarde>("select * from fg.sauvegarde_parametres where id = 1"));

    public async Task EnregistrerParametresAsync(ParametresSauvegarde p)
    {
        var v = await b.AvecConnexionAsync(c => c.QuerySingleOrDefaultAsync<int?>(
            """
            update fg.sauvegarde_parametres set horaires = @Horaires, dossier = @Dossier, dossier_copie = @DossierCopie,
                   retention_jours = @RetentionJours, actif = @Actif, alerte_heures = @AlerteHeures
             where id = 1 and version = @Version returning version
            """, p));
        p.Version = v ?? throw new ConflitModificationException("Le réglage des sauvegardes", null, null);
    }

    public Task<IReadOnlyList<LigneSauvegarde>> HistoriqueAsync(int limite = 200)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<LigneSauvegarde>)(await c.QueryAsync<LigneSauvegarde>(
            "select * from fg.sauvegardes order by id desc limit @limite", new { limite })).AsList());

    /// <summary>Demande une sauvegarde immédiate ; le service du serveur la prend en charge dans la minute.</summary>
    public Task DemanderMaintenantAsync()
        => b.AvecConnexionAsync(c => c.ExecuteAsync("insert into fg.sauvegardes (declenchement, statut) values ('MANUELLE', 'EN_ATTENTE')"));

    /// <summary>Fin de la dernière sauvegarde réussie (heure universelle), ou null s'il n'y en a jamais eu.</summary>
    public Task<DateTime?> DerniereReussiteAsync()
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<DateTime?>(
            "select max(coalesce(fin, cree_le)) from fg.sauvegardes where statut = 'REUSSIE'"));

    /// <summary>Dernière sauvegarde terminée en échec, s'il n'y a pas eu de réussite depuis (pour l'alerte).</summary>
    public Task<LigneSauvegarde?> DernierEchecNonResoluAsync()
        => b.AvecConnexionAsync(c => c.QuerySingleOrDefaultAsync<LigneSauvegarde>(
            """
            select * from fg.sauvegardes s
             where s.statut = 'ECHEC'
               and not exists (select 1 from fg.sauvegardes r where r.statut = 'REUSSIE' and r.id > s.id)
             order by id desc limit 1
            """));
}
