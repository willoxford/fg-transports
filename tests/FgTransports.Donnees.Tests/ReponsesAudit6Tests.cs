using Dapper;
using FgTransports.Claude;
using FgTransports.Domaine.Dossiers;
using FgTransports.Domaine.Facturation;
using FgTransports.Donnees.Depots;

namespace FgTransports.Donnees.Tests;

/// <summary>Réponses de Ludovic aux questions de l'audit de nuit n°6 (version 1.45.0, migration 0052).</summary>
[Collection("base")]
public class ReponsesAudit6Tests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    private readonly BaseDeTest _bdd = bdd;

    // ------------------------------------------------------------------ client bloqué : se facture normalement

    [Fact]
    public async Task Un_lot_livre_d_un_client_bloque_se_facture_normalement()
    {
        await using var e = await _bdd.ConnecterAsync("exploit");
        await using var c = await _bdd.ConnecterAsync("compta");
        var client = await Tiers(e, "R6FAC" + Hasard());
        var d = await Livre(e, client, 120);
        Executer("update fg.tiers set bloque = true, motif_blocage = 'Impayés' where id = @client", new { client });

        Assert.Equal("", Valeur<string>("select anomalies from fg.v_a_facturer where dossier_id = @Id", d));
        var id = await new DepotFacturation(c).EmettreAsync(client, [d.Id], DateTime.Today, false);
        Assert.True(id > 0);
    }

    // ------------------------------------------------------------------ tiers bloqué : seulement une nouvelle commande

    [Fact]
    public async Task Un_chauffeur_bloque_reste_utilisable_dans_un_groupage_mais_pas_dans_une_nouvelle_commande()
    {
        await using var e = await _bdd.ConnecterAsync("exploit");
        var chauffeur = await Tiers(e, "R6CHA" + Hasard());
        Executer("update fg.tiers set est_chauffeur = true where id = @chauffeur", new { chauffeur });
        var d = await e.Dossiers().NouveauAsync();
        d.DonneurOrdreId = await Tiers(e, "R6DO" + Hasard());
        d.SensId = await Id(e, "select id from fg.sens where code = 'LILLE_LIV'");
        d.ServiceId = await Id(e, "select id from fg.services where code = 'STANDARD'");
        d.DateEnlevement = DateTime.Today;
        await new DepotDossiers(e).CreerAsync(d);
        Executer("update fg.tiers set bloque = true, motif_blocage = 'Plus de contrat' where id = @chauffeur", new { chauffeur });

        // Le groupage pose son chauffeur (bloqué) sur la commande existante : permis.
        var ramasse = await Id(e, "select id from fg.etapes where dossier_id = @Id and nature = 'RAMASSE'", d);
        await new DepotGroupages(e).CreerAsync(new FicheGroupage { Nature = "RAMASSE", ChauffeurId = chauffeur, DateDepart = DateTime.Now }, [ramasse]);
        Assert.Equal(chauffeur, (await new DepotDossiers(e).LireAsync(d.Id))!.EnlevementParId);

        // Sur une commande existante, le mettre en destinataire reste refusé.
        var ex = await Assert.ThrowsAnyAsync<Exception>(() => e.AvecConnexionAsync(c =>
            c.ExecuteAsync("update fg.dossiers set destinataire_id = @chauffeur where id = @id", new { chauffeur, id = d.Id })));
        Assert.Contains("Plus de contrat", ex.Message);

        // Une nouvelle commande ne peut le prendre nulle part, pas même en « enlèvement par ».
        var n = await e.Dossiers().NouveauAsync();
        n.DonneurOrdreId = d.DonneurOrdreId;
        n.SensId = d.SensId; n.ServiceId = d.ServiceId; n.DateEnlevement = DateTime.Today;
        n.EnlevementParId = chauffeur;
        var ex2 = await Assert.ThrowsAnyAsync<Exception>(() => new DepotDossiers(e).CreerAsync(n));
        Assert.Contains("Plus de contrat", ex2.Message);
    }

    // ------------------------------------------------------------------ délai de paiement : 30 jours pour tous

    [Fact]
    public async Task Un_nouveau_tiers_est_a_30_jours_date_de_facture()
    {
        await using var e = await _bdd.ConnecterAsync("exploit");
        var id = await Tiers(e, "R6DEL" + Hasard());
        Assert.Equal(30, Valeur<int>("select delai_paiement_jours from fg.tiers where id = @id", new { id }));
        Assert.False(Valeur<bool>("select fin_de_mois from fg.tiers where id = @id", new { id }));
        Assert.Equal(30, Valeur<int>("select column_default::int from information_schema.columns where table_schema = 'fg' and table_name = 'tiers' and column_name = 'delai_paiement_jours'"));
        // La reprise Winfret n'importe plus le délai (ni la fin de mois) : 30 jours pour tous.
        var def = Valeur<string>("select pg_get_functiondef(p.oid) from pg_proc p where p.proname = 'reprise_integrer'");
        Assert.DoesNotContain("reprise_num(j ->> 'delai_paiement_jours')", def);
        Assert.DoesNotContain("reprise_bool(j ->> 'fin_de_mois'", def);
        Assert.DoesNotContain("delai_paiement_fournisseur_jours')",
            Valeur<string>("select pg_get_functiondef('fg.reprise_tiers_complements(bigint)'::regprocedure)"));
    }

    // ------------------------------------------------------------------ mode de règlement sur la facture

    [Fact]
    public async Task La_facture_garde_et_imprime_le_mode_de_reglement_du_client()
    {
        await using var e = await _bdd.ConnecterAsync("exploit");
        await using var c = await _bdd.ConnecterAsync("compta");
        var client = await Tiers(e, "R6CHQ" + Hasard());
        Executer("update fg.tiers set mode_reglement_id = (select id from fg.modes_reglement where code = 'CHQ') where id = @client", new { client });
        var d = await Livre(e, client, 90);
        var f = new DepotFacturation(c);
        var id = await f.EmettreAsync(client, [d.Id], DateTime.Today, false);

        var doc = await f.DocumentAsync(id);
        Assert.StartsWith("Règlement par chèque à l'ordre de", doc.ReglementImprime);
        Assert.Equal("20", doc.CodePaiementFacturX);

        // La fiche change ensuite : la facture émise, elle, ne change pas.
        Executer("update fg.tiers set mode_reglement_id = (select id from fg.modes_reglement where code = 'LCR') where id = @client", new { client });
        Assert.StartsWith("Règlement par chèque", (await f.DocumentAsync(id)).ReglementImprime);
        Assert.Equal("CHQ", Valeur<string>("select reglement ->> 'code' from fg.factures where id = @id", new { id }));
    }

    // ------------------------------------------------------------------ suivi : couleurs du retard

    [Fact]
    public async Task Le_suivi_donne_le_retard_en_jours_et_sa_couleur()
    {
        await using var e = await _bdd.ConnecterAsync("exploit");
        await using var c = await _bdd.ConnecterAsync("compta");
        var client = await Tiers(e, "R6RET" + Hasard());
        var d = await Livre(e, client, 100);
        var f = new DepotFacturation(c);
        var id = await f.EmettreAsync(client, [d.Id], DateTime.Today, false);

        var ligne = (await f.SuiviAsync(tiersId: client)).Single(l => l.Id == id);
        Assert.Equal(0, ligne.JoursRetard);           // échéance à 30 jours : pas encore en retard
        Assert.False(ligne.EnRetard);
        Assert.Equal(RetardFactures.Lire(RetardFactures.Defaut), ligne.TranchesRetard);
        Assert.Equal("#EA580C", RetardFactures.Couleur(20, ligne.TranchesRetard));
        // Chaque étape de recouvrement a sa case (vide) : la colonne de l'étape trouve toujours sa valeur.
        Assert.All(ligne.Procedure, p => Assert.True(ligne.DatesEtapes.ContainsKey(p.Id.ToString())));
    }

    // ------------------------------------------------------------------ Claude ne passe jamais en livré

    [Fact]
    public async Task Claude_ne_passe_jamais_un_dossier_en_livre()
    {
        Executer("update fg.modules set actif = true where code = 'claude' and not actif");
        await using var e = await _bdd.ConnecterAsync("exploit");
        var jeton = await new DepotSysteme(e).CreerJetonClaudeAsync("PC-R6");
        await using var claude = await Base.ConnecterClaudeAsync(_bdd.Parametres, jeton, BaseDeTest.Version, "PC-R6");

        var d = await e.Dossiers().NouveauAsync();
        d.DonneurOrdreId = await Tiers(e, "R6CLA" + Hasard());
        d.SensId = await Id(e, "select id from fg.sens where code = 'BORD_LIV'");
        d.ServiceId = await Id(e, "select id from fg.services where code = 'REGIONAL'");
        d.DateEnlevement = DateTime.Today;
        await new DepotDossiers(e).CreerAsync(d);
        var livre = await Id(e, "select id from fg.statuts where marque_livre and actif order by ordre limit 1");

        // L'outil refuse, et ne propose pas le statut.
        var s = new ServiceClaude(claude);
        var code = Valeur<string>("select code from fg.statuts where id = @livre", new { livre });
        await Assert.ThrowsAsync<ErreurMetier>(() => s.ChangerStatutAsync(d.Numero, code));
        Assert.DoesNotContain($"\"{code}\"", await s.ListesDeChoixAsync());
        // La base refuse aussi, quel que soit le chemin.
        var ex = await Assert.ThrowsAnyAsync<ErreurMetier>(() => new DepotDossiers(claude).PoserStatutAsync(d.Id, livre));
        Assert.Contains("livré", ex.Message);
        await Assert.ThrowsAnyAsync<ErreurMetier>(() => claude.AvecConnexionAsync(cx =>
            cx.ExecuteAsync("update fg.dossiers set livre_le = now() where id = @Id", d)));
        Assert.Null(Valeur<DateTime?>("select livre_le from fg.dossiers where id = @Id", d));

        // À la main, c'est toujours possible (même sans CMR).
        await e.Dossiers().PoserStatutAsync(d.Id, livre);
        Assert.NotNull(Valeur<DateTime?>("select livre_le from fg.dossiers where id = @Id", d));
    }

    // ------------------------------------------------------------------ onglet Compta : Compta et Secrétariat seulement

    [Fact]
    public async Task Seules_la_compta_et_le_secretariat_modifient_l_onglet_compta()
    {
        await using var e = await _bdd.ConnecterAsync("exploit");
        await using var c = await _bdd.ConnecterAsync("compta");
        // L'exploitation crée un tiers (valeurs de départ) et modifie le reste de la fiche, comptes vides compris.
        var id = await Tiers(e, "R6CPT" + Hasard());
        var fiche = (await new DepotTiers(e).LireAsync(id))!;
        fiche.Telephone = "05 56 00 00 00";
        fiche.CompteGeneralClient = "";
        await new DepotTiers(e).ModifierAsync(fiche);

        // Mais pas le délai ni les comptes.
        fiche = (await new DepotTiers(e).LireAsync(id))!;
        fiche.DelaiPaiementJours = 45;
        var ex = await Assert.ThrowsAsync<ErreurMetier>(() => new DepotTiers(e).ModifierAsync(fiche));
        Assert.Contains("Compta et le Secrétariat", ex.Message);
        var n = new FgTransports.Domaine.Tiers.FicheTiers
        {
            Code = "R6CPN" + Hasard(),
            RaisonSociale = "X",
            CodePostal = "33000",
            Ville = "Bordeaux",
            PaysCode = "FR",
            CompteAuxiliaireClient = "411X"
        };
        await Assert.ThrowsAsync<ErreurMetier>(() => new DepotTiers(e).CreerAsync(n));

        // La Compta, oui.
        fiche = (await new DepotTiers(c).LireAsync(id))!;
        fiche.DelaiPaiementJours = 45;
        fiche.CompteAuxiliaireClient = "411R6";
        await new DepotTiers(c).ModifierAsync(fiche);
        Assert.Equal(45, Valeur<int>("select delai_paiement_jours from fg.tiers where id = @id", new { id }));
        Assert.Equal(1, Valeur<long>("""
            select count(*) from fg.types_compte_droits d join fg.types_compte t on t.id = d.type_compte_id
             where d.droit_code = 'tiers.compta' and t.nom = 'Secrétariat'
            """));
    }
}
