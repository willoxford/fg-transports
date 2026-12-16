using System.IO.Compression;
using System.Text.Json;
using Dapper;
using FgTransports.Domaine.Systeme;

namespace FgTransports.Donnees.Depots;

/// <summary>Catégorie proposée à l'export (une case à cocher).</summary>
public sealed class CategorieExport
{
    public long? Id { get; set; }
    public string Libelle { get; set; } = "";
    public bool Coche { get; set; }
}

/// <summary>Un document à exporter.</summary>
public sealed class DocumentAExporter
{
    public long Id { get; set; }
    public string ObjetType { get; set; } = "";
    public long ObjetId { get; set; }
    public long? CategorieId { get; set; }
    public string? Categorie { get; set; }
    public string? Rattachement { get; set; }
    public string NomFichier { get; set; } = "";
    public string CheminRelatif { get; set; } = "";
    public string EmpreinteSha256 { get; set; } = "";
    public long TailleOctets { get; set; }
}

public sealed record DemandeExport(DateTime Du, DateTime Au, bool SurDateDuDossier, IReadOnlyCollection<long?> Categories, bool FacturesClients);

public sealed record BilanExport(int Fichiers, int Manquants, string Destination);

/// <summary>
/// Nouveauté Winfret V.6 n°09 : exporter d'un coup les documents d'une période (CMR signées pour un contrôle DREAL,
/// factures fournisseurs pour le comptable…). Droit « documents.exporter », chaque export est noté au journal.
/// </summary>
public sealed class DepotExportDocuments(Base b)
{
    public Task<IReadOnlyList<CategorieExport>> CategoriesAsync()
        => b.AvecConnexionAsync(async c =>
        {
            var l = (await c.QueryAsync<CategorieExport>("select id, libelle from fg.categories_documents where actif order by ordre, libelle")).AsList();
            if (await c.ExecuteScalarAsync<bool>("select exists (select 1 from fg.documents where categorie_id is null)"))
                l.Add(new CategorieExport { Id = null, Libelle = "Sans catégorie" });
            return (IReadOnlyList<CategorieExport>)l;
        });

    /// <summary>
    /// Documents de la période. Sur « date du dossier » : date de livraison du dossier (sinon d'enlèvement), date de la
    /// facture fournisseur ; les autres documents gardent leur date d'ajout.
    /// </summary>
    public Task<IReadOnlyList<DocumentAExporter>> DocumentsAsync(DemandeExport d)
    {
        var ids = d.Categories.Where(x => x is not null).Select(x => x!.Value).ToArray();
        var sansCategorie = d.Categories.Any(x => x is null);
        return b.AvecConnexionAsync(async c => (IReadOnlyList<DocumentAExporter>)(await c.QueryAsync<DocumentAExporter>(
            """
            select x.id, x.objet_type, x.objet_id, x.categorie_id, k.libelle as categorie, x.nom_fichier, x.chemin_relatif,
                   x.empreinte_sha256, x.taille_octets,
                   case x.objet_type when 'dossiers' then dd.numero when 'groupages' then g.numero when 'tiers' then t.code
                        when 'factures_fournisseurs' then concat_ws(' ', st.code, ff.numero) else x.objet_type || ' ' || x.objet_id end as rattachement
              from fg.documents x
              left join fg.categories_documents k on k.id = x.categorie_id
              left join fg.dossiers dd on x.objet_type = 'dossiers' and dd.id = x.objet_id
              left join fg.groupages g on x.objet_type = 'groupages' and g.id = x.objet_id
              left join fg.tiers t on x.objet_type = 'tiers' and t.id = x.objet_id
              left join fg.factures_fournisseurs ff on x.objet_type = 'factures_fournisseurs' and ff.id = x.objet_id
              left join fg.tiers st on st.id = ff.tiers_id
             where (x.categorie_id = any(@ids) or (@sansCategorie and x.categorie_id is null))
               and (case when @surDossier and x.objet_type = 'dossiers' then coalesce(dd.date_livraison, dd.date_enlevement, x.cree_le::date)
                         when @surDossier and x.objet_type = 'factures_fournisseurs' then ff.date_facture
                         else (x.cree_le at time zone 'Europe/Paris')::date end) between @du and @au
             order by k.libelle nulls last, rattachement, x.id
            """, new { ids, sansCategorie, surDossier = d.SurDateDuDossier, du = d.Du.Date, au = d.Au.Date })).AsList());
    }

