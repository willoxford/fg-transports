using Dapper;
using FgTransports.Donnees;

namespace FgTransports.Donnees.Depots;

public sealed class DroitCatalogue
{
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public string Ecran { get; set; } = "";
    public int Ordre { get; set; }
}

/// <summary>Coordonnées de l'utilisateur connecté (paramétrage de la première connexion).</summary>
public sealed class MonCompte
{
    public string Login { get; set; } = "";
    public string Nom { get; set; } = "";
    public string? Prenom { get; set; }
    public string? Telephone { get; set; }
    public string? Email { get; set; }
    public int Version { get; set; }
}

public sealed class TypeCompte
{
    public long Id { get; set; }
    public string Nom { get; set; } = "";
    public bool EstAdmin { get; set; }
}

public sealed class LigneJournal
{
    public long Id { get; set; }
    public DateTime Horodatage { get; set; }
    public string? UtilisateurLogin { get; set; }
    public string ObjetType { get; set; } = "";
    public long? ObjetId { get; set; }
    public string Operation { get; set; } = "";
    public string? Resume { get; set; }
    public string? Details { get; set; }
    public DateTime HorodatageLocal => Horodatage.ToLocalTime();
}

public sealed record FiltreJournal(DateTime? Du, DateTime? Au, string? Utilisateur, string? ObjetType, long? ObjetId, string? Texte, int Limite = 2000);

public sealed class UtilisateurConnecte
{
    public string Login { get; set; } = "";
    public string NomComplet { get; set; } = "";
    public string? Machine { get; set; }
    public DateTime Depuis { get; set; }
}

/// <summary>Résultat de l'ouverture d'une fiche : main prise, ou qui l'a déjà.</summary>
public sealed class EtatVerrou
{
    public bool ALaMain { get; set; }
    public string? NomComplet { get; set; }
    public string? Machine { get; set; }
    public DateTime? Depuis { get; set; }

    /// <summary>« Ouvert par Jordan Exploit (PC-02) depuis 09:12 ».</summary>
    public string Texte => ALaMain ? "" :
        $"Ouvert par {NomComplet}{(string.IsNullOrWhiteSpace(Machine) ? "" : $" ({Machine})")}{(Depuis is { } d ? $" depuis {d.ToLocalTime():HH:mm}" : "")}";
}

/// <summary>Utilisateurs, droits, journal, verrous, préférences, version minimale.</summary>
public sealed class DepotSysteme(Base b)
{
    // ----- Droits par type de compte -----

    public Task<IReadOnlyList<DroitCatalogue>> CatalogueDroitsAsync()
        => b.AvecConnexionAsync(async c => (IReadOnlyList<DroitCatalogue>)(await c.QueryAsync<DroitCatalogue>(
            "select code, libelle, ecran, ordre from fg.droits order by ordre, code")).AsList());

    public Task<IReadOnlyList<TypeCompte>> TypesCompteAsync()
        => b.AvecConnexionAsync(async c => (IReadOnlyList<TypeCompte>)(await c.QueryAsync<TypeCompte>(
            "select id, nom, est_admin from fg.types_compte where actif order by ordre, nom")).AsList());

    /// <summary>Paires (type de compte, droit) accordées.</summary>
    public Task<IReadOnlyList<(long TypeCompteId, string Droit)>> DroitsAccordesAsync()
        => b.AvecConnexionAsync(async c => (IReadOnlyList<(long, string)>)(await c.QueryAsync<(long, string)>(
            "select type_compte_id, droit_code from fg.types_compte_droits")).AsList());

    /// <summary>
    /// Enregistre seulement les cases changées à l'écran (une seule transaction) : ce qu'un collègue a changé entre-temps
    /// sur d'autres cases, et les droits des types de compte qui ne sont pas à l'écran (inactifs, créés depuis), restent.
    /// </summary>
    public Task EnregistrerDroitsAsync(IReadOnlyCollection<(long TypeCompteId, string Droit)> ajouts,
                                       IReadOnlyCollection<(long TypeCompteId, string Droit)> retraits)
        => b.EnTransactionAsync(async (c, tx) =>
        {
            foreach (var (t, d) in retraits)
                await c.ExecuteAsync("delete from fg.types_compte_droits where type_compte_id = @t and droit_code = @d", new { t, d }, tx);
            foreach (var (t, d) in ajouts)
                await c.ExecuteAsync("insert into fg.types_compte_droits (type_compte_id, droit_code) values (@t, @d) on conflict do nothing", new { t, d }, tx);
        });

    public Task DefinirMotDePasseAsync(long utilisateurId, string motDePasse, bool provisoire = true)
        => b.AvecConnexionAsync(c => c.ExecuteAsync("select fg.definir_mot_de_passe(@utilisateurId, @motDePasse, @provisoire)",
            new { utilisateurId, motDePasse, provisoire }));

