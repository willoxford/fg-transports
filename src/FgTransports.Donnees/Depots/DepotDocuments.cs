using System.Security.Cryptography;
using Dapper;
using FgTransports.Domaine.Securite;

namespace FgTransports.Donnees.Depots;

public sealed class DocumentJoint
{
    public long Id { get; set; }
    public int Version { get; set; }
    public string ObjetType { get; set; } = "";
    public long ObjetId { get; set; }
    public long? CategorieId { get; set; }
    public string? CategorieLibelle { get; set; }
    public string NomFichier { get; set; } = "";
    public string? TypeMime { get; set; }
    public long TailleOctets { get; set; }
    public string EmpreinteSha256 { get; set; } = "";
    public string CheminRelatif { get; set; } = "";
    public string? Commentaire { get; set; }
    public DateTime CreeLe { get; set; }
    public string? CreeParLogin { get; set; }
    public DateTime CreeLeLocal => CreeLe.ToLocalTime();
}

/// <summary>
/// Documents joints (commande du client, CMR signée, documents d'un tiers…).
/// Le fichier est copié dans le dossier partagé du serveur, rangé par année et par mois ;
/// la base garde sa description et son empreinte (pour vérifier qu'il n'a pas été altéré).
/// </summary>
public sealed class DepotDocuments(Base b)
{
    private static readonly Dictionary<string, string> Mimes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf",
        [".doc"] = "application/msword",
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        [".xls"] = "application/vnd.ms-excel",
        [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        [".msg"] = "application/vnd.ms-outlook",
        [".eml"] = "message/rfc822",
        [".txt"] = "text/plain",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".tif"] = "image/tiff",
        [".tiff"] = "image/tiff",
    };

    private async Task<string> DossierRacineAsync()
    {
        var racine = await b.AvecConnexionAsync(c => c.ExecuteScalarAsync<string?>("select valeur from fg.parametres where cle = 'documents.dossier'"));
        if (string.IsNullOrWhiteSpace(racine)) racine = b.Parametres.DossierDocuments;
        if (string.IsNullOrWhiteSpace(racine))
            throw new ErreurMetier("Le dossier des documents n'est pas réglé. L'administrateur doit l'indiquer dans Paramètres > Paramètres divers.");
        return racine;
    }

    public Task<IReadOnlyList<DocumentJoint>> ListerAsync(string objetType, long objetId)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<DocumentJoint>)(await c.QueryAsync<DocumentJoint>(
            """
            select d.*, k.libelle as categorie_libelle, u.login as cree_par_login
              from fg.documents d
              left join fg.categories_documents k on k.id = d.categorie_id
              left join fg.utilisateurs u on u.id = d.cree_par
             where d.objet_type = @objetType and d.objet_id = @objetId
             order by d.id
            """, new { objetType, objetId })).AsList());

    /// <summary>Copie le fichier sur le serveur et l'enregistre. Si l'enregistrement échoue, la copie est retirée.</summary>
    public async Task<DocumentJoint> JoindreAsync(string objetType, long objetId, string cheminSource, long? categorieId, string? commentaire = null)
    {
        var info = new FileInfo(cheminSource);
        if (!info.Exists) throw new ErreurMetier($"Fichier introuvable : {cheminSource}");
        if (FichiersJoints.EstExecutable(info.Name))
            throw new ErreurMetier($"« {info.Name} » est un programme : par sécurité, on ne joint pas ce type de fichier. " +
                                   "Joignez plutôt un PDF, une image, un document Word ou Excel, ou un mail.");
        var racine = await DossierRacineAsync();
        var maintenant = DateTime.Now;
        var relatif = Path.Combine(maintenant.ToString("yyyy"), maintenant.ToString("MM"), $"{Guid.NewGuid():N}{info.Extension.ToLowerInvariant()}");
        var destination = Path.Combine(racine, relatif);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);

        string empreinte;
        await using (var src = File.OpenRead(cheminSource))
        await using (var dst = new FileStream(destination, FileMode.CreateNew, FileAccess.Write))
        {
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var tampon = new byte[81920];
            int lus;
            while ((lus = await src.ReadAsync(tampon)) > 0)
            {
                sha.AppendData(tampon, 0, lus);
                await dst.WriteAsync(tampon.AsMemory(0, lus));
            }
            empreinte = Convert.ToHexString(sha.GetHashAndReset());
        }

        var doc = new DocumentJoint
        {
            ObjetType = objetType,
            ObjetId = objetId,
            CategorieId = categorieId,
            NomFichier = info.Name,
            TypeMime = Mimes.GetValueOrDefault(info.Extension),
            TailleOctets = info.Length,
            EmpreinteSha256 = empreinte,
            CheminRelatif = relatif.Replace('\\', '/'),
            Commentaire = commentaire,
        };
        try
        {
            (doc.Id, doc.Version) = await b.AvecConnexionAsync(c => c.QuerySingleAsync<(long, int)>(
                """
                insert into fg.documents (objet_type, objet_id, categorie_id, nom_fichier, type_mime, taille_octets, empreinte_sha256, chemin_relatif, commentaire)
                values (@ObjetType, @ObjetId, @CategorieId, @NomFichier, @TypeMime, @TailleOctets, @EmpreinteSha256, @CheminRelatif, @Commentaire)
                returning id, version
                """, doc));
        }
        catch
        {
            try { File.Delete(destination); } catch { }
            throw;
        }
        return doc;
    }

    /// <summary>Chemin complet du fichier sur le serveur, après vérification de son empreinte.</summary>
    public async Task<string> CheminAsync(DocumentJoint d, bool verifier = true)
    {
        var chemin = FichiersJoints.CheminDansRacine(await DossierRacineAsync(), d.CheminRelatif)
                     ?? throw new ErreurMetier($"Le fichier « {d.NomFichier} » n'est pas rangé dans le dossier des documents : il ne sera pas ouvert.");
        if (!File.Exists(chemin)) throw new ErreurMetier($"Le fichier « {d.NomFichier} » est introuvable sur le serveur.");
        if (verifier)
        {
            await using var f = File.OpenRead(chemin);
            var h = Convert.ToHexString(await SHA256.HashDataAsync(f));
            if (h != d.EmpreinteSha256) throw new ErreurMetier($"Le fichier « {d.NomFichier} » a été altéré sur le serveur.");
        }
        return chemin;
    }

    /// <summary>
    /// Copie locale, en lecture seule, du document à ouvrir (le document conservé sur le serveur ne peut pas être modifié
    /// par mégarde). Refuse d'ouvrir un programme.
    /// </summary>
    public async Task<string> CopieAOuvrirAsync(DocumentJoint d)
    {
        var nom = FichiersJoints.NomSur(d.NomFichier);
        if (FichiersJoints.EstExecutable(nom) || FichiersJoints.EstExecutable(d.CheminRelatif))
            throw new ErreurMetier($"« {nom} » est un programme : par sécurité, il ne sera pas ouvert.");
        var source = await CheminAsync(d);
        var dossier = Path.Combine(Path.GetTempPath(), "FgTransports", "doc" + d.Id);
        Directory.CreateDirectory(dossier);
        var copie = Path.Combine(dossier, nom);
        if (File.Exists(copie)) File.SetAttributes(copie, FileAttributes.Normal);
        File.Copy(source, copie, overwrite: true);
        // Un document Office s'ouvre en « mode protégé » (macros bloquées), comme s'il venait d'internet (SEC-024).
        if (OperatingSystem.IsWindows() && FichiersJoints.OuvrirEnModeProtege(nom))
            try { File.WriteAllText(copie + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n"); } catch { /* disque non NTFS */ }
        File.SetAttributes(copie, FileAttributes.ReadOnly);
        return copie;
    }

    /// <summary>Retire le document de la fiche. Le fichier reste sur le serveur (il peut servir de preuve).</summary>
    public async Task RetirerAsync(DocumentJoint d)
    {
        var n = await b.AvecConnexionAsync(c => c.ExecuteAsync("delete from fg.documents where id = @Id and version = @Version", d));
        if (n == 0) throw new ConflitModificationException("Ce document", null, null);
    }
}
