using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using FgTransports.Client.Vues;
using FgTransports.Donnees;

namespace FgTransports.Client.Services;

/// <summary>
/// Essai automatique du logiciel installé (intégration continue sur Windows) :
/// connexion, ouverture de tous les onglets et de tous les paramètres, d'une fiche tiers, sauvegarde par le service.
/// Lancement : FgTransports.Client.exe --essai-auto (identifiants dans FG_ESSAI_LOGIN et FG_ESSAI_MDP).
/// Résultat dans %TEMP%\fgtransports-essai-auto.txt.
/// </summary>
public static class EssaiAutomatique
{
    public static string FichierResultat => Path.Combine(Path.GetTempPath(), "fgtransports-essai-auto.txt");

    private sealed class EcouteurLiaisons : TraceListener
    {
        public readonly List<string> Erreurs = [];
        public override void Write(string? message) { }
        public override void WriteLine(string? message)
        {
            if (message is null) return;
            // Les infobulles de cellules sans texte (cases à cocher) ne sont pas des erreurs.
            if (message.Contains("Path=Content.Text", StringComparison.Ordinal)) return;
            lock (Erreurs) Erreurs.Add(message);
        }
    }

    public static async Task<int> ExecuterAsync(ParametresConnexion parametres)
    {
        var journal = new List<string>();
        Dialogues.JournalAutomatique = journal;
        var liaisons = new EcouteurLiaisons();
        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Listeners.Add(liaisons);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning;
        var etapes = new List<string>();
        var ok = true;
        void Etape(string e) { etapes.Add($"{DateTime.Now:HH:mm:ss} {e}"); }

        try
        {
            var b = await Base.ConnecterAsync(parametres, Environment.GetEnvironmentVariable("FG_ESSAI_LOGIN") ?? "LUDOVIC",
                Environment.GetEnvironmentVariable("FG_ESSAI_MDP") ?? "", Contexte.VersionLogiciel, Environment.MachineName);
            Etape($"Connexion : {b.Session.NomComplet} ({b.Session.TypeCompte})");
            var ctx = await Contexte.DemarrerAsync(b);
            var fenetre = new FenetrePrincipale(ctx);
            Application.Current.MainWindow = fenetre;
            fenetre.Show();
            await Task.Delay(4000);

            var tiers = await ctx.Tiers.ListerAsync();
            Etape($"Tiers en base : {tiers.Count}");
            if (tiers.Count == 0) { ok = false; Etape("ÉCHEC : aucun tiers (données d'exemple absentes ?)"); }

            var onglets = (TabControl)fenetre.FindName("Onglets");
            foreach (TabItem t in onglets.Items)
            {
                if (!t.IsEnabled || t.Visibility != Visibility.Visible && !fenetre.EstRange(t)) continue;
                onglets.SelectedItem = t;
                await Task.Delay(2000);
                Etape($"Onglet ouvert : {t.Header}");
                if (t.Content is EcranParametres p)
                    foreach (var nom in await p.ParcourirToutAsync()) Etape($"  Paramètre ouvert : {nom}");
            }

            if (tiers.Count > 0)
            {
                FenetreTiers.Ouvrir(ctx, tiers[0].Id, fenetre);
                await Task.Delay(3000);
                Etape($"Fiche ouverte : {tiers[0].Code}");
            }
            FenetreTiers.Ouvrir(ctx, null, fenetre);
            await Task.Delay(2000);
            Etape("Fiche nouveau tiers ouverte");

            var dossiers = await ctx.Dossiers.ListerAsync(new Donnees.Depots.FiltreDossiers(null, null));
            Etape($"Dossiers en base : {dossiers.Count}");
            if (dossiers.Count > 0)
            {
                FenetreDossier.Ouvrir(ctx, dossiers[0].Id, fenetre);
                await Task.Delay(3000);
                Etape($"Dossier ouvert : {dossiers[0].Numero} ({dossiers[0].StatutLibelle})");
            }
            FenetreDossier.Nouveau(ctx, fenetre);
            await Task.Delay(2500);
            Etape("Fiche nouveau dossier ouverte");
            if (fenetre.OwnedWindows.OfType<FenetreDossier>().LastOrDefault() is { } nouveau)
            {
                nouveau.Activate();
                var menuOk = await nouveau.EssaiMenuEmballageAsync();
                Etape(menuOk ? "Menu des emballages : reste ouvert pendant la saisie" : "ÉCHEC : le menu des emballages se referme tout seul");
                if (!menuOk) ok = false;
                if (Descendants(nouveau).OfType<System.Windows.Controls.DatePicker>().FirstOrDefault() is { } champDate)
                {
                    var probleme = await SaisieDates.EssayerAsync(champDate);
                    Etape(probleme is null ? "Champ date : saisie rapide, calendrier et « Aujourd'hui » fonctionnent" : "ÉCHEC : champ date : " + probleme);
                    if (probleme is not null) ok = false;
                }
                else { ok = false; Etape("ÉCHEC : aucun champ date dans la fiche dossier"); }
            }
            var parametrage = new FenetreParametrageCompte(ctx, premiereConnexion: true) { Owner = fenetre };
            parametrage.Show();
            await Task.Delay(1200);
            parametrage.Close();   // sans enregistrer : la taille des caractères revient comme avant
            Etape("Paramétrage de mon compte ouvert");
            var recherche = new FenetreRecherche(ctx) { Owner = fenetre };
            recherche.Show();
            await Task.Delay(800);
            recherche.Close();
            Etape("Recherche globale ouverte");

            var groupages = await ctx.Groupages.ListerAsync(new Donnees.Depots.FiltreGroupages(null, null));
            Etape($"Groupages en base : {groupages.Count}");
            if (groupages.Count > 0)
            {
                FenetreGroupage.Ouvrir(ctx, groupages[0].Id, fenetre);
                await Task.Delay(2500);
                Etape($"Groupage ouvert : {groupages[0].Numero} ({groupages[0].Lots} lots)");

                // Documents : PDF et dessin pour l'imprimante (sans imprimer).
                var imp = new Donnees.Depots.DepotImpressions(ctx.Base);
                var manifeste = new Documents.GabaritManifeste(await imp.ManifesteAsync(groupages[0].Id));
                var pdf = Impression.EnregistrerPdf(manifeste);
                var traceur = new TraceurWpf();
                manifeste.Dessiner(traceur);
                Etape($"Manifeste : PDF {new FileInfo(pdf).Length / 1024} Ko, {traceur.Pages.Count} page(s) pour l'imprimante");
                var dossiersG = await imp.DossiersDuGroupageAsync(groupages[0].Id);
                if (dossiersG.Count > 0)
                {
                    var cmr = Impression.EnregistrerPdf(new Documents.GabaritCmr(await imp.CmrAsync(dossiersG[0])));
                    var format = await imp.FormatsAsync();
                    var etiq = Impression.EnregistrerPdf(new Documents.Recueil("Étiquettes essai",
                        (await imp.EtiquettesAsync(dossiersG)).Select(x => (Documents.IGabarit)new Documents.GabaritEtiquette(x, format))));
                    Etape($"CMR {new FileInfo(cmr).Length / 1024} Ko, étiquettes {new FileInfo(etiq).Length / 1024} Ko");
                }
                FenetreImpressions.Groupage(ctx, groupages[0].Id, groupages[0].Numero, fenetre);
                await Task.Delay(1500);
                Etape("Fenêtre des impressions ouverte");
            }
            foreach (var w in fenetre.OwnedWindows.OfType<Window>().ToList()) w.Close();

            // Lot 5 : palettes Europe et hausse gasoil.
            var soldes = await ctx.Palettes.SoldesAsync();
            Etape($"Palettes Europe : {soldes.Count} donneur(s) d'ordre suivi(s), {(await ctx.Palettes.NonApureesAsync()).Count} dossier(s) non apuré(s)");
            if (soldes.Count > 0)
            {
                var (recap, _) = await ctx.Palettes.RecapAsync(soldes[0].TiersId, DateTime.Today.AddMonths(-3), DateTime.Today);
                var pdfRecap = Impression.EnregistrerPdf(new Documents.GabaritRecapPalettes(recap));
                Etape($"Récapitulatif palettes {soldes[0].Code} : {recap.Lignes.Count} ligne(s), solde {recap.SoldeFinal}, PDF {new FileInfo(pdfRecap).Length / 1024} Ko");
            }
            var donneursGasoil = (await ctx.Gasoil.DonneursOrdreAsync()).Where(t => t.SoumisHausseGasoil).Select(t => t.Id).ToList();
            if (await ctx.Gasoil.ArticleAsync("gasoil.article_base", "301") is { } art301 && donneursGasoil.Count > 0)
            {
                var apercu = await ctx.Gasoil.ApercuAsync(donneursGasoil, DateTime.Today.AddDays(-30), DateTime.Today.AddDays(30), 3.5m, art301);
                Etape($"Hausse gasoil (aperçu seulement) : {apercu.Count(a => a.Montant != 0)} dossier(s), {apercu.Sum(a => a.Montant):N2} €");
            }

            // Lot 6 : facturation client (sur la base d'essai uniquement).
            var aFacturer = await ctx.Facturation.AFacturerAsync();
            Etape($"À facturer : {aFacturer.Count} dossier(s), dont {aFacturer.Count(l => l.EnAnomalie)} en anomalie");
            var client = aFacturer.Where(l => !l.EnAnomalie && l.TiersId is not null).GroupBy(l => l.TiersId!.Value).FirstOrDefault();
            if (client is not null)
            {
                var ids = client.Select(l => l.DossierId).ToList();
                var apercuFacture = await ctx.Facturation.ApercuAsync(client.Key, ids, DateTime.Today);
                var pdfApercu = Impression.EnregistrerPdf(new Documents.GabaritFacture(apercuFacture));
                Etape($"Aperçu facture {client.First().TiersCode} : {apercuFacture.Lignes.Count} ligne(s), {apercuFacture.TotalTtc:N2} € TTC, PDF {new FileInfo(pdfApercu).Length / 1024} Ko");
                var idFacture = await ctx.Facturation.EmettreAsync(client.Key, ids, DateTime.Today, true);
                var emise = (await ctx.Facturation.SuiviAsync(DateTime.Today, DateTime.Today)).First(f => f.Id == idFacture);
                var pdfFacture = await EnvoiFactures.PdfAsync(ctx, emise.Id, emise.Numero, false);
                Etape($"Facture émise {emise.Numero} : {emise.TotalTtc:N2} € TTC, Factur-X {new FileInfo(pdfFacture).Length / 1024} Ko, état « {emise.Etat} »");
                var acompte = Math.Round(emise.TotalTtc / 2, 2);
                await ctx.Facturation.EnregistrerReglementAsync(emise.TiersId, DateTime.Today, null, acompte, "ESSAI", null, [(emise.Id, acompte)]);
                var apres = (await ctx.Facturation.SuiviAsync(DateTime.Today, DateTime.Today)).First(f => f.Id == idFacture);
                Etape($"Règlement de {acompte:N2} € pointé : reste dû {apres.Reste:N2} €, état « {apres.Etat} »");
                var (export, exportees, nbEcritures) = await ctx.Facturation.ExportEbpAsync(DateTime.Today, DateTime.Today, true);
                Etape($"Export EBP : {exportees.Count} facture(s), {nbEcritures} écriture(s), {export.Length} caractères");
            }
            var relances = await ctx.Facturation.RelancesAsync(DateTime.Today.AddDays(60));
            Etape($"Relances proposées dans 60 jours : {relances.Count}");
            if (relances.Count > 0)
            {
                var lettre = Impression.EnregistrerPdf(new Documents.GabaritRelance(await ctx.Facturation.LettreRelanceAsync(relances[0], DateTime.Today)));
                Etape($"Lettre « {relances[0].Etape.Libelle} » pour {relances[0].TiersCode} : PDF {new FileInfo(lettre).Length / 1024} Ko");
            }
            new FenetreRelances(ctx) { Owner = fenetre }.Show();
            await Task.Delay(1500);
            Etape("Fenêtre des relances ouverte");
            new FenetreReglement(ctx) { Owner = fenetre }.Show();
            await Task.Delay(1500);
            Etape("Fenêtre de saisie d'un règlement ouverte");
            foreach (var w in fenetre.OwnedWindows.OfType<Window>().ToList()) w.Close();

            // Lot 7 : facturation fournisseur.
            var achats = await ctx.Fournisseurs.LignesAsync();
            Etape($"Factures sous-traitants : {achats.Count(l => l.Etat == "ATTENDUE")} attendue(s), {achats.Count(l => l.Etat == "ECART")} en écart, {achats.Count(l => l.Etat == "RECUE")} reçue(s)");
            var attendue = achats.FirstOrDefault(l => l.Etat == "ATTENDUE" && l.TiersId is not null);
            if (attendue is not null)
            {
                var pdfAchat = Path.Combine(Path.GetTempPath(), "FgTransports", "facture-sous-traitant-essai.pdf");
                Directory.CreateDirectory(Path.GetDirectoryName(pdfAchat)!);
                await File.WriteAllTextAsync(pdfAchat, "%PDF-1.4 facture de sous-traitant (essai)");
                var idAchat = await ctx.Fournisseurs.EnregistrerAsync(null, null, attendue.TiersId!.Value, "ESSAI-" + DateTime.Now.ToString("HHmmss"), DateTime.Today,
                    DateTime.Today.AddDays(30), attendue.MontantAttendu, Math.Round(attendue.MontantAttendu * 0.2m, 2), null, [attendue.DossierId], pdfAchat);
                var recue = (await ctx.Fournisseurs.LireAsync(idAchat))!;
                Etape($"Facture sous-traitant {recue.Numero} enregistrée avec son PDF : « {recue.EtatLibelle} », écart {recue.Ecart:N2} €");
                await ctx.Fournisseurs.ChangerEtatAsync(recue.Id, recue.Version, "VALIDEE", null);
                var (exportAchats, idsAchats, nbAchats) = await ctx.Fournisseurs.ExportEbpAsync(DateTime.Today, DateTime.Today, true);
                Etape($"Validée ; export EBP des achats : {idsAchats.Count} facture(s), {nbAchats} écriture(s), {exportAchats.Length} caractères");
                var l1 = (await ctx.Fournisseurs.LignesAsync()).First(l => l.FactureFournisseurId == idAchat);
                new FenetreFactureFournisseur(ctx, l1.TiersId!.Value, l1.TiersCode ?? "", [], null, (await ctx.Fournisseurs.LireAsync(idAchat))!) { Owner = fenetre }.Show();
                await Task.Delay(1500);
                Etape("Fenêtre de facture sous-traitant ouverte");
                foreach (var w in fenetre.OwnedWindows.OfType<Window>().ToList()) w.Close();
            }

            // Lot 8 : reprise Winfret avec les données de démonstration (rejouée deux fois : rien ne doit doubler).
            if (ctx.Droits.A(Domaine.Securite.Droits.RepriseExecuter))
            {
                var reprise = await new FgTransports.Reprise.ImportWinfret(ctx.Base).ExecuterAsync(FgTransports.Reprise.Demonstration.Source());
                var depotReprise = new FgTransports.Reprise.DepotReprise(ctx.Base);
                var controle = await depotReprise.ControleAsync(reprise.ExecutionId);
                Etape($"Reprise de démonstration : {reprise.Lues.Values.Sum()} ligne(s) lue(s), {reprise.Integrees.Values.Sum(v => v.Crees)} fiche(s) créée(s), " +
                      $"{controle.Count(c => c.EnEcart)} écart(s) au contrôle, {reprise.RequetesEnEchec.Count} requête(s) en échec");
                var reprise2 = await new FgTransports.Reprise.ImportWinfret(ctx.Base).ExecuterAsync(FgTransports.Reprise.Demonstration.Source());
                var crees2 = reprise2.Integrees.Where(k => k.Key is "tiers" or "dossiers" or "factures" or "groupages").Sum(k => k.Value.Crees);
                Etape($"Reprise rejouée : {crees2} fiche(s) en double (attendu : 0)");
                if (crees2 != 0 || controle.Any(c => c.EnEcart) || reprise.RequetesEnEchec.Count > 0) ok = false;
                Etape($"Doublons de tiers proposés : {(await depotReprise.GroupesDoublonsAsync()).Count} groupe(s)");
            }

            // Lot 9 : statistiques (les trois vues doivent donner le même CA sur la même période).
            if (ctx.Droits.A(Domaine.Securite.Droits.StatistiquesConsulter))
            {
                var annee = new Donnees.Depots.FiltreStatistiques(new DateTime(DateTime.Today.Year, 1, 1), new DateTime(DateTime.Today.Year, 12, 31));
                var parClient = await ctx.Statistiques.ParClientAsync(annee);
                var parJour = await ctx.Statistiques.ParJourAsync(annee);
                var parMois = await ctx.Statistiques.ComparaisonAsync(DateTime.Today.Year, null, new DateTime(DateTime.Today.Year, 12, 31));
                decimal caClients = parClient.Sum(c => c.Ca), caJours = parJour.Sum(j => j.Ca), caMois = parMois.Sum(m => m.CaN);
                Etape($"Statistiques {DateTime.Today.Year} : {parClient.Count} client(s), {parJour.Count} jour(s), CA {caClients:N2} € par client / {caJours:N2} € par jour / {caMois:N2} € par mois, " +
                      $"marges visibles : {(await ctx.Statistiques.VoitMargesAsync() ? "oui" : "non")}");
                if (caClients != caJours || caClients != caMois) { ok = false; Etape("ÉCHEC : le CA diffère selon la vue"); }
                foreach (var vue in new[] { EcranStatistiques.VueClients, EcranStatistiques.VueJours, EcranStatistiques.VueComparaison })
                {
                    fenetre.OuvrirStatistiques(vue);
                    await Task.Delay(1500);
                    Etape($"Statistiques : vue {vue + 1} ouverte");
                }
            }

            // Lot 10 : grilles tarifaires (prix proposé d'après le département de livraison et le nombre de palettes).
            var grilles = await ctx.Tarifs.ListerAsync();
            Etape($"Grilles tarifaires : {grilles.Count} grille(s), module {(await ctx.Tarifs.ModuleActifAsync() ? "activé" : "désactivé")}");
            var avecPrix = grilles.FirstOrDefault(g => g.Actif && g.NbDepartements > 0);
            if (avecPrix is not null)
            {
                var fiche = (await ctx.Tarifs.LireAsync(avecPrix.Id))!;
                var (dep, tranche) = fiche.Prix.Keys.First();
                var prix = await ctx.Tarifs.ProposerAsync(avecPrix.ClientId, dep, fiche.Tranches[tranche].Min, DateTime.Today);
                Etape($"Prix proposé ({avecPrix.Pour}, département {dep}, {fiche.Tranches[tranche].LibelleLong}) : {prix?.Prix:N2} € par « {prix?.GrilleNom} »");
                if (prix is null) { ok = false; Etape("ÉCHEC : aucun prix trouvé dans une grille qui en a"); }
            }
            new FenetreGrillesTarifaires(ctx) { Owner = fenetre }.Show();
            await Task.Delay(2000);
            Etape("Fenêtre des grilles tarifaires ouverte");
            foreach (var w in fenetre.OwnedWindows.OfType<Window>().ToList()) w.Close();

            // Sauvegarde par le service du serveur.
            await ctx.Sauvegardes.DemanderMaintenantAsync();
            Etape("Sauvegarde demandée");
            var limite = DateTime.Now.AddMinutes(3);
            Donnees.Depots.LigneSauvegarde? derniere = null;
            while (DateTime.Now < limite)
            {
                derniere = (await ctx.Sauvegardes.HistoriqueAsync(1)).FirstOrDefault();
                if (derniere?.Statut is "REUSSIE" or "ECHEC") break;
                await Task.Delay(5000);
            }
            Etape($"Sauvegarde : {derniere?.Statut ?? "aucune"} — {derniere?.Message} — {derniere?.Fichier} ({derniere?.Taille})");
            if (derniere?.Statut != "REUSSIE") ok = false;

            fenetre.Close();
            await Task.Delay(1000);
        }
        catch (Exception ex)
        {
            ok = false;
            Etape("ÉCHEC : " + ex);
        }

        var erreurs = journal.Where(l => l.StartsWith("ERREUR", StringComparison.Ordinal)).ToList();
        if (erreurs.Count > 0) ok = false;
        var lignes = new List<string> { ok ? "RESULTAT: OK" : "RESULTAT: ECHEC", "", "Étapes :" };
        lignes.AddRange(etapes);
        lignes.Add(""); lignes.Add("Messages affichés :"); lignes.AddRange(journal);
        lignes.Add(""); lignes.Add($"Erreurs de liaison ({liaisons.Erreurs.Count}) :");
        lock (liaisons.Erreurs) lignes.AddRange(liaisons.Erreurs.Distinct().Take(200));
        await File.WriteAllLinesAsync(FichierResultat, lignes);
        return ok ? 0 : 4;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var enfant = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            yield return enfant;
            foreach (var d in Descendants(enfant)) yield return d;
        }
    }
}
