namespace FgTransports.Documents;

public enum Alignement { Gauche, Centre, Droite }

/// <summary>Police : « Sans » (équivalent Arial) ou « Mono » (équivalent Courier).</summary>
public sealed record Police(double Taille = 9, bool Gras = false, bool Italique = false, string Famille = "Sans")
{
    public static Police Sans(double t, bool gras = false, bool italique = false) => new(t, gras, italique);
    public static Police Mono(double t, bool gras = false) => new(t, gras, false, "Mono");
}

/// <summary>
/// Dessin d'un document, en millimètres depuis le coin haut-gauche de la page.
/// Le même gabarit sert à produire le PDF et à imprimer directement.
/// </summary>
public interface ITraceur
{
    void NouvellePage(double largeurMm, double hauteurMm);
    void Texte(double x, double y, double l, double h, string? texte, Police police, Alignement alignement = Alignement.Gauche, string? couleur = null);
    void Cadre(double x, double y, double l, double h, double epaisseur = 0.25, string? remplissage = null, string? trait = "#000000");
    void Ligne(double x1, double y1, double x2, double y2, double epaisseur = 0.25);
    void Image(double x, double y, double l, double h, byte[] image);
    /// <summary>Code-barres Code 128.</summary>
    void CodeBarres(double x, double y, double l, double h, string valeur);
}

/// <summary>Un document à produire (CMR, manifeste…), qui sait se dessiner.</summary>
public interface IGabarit
{
    string Titre { get; }
    void Dessiner(ITraceur t);
}

/// <summary>Plusieurs documents à la suite dans un même fichier (ex. les CMR de tout un groupage).</summary>
public sealed class Recueil(string titre, IEnumerable<IGabarit> documents) : IGabarit
{
    public string Titre => titre;
    public void Dessiner(ITraceur t) { foreach (var d in documents) d.Dessiner(t); }
}
