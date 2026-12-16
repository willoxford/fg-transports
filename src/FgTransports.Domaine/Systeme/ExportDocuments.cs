using FgTransports.Domaine.Securite;

namespace FgTransports.Domaine.Systeme;

/// <summary>
/// Export des documents d'une période (nouveauté Winfret V.6 n°09) : un sous-dossier par catégorie, chaque fichier
/// préfixé par ce à quoi il est rattaché (n° de dossier, de facture…). Deux fichiers au même nom ne s'écrasent jamais.
/// </summary>
public sealed class ExportDocuments
{
    private readonly HashSet<string> _pris = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Chemin relatif (« CMR signée/D10676628 - cmr.pdf ») unique dans cet export.</summary>
    public string Chemin(string? categorie, string? rattachement, string? nomFichier)
    {
        var dossier = Morceau(string.IsNullOrWhiteSpace(categorie) ? "Sans catégorie" : categorie);
        var nom = FichiersJoints.NomSur(nomFichier);
        if (!string.IsNullOrWhiteSpace(rattachement)) nom = FichiersJoints.NomSur(Morceau(rattachement) + " - " + nom);
        var extension = Path.GetExtension(nom);
        var base_ = nom[..^extension.Length];
        var chemin = $"{dossier}/{nom}";
        for (var i = 2; !_pris.Add(chemin); i++) chemin = $"{dossier}/{base_} ({i}){extension}";
        return chemin;
    }

    /// <summary>Un texte (catégorie, n° de facture « F/2026:12 ») devenu un seul morceau de nom de fichier.</summary>
    public static string Morceau(string texte) => FichiersJoints.NomSur(texte.Replace('/', '_').Replace('\\', '_'));
}
