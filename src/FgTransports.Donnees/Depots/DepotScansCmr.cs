using Dapper;

namespace FgTransports.Donnees.Depots;

/// <summary>Dossier trouvé pour une page de CMR scannée.</summary>
public sealed record DossierPourCmr(long Id, string Numero, string? Client, string? Statut, bool DejaUneCmr, bool Facture, bool Archive = false);

/// <summary>
/// Rangement des CMR scannées : quels numéros sont des dossiers, et pose de la page sur le dossier comme « CMR signée »
/// (la catégorie de document qui pose le statut livré, réglable dans Paramètres > Statuts).
/// </summary>
public sealed class DepotScansCmr(Base b)
{
    /// <summary>Parmi ces numéros, ceux qui sont des dossiers.</summary>
    public async Task<IReadOnlySet<string>> ExistantsAsync(IReadOnlyCollection<string> numeros)
        => numeros.Count == 0 ? new HashSet<string>()
            : (await b.AvecConnexionAsync(c => c.QueryAsync<string>("select numero from fg.dossiers where numero = any(@n)", new { n = numeros.ToArray() }))).ToHashSet();

    public async Task<IReadOnlyDictionary<string, DossierPourCmr>> DossiersAsync(IReadOnlyCollection<string> numeros)
    {
        var categorie = await CategorieCmrAsync();
        return (await b.AvecConnexionAsync(c => c.QueryAsync<DossierPourCmr>(
            """
            select d.id, d.numero, t.code as client, s.libelle as statut,
                   exists (select 1 from fg.documents x where x.objet_type = 'dossiers' and x.objet_id = d.id and x.categorie_id = @categorie) as deja_une_cmr,
                   d.facture_le is not null as facture,
                   exists (select 1 from fg.dossiers_archives a where a.dossier_id = d.id) as archive
              from fg.dossiers d
              left join fg.tiers t on t.id = d.donneur_ordre_id
              left join fg.statuts s on s.id = d.statut_id
             where d.numero = any(@n)
            """, new { n = numeros.ToArray(), categorie }))).ToDictionary(x => x.Numero);
    }

    /// <summary>Catégorie « CMR signée » : celle qui pose le statut livré.</summary>
    public async Task<long> CategorieCmrAsync()
        => await b.AvecConnexionAsync(c => c.ExecuteScalarAsync<long?>(
               "select categorie_document_id from fg.statuts where marque_livre and actif and categorie_document_id is not null order by ordre, id limit 1"))
           ?? throw new ErreurMetier("Aucun statut « livré » n'est lié à un type de document (Paramètres > Statuts) : on ne sait pas comment ranger les CMR.");

    /// <summary>
    /// Retour de test n°38 : lots sortis de tous les plannings mais pas encore livrés, à partir du lendemain de la date
    /// de livraison prévue (J+1), les plus anciens en haut. Affrètements compris, dossiers archivés exclus.
    /// </summary>
    public async Task<IReadOnlyList<LigneAttenteCmr>> AttenteCmrAsync()
    {
        var jours = await b.AvecConnexionAsync(c => c.ExecuteScalarAsync<string?>("select valeur from fg.parametres where cle = 'cmr.jours_alerte'"));
        LigneAttenteCmr.JoursAlerte = int.TryParse(jours, out var j) && j > 0 ? j : 3;
        var lignes = (await b.AvecConnexionAsync(c => c.QueryAsync<LigneAttenteCmr>(
            "select * from fg.v_attente_cmr order by date_livraison, numero"))).AsList();
        // Retour de debug n°26 : chaque groupage avec sa nature, pour le colorer comme dans les plannings.
        var ids = lignes.Select(l => l.DossierId).ToArray();
        var groupages = (await b.AvecConnexionAsync(c => c.QueryAsync<(long DossierId, string Numero, string Nature)>(
            """
            select distinct e.dossier_id, g.numero, g.nature
              from fg.etapes e join fg.groupages g on g.id = e.groupage_id
             where e.dossier_id = any(@ids)
             order by g.numero
            """, new { ids }))).ToLookup(x => x.DossierId);
        // Retour de debug n°32 : anomalie relevée au rangement du scan (signature manquante…).
        var anomalies = (await b.AvecConnexionAsync(c => c.QueryAsync<(long DossierId, string Texte)>(
            "select dossier_id, texte from fg.cmr_anomalies where dossier_id = any(@ids)", new { ids }))).ToDictionary(x => x.DossierId, x => x.Texte);
        foreach (var l in lignes)
        {
            l.GroupagesDetail = groupages[l.DossierId].Select(g => new GroupageColore(g.Numero, g.Nature)).ToList();
            l.AnomalieCmr = anomalies.GetValueOrDefault(l.DossierId);
        }
        return lignes;
    }

