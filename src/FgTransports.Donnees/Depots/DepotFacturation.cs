using System.Text.Json;
using Dapper;
using FgTransports.Documents;
using FgTransports.Domaine.Facturation;
using Npgsql;

namespace FgTransports.Donnees.Depots;

public sealed class LigneAFacturer
{
    public long DossierId { get; set; }
    public string Numero { get; set; } = "";
    public DateTime? DateEnlevement { get; set; }
    public DateTime? DateLivraison { get; set; }
    public DateTime? LivreLe { get; set; }
    public string? RefEnlevement { get; set; }
    public long? TiersId { get; set; }
    public string? TiersCode { get; set; }
    public string? TiersNom { get; set; }
    public bool CmrJointesFactureDefaut { get; set; }
    public string? ExpVille { get; set; }
    public string? DesVille { get; set; }
    public string? DesNom { get; set; }
    public decimal Quantite { get; set; }
    public decimal? PoidsKg { get; set; }
    public decimal TotalVente { get; set; }
    public decimal TotalAchat { get; set; }
    public string Anomalies { get; set; } = "";
    /// <summary>TVA qui sera appliquée sur la facture (« TVA 20 % », « Autoliquidation »…), retour de debug n°27.</summary>
    public string? Tva { get; set; }
    public bool EnAnomalie => Anomalies.Length > 0;
    public DateTime? LivreLeLocal => LivreLe?.ToLocalTime();
    /// <summary>Date de livraison pour le classement « dernières livraisons d'abord » (n°37) : la date prévue du dossier.</summary>
    public DateTime? DateLivraisonClassement => DateLivraison ?? LivreLeLocal?.Date;
    public string Groupe => TiersId is null ? "Sans donneur d'ordre" : $"{TiersCode} — {TiersNom}";
    /// <summary>Tri : anomalies en tête.</summary>
    public int Rang => EnAnomalie ? 0 : 1;
}

public sealed class LigneSuiviFacture
{
    public long Id { get; set; }
    public string Numero { get; set; } = "";
    public string Nature { get; set; } = "";
    public long TiersId { get; set; }
    public string TiersCode { get; set; } = "";
    public string? TiersNom { get; set; }
    public string? Email { get; set; }
    public DateTime DateFacture { get; set; }
    public DateTime DateEcheance { get; set; }
    public decimal TotalHt { get; set; }
    public decimal TotalTva { get; set; }
    public decimal TotalTtc { get; set; }
    public string RegimeTva { get; set; } = "";
    public bool CmrJointes { get; set; }
    public DateTime? EnvoyeeLe { get; set; }
    public DateTime? Relance1Le { get; set; }
    public DateTime? Relance2Le { get; set; }
    public DateTime? Relance3Le { get; set; }
    public DateTime? Relance4Le { get; set; }
    public DateTime? ExporteeLe { get; set; }
    public long? FactureOrigineId { get; set; }
    public string? FactureOrigine { get; set; }
    public decimal Regle { get; set; }
    public decimal Reste { get; set; }
    public DateTime? DernierReglement { get; set; }
    public int NbDossiers { get; set; }
    /// <summary>Total (négatif) des avoirs faits sur cette facture.</summary>
    public decimal Avoirs { get; set; }
    public bool EstAvoir => Nature == "AVOIR";
    public string TypeDocument => EstAvoir ? "Avoir" : "Facture";
    /// <summary>Étapes de recouvrement faites (identifiant de l'étape → date), lues en JSON dans la vue.</summary>
    public string Etapes
    {
        get => _etapesJson;
        set
        {
            _etapesJson = value ?? "{}";
            var lu = string.IsNullOrWhiteSpace(_etapesJson) ? null : JsonSerializer.Deserialize<Dictionary<string, DateTime>>(_etapesJson);
            EtapesFaites = (lu ?? []).ToDictionary(kv => long.Parse(kv.Key), kv => kv.Value);
            DatesEtapes = (lu ?? []).ToDictionary(kv => kv.Key, kv => (DateTime?)kv.Value);
        }
    }
    private string _etapesJson = "{}";
    public IReadOnlyDictionary<long, DateTime> EtapesFaites { get; private set; } = new Dictionary<long, DateTime>();
    /// <summary>Pour les colonnes du suivi : une colonne par étape (clé = identifiant de l'étape).</summary>
    public Dictionary<string, DateTime?> DatesEtapes { get; private set; } = [];
    /// <summary>Procédure en vigueur (étapes actives dans l'ordre), posée au chargement. Chaque étape a sa case dans
    /// <see cref="DatesEtapes"/>, vide si elle n'est pas faite (sinon la colonne de l'étape ne trouve pas sa valeur).</summary>
    public IReadOnlyList<EtapeRecouvrement> Procedure
    {
        get => _procedure;
        set
        {
            _procedure = value ?? [];
            foreach (var e in _procedure) DatesEtapes.TryAdd(e.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), null);
        }
    }
    private IReadOnlyList<EtapeRecouvrement> _procedure = [];
    /// <summary>Tranches de couleur du retard (paramètre « suivi.tranches_retard »), posées au chargement.</summary>
    public IReadOnlyList<TrancheRetard> TranchesRetard { get; set; } = [];
    /// <summary>Jours écoulés depuis l'échéance, pour une facture pas entièrement réglée (0 sinon).</summary>
    public int JoursRetard => RetardFactures.Jours(EstAvoir, Reste, DateEcheance, DateTime.Today);
    public int? JoursRetardAffiches => JoursRetard > 0 ? JoursRetard : null;
    /// <summary>Couleur de la tranche de retard atteinte (rien si pas en retard).</summary>
    public string? CouleurRetard => RetardFactures.Couleur(JoursRetard, TranchesRetard);
    /// <summary>Fond clair de la ligne, de la couleur du retard.</summary>
    public string? FondRetard => CouleurRetard is { } c ? RetardFactures.Teinte(c) : null;
    public bool EnRetard => CouleurRetard is not null;
    public EtapeRecouvrement? DerniereEtape => Recouvrement.Derniere(Procedure, EtapesFaites);
    public string? EmailFacturation { get; set; }
    public string? EmailContact { get; set; }
    public bool CmrMailSepare { get; set; }
    /// <summary>Dossiers débloqués après cette facture (avoir et refacturation à faire).</summary>
    public string? DossiersDebloques { get; set; }
    /// <summary>Où partent la facture et les CMR (fiche du client).</summary>
    public PlanEnvoi Envoi => PlanEnvoi.Calculer(EmailFacturation ?? Email, EmailContact, CmrMailSepare);
    public string EnvoiCmr => !CmrJointes ? "Non" : Envoi.CmrAPart ? $"À part : {Envoi.AdresseCmr ?? "(pas d'adresse)"}" : "Avec la facture";
    private (string Etat, string Couleur) EtatCouleur
        => RegleFacturation.Etat(EstAvoir, TotalTtc, Reste, DateEcheance, DerniereEtape?.Libelle, DateTime.Today, Avoirs,
                                 DerniereEtape is { } d && Procedure.Count > 0 && Procedure[^1] == d);
    public string Etat => EtatCouleur.Etat;
    public string Couleur => EtatCouleur.Couleur;
    public string EcheanceTexte => DateEcheance <= DateFacture ? "À réception" : DateEcheance.ToString("dd/MM/yyyy");
    public DateTime? EnvoyeeLeLocal => EnvoyeeLe?.ToLocalTime();
}

