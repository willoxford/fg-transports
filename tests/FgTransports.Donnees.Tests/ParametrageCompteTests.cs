using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

/// <summary>Paramétrage de la première connexion (version 1.37.0, migration 0043).</summary>
[Collection("base")]
public class ParametrageCompteTests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    [Fact]
    public async Task Propose_aux_comptes_hors_admin_jusqu_a_l_enregistrement_et_l_admin_peut_le_faire_revenir()
    {
        await using var admin = await bdd.ConnecterAsync("admin");
        await using var jordan = await bdd.ConnecterAsync("exploit");
        var sa = new DepotSysteme(admin);
        var sj = new DepotSysteme(jordan);
        var id = jordan.Session.UtilisateurId;
        await sa.ReinitialiserParametrageAsync(id);

        Assert.False(await sa.ParametrageAFaireAsync());   // un administrateur ne le voit jamais
        Assert.True(await sj.ParametrageAFaireAsync());

        var m = await sj.MonCompteAsync();
        Assert.Equal("EXPLOIT", m.Login.ToUpperInvariant());
        await sj.EnregistrerMonCompteAsync(new MonCompte { Nom = m.Nom, Prenom = m.Prenom, Telephone = " 06 12 34 56 78 ", Email = "jordan@exemple.fr" });
        Assert.False(await sj.ParametrageAFaireAsync());
        var apres = await sj.MonCompteAsync();
        Assert.Equal("06 12 34 56 78", apres.Telephone);
        Assert.Equal("jordan@exemple.fr", apres.Email);

        // Un utilisateur sans le droit de gérer les comptes ne peut pas le faire revenir pour un autre.
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => sj.ReinitialiserParametrageAsync(admin.Session.UtilisateurId));
        Assert.Contains("droit", ex.Message);

        await sa.ReinitialiserParametrageAsync(id);
        Assert.True(await sj.ParametrageAFaireAsync());
        Assert.Contains("administrateur",
            Valeur<string>("select string_agg(resume, ' | ') from fg.journal where objet_type = 'utilisateurs' and objet_id = @id and operation = 'PARAMETRAGE'", new { id }));
    }

    [Fact]
    public async Task Nom_obligatoire_et_email_verifie()
    {
        await using var jordan = await bdd.ConnecterAsync("exploit");
        var sj = new DepotSysteme(jordan);
        var m = await sj.MonCompteAsync();
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => sj.EnregistrerMonCompteAsync(new MonCompte { Nom = "  " }));
        Assert.Contains("nom est obligatoire", ex.Message);
        ex = await Assert.ThrowsAnyAsync<Exception>(() => sj.EnregistrerMonCompteAsync(new MonCompte { Nom = m.Nom, Email = "pas-un-mail" }));
        Assert.Contains("n'est pas valable", ex.Message);
        Assert.Equal(m.Nom, (await sj.MonCompteAsync()).Nom);
    }
}
