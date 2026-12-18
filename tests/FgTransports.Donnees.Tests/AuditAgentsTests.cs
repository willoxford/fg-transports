using Dapper;
using FgTransports.Donnees.Installation;
using FgTransports.Sauvegarde;
using Npgsql;

namespace FgTransports.Donnees.Tests;

/// <summary>
/// Audit du 18/12/2026 par trois relecteurs (version 1.59.0, migration 0063) : émission possible après une restauration
/// sur une autre installation, lectures réservées, sauvegardes sans sessions, index de vitesse.
/// </summary>
[Collection("base")]
public class AuditAgentsTests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    private readonly BaseDeTest _bdd = bdd;

    private NpgsqlConnection SansSession() => new(new NpgsqlConnectionStringBuilder
    {
        Host = _bdd.Parametres.Hote,
        Port = _bdd.Parametres.Port,
        Database = _bdd.NomBase,
        Username = Migrateur.RoleApplication,
        Password = BaseDeTest.MotDePasseApp,
        Pooling = false
    }.ConnectionString);

    [Fact]
    public async Task Une_transaction_venue_d_une_base_restauree_ne_bloque_plus_l_emission()
    {
        // Identifiant « dans le futur », comme après une restauration sur une installation PostgreSQL neuve.
        Executer("insert into fg.facturation_transactions values ((pg_current_xact_id()::text::bigint + 5000000)::text::xid8)");
        Executer("insert into fg.fusion_transactions values ((pg_current_xact_id()::text::bigint + 5000001)::text::xid8)");
        await using var compta = await _bdd.ConnecterAsync("compta");
        await compta.AvecConnexionAsync(async c =>
        {
            await using var tx = await c.BeginTransactionAsync();
            await c.ExecuteAsync("select fg.debut_facturation()", transaction: tx);
            Assert.True(await c.ExecuteScalarAsync<bool>("select fg.en_facturation()", transaction: tx));
            await tx.RollbackAsync();   // le ménage est annulé avec la transaction : l'essai est seulement qu'elle n'échoue plus
            return 0;
        });
        Executer("delete from fg.facturation_transactions where fg.transaction_terminee(xid)");
        Assert.Equal(0, Valeur<int>("select count(*) from fg.facturation_transactions"));
        Assert.True(Valeur<bool>("select fg.transaction_terminee((pg_current_xact_id()::text::bigint + 5000001)::text::xid8)"));
        Executer("delete from fg.fusion_transactions");
    }

    [Fact]
    public async Task Les_parametres_et_les_montants_de_factures_sont_reserves()
    {
        Executer("insert into fg.parametres (cle, libelle, valeur) values ('essai.audit_agents', 'Essai', 'secret') on conflict (cle) do update set valeur = 'secret'");
        await using (var brute = SansSession())
        {
            await brute.OpenAsync();
            Assert.Null(await brute.ExecuteScalarAsync<string?>("select fg.parametre('essai.audit_agents', 'défaut')"));
        }
        await using var e = await _bdd.ConnecterAsync("exploit");
        Assert.Equal("secret", await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<string>("select fg.parametre('essai.audit_agents', 'défaut')")));
        Executer("delete from fg.parametres where cle = 'essai.audit_agents'");

        // Montants d'une facture : seulement avec un droit de facturation.
        var facture = Valeur<long?>("select max(id) from fg.factures");
        if (facture is null) return;
        var droitFacturation = await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<bool>("select fg.peut_lire_factures()"));
        var lignesExploit = await e.AvecConnexionAsync(async c => (await c.QueryAsync("select * from fg.tva_facture(@facture)", new { facture })).Count());
        if (!droitFacturation) Assert.Equal(0, lignesExploit);
        await using var compta = await _bdd.ConnecterAsync("compta");
        Assert.True(await compta.AvecConnexionAsync(c => c.ExecuteScalarAsync<bool>("select fg.peut_lire_factures()")));
    }

    [Fact]
    public void Les_sauvegardes_n_emportent_ni_sessions_ni_transactions_en_cours()
    {
        foreach (var t in new[] { "sessions", "verrous", "echecs_connexion", "facturation_transactions", "fusion_transactions", "reprise_transactions" })
        {
            Assert.Contains($"--exclude-table-data=fg.{t}", MoteurSauvegarde.TablesSansDonnees);
            Assert.True(Valeur<bool>("select to_regclass(@t) is not null", new { t = "fg." + t }), t);
        }
    }

    [Fact]
    public void Les_index_de_vitesse_existent()
    {
        foreach (var i in new[]
                 {
                     "dossiers_enlevement_par_id_idx", "dossiers_livraison_par_id_idx", "etapes_affecte_id_idx", "etapes_planning_non_groupees_idx",
                     "groupages_chauffeur_id_idx", "groupages_correspondant_id_idx", "groupages_expediteur_id_idx", "groupages_destinataire_id_idx",
                     "tiers_code_prefixe_idx", "dossiers_a_facturer_idx", "dossiers_non_livres_idx", "impressions_confirmations_idx",
                 })
            Assert.True(Valeur<bool>("select to_regclass('fg.' || @i) is not null", new { i }), i);
    }
}