    /// <summary>Joint la page (fichier PDF) au dossier comme CMR signée : le dossier passe livré et arrive dans « À facturer ».</summary>
    public async Task<DocumentJoint> JoindreAsync(long dossierId, string fichierPdf, string commentaire = "CMR lue dans un scan")
    {
        // Audit n°7 : le dossier a pu être archivé sur un autre poste depuis la lecture du scan.
        if (await b.AvecConnexionAsync(c => c.ExecuteScalarAsync<bool>("select exists (select 1 from fg.dossiers_archives where dossier_id = @dossierId)", new { dossierId })))
            throw new ErreurMetier("Ce dossier a été archivé entre-temps : la CMR n'y est pas rangée.");
        var doc = await new DepotDocuments(b).JoindreAsync("dossiers", dossierId, fichierPdf, await CategorieCmrAsync(), commentaire);
        await NoterAnomalieAsync(dossierId, null);   // la CMR est rangée : l'ancienne anomalie n'a plus lieu d'être
        return doc;
    }

    /// <summary>Retour de debug n°32 : note (ou efface, texte vide) l'anomalie de CMR d'un lot resté en attente.</summary>
    public Task NoterAnomalieAsync(long dossierId, string? texte)
        => b.AvecConnexionAsync(c => c.ExecuteAsync("select fg.noter_anomalie_cmr(@dossierId, @texte)", new { dossierId, texte = texte ?? "" }));

    /// <summary>Seuil d'encre (pour mille) au-delà duquel une case 22 ou 24 est jugée signée (Paramètres).</summary>
    public async Task<string?> SeuilSignatureAsync()
        => await b.AvecConnexionAsync(c => c.ExecuteScalarAsync<string?>("select valeur from fg.parametres where cle = 'cmr.seuil_signature'"));
}

/// <summary>Un lot en attente de CMR (n°38) : rouge à partir de J+3 après la date de livraison.</summary>
public sealed class LigneAttenteCmr
{
    /// <summary>Nombre de jours après la livraison prévue à partir duquel la ligne passe en rouge.</summary>
    /// <remarks>Réglable dans Paramètres (cmr.jours_alerte) ; relu à chaque chargement de la liste.</remarks>
    public static int JoursAlerte { get; set; } = 3;

    public long DossierId { get; set; }
    public string Numero { get; set; } = "";
    public DateTime? DateEnlevement { get; set; }
    public DateTime? DateLivraison { get; set; }
    public int JoursAttente { get; set; }
    public string? DoCode { get; set; }
    public string? DoNom { get; set; }
    public string? ExpNom { get; set; }
    public string? ExpVille { get; set; }
    public string? DesNom { get; set; }
    public string? DesVille { get; set; }
    public string? RefEnlevement { get; set; }
    public string? RefLivraison { get; set; }
    public decimal Quantite { get; set; }
    public decimal? PoidsKg { get; set; }
    public decimal Ml { get; set; }
    public string? Service { get; set; }
    public string? Groupages { get; set; }
    public IReadOnlyList<GroupageColore> GroupagesDetail { get; set; } = [];
    public string? LivrePar { get; set; }
    /// <summary>Anomalie relevée au rangement du scan (ex. signature absente en case 24).</summary>
    public string? AnomalieCmr { get; set; }
    public bool EnRetard => JoursAttente >= JoursAlerte;
}

/// <summary>Un groupage d'un lot en attente de CMR, à la couleur de sa nature (ramasse, traction, livraison…).</summary>
public sealed record GroupageColore(string Numero, string Nature)
{
    public string Couleur => LignePlanning.CouleurNature(Nature);
    public string Infobulle => Nature switch { "RAMASSE" => "Ramasse", "TRACTION" => "Traction", "LIVRAISON" => "Livraison", "AFFRETEMENT" => "Affrètement", _ => "Distribution" };
}
