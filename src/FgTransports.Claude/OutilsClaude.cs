using System.ComponentModel;
using FgTransports.Donnees;
using ModelContextProtocol.Server;

namespace FgTransports.Claude;

/// <summary>Connexion à la base, ouverte au premier besoin avec le jeton de la personne, rouverte si la session a expiré.</summary>
public static class Liaison
{
    public static string? CheminConnexion { get; set; }
    public static string Version => typeof(Liaison).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    private static Base? _base;
    private static readonly SemaphoreSlim Verrou = new(1, 1);

    private static async Task<Base> BaseAsync(bool neuve)
    {
        if (!neuve && _base is not null) return _base;
        if (_base is not null) { try { await _base.DisposeAsync(); } catch { /* déjà fermée */ } _base = null; }
        var jeton = LiaisonClaude.LireJeton()
                    ?? throw new ErreurMetier("Claude n'est pas branché sur ce PC. Dans FG Transports : menu Fichier, « Brancher Claude sur mon compte ».");
        if (string.IsNullOrWhiteSpace(CheminConnexion) || !File.Exists(CheminConnexion))
            throw new ErreurMetier("Réglage de connexion introuvable. Rebranchez Claude depuis FG Transports.");
        _base = await Base.ConnecterClaudeAsync(ParametresConnexion.Lire(CheminConnexion), jeton, Version, Environment.MachineName);
        return _base;
    }

    /// <summary>
    /// Écritures (créer, modifier, changer un statut) : limitées en nombre par heure, pour qu'un texte piégé lu dans une
    /// fiche ne puisse pas faire modifier des dossiers en série (SEC-022).
    /// </summary>
    public static readonly LimiteEcritures Limite = new(LimiteEcritures.ParHeureParDefaut);

    public static Task<string> EcrireAsync(Func<ServiceClaude, Task<string>> action)
        => Limite.Prendre(DateTime.UtcNow)
            ? ExecuterAsync(action)
            : Task.FromResult($"ERREUR : Claude a déjà fait {Limite.Maximum} créations ou modifications dans l'heure. " +
                              "Par sécurité, les suivantes sont à faire dans FG Transports (ou plus tard).");

    /// <summary>Exécute une action et renvoie toujours un texte lisible par Claude, même en cas d'erreur.</summary>
    public static async Task<string> ExecuterAsync(Func<ServiceClaude, Task<string>> action)
    {
        await Verrou.WaitAsync();
        try
        {
            // La session expire après une longue inactivité : on la rouvre avec le jeton, une fois.
            var b = await BaseAsync(false);
            if (!await b.SignalerPresenceAsync())
            {
                b = await BaseAsync(true);
                if (!await b.SignalerPresenceAsync())
                    return "ERREUR : FG Transports refuse la connexion de Claude (mot de passe provisoire à changer, ou compte désactivé).";
            }
            try { return await action(new ServiceClaude(b)); }
            catch (SessionExpireeException) { return await action(new ServiceClaude(await BaseAsync(true))); }
        }
        catch (ErreurMetier ex) { return "ERREUR : " + ex.Message; }
        catch (Exception ex) { return "ERREUR : " + TraductionErreurs.Traduire(ex).Message; }
        finally { Verrou.Release(); }
    }
}

/// <summary>Au plus N écritures sur une heure glissante.</summary>
public sealed class LimiteEcritures(int maximum)
{
    public const int ParHeureParDefaut = 30;
    private readonly Queue<DateTime> _faites = new();
    public int Maximum { get; } = maximum;

    public bool Prendre(DateTime maintenantUtc)
    {
        lock (_faites)
        {
            while (_faites.Count > 0 && _faites.Peek() <= maintenantUtc.AddHours(-1)) _faites.Dequeue();
            if (_faites.Count >= Maximum) return false;
            _faites.Enqueue(maintenantUtc);
            return true;
        }
    }
}

[McpServerToolType]
public sealed class OutilsClaude
{
    [McpServerTool(Name = "rechercher", ReadOnly = true), Description("Recherche dans FG Transports (numéro de dossier, référence, nom de client, ville…).")]
    public static Task<string> Rechercher([Description("Texte à chercher")] string texte)
        => Liaison.ExecuterAsync(s => s.RechercherAsync(texte));

    [McpServerTool(Name = "lister_dossiers", ReadOnly = true), Description("Liste les dossiers (commandes) par date d'enlèvement. Sans date : ceux du jour.")]
    public static Task<string> ListerDossiers(
        [Description("Date de début, jj/mm/aaaa")] string? du = null,
        [Description("Date de fin, jj/mm/aaaa")] string? au = null,
        [Description("Code ou nom du client (donneur d'ordre ou expéditeur/destinataire)")] string? client = null,
        [Description("Code postal ou ville")] string? ville = null)
        => Liaison.ExecuterAsync(s => s.ListerDossiersAsync(du, au, client, ville));

    [McpServerTool(Name = "lire_dossier", ReadOnly = true), Description("Tout le détail d'un dossier à partir de son numéro.")]
    public static Task<string> LireDossier([Description("Numéro du dossier")] string numero)
        => Liaison.ExecuterAsync(s => s.LireDossierAsync(numero));

    [McpServerTool(Name = "lire_tiers", ReadOnly = true), Description("Fiche d'un tiers (client, adresse, transporteur…) par son code ou son nom.")]
    public static Task<string> LireTiers([Description("Code ou nom du tiers")] string code)
        => Liaison.ExecuterAsync(s => s.LireTiersAsync(code));

