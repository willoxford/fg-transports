using Dapper;
using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

/// <summary>Audit de nuit n°5 (version 1.38.0, migrations 0044 et 0045).</summary>
[Collection("base")]
public class AuditNuit5Tests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    [Fact]
    public async Task Client_UE_sans_numero_de_TVA_bloque_la_facture()
    {
        await using var e = await bdd.ConnecterAsync("admin");
        var client = await Tiers(e, "AN5U" + Hasard()[..4]);
        Executer("update fg.tiers set regime_tva = 'UE', tva_intra = null where id = @client", new { client });
        var d = await Livre(e, client, 50);
        Assert.Contains("N° de TVA intracommunautaire du client manquant",
            Valeur<string>("select anomalies from fg.v_a_facturer where dossier_id = @id", new { id = d.Id }));
    }

    [Fact]
    public async Task Le_PDF_d_une_facture_ne_s_enregistre_qu_a_son_emission()
    {
        await using var e = await bdd.ConnecterAsync("admin");
        var client = await Tiers(e, "AN5P" + Hasard()[..4]);
        var d = await Livre(e, client, 60);
        var facture = await new DepotFacturation(e).EmettreAsync(client, [d.Id], DateTime.Today, false);
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => e.AvecConnexionAsync(c =>
            c.ExecuteAsync("select fg.enregistrer_pdf_facture(@facture, '\\x00'::bytea)", new { facture })));
        Assert.Contains("au moment de son émission", ex.Message);
    }

    [Fact]
    public async Task Reglement_au_centime_pres_et_jamais_ecrit_en_direct()
    {
        await using var e = await bdd.ConnecterAsync("admin");
        var client = await Tiers(e, "AN5R" + Hasard()[..4]);
        var d = await Livre(e, client, 100);
        var depot = new DepotFacturation(e);
        var facture = await depot.EmettreAsync(client, [d.Id], DateTime.Today, false);
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => depot.EnregistrerReglementAsync(client, DateTime.Today, null, 10.01m, null, null,
            [(facture, 5.005m), (facture, 5.005m)]));
        Assert.Contains("au centime près", ex.Message);
        ex = await Assert.ThrowsAnyAsync<Exception>(() => e.AvecConnexionAsync(c =>
            c.ExecuteAsync("insert into fg.reglements (tiers_id, date_reglement, montant) values (@client, current_date, 1)", new { client })));
        Assert.IsAssignableFrom<ErreurMetier>(ex);
    }

    [Fact]
    public async Task Les_migrations_ne_dependent_pas_des_fins_de_ligne()
    {
        // Une base mise à jour par un kit construit sous Windows (fins de ligne CRLF) accepte un kit construit sous Linux.
        var (numero, _, sql) = Installation.Migrateur.MigrationsDisponibles()[0];
        var autre = sql.Contains("\r\n") ? sql.Replace("\r\n", "\n") : sql.Replace("\n", "\r\n");
        var empreinte = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(autre)));
        var avant = Valeur<string>("select empreinte from fg.migrations where numero = @numero", new { numero });
        try
        {
            Executer("update fg.migrations set empreinte = @empreinte where numero = @numero", new { empreinte, numero });
            await Installation.Migrateur.MigrerAsync(bdd.ChaineAdmin);
        }
        finally { Executer("update fg.migrations set empreinte = @avant where numero = @numero", new { avant, numero }); }
    }
}
