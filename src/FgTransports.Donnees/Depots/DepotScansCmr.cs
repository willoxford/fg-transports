using Dapper;

namespace FgTransports.Donnees.Depots;

/// <summary>Dossier trouvé pour une page de CMR scannée.</summary>
public sealed record DossierPourCmr(long Id, string Numero, string? Client, string? Statut, bool DejaUneCmr, bool Facture);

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
                   d.facture_le is not null as facture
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

    /// <summary>Joint la page (fichier PDF) au dossier comme CMR signée : le dossier passe livré et arrive dans « À facturer ».</summary>
    public async Task<DocumentJoint> JoindreAsync(long dossierId, string fichierPdf)
        => await new DepotDocuments(b).JoindreAsync("dossiers", dossierId, fichierPdf, await CategorieCmrAsync(), "CMR lue dans un scan");
}