public sealed class LigneReglement
{
    public long Id { get; set; }
    public long TiersId { get; set; }
    public string TiersCode { get; set; } = "";
    public string TiersNom { get; set; } = "";
    public DateTime DateReglement { get; set; }
    public string? Mode { get; set; }
    public decimal Montant { get; set; }
    public string? Reference { get; set; }
    public string? Commentaire { get; set; }
    public decimal Affecte { get; set; }
    public string? Factures { get; set; }
    public string Sens { get; set; } = "ENCAISSEMENT";
    public decimal NonAffecte => Montant - Affecte;
    public string Type => Sens == "REMBOURSEMENT" ? "Remboursement" : "Encaissement";
}

/// <summary>Relance proposée : un client, une étape de recouvrement, ses factures concernées.</summary>
public sealed record RelanceProposee(long TiersId, string TiersCode, string? TiersNom, string? Email, EtapeRecouvrement Etape, IReadOnlyList<LigneSuiviFacture> Factures)
{
    public string EtapeLibelle => Etape.Libelle;
    public decimal Total => Factures.Sum(f => f.Reste);
    public string Liste => string.Join(", ", Factures.Select(f => f.Numero));
}

/// <summary>Facturation client (§15) : à facturer, émission (Factur-X), avoirs, suivi, relances, règlements, export EBP.</summary>
public sealed class DossierFacture
{
    public long DossierId { get; set; }
    public string Numero { get; set; } = "";
    public decimal MontantHt { get; set; }
    public bool Coche { get; set; } = true;
}

/// <summary>Une ligne d'une facture, pour un avoir ligne par ligne (retour de debug n°31).</summary>
public sealed class LigneFacturePourAvoir : System.ComponentModel.INotifyPropertyChanged
{
    public long Id { get; set; }
    public long? DossierId { get; set; }
    public string? DossierNumero { get; set; }
    public string? ArticleCode { get; set; }
    public string Libelle { get; set; } = "";
    public decimal Quantite { get; set; }
    public decimal MontantHt { get; set; }
    public decimal TauxTva { get; set; }
    /// <summary>Déjà créditée par un avoir : ne peut plus être cochée.</summary>
    public bool Creditee { get; set; }
    public bool Cochable => !Creditee;
    private bool _coche;
    public bool Coche { get => _coche; set { if (_coche == value) return; _coche = value && !Creditee; PropertyChanged?.Invoke(this, new(nameof(Coche))); } }
    public string Dossier => DossierNumero ?? "Sans dossier";
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
}

