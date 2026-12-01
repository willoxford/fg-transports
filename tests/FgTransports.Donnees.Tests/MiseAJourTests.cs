using FgTransports.MiseAJour;

namespace FgTransports.Donnees.Tests;

public class MiseAJourTests : IDisposable
{
    private readonly string _racine = Directory.CreateTempSubdirectory("fgmaj").FullName;
    private string Partage => Path.Combine(_racine, "partage");
    private string Local => Path.Combine(_racine, "local");

    private string Construire(string version, string contenu)
    {
        var d = Path.Combine(_racine, "build_" + version);
        Directory.CreateDirectory(Path.Combine(d, "fr"));
        File.WriteAllText(Path.Combine(d, "FgTransports.Client.exe"), contenu);
        File.WriteAllText(Path.Combine(d, "fr", "ressources.dll"), "res " + version);
        return d;
    }

    [Fact]
    public void Publication_activation_mise_a_jour_et_retour_arriere()
    {
        GestionnaireVersions.Publier(Construire("1.0.0", "v1"), Partage, "1.0.0");
        GestionnaireVersions.Activer(Partage, "1.0.0");

        var r1 = GestionnaireVersions.Preparer(Partage, Local);
        Assert.True(r1.MisAJour);
        Assert.Equal("v1", File.ReadAllText(r1.Programme));
        Assert.False(GestionnaireVersions.Preparer(Partage, Local).MisAJour); // déjà à jour : pas de copie

        GestionnaireVersions.Publier(Construire("1.1.0", "v2"), Partage, "1.1.0");
        var etat = GestionnaireVersions.Activer(Partage, "1.1.0");
        Assert.Equal("1.0.0", etat.Precedente);
        var r2 = GestionnaireVersions.Preparer(Partage, Local);
        Assert.Equal("v2", File.ReadAllText(r2.Programme));
        Assert.Equal(["1.1.0", "1.0.0"], GestionnaireVersions.DernieresVersionsLocales(Local));

        // Retour à la version précédente : les postes reprennent 1.0.0 sans recopie.
        GestionnaireVersions.Activer(Partage, "1.0.0");
        var r3 = GestionnaireVersions.Preparer(Partage, Local);
        Assert.False(r3.MisAJour);
        Assert.Equal("v1", File.ReadAllText(r3.Programme));
    }

    [Fact]
    public void Une_version_publiee_ne_se_remplace_pas()
    {
        GestionnaireVersions.Publier(Construire("1.0.0", "v1"), Partage, "1.0.0");
        Assert.Throws<InvalidOperationException>(() => GestionnaireVersions.Publier(Construire("1.0.0", "autre"), Partage, "1.0.0"));
    }

    [Fact]
    public void Fichier_abime_sur_le_serveur_refuse()
    {
        GestionnaireVersions.Publier(Construire("1.0.0", "v1"), Partage, "1.0.0");
        GestionnaireVersions.Activer(Partage, "1.0.0");
        File.WriteAllText(Path.Combine(Partage, "versions", "1.0.0", "fr", "ressources.dll"), "abîmé");
        Assert.Throws<InvalidDataException>(() => GestionnaireVersions.Preparer(Partage, Local));
        Assert.Empty(GestionnaireVersions.DernieresVersionsLocales(Local)); // rien de partiel n'est gardé
    }

    [Fact]
    public void Serveur_injoignable_lance_la_version_locale()
    {
        GestionnaireVersions.Publier(Construire("1.0.0", "v1"), Partage, "1.0.0");
        GestionnaireVersions.Activer(Partage, "1.0.0");
        GestionnaireVersions.Preparer(Partage, Local);
        var r = GestionnaireVersions.Preparer(Path.Combine(_racine, "absent"), Local);
        Assert.Equal("1.0.0", r.Version);
        Assert.NotNull(r.Avertissement);
    }

    [Fact]
    public void Activer_une_version_non_publiee_refuse()
        => Assert.Throws<InvalidOperationException>(() => GestionnaireVersions.Activer(Partage, "9.9.9"));

    public void Dispose() => Directory.Delete(_racine, true);
}
