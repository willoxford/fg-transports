using FgTransports.Domaine.Dossiers;
using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

/// <summary>Tiers bloqués (version 1.41.0, migration 0047) : droit Compta / Secrétariat, refus dans les dossiers.</summary>
[Collection("base")]
public class TiersBloquesTests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    [Fact]
    public async Task Seules_la_compta_et_le_secretariat_bloquent_un_tiers()
    {
        await using var exploit = await bdd.ConnecterAsync("exploit");
        await using var compta = await bdd.ConnecterAsync("compta");
        var id = await Tiers(exploit, "TBQ" + Hasard());

        var fiche = (await new DepotTiers(exploit).LireAsync(id))!;
        fiche.Bloque = true;
        fiche.MotifBlocage = "Impayés";
        var ex = await Assert.ThrowsAsync<ErreurMetier>(() => new DepotTiers(exploit).ModifierAsync(fiche));
        Assert.Contains("Compta et le Secrétariat", ex.Message);

        fiche = (await new DepotTiers(compta).LireAsync(id))!;
        fiche.Bloque = true;
        fiche.MotifBlocage = "Impayés";
        await new DepotTiers(compta).ModifierAsync(fiche);
        Assert.True(Valeur<bool>("select bloque from fg.tiers where id = @id", new { id }));

        // L'exploitation peut toujours modifier le reste de la fiche d'un tiers bloqué.
        fiche = (await new DepotTiers(exploit).LireAsync(id))!;
        fiche.Telephone = "05 56 00 00 00";
        await new DepotTiers(exploit).ModifierAsync(fiche);
        Assert.True(Valeur<bool>("select bloque from fg.tiers where id = @id", new { id }));
    }

    [Fact]
    public async Task Un_tiers_bloque_ne_peut_pas_etre_pris_dans_un_dossier()
    {
        await using var exploit = await bdd.ConnecterAsync("exploit");
        await using var compta = await bdd.ConnecterAsync("compta");
        var client = await Tiers(exploit, "TBD" + Hasard());
        var bloque = await Tiers(exploit, "TBB" + Hasard());
        var dejaLa = await Livre(exploit, client, 80);   // dossier enregistré avant le blocage
        Executer("update fg.tiers set bloque = true, motif_blocage = 'Compte bloqué' where id in (@bloque, @client)", new { bloque, client });

        // Nouveau dossier : donneur d'ordre bloqué refusé, avec le motif.
        var d = await exploit.Dossiers().NouveauAsync();
        d.DonneurOrdreId = bloque;
        d.ExpediteurId = await Tiers(exploit, "AN2EXP33");
        d.DestinataireId = await Tiers(exploit, "AN2DES47");
        d.SensId = await Id(exploit, "select id from fg.sens where code = 'BORD_LIV'");
        d.ServiceId = await Id(exploit, "select id from fg.services where code = 'REGIONAL'");
        d.DateEnlevement = DateTime.Today;
        d.Quantite = 1;
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => new DepotDossiers(exploit).CreerAsync(d));
        Assert.Contains("est bloqué", ex.Message);
        Assert.Contains("Compte bloqué", ex.Message);

        // Bloqué en destinataire d'un dossier existant : refusé aussi.
        var ex2 = await Assert.ThrowsAnyAsync<Exception>(() => exploit.AvecConnexionAsync(c =>
            Dapper.SqlMapper.ExecuteAsync(c, "update fg.dossiers set destinataire_id = @bloque where id = @id", new { bloque, id = dejaLa.Id })));
        Assert.Contains("est bloqué", ex2.Message);

        // Le dossier qui avait déjà ce client reste modifiable (on ne change pas le tiers).
        Executer("update fg.dossiers set ref_livraison = 'REF2' where id = @id", new { id = dejaLa.Id });
        await exploit.AvecConnexionAsync(c =>
            Dapper.SqlMapper.ExecuteAsync(c, "update fg.dossiers set ref_enlevement = 'CMD2' where id = @id", new { id = dejaLa.Id }));

        // Débloqué par la Compta : de nouveau utilisable.
        var fiche = (await new DepotTiers(compta).LireAsync(bloque))!;
        fiche.Bloque = false;
        fiche.MotifBlocage = null;
        await new DepotTiers(compta).ModifierAsync(fiche);
        d.Id = 0;
        await new DepotDossiers(exploit).CreerAsync(d);
        Assert.True(d.Id > 0);
    }

    [Fact]
    public async Task La_recherche_dit_qu_un_tiers_est_bloque_et_pourquoi()
    {
        await using var exploit = await bdd.ConnecterAsync("exploit");
        var code = "TBR" + Hasard();
        var id = await Tiers(exploit, code);
        Executer("update fg.tiers set bloque = true, motif_blocage = 'Pas d''échange palettes' where id = @id", new { id });
        var t = (await new DepotTiers(exploit).RechercherAsync(code)).Single(x => x.Id == id);
        Assert.True(t.Bloque);
        Assert.Equal("Pas d'échange palettes", t.MotifBlocage);
    }
}