    public Task<IReadOnlyList<(long Id, string Numero, string Nature)>> FacturesClientsAsync(DemandeExport d)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<(long, string, string)>)(await c.QueryAsync<(long, string, string)>(
            "select id, numero, nature from fg.factures where date_facture between @du and @au order by numero",
            new { du = d.Du.Date, au = d.Au.Date })).AsList());

    /// <summary>
    /// Copie les documents dans <paramref name="destination"/> (un sous-dossier par catégorie), ou dans un fichier ZIP si
    /// la destination se termine par « .zip ». Un fichier manquant ou altéré sur le serveur n'arrête pas l'export : il est
    /// compté et listé dans « LISEZ-MOI.txt ».
    /// </summary>
    public async Task<BilanExport> ExporterAsync(DemandeExport d, string destination, IProgress<int>? progression = null, CancellationToken annulation = default)
    {
        var docs = d.Categories.Count > 0 ? await DocumentsAsync(d) : [];
        var factures = d.FacturesClients ? await FacturesClientsAsync(d) : [];
        if (docs.Count + factures.Count == 0) throw new ErreurMetier("Aucun document sur cette période pour ce choix.");
        await b.AvecConnexionAsync(c => c.ExecuteAsync("select fg.noter_export_documents(@du::date, @au::date, @n, @details::jsonb)",
            new
            {
                du = d.Du.Date,
                au = d.Au.Date,
                n = docs.Count + factures.Count,
                details = JsonSerializer.Serialize(new { documents = docs.Count, factures = factures.Count, d.SurDateDuDossier, categories = docs.Select(x => x.Categorie ?? "Sans catégorie").Distinct() })
            }));

        var zip = destination.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
        var dossier = zip ? Path.Combine(Path.GetTempPath(), "FgExport-" + Guid.NewGuid().ToString("N")) : destination;
        Directory.CreateDirectory(dossier);
        var noms = new ExportDocuments();
        var manquants = new List<string>();
        var depot = new DepotDocuments(b);
        var fait = 0;
        try
        {
            foreach (var x in docs)
            {
                annulation.ThrowIfCancellationRequested();
                var rel = noms.Chemin(x.Categorie, x.Rattachement, x.NomFichier);
                try
                {
                    var source = await depot.CheminAsync(new DocumentJoint { NomFichier = x.NomFichier, CheminRelatif = x.CheminRelatif, EmpreinteSha256 = x.EmpreinteSha256 });
                    var cible = Path.Combine(dossier, rel.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(cible)!);
                    File.Copy(source, cible, overwrite: false);
                }
                catch (ErreurMetier e) { manquants.Add($"{rel} : {e.Message}"); }
                // Audit n°7 : un fichier verrouillé, un partage coupé… n'arrêtent pas l'export, ils sont listés.
                catch (IOException e) { manquants.Add($"{rel} : {e.Message}"); }
                catch (UnauthorizedAccessException e) { manquants.Add($"{rel} : accès refusé ({e.Message})"); }
                progression?.Report(++fait);
            }
            var facturation = new DepotFacturation(b);
            foreach (var (id, numero, nature) in factures)
            {
                annulation.ThrowIfCancellationRequested();
                var rel = noms.Chemin(nature == "AVOIR" ? "Avoirs clients" : "Factures clients", null, ExportDocuments.Morceau(numero) + ".pdf");
                var cible = Path.Combine(dossier, rel.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(cible)!);
                await File.WriteAllBytesAsync(cible, await facturation.PdfAsync(id), annulation);
                progression?.Report(++fait);
            }
            if (manquants.Count > 0)
                await File.WriteAllLinesAsync(Path.Combine(dossier, "LISEZ-MOI.txt"),
                    ["Documents non exportés (introuvables, altérés ou illisibles sur le serveur) :", "", .. manquants], annulation);
            if (zip)
            {
                // Le nouveau ZIP est fabriqué à côté, puis remplace l'ancien : un échec ne fait pas perdre l'ancien.
                var provisoire = destination + ".en-cours";
                if (File.Exists(provisoire)) File.Delete(provisoire);
                ZipFile.CreateFromDirectory(dossier, provisoire);
                File.Move(provisoire, destination, overwrite: true);
            }
        }
        finally
        {
            if (zip) try { Directory.Delete(dossier, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        return new BilanExport(docs.Count + factures.Count - manquants.Count, manquants.Count, destination);
    }
}