    public Task DebloquerAsync(long utilisateurId)
        => b.AvecConnexionAsync(c => c.ExecuteAsync("select fg.debloquer_utilisateur(@utilisateurId)", new { utilisateurId }));

    // ----- Version minimale des postes -----

    public Task<string> VersionMinimaleAsync()
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<string>("select version_client_minimale from fg.systeme")!)!;

    public Task DefinirVersionMinimaleAsync(string version)
        => b.AvecConnexionAsync(c => c.ExecuteAsync("select fg.definir_version_minimale(@version)", new { version }));

    // ----- Journal d'audit -----

    public Task<IReadOnlyList<LigneJournal>> JournalAsync(FiltreJournal f)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<LigneJournal>)(await c.QueryAsync<LigneJournal>(
            """
            select id, horodatage, utilisateur_login, objet_type, objet_id, operation, resume, details::text as details
              from fg.journal
             where (@Du::timestamptz is null or horodatage >= @Du)
               and (@Au::timestamptz is null or horodatage < @Au)
               and (@Utilisateur::text is null or utilisateur_login ilike @Utilisateur)
               and (@ObjetType::text is null or objet_type = @ObjetType)
               and (@ObjetId::bigint is null or objet_id = @ObjetId)
               and (@Texte::text is null or resume ilike '%' || @Texte || '%' or details::text ilike '%' || @Texte || '%')
             order by id desc
             limit @Limite
            """, f)).AsList());

    // ----- Claude -----

    /// <summary>Branche Claude sur ce PC : retourne le jeton (à garder sur le PC, il n'est montré qu'une fois).</summary>
    public Task<string> CreerJetonClaudeAsync(string machine)
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<string>("select fg.creer_jeton_claude(@machine)", new { machine }))!;

    /// <summary>Débranche Claude de ce PC (ou de tous les PC si machine est null).</summary>
    public Task<int> RevoquerJetonsClaudeAsync(string? machine)
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<int>("select fg.revoquer_jetons_claude(@machine)", new { machine }));

    public Task<IReadOnlyList<(string Machine, DateTime CreeLe, DateTime? DernierUsage)>> JetonsClaudeAsync()
        => b.AvecConnexionAsync(async c => (IReadOnlyList<(string, DateTime, DateTime?)>)(await c.QueryAsync<(string, DateTime, DateTime?)>(
            "select machine, cree_le, dernier_usage from fg.jetons_claude_actifs()")).AsList());

    // ----- Verrou des fiches -----

    /// <summary>
    /// Ouvre une fiche (dossier, groupage, tiers) : prend la main si personne ne l'a,
    /// sinon indique qui l'a (la fiche est alors en lecture seule).
    /// </summary>
    public Task<EtatVerrou> OuvrirFicheAsync(string objetType, long objetId)
        => b.AvecConnexionAsync(c => c.QuerySingleAsync<EtatVerrou>(
            "select a_la_main as ALaMain, nom_complet as NomComplet, machine as Machine, depuis as Depuis from fg.ouvrir_fiche(@objetType, @objetId)",
            new { objetType, objetId }));

    /// <summary>
    /// Signe de vie des fiches ouvertes sur ce poste : la base retire les verrous des fiches fermées (restés coincés
    /// après une coupure), reprend la main sur celles qui sont libres et dit qui tient les autres.
    /// </summary>
    public async Task<IReadOnlyList<(string Type, long Id, EtatVerrou Etat)>> GarderFichesAsync(IReadOnlyCollection<(string Type, long Id)> fiches)
    {
        var lignes = await b.AvecConnexionAsync(c => c.QueryAsync<(string, long, bool, string?, string?, DateTime?)>(
            "select objet_type, objet_id, a_la_main, nom_complet, machine, depuis from fg.garder_fiches(@types, @ids)",
            new { types = fiches.Select(f => f.Type).ToArray(), ids = fiches.Select(f => f.Id).ToArray() }));
        return lignes.Select(l => (l.Item1, l.Item2, new EtatVerrou { ALaMain = l.Item3, NomComplet = l.Item4, Machine = l.Item5, Depuis = l.Item6 })).ToList();
    }

    public Task FermerFicheAsync(string objetType, long objetId)
        => b.AvecConnexionAsync(c => c.ExecuteAsync("select fg.liberer_verrou(@objetType, @objetId)", new { objetType, objetId }));

    // ----- Préférences de l'utilisateur -----

    public Task<string?> LirePreferenceAsync(string cle)
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<string?>(
            "select valeur from fg.preferences_utilisateur where utilisateur_id = fg.utilisateur_courant() and cle = @cle", new { cle }));

    public Task EcrirePreferenceAsync(string cle, string? valeur)
        => b.AvecConnexionAsync(c => c.ExecuteAsync(
            """
            insert into fg.preferences_utilisateur (utilisateur_id, cle, valeur) values (fg.utilisateur_courant(), @cle, @valeur)
            on conflict (utilisateur_id, cle) do update set valeur = excluded.valeur
            """, new { cle, valeur }));

    // ----- Paramétrage de la première connexion (comptes hors administrateur) -----

    /// <summary>Vrai si l'utilisateur connecté (hors administrateur) n'a pas encore paramétré son compte.</summary>
    public Task<bool> ParametrageAFaireAsync()
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<bool>("select coalesce(fg.parametrage_a_faire(), false)"));

    public Task<MonCompte> MonCompteAsync()
        => b.AvecConnexionAsync(c => c.QuerySingleAsync<MonCompte>(
            "select login, nom, prenom, telephone, email, version from fg.utilisateurs where id = fg.utilisateur_courant()"));

    /// <summary>Enregistre les coordonnées de l'utilisateur connecté et note le paramétrage comme fait.</summary>
    public Task EnregistrerMonCompteAsync(MonCompte m)
        => b.AvecConnexionAsync(c => c.ExecuteAsync("select fg.enregistrer_mon_compte(@Nom, @Prenom, @Telephone, @Email, @Version)", m));

    /// <summary>L'administrateur fait revenir la fenêtre de paramétrage à la prochaine connexion de l'utilisateur.</summary>
    public Task ReinitialiserParametrageAsync(long utilisateurId)
        => b.AvecConnexionAsync(c => c.ExecuteAsync("select fg.reinitialiser_parametrage(@utilisateurId)", new { utilisateurId }));

    // ----- Paramètres divers -----

    public Task<string?> ParametreAsync(string cle)
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<string?>("select valeur from fg.parametres where cle = @cle", new { cle }));

    /// <summary>Prochain numéro d'une numérotation (DOSSIER, GROUPAGE, FACTURE…).</summary>
    public Task<string> ProchainNumeroAsync(string code)
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<string>("select fg.prochain_numero(@code)", new { code })!)!;
}

