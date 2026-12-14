using FgTransports.Domaine.Systeme;

namespace FgTransports.Donnees.Tests;

/// <summary>1.30.0 — onglets affichés par type de compte (migration 0035).</summary>
[Collection("base")]
public class OngletsTests(BaseDeTest bdd)
{
    private static readonly string[] Tous =
        ["DOSSIERS", "GROUPAGES", "PLANNINGS", "A_FACTURER", "ATTENTE_CMR", "SUIVI_FACTURES", "REGLEMENTS", "FOURNISSEURS", "PALETTES",
         "GASOIL", "STATISTIQUES", "TIERS", "PARAMETRES", "JOURNAL"];

    [Fact]
    public async Task L_administrateur_voit_tous_les_onglets_les_autres_ceux_coches_pour_leur_type()
    {
        await using var admin = await bdd.ConnecterAsync("admin");
        Assert.All(Tous, code => Assert.True(OngletsPermanents.Affiche(code, admin.Session.Droits.A), code));

        await using var compta = await bdd.ConnecterAsync("compta");
        var d = compta.Session.Droits;
        Assert.True(OngletsPermanents.Affiche("DOSSIERS", d.A));
        Assert.True(OngletsPermanents.Affiche("A_FACTURER", d.A));
        Assert.True(OngletsPermanents.Affiche("ATTENTE_CMR", d.A));   // 1.33.0 : à côté de « À facturer »
        Assert.False(OngletsPermanents.Affiche("GROUPAGES", d.A));
        Assert.False(OngletsPermanents.Affiche("PARAMETRES", d.A));

        // Chaque onglet existe comme droit réglable dans « Droits par type de compte ».
        var codes = await admin.AvecConnexionAsync(c => Dapper.SqlMapper.QueryAsync<string>(c, "select code from fg.droits where ecran = 'Onglets'"));
        Assert.Equal(Tous.Select(OngletsPermanents.Droit).Order(), codes.Order());
    }
}
