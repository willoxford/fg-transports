using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FgTransports.Client.Services;
using FgTransports.Domaine.Gasoil;
using FgTransports.Domaine.Securite;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

/// <summary>
/// Hausse gasoil (§14) : assistant (clients, période, %, article de base, aperçu, validation) et historique des hausses,
/// avec modification du % (recalcul de la période) et annulation en une fois. Jamais sur un dossier facturé.
/// </summary>
public partial class EcranGasoil : UserControl
{
    public sealed class ClientCoche(TiersGasoil t) : INotifyPropertyChanged
    {
        public long Id { get; } = t.Id;
        public string Code { get; } = t.Code;
        public string Nom { get; } = t.RaisonSociale;
        public string? Ville { get; } = t.Ville;
        private bool _coche = t.SoumisHausseGasoil;
        public bool Coche { get => _coche; set { _coche = value; PropertyChanged?.Invoke(this, new(nameof(Coche))); } }
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    private readonly Contexte? _ctx;
    private bool _pret;
    private List<ClientCoche> _clients = [];
    private long? _articleHausse;
    private bool _apercuAJour;

    private EcranGasoil() { InitializeComponent(); }

    public EcranGasoil(Contexte ctx) : this()
    {
        _ctx = ctx;
        GrilleApercu.Contexte = GrilleHausses.Contexte = ctx;
        var peut = ctx.Droits.A(Droits.GasoilAppliquer);
        Assistant.IsEnabled = peut;
        BoutonModifier.IsEnabled = BoutonAnnuler.IsEnabled = BoutonClients.IsEnabled = peut;
        if (!peut) Assistant.ToolTip = "Réservé au chef d'exploitation (droit « Appliquer une hausse gasoil »).";
        var (du, au) = HausseGasoil.PeriodeParDefaut(DateTime.Today);
        Du.SelectedDate = du; Au.SelectedDate = au;
        ctx.AbonnerTable("hausses_gasoil", ch => { if (_pret) { _ = ChargerHaussesAsync(); } });
        Loaded += async (_, _) =>
        {
            if (_pret) return;
            await Dialogues.EssayerAsync(async () =>
            {
                _clients = (await ctx.Gasoil.DonneursOrdreAsync()).Select(t => new ClientCoche(t)).ToList();
                ListeClients.ItemsSource = _clients;
                var articles = (await ctx.Listes.ArticlesAsync()).Where(a => a.Actif).ToList();
                ArticleBase.ItemsSource = articles;
                var b = await ctx.Gasoil.ArticleAsync("gasoil.article_base", "301");
                ArticleBase.SelectedItem = articles.FirstOrDefault(a => a.Id == b);
                _articleHausse = await ctx.Gasoil.ArticleAsync("gasoil.article_hausse", "999");
                var ah = articles.FirstOrDefault(a => a.Id == _articleHausse);
                TexteArticleHausse.Text = ah is null
                    ? "Article de hausse introuvable : vérifiez le paramètre « gasoil.article_hausse » et la liste des articles."
                    : $"La ligne ajoutée aux dossiers : {ah.Affichage} = % × montant de l'article de base, arrondi au centime. Vente uniquement.";
                await ChargerHaussesAsync();
            });
            _pret = true;
        };
    }

    public async Task ActualiserAsync() => await Dialogues.EssayerAsync(ChargerHaussesAsync);

    private async Task ChargerHaussesAsync()
    {
        if (_ctx is null) return;
        GrilleHausses.ItemsSource = await _ctx.Gasoil.OperationsAsync();
    }

    private IReadOnlyList<long> ClientsCoches => _clients.Where(c => c.Coche).Select(c => c.Id).ToList();

    private decimal? LirePourcentage()
        // La base garde 3 décimales : l'aperçu calcule avec le même pourcentage que celui qui sera appliqué.
        => decimal.TryParse(Pourcentage.Text.Trim().Replace('.', ','), NumberStyles.Number, CultureInfo.GetCultureInfo("fr-FR"), out var p)
            ? Math.Round(p, 3, MidpointRounding.AwayFromZero) : null;

    private void Saisie_Changed(object sender, EventArgs e)
    {
        if (_hausseEnCours is not null) return; // modification des clients d'une hausse : rien à prévisualiser
        _apercuAJour = false;
        if (BoutonValider is not null) BoutonValider.IsEnabled = false;
    }

