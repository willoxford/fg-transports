using System.Diagnostics;
using Dapper;
using FgTransports.Domaine.Dossiers;
using FgTransports.Domaine.Tiers;
using FgTransports.Donnees.Depots;
using Npgsql;
using Xunit.Abstractions;

namespace FgTransports.Donnees.Tests;

/// <summary>
/// Check-up de bout en bout demandé par Ludovic : une centaine de commandes suivies de la saisie jusqu'à la relance,
/// en contrôlant les chiffres à chaque étape (saisie → plannings → groupages → impressions → livraison / CMR →
/// à facturer → factures → achats sous-traitants → règlements → relances → statistiques → export comptable).
/// Les données sont tirées au hasard mais toujours les mêmes (graine fixe), pour que tout échec soit reproductible.
/// </summary>
[Collection("base")]
public class ParcoursCompletTests(BaseDeTest bdd, ITestOutputHelper sortie)
{
    private const int NombreCommandes = 100;

    private static Task<long> Id(Base b, string sql, object? p = null) => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>(sql, p));

    private static async Task<long> Tiers(Base b, string code, string ville, string cp, Action<FicheTiers>? reglage = null)
    {
        if (await new DepotTiers(b).LireParCodeAsync(code) is { } t) return t.Id;
        var f = new FicheTiers { Code = code, RaisonSociale = code + " SAS", CodePostal = cp, Ville = ville, PaysCode = "FR" };
        reglage?.Invoke(f);
        return (await new DepotTiers(b).CreerAsync(f)).Id;
    }

    [Fact]
    public async Task Cent_commandes_de_la_saisie_a_la_relance()
    {
        var chrono = Stopwatch.StartNew();
        var rapport = new List<string>();
        void Noter(string s) { rapport.Add($"{chrono.Elapsed.TotalSeconds,6:0.0} s  {s}"); sortie.WriteLine(rapport[^1]); }

        await using var e = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        var hasard = new Random(2026);

        // ------------------------------------------------------------ tiers (délais de paiement : posés par la Compta)
        var clients = new List<long>
        {
            await Tiers(c, "PCGIR33MER", "Mérignac", "33700", t => { t.EstDonneurOrdre = true; t.DelaiPaiementJours = 30; }),
            await Tiers(c, "PCATL33BOR", "Bordeaux", "33000", t => { t.EstDonneurOrdre = true; t.DelaiPaiementJours = 45; }),
            await Tiers(e, "PCNOR59LIL", "Lille", "59000", t => { t.EstDonneurOrdre = true; }),
            await Tiers(c, "PCVIN33LIB", "Libourne", "33500", t => { t.EstDonneurOrdre = true; t.DelaiPaiementJours = 60; }),
            await Tiers(c, "PCBEL00BRU", "Bruxelles", "1000", t => { t.EstDonneurOrdre = true; t.PaysCode = "BE"; t.TvaIntra = "BE0123456789"; t.DelaiPaiementJours = 30; }),
        };
        var expediteurs = new[]
        {
            await Tiers(e, "PCEXP33CES", "Cestas", "33610"), await Tiers(e, "PCEXP33MER", "Mérignac", "33700"),
            await Tiers(e, "PCEXP59ROU", "Roubaix", "59100"),
        };
        var destinataires = new[]
        {
            await Tiers(e, "PCDES59LOM", "Lomme", "59160"), await Tiers(e, "PCDES62ARR", "Arras", "62000"),
            await Tiers(e, "PCDES33LAN", "Langon", "33210"), await Tiers(e, "PCDES47AGE", "Agen", "47000"),
        };
        var chauffeurSud = await Tiers(e, "PCCHA33SUD", "Bordeaux", "33000", t => t.EstChauffeur = true);
        var chauffeurNord = await Tiers(e, "PCCHA59NOR", "Lille", "59000", t => t.EstChauffeur = true);
        var tractionnaire = await Tiers(e, "PCTRA33TRA", "Cestas", "33610", t => t.EstChauffeur = true);
        var relais = await Tiers(e, "PCREL45ORL", "Orléans", "45000", t => t.EstSousTraitant = true);
        var sousTraitant = await Tiers(e, "PCSTR59LES", "Lesquin", "59810", t => t.EstSousTraitant = true);

        var sens = new Dictionary<string, long>
        {
            ["LILLE_LIV"] = await Id(e, "select id from fg.sens where code = 'LILLE_LIV'"),
            ["BORD_LIV"] = await Id(e, "select id from fg.sens where code = 'BORD_LIV'"),
        };
        var services = (await e.AvecConnexionAsync(x => x.QueryAsync<(string, long)>("select code, id from fg.services"))).ToDictionary(x => x.Item1, x => x.Item2);
        var emballages = (await e.AvecConnexionAsync(x => x.QueryAsync<long>("select id from fg.emballages where actif and coalesce(equivalent_palettes, 1) > 0 order by id"))).ToList();
        var a301 = await Id(e, "select id from fg.articles where code = '301'");
        Assert.NotEmpty(emballages);

        // ------------------------------------------------------------ 1. saisie
        var depot = new DepotDossiers(e);
        var dossiers = new List<FicheDossier>();
        var affretes = new HashSet<long>();
        for (var i = 0; i < NombreCommandes; i++)
        {
            var d = await depot.NouveauAsync();
            var client = clients[i % clients.Count];
            d.DonneurOrdreId = client;
            d.ExpediteurId = expediteurs[hasard.Next(expediteurs.Length)];
            d.DestinataireId = destinataires[hasard.Next(destinataires.Length)];
            d.DateEnlevement = DateTime.Today.AddDays(-hasard.Next(2, 12));
            d.DateLivraison = d.DateEnlevement.Value.AddDays(hasard.Next(1, 4));
            d.RefEnlevement = $"CMD-{i:000}";
            var (s, srv) = (i % 10) switch
            {
                < 4 => ("LILLE_LIV", "STANDARD"),
                < 7 => ("BORD_LIV", "REGIONAL"),
                7 => ("LILLE_LIV", "STOCK IN"),
                8 => ("BORD_LIV", "STOCK OUT"),
                _ => ("LILLE_LIV", "AFFRETEMENT"),
            };
            d.SensId = sens[s];
            d.ServiceId = services[srv];
            var palettes = hasard.Next(1, 9);
            d.Marchandises = [new MarchandiseDossier { Quantite = palettes, EmballageId = emballages[hasard.Next(emballages.Count)] }];
            d.PoidsKg = palettes * hasard.Next(150, 700);
            d.Km = hasard.Next(30, 950);
            var vente = Math.Round(80m + palettes * hasard.Next(25, 90) + hasard.Next(0, 100) / 100m, 2);
            var ligne = new PrefacturationDossier { ArticleId = a301, PrixVente = vente };
            if (srv == "AFFRETEMENT")
            {
                ligne.PrixAchat = Math.Round(vente * 0.8m, 2);
                ligne.SousTraitantId = sousTraitant;
                d.EnlevementParId = sousTraitant;
                d.LivraisonParId = sousTraitant;
            }
            d.Prefacturation = [ligne];
            await depot.CreerAsync(d);
            if (srv == "AFFRETEMENT") affretes.Add(d.Id);
            dossiers.Add(d);
        }
        var ids = dossiers.Select(d => d.Id).ToList();
        var caAttendu = dossiers.Sum(d => d.Prefacturation.Sum(l => l.PrixVente ?? 0));
        Assert.Equal(NombreCommandes, ids.Distinct().Count());
        Assert.Equal(NombreCommandes, dossiers.Select(d => d.Numero).Distinct().Count());
        var relus = (await depot.ListerAsync(new FiltreDossiers(null, null))).Where(l => ids.Contains(l.Id)).ToList();
        Assert.Equal(NombreCommandes, relus.Count);
        Assert.Equal(caAttendu, relus.Sum(l => l.TotalVente));
        Assert.All(relus, l => Assert.True(l.Ml > 0, $"dossier {l.Numero} : mètres linéaires non calculés"));
        Noter($"Saisie : {NombreCommandes} commandes, {clients.Count} clients, CA {caAttendu:N2} € HT, dont {affretes.Count} affrétées");

        // ------------------------------------------------------------ 2. plannings et groupages
        var plannings = new DepotPlannings(e);
        var groupages = new DepotGroupages(e);
        var types = (await plannings.TypesAsync()).Select(t => t.Id).ToList();
        var nbGroupages = 0;
        var etapesGroupees = 0;
        for (var tour = 0; tour < 6; tour++)
        {
            var aGrouper = (await plannings.LignesAsync(new FiltrePlanning(types)))
                .Where(l => ids.Contains(l.DossierId) && l.GroupageId is null).ToList();
            if (aGrouper.Count == 0) break;
            foreach (var parNature in aGrouper.GroupBy(l => l.Nature))
                foreach (var lot in parNature.Chunk(12))
                {
                    var g = new FicheGroupage
                    {
                        Nature = parNature.Key,
                        DateDepart = DateTime.Now,
                        ChauffeurId = parNature.Key switch { "TRACTION" => tractionnaire, "LIVRAISON" => chauffeurNord, _ => chauffeurSud },
                        CorrespondantId = parNature.Key == "TRACTION" ? relais : null,
                    };
                    var cree = await groupages.CreerAsync(g, lot.Select(l => l.EtapeId).ToList());
                    Assert.Equal(lot.Length, (await groupages.LireLigneAsync(cree.Id))!.Lots);
                    Assert.Equal(lot.Length, (await groupages.ContenuAsync(cree.Id)).Count);
                    nbGroupages++;
                    etapesGroupees += lot.Length;
                }
        }
        var restantes = (await plannings.LignesAsync(new FiltrePlanning(types))).Where(l => ids.Contains(l.DossierId) && l.GroupageId is null).ToList();
        Assert.True(restantes.Count == 0, $"{restantes.Count} étape(s) restent dans les plannings : " + string.Join(", ", restantes.Take(5).Select(r => $"{r.Numero} {r.Nature}")));
        // Affrètement : chargeur et livreur connus, rien dans les plannings.
        Assert.DoesNotContain(await plannings.LignesAsync(new FiltrePlanning(types)), l => affretes.Contains(l.DossierId));
        // Les groupages recopient le chauffeur dans le dossier.
        foreach (var d in dossiers.Where(d => !affretes.Contains(d.Id)))
        {
            var f = (await depot.LireAsync(d.Id))!;
            Assert.True(f.EnlevementParId is not null || f.LivraisonParId is not null, $"dossier {f.Numero} : aucun chauffeur après groupage");
        }
        // Le filtre « Tiers » retrouve les dossiers du tractionnaire et du relais.
        Assert.NotEmpty((await depot.ListerAsync(new FiltreDossiers(null, null, TiersId: tractionnaire))).Where(l => ids.Contains(l.Id)));
        Assert.NotEmpty((await depot.ListerAsync(new FiltreDossiers(null, null, TiersId: relais))).Where(l => ids.Contains(l.Id)));
        Noter($"Plannings / groupages : {etapesGroupees} étapes groupées dans {nbGroupages} groupages, plus rien en attente");

        // ------------------------------------------------------------ 3. impressions (données des documents)
        var imp = new DepotImpressions(e);
        foreach (var d in dossiers) Assert.NotNull(await imp.CmrAsync(d.Id));
        Assert.True((await imp.EtiquettesAsync(ids)).Count >= NombreCommandes, "étiquettes manquantes");
        var idsGroupages = (await e.AvecConnexionAsync(x => x.QueryAsync<long>(
            "select distinct groupage_id from fg.etapes where dossier_id = any(@ids) and groupage_id is not null", new { ids = ids.ToArray() }))).ToList();
        foreach (var g in idsGroupages) Assert.NotEmpty((await imp.ManifesteAsync(g)).Lignes);
        foreach (var d in affretes) Assert.NotNull((await imp.ConfirmationAsync(d, sousTraitant)).Doc);
        Noter($"Impressions : {NombreCommandes} CMR, étiquettes, {idsGroupages.Count} manifestes, {affretes.Count} confirmations d'affrètement");

        // ------------------------------------------------------------ 4. livraison : CMR signée jointe (10) ou statut LIVRÉ (le reste)
        var dossierDocs = Path.Combine(Path.GetTempPath(), "fgdocs_" + Guid.NewGuid().ToString("N"));
        var cmrPdf = Path.Combine(Path.GetTempPath(), $"cmr-{Guid.NewGuid():N}.pdf");
        await File.WriteAllTextAsync(cmrPdf, "%PDF-1.4 CMR signée");
        try
        {
            await using (var sa = new NpgsqlConnection(bdd.ChaineAdmin))
                await sa.ExecuteAsync("update fg.parametres set valeur = @dossierDocs where cle = 'documents.dossier'", new { dossierDocs });
            var cmr = await Id(e, "select id from fg.categories_documents where code = 'CMR_SIGNEE'");
            var commande = await Id(e, "select id from fg.categories_documents where code = 'COMMANDE_CLIENT'");
            var docs = new DepotDocuments(e);
            foreach (var d in dossiers.Take(10))
            {
                await docs.JoindreAsync("dossiers", d.Id, cmrPdf, commande);
                Assert.Equal("OTCLIENT", (await depot.LireLigneAsync(d.Id))!.StatutLibelle);
                await docs.JoindreAsync("dossiers", d.Id, cmrPdf, cmr);
            }
            var livre = await Id(e, "select id from fg.statuts where marque_livre and actif order by ordre limit 1");
            await depot.PoserStatutAsync(ids.Skip(10).ToList(), livre);
        }
        finally
        {
            File.Delete(cmrPdf);
            if (Directory.Exists(dossierDocs)) Directory.Delete(dossierDocs, true);
        }
        var statuts = (await depot.ListerAsync(new FiltreDossiers(null, null))).Where(l => ids.Contains(l.Id)).GroupBy(l => l.StatutLibelle).ToDictionary(g => g.Key ?? "", g => g.Count());
        Assert.Equal(NombreCommandes, statuts.GetValueOrDefault("LIVRÉ"));
        Assert.Equal(NombreCommandes, (await new DepotFacturation(c).AFacturerAsync()).Count(l => ids.Contains(l.DossierId)));
        Noter($"Livraison : 10 CMR signées jointes, 90 passés « livré » : {NombreCommandes} dossiers « LIVRÉ », tous dans « À facturer »");

        // ------------------------------------------------------------ 5. facturation
        var fact = new DepotFacturation(c);
        var aFacturer = (await fact.AFacturerAsync()).Where(l => ids.Contains(l.DossierId)).ToList();
        Assert.Equal(NombreCommandes, aFacturer.Count);
        Assert.All(aFacturer, l => Assert.True(string.IsNullOrEmpty(l.Anomalies), $"dossier {l.Numero} en anomalie : {l.Anomalies}"));
        var factures = new Dictionary<long, long>(); // client → facture
        decimal totalHt = 0, totalTtc = 0;
        foreach (var parClient in aFacturer.GroupBy(l => l.TiersId!.Value))
        {
            var lesDossiers = parClient.Select(l => l.DossierId).ToList();
            var htAttendu = dossiers.Where(d => lesDossiers.Contains(d.Id)).Sum(d => d.Prefacturation.Sum(l => l.PrixVente ?? 0));
            var apercu = await fact.ApercuAsync(parClient.Key, lesDossiers, DateTime.Today);
            Assert.Equal(htAttendu, apercu.TotalHt);
            var id = await fact.EmettreAsync(parClient.Key, lesDossiers, DateTime.Today, false);
            var doc = await fact.DocumentAsync(id);
            Assert.Equal(apercu.TotalHt, doc.TotalHt);
            Assert.Equal(doc.TotalHt + doc.TotalTva, doc.TotalTtc);
            if (parClient.Key == clients[4]) Assert.Equal(0m, doc.TotalTva);                          // Belgique : autoliquidation
            else Assert.Equal(Math.Round(doc.TotalHt * 0.20m, 2, MidpointRounding.AwayFromZero), doc.TotalTva);
            Assert.True((await fact.PdfAsync(id)).Length > 1000, "PDF de facture vide");
            Assert.Equal(lesDossiers.Count, (await fact.DossiersAsync(id)).Count);
            factures[parClient.Key] = id;
            totalHt += doc.TotalHt;
            totalTtc += doc.TotalTtc;
        }
        Assert.Equal(caAttendu, totalHt);
        Assert.Empty((await fact.AFacturerAsync()).Where(l => ids.Contains(l.DossierId)));
        Assert.Equal(NombreCommandes, await e.AvecConnexionAsync(x => x.ExecuteScalarAsync<int>(
            "select count(*) from fg.dossiers where id = any(@ids) and verrouille", new { ids = ids.ToArray() })));
        // Un dossier facturé ne se modifie plus côté exploitation.
        var verrouille = (await depot.LireAsync(ids[0]))!;
        verrouille.PoidsKg = 1;
        await Assert.ThrowsAnyAsync<Exception>(() => depot.ModifierAsync(verrouille));
        await fact.NoterSuiviAsync(factures.Values.ToList(), "ENVOI");
        Noter($"Facturation : {factures.Count} factures, {totalHt:N2} € HT = CA saisi, {totalTtc:N2} € TTC, dossiers verrouillés");

        // ------------------------------------------------------------ 6. achats sous-traitants
        var four = new DepotFournisseurs(c);
        var attendus = (await four.LignesAsync()).Where(l => affretes.Contains(l.DossierId)).ToList();
        Assert.Equal(affretes.Count, attendus.Count);
        Assert.All(attendus, l => Assert.Equal("ATTENDUE", l.Etat));
        var achatHt = attendus.Sum(l => l.MontantAttendu);
        var ff = await four.EnregistrerAsync(null, null, sousTraitant, "PC-ST-001", DateTime.Today, DateTime.Today.AddDays(30),
            achatHt, Math.Round(achatHt * 0.2m, 2), null, attendus.Select(l => l.DossierId).ToList(), null);
        var lue = (await four.LireAsync(ff))!;
        Assert.Equal("RECUE", lue.Etat);
        await four.ChangerEtatAsync(ff, lue.Version, "VALIDEE", null);
        lue = (await four.LireAsync(ff))!;
        await four.ChangerEtatAsync(ff, lue.Version, "PAYEE", null, DateTime.Today);
        Assert.Equal("PAYEE", (await four.LireAsync(ff))!.Etat);
        Noter($"Achats : facture sous-traitant {achatHt:N2} € HT pour {affretes.Count} dossiers, reçue sans écart, validée, payée");

        // ------------------------------------------------------------ 7. règlements clients
        // Client 0 : tout payé. Client 1 : moitié. Les autres : rien.
        var f0 = (await fact.SuiviAsync(tiersId: clients[0])).Single(x => x.Id == factures[clients[0]]);
        await fact.EnregistrerReglementAsync(clients[0], DateTime.Today, null, f0.TotalTtc, "VIR PC0", null, [(f0.Id, f0.TotalTtc)]);
        var f1 = (await fact.SuiviAsync(tiersId: clients[1])).Single(x => x.Id == factures[clients[1]]);
        var moitie = Math.Round(f1.TotalTtc / 2, 2);
        await fact.EnregistrerReglementAsync(clients[1], DateTime.Today, null, moitie, "VIR PC1", null, [(f1.Id, moitie)]);
        Assert.Equal(0m, (await fact.SuiviAsync(tiersId: clients[0])).Single(x => x.Id == f0.Id).Reste);
        Assert.Equal(f1.TotalTtc - moitie, (await fact.SuiviAsync(tiersId: clients[1])).Single(x => x.Id == f1.Id).Reste);
        await Assert.ThrowsAsync<ErreurMetier>(() => fact.EnregistrerReglementAsync(clients[0], DateTime.Today, null, 10, null, null, [(f0.Id, 10m)]));
        Noter($"Règlements : 1 facture soldée, 1 réglée à moitié ({moitie:N2} €), un trop-perçu refusé");

        // ------------------------------------------------------------ 8. relances
        var dans90 = DateTime.Today.AddDays(90);
        var relances = (await fact.RelancesAsync(dans90)).Where(r => clients.Contains(r.TiersId)).ToList();
        var relancees = relances.SelectMany(r => r.Factures.Select(f => f.Id)).ToHashSet();
        Assert.DoesNotContain(factures[clients[0]], relancees);                                  // payée : jamais relancée
        foreach (var cl in clients.Skip(1)) Assert.Contains(factures[cl], relancees);           // les autres le sont
        foreach (var r in relances)
        {
            var lettre = await fact.LettreRelanceAsync(r, dans90);
            Assert.NotEmpty(lettre.Factures);
            Assert.True(lettre.Total > 0);
            await fact.NoterRecouvrementAsync(r.Factures.Select(f => f.Id).ToList(), r.Etape.Id, dans90);
        }
        var apres = (await fact.RelancesAsync(dans90)).Where(r => clients.Contains(r.TiersId))
            .SelectMany(r => r.Factures.Select(f => (f.Id, r.Etape.Ordre))).ToList();
        foreach (var r in relances)
            Assert.DoesNotContain(apres, x => r.Factures.Any(f => f.Id == x.Id) && x.Ordre <= r.Etape.Ordre);   // pas relancé deux fois au même niveau
        Noter($"Relances à J+90 : {relances.Count} lettre(s) pour {relancees.Count} facture(s), payée exclue, pas de doublon après envoi");

        // ------------------------------------------------------------ 9. statistiques et export comptable
        var du = DateTime.Today.AddDays(-15);
        var stats = (await new DepotStatistiques(c).ParClientAsync(new FiltreStatistiques(du, DateTime.Today))).Where(s => s.TiersId is { } t && clients.Contains(t)).ToList();
        Assert.Equal(caAttendu, stats.Sum(s => s.Ca));
        Assert.Equal(NombreCommandes, stats.Sum(s => s.Dossiers));
        var (ebp, exportees, nbEcritures) = await fact.ExportEbpAsync(DateTime.Today, DateTime.Today, false);
        Assert.All(factures.Values, id => Assert.Contains(id, exportees));
        Assert.True(nbEcritures >= factures.Count * 2);
        Noter($"Statistiques : CA {stats.Sum(s => s.Ca):N2} € = CA saisi ; export EBP : {nbEcritures} écritures");

        Noter($"Parcours complet terminé sans erreur en {chrono.Elapsed.TotalSeconds:0} s");
        var fichier = Environment.GetEnvironmentVariable("FG_RAPPORT_PARCOURS");
        if (!string.IsNullOrEmpty(fichier)) await File.WriteAllLinesAsync(fichier, rapport);
    }

    /// <summary>Les imprévus de tous les jours, sur une vingtaine de commandes : rien ne doit se perdre ni se fausser.</summary>
    [Fact]
    public async Task Imprevus_conflits_duplication_groupage_avoir_gasoil()
    {
        await using var e = await bdd.ConnecterAsync("exploit");
        await using var e2 = await bdd.ConnecterAsync("exploit");
        await using var c = await bdd.ConnecterAsync("compta");
        await using var a = await bdd.ConnecterAsync("admin");
        var client = await Tiers(e, "PCIMP33BOR", "Bordeaux", "33000", t => { t.EstDonneurOrdre = true; t.DelaiPaiementJours = 30; });
        var dest = await Tiers(e, "PCIMD59LIL", "Lille", "59000");
        var chauffeur = await Tiers(e, "PCIMC33CHA", "Bordeaux", "33000", t => t.EstChauffeur = true);
        var a301 = await Id(e, "select id from fg.articles where code = '301'");
        var emb = await Id(e, "select id from fg.emballages where actif order by id limit 1");
        var sensId = await Id(e, "select id from fg.sens where code = 'LILLE_LIV'");
        var standard = await Id(e, "select id from fg.services where code = 'STANDARD'");
        var depot = new DepotDossiers(e);
        var debut = DateTime.Today.AddDays(-6);

        var dossiers = new List<FicheDossier>();
        for (var i = 0; i < 20; i++)
        {
            var d = await depot.NouveauAsync();
            d.DonneurOrdreId = client; d.DestinataireId = dest; d.SensId = sensId; d.ServiceId = standard;
            d.DateEnlevement = debut.AddDays(i % 5);
            d.Marchandises = [new MarchandiseDossier { Quantite = 2, EmballageId = emb }];
            d.Prefacturation = [new PrefacturationDossier { ArticleId = a301, PrixVente = 100m + i }];
            dossiers.Add(await depot.CreerAsync(d));
        }

        // 1. Deux personnes ouvrent le même dossier : la deuxième à enregistrer est prévenue, rien n'est écrasé.
        var vueA = (await depot.LireAsync(dossiers[0].Id))!;
        var vueB = (await new DepotDossiers(e2).LireAsync(dossiers[0].Id))!;
        vueA.RefEnlevement = "MODIF-A"; await depot.ModifierAsync(vueA);
        vueB.RefEnlevement = "MODIF-B";
        await Assert.ThrowsAsync<ConflitModificationException>(() => new DepotDossiers(e2).ModifierAsync(vueB));
        Assert.Equal("MODIF-A", (await depot.LireAsync(dossiers[0].Id))!.RefEnlevement);

        // 2. Dupliquer : nouveau numéro, même contenu, ses propres étapes.
        var copie = await depot.CreerAsync(await depot.DupliquerAsync(dossiers[1].Id)); // comme à l'écran : la copie s'ouvre puis on l'enregistre
        Assert.NotEqual(dossiers[1].Numero, copie.Numero);
        Assert.Equal(101m, copie.Prefacturation.Single().PrixVente);
        dossiers.Add(copie);
        var ids = dossiers.Select(d => d.Id).ToList();
        Assert.Equal(3 * 21, await e.AvecConnexionAsync(x => x.ExecuteScalarAsync<int>("select count(*) from fg.etapes where dossier_id = any(@ids)", new { ids = ids.ToArray() })));

        // 3. Groupage : on retire une ramasse, elle revient dans le planning ; on la remet.
        var plannings = new DepotPlannings(e);
        var groupages = new DepotGroupages(e);
        var types = (await plannings.TypesAsync()).Select(t => t.Id).ToList();
        var ramasses = (await plannings.LignesAsync(new FiltrePlanning(types))).Where(l => ids.Contains(l.DossierId) && l.Nature == "RAMASSE").ToList();
        Assert.Equal(21, ramasses.Count);
        var g = await groupages.CreerAsync(new FicheGroupage { Nature = "RAMASSE", ChauffeurId = chauffeur, DateDepart = DateTime.Now }, ramasses.Select(l => l.EtapeId).ToList());
        await groupages.RetirerAsync([ramasses[0].EtapeId]);
        Assert.Contains(await plannings.LignesAsync(new FiltrePlanning(types)), l => l.EtapeId == ramasses[0].EtapeId && l.GroupageId is null);
        Assert.Equal(20, (await groupages.LireLigneAsync(g.Id))!.Lots);
        await groupages.InsererAsync(g.Id, [ramasses[0].EtapeId]);
        Assert.Equal(21, (await groupages.LireLigneAsync(g.Id))!.Lots);

        // 4. Supprimer une commande annulée (non facturée) : elle disparaît, ses étapes aussi.
        var annule = dossiers[^1];
        await groupages.RetirerAsync([ramasses.Single(r => r.DossierId == annule.Id).EtapeId]);
        await depot.SupprimerAsync(annule.Id, (await depot.LireAsync(annule.Id))!.Version);
        Assert.Null(await depot.LireAsync(annule.Id));
        dossiers.RemoveAt(dossiers.Count - 1);
        ids = dossiers.Select(d => d.Id).ToList();

        // 5. Hausse gasoil sur la période, puis livraison et facturation : la hausse est facturée.
        var gas = new DepotGasoil(a);
        var b301 = (await gas.ArticleAsync("gasoil.article_base", "301"))!.Value;
        var a999 = (await gas.ArticleAsync("gasoil.article_hausse", "999"))!.Value;
        var hausse = await gas.AppliquerAsync([client], debut, DateTime.Today, 5m, b301, a999);
        var lignesGasoil = await gas.DossiersAsync(hausse);
        Assert.Equal(20, lignesGasoil.Count(x => ids.Contains(x.DossierId)));
        var caAvecHausse = 0m;
        foreach (var d in dossiers)
        {
            var f = (await depot.LireAsync(d.Id))!;
            Assert.Single(f.Prefacturation, l => l.EstHausseGasoil);
            caAvecHausse += f.TotalVente;
        }
        var livre = await Id(e, "select id from fg.statuts where marque_livre and actif order by ordre limit 1");
        await depot.PoserStatutAsync(ids, livre);
        var fact = new DepotFacturation(c);
        var facture = await fact.EmettreAsync(client, ids, DateTime.Today, false);
        Assert.Equal(caAvecHausse, (await fact.DocumentAsync(facture)).TotalHt);
        // Annuler la hausse après facturation : les dossiers facturés gardent leur ligne (la facture ne change jamais).
        Assert.Equal(0, await gas.AnnulerAsync(hausse));
        foreach (var d in dossiers) Assert.Single((await depot.LireAsync(d.Id))!.Prefacturation, l => l.EstHausseGasoil);
        Assert.Equal(caAvecHausse, (await fact.DocumentAsync(facture)).TotalHt);

        // 6. Erreur de prix sur un dossier : avoir, correction du prix par la compta, nouvelle facture.
        var faux = dossiers[2];
        var ancienPrix = (await depot.LireAsync(faux.Id))!.TotalVente;
        var avoir = await fact.AvoirAsync(facture, [faux.Id], DateTime.Today, "Prix erroné");
        var docAvoir = await fact.DocumentAsync(avoir);
        Assert.Equal(-ancienPrix, docAvoir.TotalHt);
        // La hausse a été annulée entre-temps : le dossier rouvert par l'avoir ne la porte plus.
        Assert.DoesNotContain((await depot.LireAsync(faux.Id))!.Prefacturation, l => l.EstHausseGasoil);
        Assert.Contains(await fact.AFacturerAsync(), x => x.DossierId == faux.Id);
        var corrige = (await new DepotDossiers(c).LireAsync(faux.Id))!;
        corrige.Prefacturation.First(l => !l.EstHausseGasoil).PrixVente = 250m;
        await new DepotDossiers(c).ModifierAsync(corrige);
        var refacture = await fact.EmettreAsync(client, [faux.Id], DateTime.Today, false);
        var nouveauPrix = (await depot.LireAsync(faux.Id))!.TotalVente;
        Assert.Equal(nouveauPrix, (await fact.DocumentAsync(refacture)).TotalHt);
        // Bilan du client : factures - avoir = CA réel des dossiers.
        var suivi = (await fact.SuiviAsync(tiersId: client)).ToList();
        Assert.Equal(caAvecHausse - ancienPrix + nouveauPrix, suivi.Sum(x => x.TotalHt));

        // 7. Le client paie tout : plus aucune relance, même dans 6 mois.
        foreach (var f in suivi.Where(x => !x.EstAvoir))
        {
            var reste = (await fact.SuiviAsync(tiersId: client)).Single(x => x.Id == f.Id).Reste;
            if (reste > 0) await fact.EnregistrerReglementAsync(client, DateTime.Today, null, reste, "VIR", null, [(f.Id, reste)]);
        }
        Assert.DoesNotContain(await fact.RelancesAsync(DateTime.Today.AddDays(180)), r => r.TiersId == client);
        sortie.WriteLine($"Imprévus : conflit, duplication, retrait/remise en groupage, suppression, hausse gasoil, avoir + refacturation, règlement : OK ({caAvecHausse - ancienPrix + nouveauPrix:N2} € HT)");
    }
}
