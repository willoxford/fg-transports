using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

/// <summary>Retour de debug n°33 (migration 0057) : palettes Europe lues sur les CMR scannées, et lots à vérifier.</summary>
[Collection("base")]
public class PalettesCmrScanneesTests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];

    [Fact]
    public async Task Lecture_sure_cree_la_grille_puis_jamais_d_ecrasement()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var d = await Livre(e, await Tiers(e, "PCMR" + Hasard()), 100);
        var p = new DepotPalettes(e);

        Assert.Equal("ENREGISTRE", await p.DepuisCmrAsync(d.Id, [26, 0, 26, 0], true, null, Png));
        var m = (await p.DuDossierAsync(d.Id))!;
        Assert.Equal((26, 0, 26, 0), (m.Chargees, m.Rendues, m.Livrees, m.Recues));
        Assert.Equal("Lu sur la CMR scannée", m.Commentaire);
        Assert.Equal([26, null, 26, null], await p.ImprimeesAsync(d.Id));

        // Même CMR rangée une seconde fois : rien ne change.
        Assert.Equal("IDENTIQUE", await p.DepuisCmrAsync(d.Id, [26, 0, 26, 0], true, null, Png));
        // Lecture différente de la grille déjà saisie : la grille n'est pas touchée, le lot est à vérifier.
        Assert.Equal("A_VERIFIER", await p.DepuisCmrAsync(d.Id, [26, 4, 26, 0], true, null, Png));
        Assert.Equal(0, (await p.DuDossierAsync(d.Id))!.Rendues);
        var a = (await p.AVerifierAsync()).Single(x => x.DossierId == d.Id);
        Assert.Contains("grille déjà saisie", a.Doute);
        Assert.Equal(m.Version, a.VersionGrille);
        Assert.Equal(4, a.Rendues);
    }

    [Fact]
    public async Task Rien_a_faire_sans_palettes_hors_consignees()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var d = await Livre(e, await Tiers(e, "PCMR" + Hasard()), 100);
        var p = new DepotPalettes(e);
        Assert.Equal([null, null, null, null], await p.ImprimeesAsync(d.Id));
        Assert.Equal("RIEN", await p.DepuisCmrAsync(d.Id, [0, 0, 0, 0], true, null, Png));
        Assert.Equal("RIEN", await p.DepuisCmrAsync(d.Id, null, false, null, null));   // CMR d'un autre modèle
        Assert.Null(await p.DuDossierAsync(d.Id));
        Assert.DoesNotContain(await p.AVerifierAsync(), x => x.DossierId == d.Id);
    }

    [Fact]
    public async Task Consignees_cmr_d_un_autre_modele_est_a_verifier()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var d = await Livre(e, await Tiers(e, "PCMR" + Hasard()), 100);
        Executer("update fg.dossiers set palettes_consignees = true, palettes_nombre = 12 where id = @id", new { id = d.Id });
        var p = new DepotPalettes(e);
        Assert.Equal([12, null, 12, null], await p.ImprimeesAsync(d.Id));
        Assert.Equal("A_VERIFIER", await p.DepuisCmrAsync(d.Id, null, false, null, null));
        var a = (await p.AVerifierAsync()).Single(x => x.DossierId == d.Id);
        Assert.Contains("autre modèle", a.Doute);
        Assert.Null(a.Image);
        Assert.Null(a.VersionGrille);
    }

    [Fact]
    public async Task Doute_verifie_a_la_main_par_lot()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        var d = await Livre(e, await Tiers(e, "PCMR" + Hasard()), 100);
        var p = new DepotPalettes(e);
        Assert.Equal("A_VERIFIER", await p.DepuisCmrAsync(d.Id, [26, null, 26, 0], false, "Rendues : rature ou signe illisible", Png));
        Assert.Null(await p.DuDossierAsync(d.Id));
        var a = (await p.AVerifierAsync()).Single(x => x.DossierId == d.Id);
        Assert.Equal(Png, a.Image);
        Assert.Null(a.Rendues);
        Assert.Equal(d.Numero, a.Numero);

        // L'exploitation range les CMR mais ne saisit pas les palettes (droit « palettes.saisir »).
        await Assert.ThrowsAsync<DroitManquantException>(() => p.ValiderAVerifierAsync(a, 26, 3, 26, 0));

        await using var c = await bdd.ConnecterAsync("compta");
        var pc = new DepotPalettes(c);
        await Assert.ThrowsAsync<ErreurMetier>(() => pc.ValiderAVerifierAsync(a, 26, -1, 26, 0));
        await pc.ValiderAVerifierAsync(a, 26, 3, 26, 0);
        var m = (await pc.DuDossierAsync(d.Id))!;
        Assert.Equal((26, 3, 26, 0), (m.Chargees, m.Rendues, m.Livrees, m.Recues));
        Assert.DoesNotContain(await pc.AVerifierAsync(), x => x.DossierId == d.Id);
        Assert.Equal(1, Valeur<int>("select count(*) from fg.journal where objet_type = 'dossiers' and objet_id = @id and operation = 'PALETTES_CMR'", new { id = d.Id }));

        // Validé une seconde fois (autre poste qui n'a pas actualisé) : refus, pas d'écrasement.
        await Assert.ThrowsAsync<ErreurMetier>(() => pc.ValiderAVerifierAsync(a, 1, 1, 1, 1));
    }

    [Fact]
    public async Task Grille_modifiee_pendant_la_verification_refusee()
    {
        await using var c = await bdd.ConnecterAsync("compta");
        var d = await Livre(c, await Tiers(c, "PCMR" + Hasard()), 100);
        var p = new DepotPalettes(c);
        Assert.Equal("A_VERIFIER", await p.DepuisCmrAsync(d.Id, [5, null, 5, 0], false, "Rendues : chiffre mal formé", Png));
        var a = (await p.AVerifierAsync()).Single(x => x.DossierId == d.Id);
        // Un collègue saisit la grille à la main entre-temps.
        await p.EnregistrerAsync(new MouvementPalettes { DossierId = d.Id, Chargees = 5, Rendues = 5, Livrees = 5 });
        var ex = await Assert.ThrowsAsync<ErreurMetier>(() => p.ValiderAVerifierAsync(a, 5, 0, 5, 0));
        Assert.Contains("modifiée entre-temps", ex.Message);
        Assert.Equal(5, (await p.DuDossierAsync(d.Id))!.Rendues);
    }
}