public sealed class PaysListe
{
    public string Code { get; set; } = "";
    public string Nom { get; set; } = "";
    public override string ToString() => $"{Nom} ({Code})";
}

public sealed class ArticleListe
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public bool Actif { get; set; }
    /// <summary>Taux de TVA de l'article, repris sur la ligne de préfacturation (retour de debug n°27).</summary>
    public long? TauxTvaId { get; set; }
    public string Affichage => $"{Code} — {Libelle}";
    public override string ToString() => Affichage;
}

public sealed class ElementCode
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public override string ToString() => Libelle;
}

/// <summary>Type de pièce jointe, avec le statut que le dossier prend quand on en joint un (s'il y en a un).</summary>
public sealed class TypeDocument
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public string? StatutPose { get; set; }
    public string Explication => StatutPose is null ? "" : $"le dossier passe en {StatutPose}";
    public override string ToString() => Libelle;
}

/// <summary>Listes de choix utilisées dans les fiches.</summary>
public sealed class DepotListes(Base b)
{
    public Task<IReadOnlyList<PaysListe>> PaysAsync()
        => b.AvecConnexionAsync(async c => (IReadOnlyList<PaysListe>)(await c.QueryAsync<PaysListe>(
            "select code, nom from fg.pays where actif order by (code = 'FR') desc, nom")).AsList());

    public Task<IReadOnlyList<ArticleListe>> ArticlesAsync()
        => b.AvecConnexionAsync(async c => (IReadOnlyList<ArticleListe>)(await c.QueryAsync<ArticleListe>(
            "select id, code, libelle, actif, taux_tva_id from fg.articles order by ordre, code")).AsList());

    public Task<IReadOnlyList<ElementCode>> ModesReglementAsync()
        => b.AvecConnexionAsync(async c => (IReadOnlyList<ElementCode>)(await c.QueryAsync<ElementCode>(
            "select id, code, libelle from fg.modes_reglement where actif order by ordre, libelle")).AsList());

    public Task<IReadOnlyList<ElementCode>> CategoriesDocumentsAsync()
        => b.AvecConnexionAsync(async c => (IReadOnlyList<ElementCode>)(await c.QueryAsync<ElementCode>(
            "select id, code, libelle from fg.categories_documents where actif order by ordre, libelle")).AsList());

    public Task<IReadOnlyList<TypeDocument>> TypesDocumentsAsync()
        => b.AvecConnexionAsync(async c => (IReadOnlyList<TypeDocument>)(await c.QueryAsync<TypeDocument>(
            """
            select k.id, k.code, k.libelle,
                   (select s.libelle from fg.statuts s where s.categorie_document_id = k.id and s.actif order by s.ordre limit 1) as statut_pose
              from fg.categories_documents k
             where k.actif
             order by k.ordre, k.libelle
            """)).AsList());
}