    [McpServerTool(Name = "listes_de_choix", ReadOnly = true), Description("Codes possibles pour le sens, le service, les emballages et les statuts.")]
    public static Task<string> ListesDeChoix() => Liaison.ExecuterAsync(s => s.ListesDeChoixAsync());

    [McpServerTool(Name = "creer_dossier", Destructive = true, ReadOnly = false),
     Description("Crée un dossier (commande de transport). Le donneur d'ordre, l'expéditeur et le destinataire sont des codes tiers ; " +
                 "pour une adresse sans fiche, utiliser expediteur_ponctuel / destinataire_ponctuel. Les tarifs par défaut du client sont repris.")]
    public static Task<string> CreerDossier(
        [Description("Code du donneur d'ordre (client facturé)")] string donneur_ordre,
        [Description("Code tiers de l'expéditeur")] string? expediteur = null,
        [Description("Adresse ponctuelle de l'expéditeur si pas de fiche")] AdresseClaude? expediteur_ponctuel = null,
        [Description("Code tiers du destinataire")] string? destinataire = null,
        [Description("Adresse ponctuelle du destinataire si pas de fiche")] AdresseClaude? destinataire_ponctuel = null,
        [Description("Date d'enlèvement jj/mm/aaaa")] string? date_enlevement = null,
        [Description("Date de livraison jj/mm/aaaa")] string? date_livraison = null,
        [Description("Référence d'enlèvement")] string? ref_enlevement = null,
        [Description("Référence de livraison")] string? ref_livraison = null,
        [Description("Impératif d'enlèvement (heure, RDV…)")] string? imperatif_enlevement = null,
        [Description("Impératif de livraison")] string? imperatif_livraison = null,
        [Description("Code du sens")] string? sens = null,
        [Description("Code du service")] string? service = null,
        [Description("Marchandises : quantité, code emballage, description")] MarchandiseClaude[]? marchandises = null,
        [Description("Poids total en kg")] decimal? poids_kg = null,
        [Description("Commentaires")] string? commentaires = null)
        => Liaison.EcrireAsync(s => s.CreerDossierAsync(donneur_ordre, new ChampsDossier
        {
            Expediteur = expediteur,
            ExpediteurPonctuel = expediteur_ponctuel,
            Destinataire = destinataire,
            DestinatairePonctuel = destinataire_ponctuel,
            DateEnlevement = date_enlevement,
            DateLivraison = date_livraison,
            RefEnlevement = ref_enlevement,
            RefLivraison = ref_livraison,
            ImperatifEnlevement = imperatif_enlevement,
            ImperatifLivraison = imperatif_livraison,
            Sens = sens,
            Service = service,
            Marchandises = marchandises,
            PoidsKg = poids_kg,
            Commentaires = commentaires,
        }));

    [McpServerTool(Name = "modifier_dossier", Destructive = true, ReadOnly = false),
     Description("Modifie un dossier existant. Seuls les champs indiqués changent. Les marchandises indiquées remplacent toutes les lignes.")]
    public static Task<string> ModifierDossier(
        [Description("Numéro du dossier")] string numero,
        [Description("Code tiers de l'expéditeur")] string? expediteur = null,
        [Description("Adresse ponctuelle de l'expéditeur")] AdresseClaude? expediteur_ponctuel = null,
        [Description("Code tiers du destinataire")] string? destinataire = null,
        [Description("Adresse ponctuelle du destinataire")] AdresseClaude? destinataire_ponctuel = null,
        [Description("Date d'enlèvement jj/mm/aaaa")] string? date_enlevement = null,
        [Description("Date de livraison jj/mm/aaaa")] string? date_livraison = null,
        [Description("Référence d'enlèvement")] string? ref_enlevement = null,
        [Description("Référence de livraison")] string? ref_livraison = null,
        [Description("Impératif d'enlèvement")] string? imperatif_enlevement = null,
        [Description("Impératif de livraison")] string? imperatif_livraison = null,
        [Description("Code du sens")] string? sens = null,
        [Description("Code du service")] string? service = null,
        [Description("Marchandises (remplacent toutes les lignes)")] MarchandiseClaude[]? marchandises = null,
        [Description("Poids total en kg")] decimal? poids_kg = null,
        [Description("Commentaires (remplacent les anciens)")] string? commentaires = null)
        => Liaison.EcrireAsync(s => s.ModifierDossierAsync(numero, new ChampsDossier
        {
            Expediteur = expediteur,
            ExpediteurPonctuel = expediteur_ponctuel,
            Destinataire = destinataire,
            DestinatairePonctuel = destinataire_ponctuel,
            DateEnlevement = date_enlevement,
            DateLivraison = date_livraison,
            RefEnlevement = ref_enlevement,
            RefLivraison = ref_livraison,
            ImperatifEnlevement = imperatif_enlevement,
            ImperatifLivraison = imperatif_livraison,
            Sens = sens,
            Service = service,
            Marchandises = marchandises,
            PoidsKg = poids_kg,
            Commentaires = commentaires,
        }));

    [McpServerTool(Name = "changer_statut", Destructive = true, ReadOnly = false), Description("Pose un statut manuel sur un dossier (voir listes_de_choix). Jamais « livré » : c'est fait à la main dans FG Transports.")]
    public static Task<string> ChangerStatut([Description("Numéro du dossier")] string numero, [Description("Code ou libellé du statut")] string statut)
        => Liaison.EcrireAsync(s => s.ChangerStatutAsync(numero, statut));
}
