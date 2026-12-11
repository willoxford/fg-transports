using FgTransports.MiseAJour;
using FgTransports.Poste;

namespace FgTransports.Donnees.Tests;

/// <summary>
/// Publication d'une mise à jour sur le serveur depuis le PC de l'administrateur (lot 9) :
/// refusée si quelqu'un travaille, puis obligatoire pour tous les postes.
/// Chaque test a sa propre base (la version minimale relevée ne doit pas gêner les autres tests).
/// </summary>
[Collection("base reprise")]   // seule à la fois : créer une base en parallèle gêne les autres
public class PublicationServeurTests : IAsyncLifetime
{
    private readonly BaseDeTest _bdd = new();
    private readonly string _racine = Path.Combine(Path.GetTempPath(), "fgpub_" + Guid.NewGuid().ToString("N")[..8]);
    private string Partage => Path.Combine(_racine, "partage");
    private string Logiciel => Path.Combine(_racine, "logiciel");
    private int _sauvegardes;

    public async Task InitializeAsync()
    {
        await _bdd.InitializeAsync();
        Directory.CreateDirectory(Logiciel);
        File.WriteAllText(Path.Combine(Logiciel, "FgTransports.Client.exe"), "programme");
        GestionnaireVersions.Publier(Logiciel, Partage, "1.0.0");
        GestionnaireVersions.Activer(Partage, "1.0.0");
    }

    public async Task DisposeAsync()
    {
        await _bdd.DisposeAsync();
        try { Directory.Delete(_racine, true); } catch { }
    }

    private Task<string> Sauvegarder(CancellationToken _)
    {
        _sauvegardes++;
        return Task.FromResult("avant-mise-a-jour.dump");
    }

    [Fact]
    public async Task Refusee_si_quelqu_un_travaille_puis_obligatoire_pour_tous_les_postes()
    {
        var pub = new PublicationServeur(_bdd.ChaineAdmin, Partage);
        await using (var jordan = await _bdd.ConnecterAsync("exploit"))
        {
            var ex = await Assert.ThrowsAsync<PersonnesConnecteesException>(() => pub.PublierAsync(Logiciel, "1.1.0", false, Sauvegarder));
            Assert.Contains("Jordan Exploit", ex.Message);
            Assert.Contains("le soir", ex.Message);
            Assert.Equal(0, _sauvegardes);
            Assert.Equal("1.0.0", GestionnaireVersions.LireEtat(Partage)!.Actuelle);
            Assert.DoesNotContain("1.1.0", GestionnaireVersions.VersionsPubliees(Partage));
        }

        // Le soir : plus personne. La publication passe, avec une sauvegarde avant.
        Assert.Empty(await pub.PersonnesConnecteesAsync());
        var message = await pub.PublierAsync(Logiciel, "1.1.0", false, Sauvegarder);
        Assert.Contains("avant-mise-a-jour.dump", message);
        Assert.Equal(1, _sauvegardes);
        var etat = GestionnaireVersions.LireEtat(Partage)!;
        Assert.Equal("1.1.0", etat.Actuelle);
        Assert.Equal("1.0.0", etat.Precedente);

        // Le matin : un poste resté en 1.0.0 ne peut plus se connecter ; une fois à jour, si.
        var refus = await Assert.ThrowsAsync<VersionTropAncienneException>(() => _bdd.ConnecterAsync("exploit", "1.0.0"));
        Assert.Equal("1.1.0", refus.VersionMinimale);
        await using var ajour = await _bdd.ConnecterAsync("exploit", "1.1.0");
        await Assert.ThrowsAsync<InvalidOperationException>(() => pub.PublierAsync(Logiciel, "1.1.0", true, Sauvegarder));
    }

    [Fact]
    public async Task Publiee_malgre_les_connectes_si_l_administrateur_le_confirme()
    {
        var pub = new PublicationServeur(_bdd.ChaineAdmin, Partage);
        await using var jordan = await _bdd.ConnecterAsync("exploit");
        await pub.PublierAsync(Logiciel, "1.2.0", true, Sauvegarder);
        Assert.Equal("1.2.0", GestionnaireVersions.LireEtat(Partage)!.Actuelle);
        // Le poste resté ouvert est déconnecté : il devra se mettre à jour.
        Assert.False(await jordan.SignalerPresenceAsync());
    }
}