    private void Filtre_Changed(object sender, TextChangedEventArgs e)
    {
        var f = Filtre.Text.Trim();
        ListeClients.ItemsSource = f == "" ? _clients
            : _clients.Where(c => $"{c.Code} {c.Nom} {c.Ville}".Contains(f, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private void Tous_Click(object sender, RoutedEventArgs e) { foreach (ClientCoche c in ListeClients.ItemsSource) c.Coche = true; Saisie_Changed(sender, e); }
    private void Aucun_Click(object sender, RoutedEventArgs e) { foreach (ClientCoche c in ListeClients.ItemsSource) c.Coche = false; Saisie_Changed(sender, e); }

    private bool Controler()
    {
        var problemes = HausseGasoil.Controler(ClientsCoches.Count, Du.SelectedDate, Au.SelectedDate, LirePourcentage(),
            (ArticleBase.SelectedItem as ArticleListe)?.Id, _articleHausse);
        if (problemes.Count == 0) return true;
        Dialogues.Info(string.Join("\n", problemes));
        return false;
    }

    private async void Apercu_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || !Controler()) return;
        var pct = LirePourcentage()!.Value;
        await Dialogues.EssayerAsync(async () =>
        {
            var lignes = await _ctx.Gasoil.ApercuAsync(ClientsCoches, Du.SelectedDate!.Value, Au.SelectedDate!.Value, pct, ((ArticleListe)ArticleBase.SelectedItem).Id);
            var avecMontant = lignes.Where(l => l.Montant != 0).ToList();
            GrilleApercu.ItemsSource = avecMontant;
            TitreApercu.Text = $"Aperçu : {avecMontant.Count} dossier(s) concerné(s) à {pct.ToString("0.###", CultureInfo.CurrentCulture)} %";
            var parClient = avecMontant.GroupBy(l => l.TiersCode).Select(g => $"{g.Key} : {g.Sum(x => x.Montant):N2} €");
            var deja = lignes.Count(l => l.DejaSoumis);
            TotauxApercu.Text = $"Total : {avecMontant.Sum(l => l.Montant):N2} €   ·   " + string.Join("   ·   ", parClient)
                + (deja > 0 ? $"\nAttention : {deja} dossier(s) ont déjà une hausse active sur cette période (la validation sera refusée ; modifiez plutôt le % de cette hausse)." : "")
                + "\nLes dossiers facturés et non facturables ne sont jamais touchés. Les dossiers créés plus tard dans la période recevront la hausse automatiquement.";
            _apercuAJour = true;
            BoutonValider.IsEnabled = true;
        });
    }

    private async void Valider_Click(object sender, RoutedEventArgs e)
    {
        if (_hausseEnCours is not null) { await EnregistrerClientsAsync(); return; }
        if (_ctx is null || !_apercuAJour || !Controler()) return;
        var pct = LirePourcentage()!.Value;
        if (!Dialogues.Confirmer($"Appliquer une hausse gasoil de {pct:0.###} % du {Du.SelectedDate:dd/MM/yyyy} au {Au.SelectedDate:dd/MM/yyyy} à {ClientsCoches.Count} client(s) ?\n\n"
                                 + "Elle pourra être modifiée ou annulée en une fois (sauf sur les dossiers facturés entre-temps).")) return;
        if (await Dialogues.EssayerAsync(async () =>
            {
                await _ctx.Gasoil.AppliquerAsync(ClientsCoches, Du.SelectedDate!.Value, Au.SelectedDate!.Value, pct, ((ArticleListe)ArticleBase.SelectedItem).Id, _articleHausse!.Value);
                await ChargerHaussesAsync();
            }))
        {
            var op = (GrilleHausses.ItemsSource as IEnumerable<OperationGasoil>)?.FirstOrDefault(o => !o.Annulee);
            Notifications.Afficher(op is null ? "Hausse gasoil appliquée." : $"Hausse gasoil appliquée : {op.NbDossiers} dossier(s), {op.MontantTotal:N2} €.");
            BoutonValider.IsEnabled = false;
            _apercuAJour = false;
        }
    }

    private OperationGasoil? Hausse => GrilleHausses.SelectedItem as OperationGasoil;

    private async void Modifier_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        if (Hausse is not { Annulee: false } h) { Dialogues.Info("Choisissez une hausse active dans la liste."); return; }
        var saisie = FenetreSaisie.Demander(Window.GetWindow(this), "Hausse gasoil",
            $"Nouveau pourcentage pour la hausse {h.Periode} (actuellement {h.Pourcentage:0.###} %).\nTous les dossiers non facturés de la période seront recalculés.",
            h.Pourcentage.ToString("0.###", CultureInfo.CurrentCulture));
        if (saisie is null) return;
        if (!decimal.TryParse(saisie.Trim().Replace('.', ','), NumberStyles.Number, CultureInfo.GetCultureInfo("fr-FR"), out var pct) || pct <= 0 || pct >= 100)
        { Dialogues.Info("Le pourcentage doit être compris entre 0 et 100."); return; }
        if (await Dialogues.EssayerAsync(async () => { await _ctx.Gasoil.ModifierPourcentageAsync(h.Id, pct, h.Version); await ChargerHaussesAsync(); }))
            Notifications.Afficher($"Hausse recalculée à {pct:0.###} %.");
    }

    // ------------------------------------------------------------------ clients d'une hausse déjà appliquée

    private OperationGasoil? _hausseEnCours;
    private List<long> _clientsHorsListe = [];

