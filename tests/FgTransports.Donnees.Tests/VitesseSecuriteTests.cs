using Dapper;
using FgTransports.Domaine.Dossiers;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees.Depots;
using FgTransports.Donnees.Installation;
using Npgsql;

namespace FgTransports.Donnees.Tests;

/// <summary>
/// Évolution « vitesse et sécurité » (version 1.58.0, migration 0060) : fonctions fermées sans session, montant attendu
/// des factures fournisseurs calculé seulement sur leurs dossiers (même résultat qu'avant), index de recherche.
/// </summary>
[Collection("base")]
public class VitesseSecuriteTests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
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

    private static async Task<long> SousTraitant(Base e, string code)
        => (await new DepotTiers(e).LireParCodeAsync(code))?.Id
           ?? (await new DepotTiers(e).CreerAsync(new FicheTiers
           {
               Code = code,
               RaisonSociale = code + " SAS",
               CodePostal = "59810",
               Ville = "Lesquin",
               PaysCode = "FR",
               EstSousTraitant = true
           })).Id;

    [Fact]
    public async Task Les_fonctions_qui_lisent_des_donnees_ne_repondent_plus_sans_session()
    {
        // Des données à lire : un tiers bloqué avec un motif, une ligne de vente, une facture.
        var tiers = Valeur<long>("""
            insert into fg.tiers (code, raison_sociale, code_postal, ville, pays_code, bloque, motif_blocage)
            values ('VSBLOQ33', 'Bloqué SAS', '33610', 'Cestas', 'FR', true, 'Impayés') returning id
            """);
        await using var e = await _bdd.ConnecterAsync("exploit");
        Assert.Contains("Impayés", await e.AvecConnexionAsync(c => c.ExecuteScalarAsync<string>("select fg.tiers_bloque_message(@tiers)", new { tiers })));

        await using var brute = SansSession();
        await brute.OpenAsync();
        Assert.Null(await brute.ExecuteScalarAsync<string?>("select fg.tiers_bloque_message(@tiers)", new { tiers }));
        Assert.Empty(await brute.QueryAsync("select * from fg.tva_facture((select max(id) from fg.factures))"));
        Assert.Equal(0m, await brute.ExecuteScalarAsync<decimal>("select fg.gasoil_base((select max(dossier_id) from fg.dossiers_prefacturation), (select id from fg.articles where code = '301'))"));
        Assert.Null(await brute.ExecuteScalarAsync<string?>("select fg.verrou_detenteur('dossiers', 1)"));
        Assert.False(await brute.ExecuteScalarAsync<bool>("select fg.ligne_facture_creditee((select max(id) from fg.factures_lignes))"));
        Assert.Equal(0m, await brute.ExecuteScalarAsync<decimal>("select fg.attendu_facture_fournisseur((select max(id) from fg.factures_fournisseurs))"));
    }

    [Fact]
    public async Task Le_montant_attendu_d_une_facture_fournisseur_ne_change_pas()
    {
        await using var e = await _bdd.ConnecterAsync("exploit");
        await using var c = await _bdd.ConnecterAsync("compta");
        var st = await SousTraitant(e, "VSSTR59LES");
        var donneur = await Tiers(e, "VSDON33CES");
        var a301 = await Id(e, "select id from fg.articles where code = '301'");

        // Un dossier dont l'achat est rattaché par la ligne, un autre par « Livraison par » (sans sous-traitant sur la ligne).
        var parLigne = await e.Dossiers().NouveauAsync();
        parLigne.DonneurOrdreId = donneur; parLigne.DateEnlevement = DateTime.Today.AddDays(-4);
        parLigne.Prefacturation = [new PrefacturationDossier { ArticleId = a301, PrixVente = 300, PrixAchat = 210.55m, SousTraitantId = st },
                                   new PrefacturationDossier { ArticleId = a301, Quantite = 2, PrixVente = 10, PrixAchat = 3.25m, SousTraitantId = st }];
        await new DepotDossiers(e).CreerAsync(parLigne);
        var parLivraison = await e.Dossiers().NouveauAsync();
        parLivraison.DonneurOrdreId = donneur; parLivraison.DateEnlevement = DateTime.Today.AddDays(-4);
        parLivraison.LivraisonParId = st;
        parLivraison.Prefacturation = [new PrefacturationDossier { ArticleId = a301, PrixVente = 200, PrixAchat = 120 }];
        await new DepotDossiers(e).CreerAsync(parLivraison);

        var id = await new DepotFournisseurs(c).EnregistrerAsync(null, null, st, "VS-2026-1", DateTime.Today, null, 337.05m, 0, null,
                                                               [parLigne.Id, parLivraison.Id], null);
        // Ancien calcul (par la vue de tous les achats attendus) et nouveau : identiques, pour toutes les factures de la base.
        var ecarts = Valeur<long>("""
            select count(*) from fg.factures_fournisseurs f
             where fg.attendu_facture_fournisseur(f.id) <> (
               select coalesce(sum(a.montant_attendu), 0) from fg.factures_fournisseurs_dossiers l
                 join fg.v_achats_attendus a on a.dossier_id = l.dossier_id and a.tiers_id = l.tiers_id
                where l.facture_fournisseur_id = f.id)
            """);
        Assert.Equal(0, ecarts);
        Assert.Equal(337.05m, Valeur<decimal>("select fg.attendu_facture_fournisseur(@id)", new { id }));
        Assert.Equal(0m, (await new DepotFournisseurs(c).LireAsync(id))!.Ecart);
    }

    [Fact]
    public void Les_index_de_vitesse_sont_en_place()
    {
        foreach (var index in new[] { "factures_facture_origine_id_idx", "reglements_affectations_reglement_id_idx",
                                      "dossiers_prefacturation_sous_traitant_id_idx", "dossiers_numero_prefixe_idx",
                                      "tiers_ville_norm_prefixe_idx" })
            Assert.True(Valeur<bool>("select exists (select 1 from pg_indexes where schemaname = 'fg' and indexname = @index)", new { index }), index);
    }
}