public sealed class DepotFacturation(Base b)
{
    /// <summary>Nombre de dossiers à facturer (accueil) : compté par la base (audit du 18/12/2026).</summary>
    public Task<long> CompterAFacturerAsync()
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>("select count(*) from fg.v_a_facturer"));

    public async Task<IReadOnlyList<LigneAFacturer>> AFacturerAsync()
    {
        var lignes = (await b.AvecConnexionAsync(c => c.QueryAsync<LigneAFacturer>(
            "select * from fg.v_a_facturer order by (anomalies = '') , tiers_code, date_enlevement, numero"))).AsList();
        // Retour de debug n°27 : la TVA qui sera appliquée (régime du client, puis taux de la ligne ou de l'article).
        var tva = (await b.AvecConnexionAsync(c => c.QueryAsync<(long DossierId, string? Tva)>(
            """
            select p.dossier_id,
                   case fg.regime_tva_tiers(d.donneur_ordre_id)
                        when 'UE' then 'Autoliquidation'
                        when 'HORS_UE' then 'Exonéré'
                        else string_agg(distinct coalesce(tl.libelle, ta.libelle, 'Taux manquant'), ' / ') end
              from fg.dossiers_prefacturation p
              join fg.dossiers d on d.id = p.dossier_id
              join fg.articles a on a.id = p.article_id
              left join fg.taux_tva tl on tl.id = p.taux_tva_id
              left join fg.taux_tva ta on ta.id = a.taux_tva_id
             where p.dossier_id = any(@ids) and coalesce(p.prix_vente, 0) * p.quantite <> 0   -- comme à l'émission (audit n°7)
             group by p.dossier_id, d.donneur_ordre_id
            """, new { ids = lignes.Select(l => l.DossierId).ToArray() }))).ToDictionary(x => x.DossierId, x => x.Tva);
        foreach (var l in lignes) l.Tva = tva.GetValueOrDefault(l.DossierId);
        return lignes;
    }

    /// <summary>
    /// Retour de debug n°29, PHASE DE TEST SEULEMENT : supprime une facture (ou un avoir) au lieu de faire un avoir.
    /// La base refuse hors administrateur, si le réglage « facturation.suppression_test » n'est pas à « oui »,
    /// ou si la base n'est pas sur le PC lui-même (serveur de l'entreprise). Les dossiers redeviennent « à facturer ».
    /// </summary>
    public async Task<string> SupprimerFactureTestAsync(long factureId)
        => await b.EnTransactionAsync((c, tx) => c.ExecuteScalarAsync<string?>("select fg.supprimer_facture_test(@factureId)", new { factureId }, tx)) ?? "";

    /// <summary>Vrai si le réglage de la phase de test permet de supprimer une facture.</summary>
    public async Task<bool> SuppressionTestPermiseAsync()
        => await b.AvecConnexionAsync(c => c.ExecuteScalarAsync<string?>("select valeur from fg.parametres where cle = 'facturation.suppression_test'")) == "oui";

    // ------------------------------------------------------------------ émission

    /// <summary>
    /// Émet la facture d'un client et enregistre son PDF Factur-X, dans une seule transaction :
    /// si le PDF ne peut pas être produit, rien n'est émis et aucun numéro n'est consommé.
    /// </summary>
    /// <param name="totauxAttendus">Version 1.60.0 : montant HT de chaque dossier tel qu'il était affiché quand l'utilisateur
    /// a confirmé. Si un dossier a changé entre-temps (autre poste, hausse gasoil), rien n'est émis et aucun numéro n'est pris.</param>
    public Task<long> EmettreAsync(long tiersId, IReadOnlyCollection<long> dossiers, DateTime date, bool cmrJointes,
                                   IReadOnlyDictionary<long, decimal>? totauxAttendus = null)
        => b.EnTransactionAsync(async (c, tx) =>
        {
            await c.ExecuteAsync("select fg.debut_facturation()", transaction: tx);
            var id = await c.ExecuteScalarAsync<long>("select fg.emettre_facture(@tiersId, @dossiers, @date::date, @cmrJointes)",
                new { tiersId, dossiers = dossiers.ToArray(), date, cmrJointes }, tx);
            if (totauxAttendus is not null)
            {
                // Les dossiers sont verrouillés par l'émission : ce qu'on lit ici est exactement ce qui a été facturé.
                var reels = await c.QueryAsync<(long Id, string Numero, decimal Total)>(
                    "select id, numero, coalesce(total_vente, 0) from fg.dossiers where id = any(@ids) order by numero",
                    new { ids = dossiers.ToArray() }, tx);
                foreach (var (dossierId, numero, total) in reels)
                    if (totauxAttendus.TryGetValue(dossierId, out var affiche) && affiche != total)
                        throw new ErreurMetier($"Le montant du dossier {numero} a changé depuis l'affichage ({affiche:N2} € → {total:N2} € HT). "
                                               + "Aucune facture n'a été émise : actualisez la liste, vérifiez, puis relancez.");
            }
            await EnregistrerPdfAsync(c, tx, id);
            return id;
        });

    /// <summary>Avoir sur une facture (tous ses dossiers si <paramref name="dossiers"/> est vide) ; les dossiers reviennent « à facturer ».</summary>
    public Task<long> AvoirAsync(long factureId, IReadOnlyCollection<long>? dossiers, DateTime date, string motif)
        => b.EnTransactionAsync(async (c, tx) =>
        {
            await c.ExecuteAsync("select fg.debut_facturation()", transaction: tx);
            var id = await c.ExecuteScalarAsync<long>("select fg.emettre_avoir(@factureId, @dossiers, @date::date, @motif)",
                new { factureId, dossiers = dossiers is { Count: > 0 } ? dossiers.ToArray() : null, date, motif }, tx);
            await EnregistrerPdfAsync(c, tx, id);
            return id;
        });

    /// <summary>Retour de debug n°31 : avoir sur des lignes choisies de la facture. Un dossier ne revient « à facturer »
    /// que lorsque toutes ses lignes de la facture sont créditées.</summary>
    public Task<long> AvoirLignesAsync(long factureId, IReadOnlyCollection<long> lignes, DateTime date, string motif)
        => b.EnTransactionAsync(async (c, tx) =>
        {
            await c.ExecuteAsync("select fg.debut_facturation()", transaction: tx);
            var id = await c.ExecuteScalarAsync<long>("select fg.emettre_avoir_lignes(@factureId, @lignes, @date::date, @motif)",
                new { factureId, lignes = lignes.ToArray(), date, motif }, tx);
            await EnregistrerPdfAsync(c, tx, id);
            return id;
        });

    /// <summary>Les lignes d'une facture, avec celles déjà créditées par un avoir.</summary>
    public async Task<IReadOnlyList<LigneFacturePourAvoir>> LignesPourAvoirAsync(long factureId)
        => (await b.AvecConnexionAsync(c => c.QueryAsync<LigneFacturePourAvoir>(
            """
            select id, dossier_id, dossier_numero, article_code, libelle, quantite, montant_ht, taux_tva,
                   fg.ligne_facture_creditee(id) as creditee
              from fg.factures_lignes where facture_id = @factureId
             order by dossier_numero nulls last, ordre, id
            """, new { factureId }))).AsList();

    private async Task EnregistrerPdfAsync(NpgsqlConnection c, NpgsqlTransaction tx, long id)
    {
        var doc = await DocumentAsync(c, tx, id);
        await c.ExecuteAsync("select fg.enregistrer_pdf_facture(@id, @pdf)", new { id, pdf = FacturX.Produire(doc) }, tx);
    }

    /// <summary>Aperçu (non émis, sans numéro) de la facture d'un client pour ces dossiers.</summary>
    public async Task<FactureDoc> ApercuAsync(long tiersId, IReadOnlyCollection<long> dossiers, DateTime date)
    {
        var t = await new DepotTiers(b).LireAsync(tiersId) ?? throw new ErreurMetier("Client introuvable.");
        var lignes = await b.AvecConnexionAsync(c => c.QueryAsync<LigneSql>(
            """
            select d.numero as dossier_numero,
                   concat_ws(' — ', to_char(d.date_enlevement, 'DD/MM/YYYY'), case when nullif(trim(d.ref_enlevement), '') is not null then 'Réf. ' || d.ref_enlevement end,
                             concat_ws(' → ', coalesce(e.ville, d.expediteur_ponctuel->>'Ville'), coalesce(x.raison_sociale, d.destinataire_ponctuel->>'Nom'))) as detail,
                   a.code as article_code,
                   coalesce(nullif(trim(p.libelle), ''), a.libelle)
                     || case when fg.regime_tva_tiers(d.donneur_ordre_id) = 'FRANCE' and tp.taux is null and ta.taux is null
                             then ' (taux de TVA manquant)' else '' end as libelle, p.quantite, p.prix_vente as prix_unitaire,
                   round(p.quantite * p.prix_vente, 2) as montant_ht,
                   case when fg.regime_tva_tiers(d.donneur_ordre_id) = 'FRANCE' then coalesce(tp.taux, ta.taux, 0) else 0 end as taux_tva
            from fg.dossiers d join fg.dossiers_prefacturation p on p.dossier_id = d.id join fg.articles a on a.id = p.article_id
            left join fg.taux_tva tp on tp.id = p.taux_tva_id left join fg.taux_tva ta on ta.id = a.taux_tva_id
            left join fg.tiers e on e.id = d.expediteur_id left join fg.tiers x on x.id = d.destinataire_id
            where d.id = any(@dossiers) and coalesce(p.prix_vente, 0) * p.quantite <> 0
            order by d.date_enlevement nulls last, d.numero, p.ordre, p.id
            """, new { dossiers = dossiers.ToArray() }));
        var regime = await b.AvecConnexionAsync(c => c.ExecuteScalarAsync<string>("select fg.regime_tva_tiers(@tiersId)", new { tiersId })) ?? "FRANCE";
        var docLignes = lignes.Select(l => l.Doc()).ToList();
        var tva = RegleFacturation.Tva(docLignes.Select(l => (l.MontantHt, l.TauxTva))).Select(x => new TvaFactureDoc(x.Taux, x.Base, x.Montant)).ToList();
        var ht = docLignes.Sum(l => l.MontantHt);
        var tvaTotal = tva.Sum(x => x.Montant);
        var (soc, iban, bic) = await SocieteAsync();
        var mention = await MentionAsync(regime, t.TvaIntra);
        var mode = await ModeReglementAsync(t.ModeReglementId);
        var echeance = RegleFacturation.Echeance(date, t.DelaiPaiementJours, t.FinDeMois);
        return new FactureDoc("(aperçu)", false, date, echeance,
            new ClientFactureDoc(t.Code, DepotImpressions.Adresse(t, null), t.Siren, t.TvaIntra, t.RefFactureLibelle),
            docLignes, tva, ht, tvaTotal, ht + tvaTotal, regime, mention,
            RegleFacturation.Conditions(await new DepotImpressions(b).ParametreAsync("facture.conditions"), date, echeance),
            null, null, null, soc, iban, bic, Apercu: true,
            Reglement: ReglementFacture.Mention(mode, iban, bic, soc.RaisonSociale), CodePaiement: ReglementFacture.CodeFacturX(mode, iban));
    }

    /// <summary>Mode de règlement d'une fiche client (phrase et code Factur-X), ou rien.</summary>
    private Task<ModeReglementFacture?> ModeReglementAsync(long? id)
        => id is null ? Task.FromResult<ModeReglementFacture?>(null)
           : b.AvecConnexionAsync(c => c.QueryFirstOrDefaultAsync<ModeReglementFacture?>(
               "select code, libelle, mention_facture as mention, code_facturx as codefacturx from fg.modes_reglement where id = @id", new { id }));

    private async Task<string> MentionAsync(string regime, string? tva)
    {
        var imp = new DepotImpressions(b);
        return regime switch
        {
            "UE" => await imp.ParametreAsync("facture.mention_ue") + " N° TVA du client : " + tva,
            "HORS_UE" => await imp.ParametreAsync("facture.mention_hors_ue"),
            _ => await imp.ParametreAsync("facture.mention_france"),
        };
    }

    private async Task<(SocieteDoc, string?, string?)> SocieteAsync()
    {
        var soc = await new DepotImpressions(b).SocieteAsync();
        var (iban, bic) = await b.AvecConnexionAsync(c => c.QueryFirstAsync<(string?, string?)>("select iban, bic from fg.societes order by par_defaut desc, id limit 1"));
        return (soc, iban, bic);
    }

    private sealed class LigneSql
    {
        public string? DossierNumero { get; set; }
        public string? Detail { get; set; }
        public string? ArticleCode { get; set; }
        public string Libelle { get; set; } = "";
        public decimal Quantite { get; set; }
        public decimal PrixUnitaire { get; set; }
        public decimal MontantHt { get; set; }
        public decimal TauxTva { get; set; }
        public string? CompteVente { get; set; }
        public LigneFactureDoc Doc() => new(DossierNumero, Detail, ArticleCode, Libelle, Quantite, PrixUnitaire, MontantHt, TauxTva);
    }

    private sealed class EnteteSql
    {
        public string Numero { get; set; } = "";
        public string Nature { get; set; } = "";
        public DateTime DateFacture { get; set; }
        public DateTime DateEcheance { get; set; }
        public string Client { get; set; } = "{}";
        public string? Reglement { get; set; }
        public string RegimeTva { get; set; } = "";
        public string? MentionTva { get; set; }
        public decimal TotalHt { get; set; }
        public decimal TotalTva { get; set; }
        public decimal TotalTtc { get; set; }
        public string? Origine { get; set; }
        public DateTime? DateOrigine { get; set; }
        public string? Motif { get; set; }
    }

    /// <summary>Les données figées d'une facture émise, prêtes à imprimer.</summary>
    public Task<FactureDoc> DocumentAsync(long id) => b.AvecConnexionAsync(c => DocumentAsync(c, null, id));

    private async Task<FactureDoc> DocumentAsync(NpgsqlConnection c, NpgsqlTransaction? tx, long id)
    {
        var e = await c.QuerySingleAsync<EnteteSql>(
            """
            select f.numero, f.nature, f.date_facture, f.date_echeance, f.client::text as client, f.reglement::text as reglement, f.regime_tva, f.mention_tva,
                   f.total_ht, f.total_tva, f.total_ttc, o.numero as origine, o.date_facture as date_origine, f.motif
            from fg.factures f left join fg.factures o on o.id = f.facture_origine_id where f.id = @id
            """, new { id }, tx);
        var lignes = (await c.QueryAsync<LigneSql>("select * from fg.factures_lignes where facture_id = @id order by ordre, id", new { id }, tx))
            .Select(l => l.Doc()).ToList();
        var cl = JsonDocument.Parse(e.Client).RootElement;
        string? S(string k) => cl.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        var adresse = new AdresseDoc(S("nom"), new[] { S("adresse1"), S("adresse2"), S("adresse3") }.Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!).ToList(),
            S("code_postal"), S("ville"), S("pays"));
        // TVA par taux telle qu'enregistrée à l'émission (l'avoir qui solde un taux reprend la TVA restante au centime près).
        var tva = (await c.QueryAsync<(decimal Taux, decimal Base, decimal Montant)>(
                "select taux, base, montant from fg.tva_facture(@id) order by taux desc", new { id }, tx))
            .Select(x => new TvaFactureDoc(x.Taux, x.Base, x.Montant)).ToList();
        var soc = await c.QueryFirstAsync<SocieteSql>("select * from fg.societes order by par_defaut desc, id limit 1", transaction: tx);
        var conditions = await c.ExecuteScalarAsync<string?>("select valeur from fg.parametres where cle = 'facture.conditions'", transaction: tx);
        // Mode de règlement gardé à l'émission (rien sur une facture d'avant la 1.45.0 : virement, comme alors).
        ModeReglementFacture? mode = null;
        if (e.Reglement is { } rj)
        {
            var r = JsonDocument.Parse(rj).RootElement;
            string? R(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            mode = new ModeReglementFacture(R("code"), R("libelle"), R("mention"), R("code_facturx"));
        }
        return new FactureDoc(e.Numero, e.Nature == "AVOIR", e.DateFacture, e.DateEcheance,
            new ClientFactureDoc(S("code") ?? "", adresse, S("siren"), S("tva"), S("reference_libelle")),
            lignes, tva, e.TotalHt, e.TotalTva, e.TotalTtc, e.RegimeTva, e.MentionTva, RegleFacturation.Conditions(conditions, e.DateFacture, e.DateEcheance), e.Origine, e.DateOrigine, e.Motif,
            soc.Doc(), soc.Iban, soc.Bic,
            Reglement: ReglementFacture.Mention(mode, soc.Iban, soc.Bic, soc.RaisonSociale), CodePaiement: ReglementFacture.CodeFacturX(mode, soc.Iban));
    }

    private sealed class SocieteSql
    {
        public string RaisonSociale { get; set; } = "";
        public string? FormeJuridique { get; set; }
        public string? Adresse1 { get; set; }
        public string? CodePostal { get; set; }
        public string? Ville { get; set; }
        public string? PaysCode { get; set; }
        public string? Telephone { get; set; }
        public string? Email { get; set; }
        public string? Capital { get; set; }
        public string? Ape { get; set; }
        public string? TvaIntra { get; set; }
        public string? Siret { get; set; }
        public byte[]? Logo { get; set; }
        public string? Iban { get; set; }
        public string? Bic { get; set; }
        public SocieteDoc Doc() => new(RaisonSociale, FormeJuridique, Adresse1, CodePostal, Ville, PaysCode, Telephone, Email, Capital, Ape, TvaIntra, Siret, Logo);
    }

    /// <summary>Le PDF Factur-X tel qu'il a été émis.</summary>
    public async Task<byte[]> PdfAsync(long id)
        => await b.AvecConnexionAsync(c => c.ExecuteScalarAsync<byte[]?>("select pdf from fg.factures_fichiers where facture_id = @id", new { id }))
           ?? FacturX.Produire(await DocumentAsync(id));

    /// <summary>Les CMR signées des dossiers d'une facture (pour les joindre au mail).</summary>
    public async Task<IReadOnlyList<DocumentJoint>> CmrSigneesAsync(long factureId)
    {
        var dossiers = await b.AvecConnexionAsync(c => c.QueryAsync<long>(
            "select distinct dossier_id from fg.factures_lignes where facture_id = @factureId and dossier_id is not null", new { factureId }));
        var cmr = await b.AvecConnexionAsync(c => c.ExecuteScalarAsync<long?>(
            "select categorie_document_id from fg.statuts where marque_livre and actif and categorie_document_id is not null order by ordre limit 1"));
        var docs = new DepotDocuments(b);
        var liste = new List<DocumentJoint>();
        foreach (var d in dossiers) liste.AddRange((await docs.ListerAsync("dossiers", d)).Where(x => x.CategorieId == cmr));
        return liste;
    }

    /// <summary>Numéros des dossiers d'une facture qui n'ont pas encore de CMR signée (bilan avant l'envoi).</summary>
    public Task<IReadOnlyList<string>> DossiersSansCmrAsync(long factureId)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<string>)(await c.QueryAsync<string>(
            """
            select distinct d.numero
              from fg.factures_lignes l
              join fg.dossiers d on d.id = l.dossier_id
             where l.facture_id = @factureId
               and not exists (select 1 from fg.documents x
                                where x.objet_type = 'dossiers' and x.objet_id = d.id
                                  and x.categorie_id = (select categorie_document_id from fg.statuts
                                                         where marque_livre and actif and categorie_document_id is not null
                                                         order by ordre limit 1))
             order by d.numero
            """, new { factureId })).AsList());

    /// <summary>Les dossiers d'une facture, avec leur montant HT (pour un avoir partiel).</summary>
    public async Task<IReadOnlyList<DossierFacture>> DossiersAsync(long factureId)
        => (await b.AvecConnexionAsync(c => c.QueryAsync<DossierFacture>(
            """
            select dossier_id, dossier_numero as numero, sum(montant_ht) as montant_ht
            from fg.factures_lignes where facture_id = @factureId and dossier_id is not null
            group by dossier_id, dossier_numero order by dossier_numero
            """, new { factureId }))).AsList();

    // ------------------------------------------------------------------ suivi et relances

    public async Task<IReadOnlyList<LigneSuiviFacture>> SuiviAsync(DateTime? du = null, DateTime? au = null, long? tiersId = null, bool seulementNonReglees = false)
    {
        var procedure = Recouvrement.Ordonner(await EtapesRecouvrementAsync());
        var lignes = (await b.AvecConnexionAsync(c => c.QueryAsync<LigneSuiviFacture>(
            """
            select * from fg.v_factures_suivi
            where (@du::date is null or date_facture >= @du::date) and (@au::date is null or date_facture <= @au::date)
              and (@tiersId::bigint is null or tiers_id = @tiersId) and (not @seulementNonReglees or reste <> 0)
            order by date_facture desc, numero desc
            """, new { du, au, tiersId, seulementNonReglees }))).AsList();
        var tranches = RetardFactures.Lire(await new DepotImpressions(b).ParametreAsync("suivi.tranches_retard", RetardFactures.Defaut));
        foreach (var l in lignes) { l.Procedure = procedure; l.TranchesRetard = tranches; }
        return lignes;
    }

    /// <summary>Factures et avoirs émis mais pas encore envoyés au client.</summary>
    public async Task<IReadOnlyList<LigneSuiviFacture>> AEnvoyerAsync()
    {
        var procedure = Recouvrement.Ordonner(await EtapesRecouvrementAsync());
        var lignes = (await b.AvecConnexionAsync(c => c.QueryAsync<LigneSuiviFacture>(
            "select * from fg.v_factures_suivi where envoyee_le is null order by tiers_code, numero"))).AsList();
        foreach (var l in lignes) l.Procedure = procedure;
        return lignes;
    }

    /// <summary>Nombre de factures émises pas encore envoyées.</summary>
    public Task<int> NombreAEnvoyerAsync()
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<int>("select count(*) from fg.factures where envoyee_le is null"));

    public Task NoterSuiviAsync(IReadOnlyCollection<long> factures, string quoi, DateTime? quand = null)
        => b.AvecConnexionAsync(c => c.ExecuteAsync("select fg.noter_suivi_facture(@factures, @quoi, coalesce(@quand, now()))",
            new { factures = factures.ToArray(), quoi, quand = quand is { } q ? new DateTimeOffset(q.ToUniversalTime()) : (DateTimeOffset?)null }));

    /// <summary>Toutes les étapes de recouvrement (actives ou non), dans l'ordre réglé.</summary>
    public async Task<IReadOnlyList<EtapeRecouvrement>> EtapesRecouvrementAsync()
        => (await b.AvecConnexionAsync(c => c.QueryAsync<(long, string, string, int, int?, string?, string?, bool)>(
                "select id, code, libelle, ordre, jours, objet_lettre, texte, actif from fg.etapes_recouvrement order by ordre, id")))
            .Select(e => new EtapeRecouvrement(e.Item1, e.Item2, e.Item3, e.Item4, e.Item5, e.Item6, e.Item7, e.Item8)).ToList();

    /// <summary>Note une étape de recouvrement comme faite (à la date donnée) sur des factures.</summary>
    public Task NoterRecouvrementAsync(IReadOnlyCollection<long> factures, long etapeId, DateTime? le = null)
        => b.AvecConnexionAsync(c => c.ExecuteAsync("select fg.noter_recouvrement(@factures, @etapeId, @le::date)",
            new { factures = factures.ToArray(), etapeId, le = (le ?? DateTime.Today).Date }));

    /// <summary>Retire une étape notée par erreur.</summary>
    public Task RetirerRecouvrementAsync(IReadOnlyCollection<long> factures, long etapeId)
        => b.AvecConnexionAsync(c => c.ExecuteAsync("select fg.retirer_recouvrement(@factures, @etapeId)",
            new { factures = factures.ToArray(), etapeId }));

    /// <summary>Étapes à faire à la date donnée, regroupées par client et par étape.</summary>
    public async Task<IReadOnlyList<RelanceProposee>> RelancesAsync(DateTime aujourdhui)
    {
        var ouvertes = (await SuiviAsync(seulementNonReglees: true)).Where(f => !f.EstAvoir && f.Reste > 0);
        return ouvertes
            .Select(f => (f, e: Recouvrement.Due(f.DateEcheance, f.Reste, f.Procedure, f.EtapesFaites, aujourdhui)))
            .Where(x => x.e is not null)
            .GroupBy(x => (x.f.TiersId, x.e!.Id))
            .Select(g => new RelanceProposee(g.Key.TiersId, g.First().f.TiersCode, g.First().f.TiersNom, g.First().f.EmailFacturation ?? g.First().f.Email,
                g.First().e!, g.Select(x => x.f).OrderBy(f => f.DateFacture).ToList()))
            .OrderBy(r => r.TiersCode).ThenBy(r => r.Etape.Ordre).ToList();
    }

    /// <summary>Alerte du matin : la personne connectée la reçoit-elle, et à quelle heure ?</summary>
    public async Task<TimeSpan?> HeureAlerteRecouvrementAsync()
    {
        var pourMoi = await b.AvecConnexionAsync(c => c.ExecuteScalarAsync<bool>("select fg.alerte_recouvrement_pour_moi()"));
        return pourMoi ? Recouvrement.HeureAlerte(await new DepotImpressions(b).ParametreAsync("recouvrement.alerte_heure", "08:00")) : null;
    }

    public async Task<RelanceDoc> LettreRelanceAsync(RelanceProposee r, DateTime date)
    {
        var t = await new DepotTiers(b).LireAsync(r.TiersId) ?? throw new ErreurMetier("Client introuvable.");
        var (soc, iban, bic) = await SocieteAsync();
        var mode = await ModeReglementAsync(t.ModeReglementId);
        return new RelanceDoc(r.Etape.Libelle, r.Etape.ObjetLettre, new ClientFactureDoc(t.Code, DepotImpressions.Adresse(t, null), t.Siren, t.TvaIntra, null), date,
            r.Etape.Texte ?? "",
            r.Factures.Select(f => new LigneRelanceDoc(f.Numero, f.DateFacture, f.DateEcheance, f.TotalTtc, f.Reste)).ToList(),
            RegleFacturation.Conditions(await new DepotImpressions(b).ParametreAsync("facture.conditions"), null, null), soc, iban, bic,
            ReglementFacture.Mention(mode, iban, bic, soc.RaisonSociale));
    }

    // ------------------------------------------------------------------ règlements

    public async Task<IReadOnlyList<LigneReglement>> ReglementsAsync(DateTime? du = null)
        => (await b.AvecConnexionAsync(c => c.QueryAsync<LigneReglement>(
            "select * from fg.v_reglements where (@du::date is null or date_reglement >= @du::date) order by date_reglement desc, id desc", new { du }))).AsList();

    public Task<long> EnregistrerReglementAsync(long tiersId, DateTime date, long? modeId, decimal montant, string? reference, string? commentaire,
                                               IReadOnlyCollection<(long FactureId, decimal Montant)> affectations)
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>(
            "select fg.enregistrer_reglement(@tiersId, @date::date, @modeId, @montant, @reference, @commentaire, @aff::jsonb)",
            new
            {
                tiersId,
                date,
                modeId,
                montant,
                reference,
                commentaire,
                aff = JsonSerializer.Serialize(affectations.Select(a => new { facture_id = a.FactureId, montant = a.Montant }))
            }));

    /// <summary>Remboursement au client du trop-payé laissé par un avoir (montants en positif).</summary>
    public Task<long> EnregistrerRemboursementAsync(long tiersId, DateTime date, long? modeId, decimal montant, string? reference, string? commentaire,
                                                   IReadOnlyCollection<(long FactureId, decimal Montant)> affectations)
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<long>(
            "select fg.enregistrer_remboursement(@tiersId, @date::date, @modeId, @montant, @reference, @commentaire, @aff::jsonb)",
            new
            {
                tiersId,
                date,
                modeId,
                montant,
                reference,
                commentaire,
                aff = JsonSerializer.Serialize(affectations.Select(a => new { facture_id = a.FactureId, montant = a.Montant }))
            }));

    /// <summary>Pointage proposé : le montant est réparti sur les factures les plus anciennes d'abord.</summary>
    public static IReadOnlyList<(long FactureId, decimal Montant)> RepartirSurLesPlusAnciennes(decimal montant, IEnumerable<LigneSuiviFacture> ouvertes)
    {
        var r = new List<(long, decimal)>();
        var reste = montant;
        foreach (var f in ouvertes.Where(f => f.Reste > 0).OrderBy(f => f.DateFacture).ThenBy(f => f.Numero))
        {
            if (reste <= 0) break;
            var m = Math.Min(reste, f.Reste);
            r.Add((f.Id, m));
            reste -= m;
        }
        return r;
    }

    // ------------------------------------------------------------------ export comptable

    private sealed class ExportSql
    {
        public long Id { get; set; }
        public string Numero { get; set; } = "";
        public string Nature { get; set; } = "";
        public DateTime DateFacture { get; set; }
        public DateTime DateEcheance { get; set; }
        public string Code { get; set; } = "";
        public string Nom { get; set; } = "";
        public string Compte { get; set; } = "";
        public decimal TotalTva { get; set; }
        public decimal TotalTtc { get; set; }
    }

    private const string SelectExport = """
        select f.id, f.numero, f.nature, f.date_facture, f.date_echeance, f.client->>'code' as code, f.client->>'nom' as nom,
               coalesce(f.client->>'compte', '411' || (f.client->>'code')) as compte, f.total_tva, f.total_ttc
        from fg.factures f
        """;

    /// <summary>Prépare le fichier d'export EBP des factures de la période (non encore exportées, sauf demande).
    /// Ne réserve rien : pour exporter les nouvelles factures sans risque de doublon, utiliser <see cref="ReserverExportEbpAsync"/>.</summary>
    public async Task<(string Contenu, IReadOnlyList<long> Factures, int NbEcritures)> ExportEbpAsync(DateTime du, DateTime au, bool dejaExportees)
    {
        var comptes = await ComptesEbpAsync();
        var r = await b.AvecConnexionAsync(c => ConstruireExportAsync(c, null,
            SelectExport + " where f.date_facture between @du::date and @au::date and (@dejaExportees or f.exportee_le is null) order by f.numero",
            new { du, au, dejaExportees }, comptes));
        return (r.Contenu, r.Factures, r.NbEcritures);
    }

    /// <summary>
    /// Version 1.60.0 : export EBP des factures pas encore exportées, sans doublon possible. Les factures sont d'abord
    /// marquées « exportées » en une seule fois (un autre poste qui exporte au même moment ne les reçoit pas), puis le
    /// fichier est préparé dans la même transaction. Si le fichier n'est finalement pas enregistré, appeler
    /// <see cref="AnnulerExportEbpAsync"/> pour qu'elles redeviennent « à exporter ».
    /// </summary>
    public async Task<ExportEbpReserve> ReserverExportEbpAsync(DateTime du, DateTime au)
    {
        var comptes = await ComptesEbpAsync();
        return await b.EnTransactionAsync(async (c, tx) =>
        {
            var reservees = (await c.QueryAsync<(long Id, DateTimeOffset Le)>(
                "select facture_id, reservee_le from fg.reserver_export_factures(@du::date, @au::date)", new { du, au }, tx)).AsList();
            if (reservees.Count == 0) return new ExportEbpReserve("", [], 0, null);
            var r = await ConstruireExportAsync(c, tx, SelectExport + " where f.id = any(@ids) order by f.numero",
                new { ids = reservees.Select(x => x.Id).ToArray() }, comptes);
            return r with { ReserveeLe = reservees[0].Le };
        });
    }

    /// <summary>Fichier non enregistré : les factures réservées redeviennent « à exporter » (sauf si exportées depuis par un autre poste).</summary>
    public Task<int> AnnulerExportEbpAsync(IReadOnlyCollection<long> factures, DateTimeOffset reserveeLe)
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<int>("select fg.annuler_export_factures(@factures, @reserveeLe)",
            new { factures = factures.ToArray(), reserveeLe }));

    private async Task<(string Journal, string Vente, string Tva, string Collectif)> ComptesEbpAsync()
    {
        var imp = new DepotImpressions(b);
        return (await imp.ParametreAsync("ebp.journal", "VE"), await imp.ParametreAsync("ebp.compte_vente", "706000"),
                await imp.ParametreAsync("ebp.compte_tva", "445710"), await imp.ParametreAsync("ebp.compte_client", "411000"));
    }

    private static async Task<ExportEbpReserve> ConstruireExportAsync(NpgsqlConnection c, NpgsqlTransaction? tx, string sql, object args,
                                                                      (string Journal, string Vente, string Tva, string Collectif) comptes)
    {
        var factures = (await c.QueryAsync<ExportSql>(sql, args, tx)).AsList();
        var ventes = (await c.QueryAsync<(long, string?, decimal)>(
            "select facture_id, compte_vente, sum(montant_ht) from fg.factures_lignes where facture_id = any(@ids) group by facture_id, compte_vente",
            new { ids = factures.Select(f => f.Id).ToArray() }, tx)).ToLookup(v => v.Item1);
        var aExporter = factures.Select(f => new FactureAExporter(f.Numero, f.Nature == "AVOIR", f.DateFacture, f.DateEcheance, f.Code, f.Nom, f.Compte,
            ventes[f.Id].Select(v => (string.IsNullOrWhiteSpace(v.Item2) ? comptes.Vente : v.Item2!, v.Item3)).ToList(), f.TotalTva, f.TotalTtc)).ToList();
        var ecritures = ExportEbp.Ecritures(aExporter, comptes.Journal, comptes.Collectif, comptes.Tva);
        if (!ExportEbp.Equilibre(ecritures)) throw new ErreurMetier("Export impossible : une facture n'est pas équilibrée. Prévenez l'administrateur.");
        return new ExportEbpReserve(ExportEbp.Fichier(ecritures), factures.Select(f => f.Id).ToList(), ecritures.Count, null);
    }
}

/// <summary>Fichier EBP préparé ; <see cref="ReserveeLe"/> est la date posée sur les factures réservées (pour annuler).</summary>
public sealed record ExportEbpReserve(string Contenu, IReadOnlyList<long> Factures, int NbEcritures, DateTimeOffset? ReserveeLe);