    private async void Clients_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        if (Hausse is not { Annulee: false } h) { Dialogues.Info("Choisissez une hausse active dans la liste."); return; }
        await Dialogues.EssayerAsync(async () =>
        {
            var ids = (await _ctx.Gasoil.ClientsAsync(h.Id)).ToHashSet();
            foreach (var c in _clients) c.Coche = ids.Contains(c.Id);
            _clientsHorsListe = ids.Where(id => _clients.All(c => c.Id != id)).ToList(); // clients devenus inactifs : on les garde
            _hausseEnCours = h;
            TitreAssistant.Text = $"Clients de la hausse {h.Periode} ({h.Pourcentage:0.###} %)";
            ZoneReglages.IsEnabled = false;
            BoutonApercu.Visibility = Visibility.Collapsed;
            BoutonRetour.Visibility = Visibility.Visible;
            BoutonValider.Content = "Enregistrer les clients";
            BoutonValider.IsEnabled = true;
            Filtre.Text = "";
        });
    }

    private async Task EnregistrerClientsAsync()
    {
        if (_ctx is null || _hausseEnCours is not { } h) return;
        var ids = ClientsCoches.Concat(_clientsHorsListe).Distinct().ToList();
        if (ids.Count == 0) { Dialogues.Info("Gardez au moins un client, ou annulez la hausse."); return; }
        if (!Dialogues.Confirmer($"Enregistrer {ids.Count} client(s) pour la hausse {h.Periode} ({h.Pourcentage:0.###} %) ?\n\n"
                                 + "Les clients ajoutés reçoivent la ligne de hausse sur leurs dossiers non facturés de la période ; "
                                 + "les clients retirés la perdent. Les dossiers déjà facturés ne changent pas.")) return;
        if (await Dialogues.EssayerAsync(async () => { await _ctx.Gasoil.ModifierClientsAsync(h.Id, ids, h.Version); await ChargerHaussesAsync(); }))
        {
            var op = (GrilleHausses.ItemsSource as IEnumerable<OperationGasoil>)?.FirstOrDefault(o => o.Id == h.Id);
            Notifications.Afficher(op is null ? "Clients de la hausse enregistrés." : $"Clients enregistrés : la hausse porte sur {op.NbDossiers} dossier(s), {op.MontantTotal:N2} €.");
            await QuitterModeClientsAsync();
        }
    }

    private async void Retour_Click(object sender, RoutedEventArgs e) => await QuitterModeClientsAsync();

    private async Task QuitterModeClientsAsync()
    {
        _hausseEnCours = null;
        _clientsHorsListe = [];
        TitreAssistant.Text = "Nouvelle hausse gasoil";
        ZoneReglages.IsEnabled = true;
        BoutonApercu.Visibility = Visibility.Visible;
        BoutonRetour.Visibility = Visibility.Collapsed;
        BoutonValider.Content = "5. Valider et appliquer";
        BoutonValider.IsEnabled = false;
        _apercuAJour = false;
        if (_ctx is not null)
            await Dialogues.EssayerAsync(async () =>
            {
                _clients = (await _ctx.Gasoil.DonneursOrdreAsync()).Select(t => new ClientCoche(t)).ToList();
                ListeClients.ItemsSource = _clients;
                Filtre.Text = "";
            });
    }

    private async void Annuler_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        if (Hausse is not { Annulee: false } h) { Dialogues.Info("Choisissez une hausse active dans la liste."); return; }
        if (!Dialogues.Confirmer($"Annuler la hausse gasoil de {h.Pourcentage:0.###} % {h.Periode} ?\n\nLa ligne sera retirée de tous les dossiers non facturés. Les dossiers déjà facturés gardent la leur.")) return;
        var n = 0;
        if (await Dialogues.EssayerAsync(async () => { n = await _ctx.Gasoil.AnnulerAsync(h.Id); await ChargerHaussesAsync(); }))
            Notifications.Afficher($"Hausse annulée : retirée de {n} dossier(s).");
    }

    private async void VoirDossiers_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null || Hausse is not { } h) { Dialogues.Info("Choisissez une hausse dans la liste."); return; }
        await Dialogues.EssayerAsync(async () =>
        {
            var lignes = await _ctx.Gasoil.DossiersAsync(h.Id);
            GrilleApercu.ItemsSource = lignes;
            TitreApercu.Text = $"Dossiers portant la hausse {h.Periode} ({h.Pourcentage:0.###} %)";
            TotauxApercu.Text = $"{lignes.Count} dossier(s), {lignes.Sum(l => l.Montant):N2} € (dont {lignes.Count(l => l.DejaSoumis)} facturé(s)).";
            BoutonValider.IsEnabled = false;
            _apercuAJour = false;
        });
    }

    private void Dossier_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_ctx is not null && GrilleApercu.SelectedItem is DossierGasoil d) FenetreDossier.Ouvrir(_ctx, d.DossierId, Window.GetWindow(this));
    }
}
