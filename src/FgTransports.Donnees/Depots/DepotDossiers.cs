using System.Globalization;
using System.Text.Json;
using Dapper;
using FgTransports.Domaine.Dossiers;
using FgTransports.Domaine.Tiers;
using Npgsql;

namespace FgTransports.Donnees.Depots;

/// <summary>Ligne de la liste D-ROUTE.</summary>
public sealed class DossierLigne
{
    public long Id { get; set; }
    public string Numero { get; set; } = "";
    public string? DoCode { get; set; }
    public string? DoNom { get; set; }
    public string? EnlRef { get; set; }
    public DateTime? DateEnlevement { get; set; }
    public string? ExpCode { get; set; }
    public string? ExpNom { get; set; }
    public string? ExpCp { get; set; }
    public string? ExpVille { get; set; }
    public string? ExpPays { get; set; }
    public string? DesCode { get; set; }
    public string? DesNom { get; set; }
    public string? DesCp { get; set; }
    public string? DesVille { get; set; }
    public string? DesPays { get; set; }
    public DateTime? DateLivraison { get; set; }
    public decimal Quantite { get; set; }
    public decimal? PoidsKg { get; set; }
    public decimal Ml { get; set; }
    public string? EnlevementPar { get; set; }
    public string? LivraisonPar { get; set; }
    public string? StatutLibelle { get; set; }
    public string? StatutCouleur { get; set; }
    public decimal TotalVente { get; set; }
    public decimal TotalAchat { get; set; }
    public string? Poste { get; set; }
    public long? CreePar { get; set; }
    public DateTime CreeLe { get; set; }
    public string? Service { get; set; }
    public string? Sens { get; set; }
    public long? AgenceId { get; set; }
    public bool Facturable { get; set; }
    public bool Verrouille { get; set; }
    public bool EnlOnTruck { get; set; }
    public bool LivOnTruck { get; set; }
    /// <summary>Archivé : retiré des plannings (retour de test n°9).</summary>
    public bool Archive { get; set; }
    public DateTime? ArchiveLe { get; set; }
    public string? ArchivePar { get; set; }
    /// <summary>Utilisateur qui a envoyé (mail, impression, PDF) la dernière confirmation d'affrètement.</summary>
    public string? ConfirmationPar { get; set; }
    public DateTime? ConfirmationLe { get; set; }
    public string? ConfirmationInfo => ConfirmationLe is { } q ? $"Dernière confirmation d'affrètement envoyée par {ConfirmationPar} le {q.ToLocalTime():dd/MM/yyyy HH:mm}" : null;
    public string ArchiveAffiche => Archive ? "Archivé" : "";
    public DateTime? ArchiveLeLocal => ArchiveLe?.ToLocalTime();

    public decimal Marge => TotalVente - TotalAchat;
    public decimal? MargePourcentage => TotalVente == 0 ? null : Math.Round(Marge / TotalVente * 100m, 1);
    public string Transporteur => string.Join(" / ", new[] { EnlevementPar, LivraisonPar }.Where(x => !string.IsNullOrEmpty(x)).Distinct());
    public DateTime CreeLeLocal => CreeLe.ToLocalTime();
}

public sealed record FiltreDossiers(DateTime? Du, DateTime? Au, long? UtilisateurId = null, long? AgenceId = null, long? TiersId = null,
    string? CpOuVille = null, string? Pays = null, int Limite = 100000, IReadOnlyCollection<long>? Ids = null);

public sealed class HistoriqueStatut
{
    public DateTime Quand { get; set; }
    public string? Statut { get; set; }
    public string? Couleur { get; set; }
    public string Origine { get; set; } = "";
    public string? Par { get; set; }
    public DateTime QuandLocal => Quand.ToLocalTime();
}

public sealed class StatutListe
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public string Couleur { get; set; } = "#9AA5B1";
    public bool Manuel { get; set; }
    /// <summary>Statut « livré » : jamais posé par Claude (manuel seulement).</summary>
    public bool MarqueLivre { get; set; }
    public override string ToString() => Libelle;
}

public sealed class EmballageListe
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public decimal MlUnitaire { get; set; }
    public decimal EquivalentPalettes { get; set; } = 1;
    public bool Consigne { get; set; }
    public bool Actif { get; set; } = true;
    public override string ToString() => Libelle;
}

public sealed class ResultatRecherche
{
    public string Type { get; set; } = "";
    public long Id { get; set; }
    public string Titre { get; set; } = "";
    public string? Detail { get; set; }
}

public sealed class DepotDossiers(Base b)
{
    private static readonly JsonSerializerOptions Json = new();

    private static readonly (string Col, string Prop)[] Colonnes =
    [
        ("agence_id", nameof(FicheDossier.AgenceId)), ("sens_id", nameof(FicheDossier.SensId)), ("service_id", nameof(FicheDossier.ServiceId)),
        ("facturable", nameof(FicheDossier.Facturable)), ("donneur_ordre_id", nameof(FicheDossier.DonneurOrdreId)),
        ("expediteur_id", nameof(FicheDossier.ExpediteurId)), ("destinataire_id", nameof(FicheDossier.DestinataireId)),
        ("quantite", nameof(FicheDossier.Quantite)), ("poids_kg", nameof(FicheDossier.PoidsKg)), ("poids_taxable_kg", nameof(FicheDossier.PoidsTaxableKg)),
        ("ml", nameof(FicheDossier.Ml)), ("ml_force", nameof(FicheDossier.MlForce)), ("volume_m3", nameof(FicheDossier.VolumeM3)),
        ("hayon", nameof(FicheDossier.Hayon)), ("palettes_consignees", nameof(FicheDossier.PalettesConsignees)),
        ("palettes_nombre", nameof(FicheDossier.PalettesNombre)), ("adr", nameof(FicheDossier.Adr)), ("adr_onu", nameof(FicheDossier.AdrOnu)),
        ("adr_classe", nameof(FicheDossier.AdrClasse)), ("adr_groupe", nameof(FicheDossier.AdrGroupe)),
        ("adr_designation", nameof(FicheDossier.AdrDesignation)), ("adr_quantite", nameof(FicheDossier.AdrQuantite)),
        ("date_enlevement", nameof(FicheDossier.DateEnlevement)), ("imperatif_enlevement", nameof(FicheDossier.ImperatifEnlevement)),
        ("ref_enlevement", nameof(FicheDossier.RefEnlevement)), ("date_livraison", nameof(FicheDossier.DateLivraison)),
        ("imperatif_livraison", nameof(FicheDossier.ImperatifLivraison)), ("ref_livraison", nameof(FicheDossier.RefLivraison)),
        ("immatriculation", nameof(FicheDossier.Immatriculation)), ("enl_on_truck", nameof(FicheDossier.EnlOnTruck)),
        ("liv_on_truck", nameof(FicheDossier.LivOnTruck)), ("enlevement_par_id", nameof(FicheDossier.EnlevementParId)),
        ("livraison_par_id", nameof(FicheDossier.LivraisonParId)), ("transbordement", nameof(FicheDossier.Transbordement)),
        ("quai_transbordement_agence_id", nameof(FicheDossier.QuaiTransbordementAgenceId)), ("commentaires", nameof(FicheDossier.Commentaires)), ("instructions_cochees", nameof(FicheDossier.InstructionsCochees)),
        ("km", nameof(FicheDossier.Km)), ("profil_co2_id", nameof(FicheDossier.ProfilCo2Id)), ("co2_kg", nameof(FicheDossier.Co2Kg)),
        ("nature_marchandise", nameof(FicheDossier.NatureMarchandise)), ("valeur_marchandise", nameof(FicheDossier.ValeurMarchandise)),
        ("assurance_ad_valorem", nameof(FicheDossier.AssuranceAdValorem)), ("contre_remboursement", nameof(FicheDossier.ContreRemboursement)),
    ];

    // ------------------------------------------------------------------ listes de choix

    public Task<IReadOnlyList<ElementCode>> SensAsync() => Liste("select id, code, libelle from fg.sens where actif order by ordre, code");
    public Task<IReadOnlyList<ElementCode>> ServicesAsync() => Liste("select id, code, libelle from fg.services where actif order by ordre, code");
    public Task<IReadOnlyList<ElementCode>> AgencesAsync() => Liste("select id, code, nom as libelle from fg.agences where actif order by ordre, code");
    public Task<IReadOnlyList<ElementCode>> UtilisateursAsync() => Liste("select id, login as code, login as libelle from fg.utilisateurs where actif order by login");

    private Task<IReadOnlyList<ElementCode>> Liste(string sql)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<ElementCode>)(await c.QueryAsync<ElementCode>(sql)).AsList());

    public Task<IReadOnlyList<StatutListe>> StatutsAsync()
        => b.AvecConnexionAsync(async c => (IReadOnlyList<StatutListe>)(await c.QueryAsync<StatutListe>(
            "select id, code, libelle, couleur, manuel, marque_livre as marquelivre from fg.statuts where actif order by ordre")).AsList());

    public Task<IReadOnlyList<FgTransports.Domaine.Dossiers.InstructionRapide>> InstructionsRapidesAsync()
        => b.AvecConnexionAsync(async c => (IReadOnlyList<FgTransports.Domaine.Dossiers.InstructionRapide>)(await c.QueryAsync<FgTransports.Domaine.Dossiers.InstructionRapide>(
            "select code, libelle, texte as modele, coche_defaut as cochedefaut from fg.instructions_rapides where actif order by ordre, code")).AsList());

    /// <summary>Emballages « utilisés » ; avec <paramref name="avecInactifs"/>, aussi ceux qui ne le sont plus (calcul du métrage des anciens dossiers).</summary>
    public Task<IReadOnlyList<EmballageListe>> EmballagesAsync(bool avecInactifs = false)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<EmballageListe>)(await c.QueryAsync<EmballageListe>(
            "select id, code, libelle, ml_unitaire, equivalent_palettes, consigne, actif from fg.emballages where actif or @avecInactifs order by ordre, code",
            new { avecInactifs })).AsList());

    // ------------------------------------------------------------------ liste D-ROUTE

    private const string SqlListe = """
        select d.id, d.numero, o.code as do_code, o.raison_sociale as do_nom, d.ref_enlevement as enl_ref, d.date_enlevement,
               e.code as exp_code, coalesce(e.raison_sociale, d.expediteur_ponctuel->>'Nom') as exp_nom,
               coalesce(e.code_postal, d.expediteur_ponctuel->>'CodePostal') as exp_cp, coalesce(e.ville, d.expediteur_ponctuel->>'Ville') as exp_ville,
               coalesce(e.pays_code, d.expediteur_ponctuel->>'PaysCode') as exp_pays,
               x.code as des_code, coalesce(x.raison_sociale, d.destinataire_ponctuel->>'Nom') as des_nom,
               coalesce(x.code_postal, d.destinataire_ponctuel->>'CodePostal') as des_cp, coalesce(x.ville, d.destinataire_ponctuel->>'Ville') as des_ville,
               coalesce(x.pays_code, d.destinataire_ponctuel->>'PaysCode') as des_pays,
               d.date_livraison, d.quantite, d.poids_kg, d.ml, ep.code as enlevement_par, lp.code as livraison_par,
               s.libelle as statut_libelle, s.couleur as statut_couleur, d.total_vente, d.total_achat, u.login as poste, d.cree_par, d.cree_le,
               sv.code as service, se.code as sens, d.agence_id, d.facturable, d.verrouille, d.enl_on_truck, d.liv_on_truck,
               ar.id is not null as archive, ar.cree_le as archive_le, ua.login as archive_par,
               cf.par as confirmation_par, cf.le as confirmation_le
          from fg.dossiers d
          -- Nouveauté Winfret V.6 n°14 : qui a envoyé la dernière confirmation d'affrètement (un aperçu n'est pas un envoi).
          left join lateral (select uc.login as par, i.cree_le as le
                               from fg.impressions i left join fg.utilisateurs uc on uc.id = i.cree_par
                              where i.objet_type = 'dossiers' and i.objet_id = d.id and i.document = 'CONFIRMATION' and i.mode <> 'APERCU'
                              order by i.id desc limit 1) cf on true
          left join fg.dossiers_archives ar on ar.dossier_id = d.id
          left join fg.utilisateurs ua on ua.id = ar.cree_par
          left join fg.tiers o on o.id = d.donneur_ordre_id
          left join fg.tiers e on e.id = d.expediteur_id
          left join fg.tiers x on x.id = d.destinataire_id
          left join fg.tiers ep on ep.id = d.enlevement_par_id
          left join fg.tiers lp on lp.id = d.livraison_par_id
          left join fg.statuts s on s.id = d.statut_id
          left join fg.utilisateurs u on u.id = d.cree_par
          left join fg.services sv on sv.id = d.service_id
          left join fg.sens se on se.id = d.sens_id
        """;

    public Task<IReadOnlyList<DossierLigne>> ListerAsync(FiltreDossiers f)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<DossierLigne>)(await c.QueryAsync<DossierLigne>(SqlListe + """
             where (@Ids::bigint[] is null or d.id = any(@Ids))
               -- Même règle que coalesce(date d'enlèvement, date de création), écrite pour que la base utilise ses index.
               and (@Du::date is null or d.date_enlevement >= @Du or (d.date_enlevement is null and d.cree_le >= @Du::date))
               and (@Au::date is null or d.date_enlevement <= @Au or (d.date_enlevement is null and d.cree_le < @Au::date + 1))
               and (@UtilisateurId::bigint is null or d.cree_par = @UtilisateurId)
               and (@AgenceId::bigint is null or d.agence_id = @AgenceId)
               and (@TiersId::bigint is null or @TiersId in (d.donneur_ordre_id, d.expediteur_id, d.destinataire_id, d.enlevement_par_id, d.livraison_par_id)
                    -- chauffeur, sous-traitant ou correspondant d'une étape (traction affectée, groupage)
                    or exists (select 1 from fg.etapes et left join fg.groupages g on g.id = et.groupage_id
                                where et.dossier_id = d.id
                                  and @TiersId in (et.affecte_id, g.chauffeur_id, g.correspondant_id, g.expediteur_id, g.destinataire_id)))
               and (@CpOuVille::text is null or concat_ws(' ', e.code_postal, e.ville, x.code_postal, x.ville,
                        d.expediteur_ponctuel->>'CodePostal', d.expediteur_ponctuel->>'Ville',
                        d.destinataire_ponctuel->>'CodePostal', d.destinataire_ponctuel->>'Ville') ilike '%' || @CpOuVille || '%')
               and (@Pays::text is null or @Pays in (coalesce(e.pays_code, d.expediteur_ponctuel->>'PaysCode'), coalesce(x.pays_code, d.destinataire_ponctuel->>'PaysCode')))
             order by d.cree_le desc, d.numero desc
             limit @Limite
            """, new { Du = f.Du?.Date, Au = f.Au?.Date, f.UtilisateurId, f.AgenceId, f.TiersId, f.CpOuVille, f.Pays, f.Limite, Ids = f.Ids?.ToArray() })).AsList());

    /// <summary>Nombre de dossiers affichés au plus dans la liste (réglage « dossiers.limite_liste », retour de debug n°21).</summary>
    public async Task<int> LimiteListeAsync()
        => int.TryParse(await b.AvecConnexionAsync(c => c.ExecuteScalarAsync<string?>("select valeur from fg.parametres where cle = 'dossiers.limite_liste'")),
                        out var n) && n > 0 ? Math.Min(n, 1_000_000) : 100000;

    public Task<DossierLigne?> LireLigneAsync(long id)
        => b.AvecConnexionAsync(c => c.QuerySingleOrDefaultAsync<DossierLigne>(SqlListe + " where d.id = @id", new { id }));

    // ------------------------------------------------------------------ fiche

    private sealed class Ponctuels
    {
        public string? Exp { get; set; }
        public string? Des { get; set; }
    }

    public Task<long?> IdParNumeroAsync(string numero)
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<long?>("select id from fg.dossiers where numero = @numero", new { numero }));

    public async Task<FicheDossier?> LireAsync(long id)
    {
        return await b.AvecConnexionAsync(async c =>
        {
            var d = await c.QuerySingleOrDefaultAsync<FicheDossier>(
                "select d.*, d.date_enlevement::timestamp as date_enlevement, d.date_livraison::timestamp as date_livraison from fg.dossiers d where id = @id", new { id });
            if (d is null) return null;
            var p = await c.QuerySingleAsync<Ponctuels>(
                "select expediteur_ponctuel::text as exp, destinataire_ponctuel::text as des from fg.dossiers where id = @id", new { id });
            d.ExpediteurPonctuel = p.Exp is null ? null : JsonSerializer.Deserialize<AdressePonctuelle>(p.Exp, Json);
            d.DestinatairePonctuel = p.Des is null ? null : JsonSerializer.Deserialize<AdressePonctuelle>(p.Des, Json);
            d.Marchandises = (await c.QueryAsync<MarchandiseDossier>("select * from fg.dossiers_marchandises where dossier_id = @id order by ordre, id", new { id })).AsList();
            d.Prefacturation = (await c.QueryAsync<PrefacturationDossier>("select * from fg.dossiers_prefacturation where dossier_id = @id order by ordre, id", new { id })).AsList();
            return d;
        });
    }

    /// <summary>Nouveau dossier préparé : valeurs de l'agence de l'utilisateur, véhicule CO2 par défaut.</summary>
    public async Task<FicheDossier> NouveauAsync()
    {
        var profil = await b.AvecConnexionAsync(c => c.ExecuteScalarAsync<long?>("select id from fg.profils_co2 where par_defaut and actif"));
        return new FicheDossier { AgenceId = b.Session.AgenceId, ProfilCo2Id = profil, Marchandises = [new MarchandiseDossier()] };
    }

    /// <summary>
    /// Reprend les valeurs par défaut du donneur d'ordre : service, facturable, hayon, palettes Europe, ADR,
    /// lignes de préfacturation. Ne remplace pas ce qui est déjà saisi.
    /// </summary>
    public async Task AppliquerDefautsDonneurOrdreAsync(FicheDossier d, long donneurOrdreId)
    {
        var t = await new DepotTiers(b).LireAsync(donneurOrdreId);
        if (t is null) return;
        if (d.ServiceId is null && t.ServiceDefautId is not null) d.ServiceId = t.ServiceDefautId;
        if (d.Id == 0)
        {
            d.Facturable = t.FacturableDefaut;
            d.Hayon |= t.HayonDefaut;
            d.PalettesConsignees |= t.PalettesEuropeDefaut;
            d.Adr |= t.AdrDefaut;
        }
        // n°19 : nouveau dossier sans prix tapé → les lignes du donneur d'ordre (3 au plus) remplacent les précédentes.
        if (d.Prefacturation.Count == 0 || (d.Id == 0 && PrefacturationDefaut.Remplacable(d.Prefacturation)))
        {
            var defaut = (await new DepotTiers(b).ListerPrefacturationAsync(donneurOrdreId)).Take(PrefacturationDefaut.Maximum).ToList();
            var tva = await b.AvecConnexionAsync(async c => (await c.QueryAsync<(long, long?)>("select id, taux_tva_id from fg.articles")).ToDictionary(x => x.Item1, x => x.Item2));
            d.Prefacturation = defaut.Select((l, i) => new PrefacturationDossier
            {
                Ordre = i + 1,
                ArticleId = l.ArticleId,
                Libelle = l.Libelle,
                Quantite = l.Quantite,
                PrixVente = l.PrixVente,
                PrixAchat = l.PrixAchat,
                TauxTvaId = tva.GetValueOrDefault(l.ArticleId),
            }).ToList();
        }
    }

    /// <summary>Calculs faits avant chaque enregistrement : quantité, ml (sauf s'il est forcé), poids taxable, CO2.</summary>
    public async Task CalculerAsync(FicheDossier d)
    {
        var (emballages, kgParMl, indice) = await b.AvecConnexionAsync(async c =>
        {
            var e = (await c.QueryAsync<(long, decimal)>("select id, ml_unitaire from fg.emballages")).ToDictionary(x => x.Item1, x => x.Item2);
            var k = decimal.TryParse(await c.ExecuteScalarAsync<string?>("select valeur from fg.parametres where cle = 'dossier.kg_par_ml'"),
                NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : 1000m;
            var i = d.ProfilCo2Id is null ? (decimal?)null : await c.ExecuteScalarAsync<decimal?>("select indice from fg.profils_co2 where id = @id", new { id = d.ProfilCo2Id });
            return (e, k, i);
        });
        d.Co2Kg = CalculsDossier.Co2Kg(d.Km, indice, d.PoidsKg);
        // Dossier facturé : colis, métrage et poids taxable sont ceux de la facture, on ne les recalcule pas.
        if (d.Verrouille) return;
        var lignes = d.Marchandises.Where(m => m.EmballageId is not null || m.Quantite != 0)
            .Select(m => new LigneMarchandise(m.Quantite, m.EmballageId is { } e ? emballages.GetValueOrDefault(e) : 0m)).ToList();
        d.Quantite = CalculsDossier.Quantite(lignes);
        if (!d.MlForce) d.Ml = CalculsDossier.MetrageLineaire(lignes);
        d.PoidsTaxableKg = CalculsDossier.PoidsTaxable(d.PoidsKg, d.Ml, kgParMl);
    }

    private static object Parametres(FicheDossier d)
    {
        if (d.ExpediteurPonctuel is { } e) d.ExpediteurPonctuel = e with { CodePostal = CodesPostaux.Normaliser(e.PaysCode, e.CodePostal) ?? "" };
        if (d.DestinatairePonctuel is { } x) d.DestinatairePonctuel = x with { CodePostal = CodesPostaux.Normaliser(x.PaysCode, x.CodePostal) ?? "" };
        var p = new DynamicParameters(d);
        p.Add("ExpPonctuel", d.ExpediteurPonctuel is null ? null : JsonSerializer.Serialize(d.ExpediteurPonctuel, Json));
        p.Add("DesPonctuel", d.DestinatairePonctuel is null ? null : JsonSerializer.Serialize(d.DestinatairePonctuel, Json));
        return p;
    }

    public async Task<FicheDossier> CreerAsync(FicheDossier d)
    {
        await CalculerAsync(d);
        var annuler = Annulation(d);
        try
        {
            await b.EnTransactionAsync(async (c, tx) =>
            {
                d.Numero = await c.ExecuteScalarAsync<string>("select fg.prochain_numero('DOSSIER')", transaction: tx) ?? throw new ErreurMetier("Numérotation impossible.");
                d.Id = await c.ExecuteScalarAsync<long>(
                    $"""
                    insert into fg.dossiers (numero, expediteur_ponctuel, destinataire_ponctuel, {string.Join(", ", Colonnes.Select(x => x.Col))})
                    values (@Numero, @ExpPonctuel::jsonb, @DesPonctuel::jsonb, {string.Join(", ", Colonnes.Select(x => "@" + x.Prop))})
                    returning id
                    """, Parametres(d), tx);
                await EnregistrerLignesAsync(c, tx, d);
            });
        }
        catch
        {
            // Rien n'a été créé : la fiche redevient « nouvelle », sinon le prochain essai modifierait un dossier qui n'existe pas.
            annuler();
            d.Id = 0; d.Numero = "";
            throw;
        }
        await RelireEtatAsync(d);
        return d;
    }

    /// <summary>
    /// Ce qu'il faut remettre à zéro si l'enregistrement échoue : les lignes nouvelles ont reçu un identifiant dans une transaction
    /// annulée. Sans cela, le prochain enregistrement croirait les mettre à jour et les perdrait.
    /// </summary>
    private static Action Annulation(FicheDossier d)
    {
        var m = d.Marchandises.Where(x => x.Id == 0).ToList();
        var p = d.Prefacturation.Where(x => x.Id == 0).ToList();
        return () => { foreach (var x in m) x.Id = 0; foreach (var x in p) x.Id = 0; };
    }

    /// <summary>Enregistre les modifications. Si quelqu'un d'autre a modifié le dossier entre-temps, rien n'est écrasé.</summary>
    public async Task ModifierAsync(FicheDossier d)
    {
        await CalculerAsync(d);
        var annuler = Annulation(d);
        try
        {
            await b.EnTransactionAsync(async (c, tx) =>
            {
                var n = await c.ExecuteAsync(
                    $"""
                    update fg.dossiers set expediteur_ponctuel = @ExpPonctuel::jsonb, destinataire_ponctuel = @DesPonctuel::jsonb,
                           {string.Join(", ", Colonnes.Select(x => $"{x.Col} = @{x.Prop}"))}
                     where id = @Id and version = @Version
                    """, Parametres(d), tx);
                if (n == 0) throw await ConflitAsync(c, d);
                await EnregistrerLignesAsync(c, tx, d);
            });
        }
        catch
        {
            annuler();
            throw;
        }
        await RelireEtatAsync(d);
    }

    private static async Task<ConflitModificationException> ConflitAsync(NpgsqlConnection c, FicheDossier d)
    {
        var info = await c.QuerySingleOrDefaultAsync<(string? Qui, DateTime? Quand)?>(
            """
            select coalesce(btrim(coalesce(u.prenom, '') || ' ' || u.nom), 'quelqu''un'), coalesce(x.modifie_le, x.cree_le)
              from fg.dossiers x left join fg.utilisateurs u on u.id = coalesce(x.modifie_par, x.cree_par) where x.id = @Id
            """, new { d.Id });
        return new ConflitModificationException($"Le dossier {d.Numero}", info?.Qui, info?.Quand);
    }

    private static async Task EnregistrerLignesAsync(NpgsqlConnection c, NpgsqlTransaction tx, FicheDossier d)
    {
        var garder = d.Marchandises.Where(m => m.Id != 0).Select(m => m.Id).ToArray();
        await c.ExecuteAsync("delete from fg.dossiers_marchandises where dossier_id = @id and not (id = any(@garder))", new { id = d.Id, garder }, tx);
        var ordre = 0;
        foreach (var m in d.Marchandises.Where(m => m.EmballageId is not null || m.Quantite != 0 || !string.IsNullOrWhiteSpace(m.Description)))
        {
            m.Ordre = ++ordre;
            if (m.Id == 0)
                m.Id = await c.ExecuteScalarAsync<long>("insert into fg.dossiers_marchandises (dossier_id, ordre, quantite, emballage_id, description) values (@d, @Ordre, @Quantite, @EmballageId, @Description) returning id",
                    new { d = d.Id, m.Ordre, m.Quantite, m.EmballageId, m.Description }, tx);
            else
                await c.ExecuteAsync("update fg.dossiers_marchandises set ordre = @Ordre, quantite = @Quantite, emballage_id = @EmballageId, description = @Description where id = @Id", m, tx);
        }
        var garderP = d.Prefacturation.Where(p => p.Id != 0).Select(p => p.Id).ToArray();
        await c.ExecuteAsync("delete from fg.dossiers_prefacturation where dossier_id = @id and not (id = any(@garderP))", new { id = d.Id, garderP }, tx);
        ordre = 0;
        foreach (var p in d.Prefacturation.Where(p => p.ArticleId != 0))
        {
            p.Ordre = ++ordre;
            if (p.Id == 0)
                p.Id = await c.ExecuteScalarAsync<long>(
                    "insert into fg.dossiers_prefacturation (dossier_id, ordre, article_id, libelle, quantite, prix_vente, taux_tva_id, prix_achat, sous_traitant_id) values (@d, @Ordre, @ArticleId, @Libelle, @Quantite, @PrixVente, @TauxTvaId, @PrixAchat, @SousTraitantId) returning id",
                    new { d = d.Id, p.Ordre, p.ArticleId, p.Libelle, p.Quantite, p.PrixVente, p.TauxTvaId, p.PrixAchat, p.SousTraitantId }, tx);
            else
                await c.ExecuteAsync(
                    "update fg.dossiers_prefacturation set ordre = @Ordre, article_id = @ArticleId, libelle = @Libelle, quantite = @Quantite, prix_vente = @PrixVente, taux_tva_id = @TauxTvaId, prix_achat = @PrixAchat, sous_traitant_id = @SousTraitantId where id = @Id",
                    p, tx);
        }
    }

    /// <summary>Après enregistrement : n° de version, totaux et statut calculés par la base.</summary>
    public async Task RelireEtatAsync(FicheDossier d)
    {
        var e = await b.AvecConnexionAsync(c => c.QuerySingleAsync<(int Version, decimal Vente, decimal Achat, long? Statut, DateTime? Livre, bool Verrou, string Numero)>(
            "select version, total_vente, total_achat, statut_id, livre_le, verrouille, numero from fg.dossiers where id = @Id", d));
        (d.Version, d.TotalVente, d.TotalAchat, d.StatutId, d.LivreLe, d.Verrouille, d.Numero) = e;
        foreach (var l in d.Prefacturation) l.Version = 0;
    }

    /// <summary>Vrai si au moins une étape du dossier est dans un groupage : le lot est alors insupprimable (retour n°28).</summary>
    public Task<bool> EstGroupeAsync(long id)
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<bool>(
            "select exists (select 1 from fg.etapes where dossier_id = @id and groupage_id is not null)", new { id }));

    public async Task SupprimerAsync(long id, int version)
    {
        var n = await b.AvecConnexionAsync(c => c.ExecuteAsync("delete from fg.dossiers where id = @id and version = @version", new { id, version }));
        if (n == 0) throw new ConflitModificationException("Ce dossier", null, null);
    }

    /// <summary>Recopie un dossier (nouveau numéro, sans statut, sans pièces jointes).</summary>
    public async Task<FicheDossier> DupliquerAsync(long id)
    {
        var d = await LireAsync(id) ?? throw new ErreurMetier("Ce dossier n'existe plus.");
        d.Id = 0; d.Version = 0; d.Numero = ""; d.StatutId = null; d.LivreLe = null; d.FactureLe = null; d.Verrouille = false;
        d.EnlevementParId = null; d.LivraisonParId = null;
        foreach (var m in d.Marchandises) m.Id = 0;
        // La ligne de hausse gasoil n'est pas recopiée : elle est recalculée pour le nouveau dossier selon sa date.
        d.Prefacturation.RemoveAll(p => p.HausseGasoilId is not null);
        foreach (var p in d.Prefacturation) p.Id = 0;
        return d;
    }

    /// <summary>Débloque un dossier facturé (Compta et Secrétariat seulement ; noté au journal).</summary>
    public async Task DebloquerAsync(FicheDossier d)
    {
        var n = await b.AvecConnexionAsync(c => c.ExecuteAsync("update fg.dossiers set verrouille = false where id = @Id and version = @Version", d));
        if (n == 0) throw new ConflitModificationException($"Le dossier {d.Numero}", null, null);
        await b.JournaliserAsync("dossiers", d.Id, "DEBLOCAGE", $"Dossier {d.Numero} débloqué après facturation");
        await RelireEtatAsync(d);
    }

    // ------------------------------------------------------------------ statuts

    public Task PoserStatutAsync(long dossierId, long statutId)
        => b.AvecConnexionAsync(c => c.ExecuteAsync("select fg.poser_statut(@dossierId, @statutId, 'MANUEL')", new { dossierId, statutId }));

    // ------------------------------------------------------------------ archivage (retour de test n°9)

    /// <summary>Archive les dossiers : ils sortent des plannings, rien d'autre ne change. Renvoie le nombre de dossiers archivés.</summary>
    public Task<int> ArchiverAsync(IEnumerable<long> dossiers)
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<int>("select fg.archiver_dossiers(@ids)", new { ids = dossiers.Distinct().ToArray() }));

    /// <summary>Désarchive les dossiers : ils reviennent dans les plannings.</summary>
    public Task<int> DesarchiverAsync(IEnumerable<long> dossiers)
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<int>("select fg.desarchiver_dossiers(@ids)", new { ids = dossiers.Distinct().ToArray() }));

    /// <summary>Dossiers archivés (paramètres administrateur), les plus récemment archivés d'abord.</summary>
    public Task<IReadOnlyList<DossierLigne>> ArchivesAsync(string? recherche = null, int limite = 2000)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<DossierLigne>)(await c.QueryAsync<DossierLigne>(SqlListe + """
             where ar.id is not null
               and (@r::text is null or concat_ws(' ', d.numero, o.code, o.raison_sociale, d.ref_enlevement, e.raison_sociale, x.raison_sociale) ilike '%' || @r || '%')
             order by ar.cree_le desc, d.numero desc
             limit @limite
            """, new { r = string.IsNullOrWhiteSpace(recherche) ? null : recherche.Trim(), limite })).AsList());

    public Task PoserStatutAsync(IEnumerable<long> dossiers, long statutId)
        => b.EnTransactionAsync(async (c, tx) =>
        {
            foreach (var d in dossiers)
                await c.ExecuteAsync("select fg.poser_statut(@d, @statutId, 'MANUEL')", new { d, statutId }, tx);
        });

    /// <summary>
    /// Passe plusieurs dossiers en facturable (PAY) ou non facturable (FOC) d'un coup. Le statut suit : un dossier « à facturer »
    /// qui passe en FOC revient à « livré » ; un dossier livré non facturé qui passe en PAY devient « à facturer ».
    /// Un dossier facturé (verrouillé) n'est pas changé. Retourne le nombre de dossiers changés et de dossiers verrouillés laissés tels quels.
    /// </summary>
    public Task<(int Changes, int Verrouilles)> ChangerFacturableAsync(IEnumerable<long> dossiers, bool facturable)
        => b.AvecConnexionAsync(async c =>
        {
            // Fonction de la base : le changement de statut qui suit est noté dans l'historique des statuts.
            var r = await c.QuerySingleAsync<(int, int)>("select changes, verrouilles from fg.changer_facturable(@ids, @facturable)",
                new { ids = dossiers.Distinct().ToArray(), facturable });
            return r;
        });

    public Task<IReadOnlyList<HistoriqueStatut>> HistoriqueStatutsAsync(long dossierId)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<HistoriqueStatut>)(await c.QueryAsync<HistoriqueStatut>(
            """
            select h.quand, s.libelle as statut, s.couleur, h.origine, u.login as par
              from fg.dossiers_statuts h left join fg.statuts s on s.id = h.statut_id left join fg.utilisateurs u on u.id = h.par
             where h.dossier_id = @dossierId order by h.id desc
            """, new { dossierId })).AsList());

    // ------------------------------------------------------------------ trajets (km mémorisés)

    /// <summary>Km d'un trajet déjà connu (dans un sens ou dans l'autre), sinon null.</summary>
    public Task<decimal?> KmMemorisesAsync(CleTrajet t)
        => b.AvecConnexionAsync(c => c.ExecuteScalarAsync<decimal?>(
            """
            select km from fg.trajets
             where (pays_depart, cp_depart, ville_depart, pays_arrivee, cp_arrivee, ville_arrivee) in
                   ((@PaysDepart, @CpDepart, @VilleDepart, @PaysArrivee, @CpArrivee, @VilleArrivee),
                    (@PaysArrivee, @CpArrivee, @VilleArrivee, @PaysDepart, @CpDepart, @VilleDepart))
             limit 1
            """, t));

    /// <summary>Mémorise les km d'un trajet (une seule fois : un trajet connu n'est jamais redemandé).</summary>
    public Task MemoriserTrajetAsync(CleTrajet t, decimal km, string source = "MANUEL")
        => b.AvecConnexionAsync(c => c.ExecuteAsync(
            """
            insert into fg.trajets (pays_depart, cp_depart, ville_depart, pays_arrivee, cp_arrivee, ville_arrivee, km, source)
            values (@PaysDepart, @CpDepart, @VilleDepart, @PaysArrivee, @CpArrivee, @VilleArrivee, @km, @source)
            on conflict (pays_depart, cp_depart, ville_depart, pays_arrivee, cp_arrivee, ville_arrivee) do update set km = excluded.km, source = excluded.source
            """, new { t.PaysDepart, t.CpDepart, t.VilleDepart, t.PaysArrivee, t.CpArrivee, t.VilleArrivee, km, source }));

    /// <summary>Importe une base de trajets (fichier CSV : CP départ ; ville départ ; CP arrivée ; ville arrivée ; km [; pays départ ; pays arrivée]).</summary>
    public async Task<(int Importes, int Ignores)> ImporterTrajetsAsync(string fichierCsv)
    {
        int ok = 0, ko = 0;
        var lignes = await File.ReadAllLinesAsync(fichierCsv);
        await b.EnTransactionAsync(async (c, tx) =>
        {
            foreach (var brute in lignes)
            {
                var sep = brute.Contains(';') ? ';' : brute.Contains('\t') ? '\t' : ',';
                var p = brute.Split(sep, StringSplitOptions.TrimEntries);
                if (p.Length < 5 || !decimal.TryParse(p[4].Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var km) || km <= 0)
                {
                    ko++;
                    continue;
                }
                var t = CleTrajet.Creer(p.Length > 5 ? p[5] : "FR", p[0], p[1], p.Length > 6 ? p[6] : "FR", p[2], p[3]);
                if (!t.Complete) { ko++; continue; }
                await c.ExecuteAsync(
                    """
                    insert into fg.trajets (pays_depart, cp_depart, ville_depart, pays_arrivee, cp_arrivee, ville_arrivee, km, source)
                    values (@PaysDepart, @CpDepart, @VilleDepart, @PaysArrivee, @CpArrivee, @VilleArrivee, @km, 'IMPORT')
                    on conflict do nothing
                    """, new { t.PaysDepart, t.CpDepart, t.VilleDepart, t.PaysArrivee, t.CpArrivee, t.VilleArrivee, km }, tx);
                ok++;
            }
        });
        await b.JournaliserAsync("trajets", null, "IMPORT", $"Import de trajets : {ok} lignes lues, {ko} ignorées ({Path.GetFileName(fichierCsv)})");
        return (ok, ko);
    }

    // ------------------------------------------------------------------ recherche globale (Ctrl+K)

    /// <summary>Recherche dans les dossiers (n°, référence d'enlèvement, code tiers, ville) et les tiers.</summary>
    public Task<IReadOnlyList<ResultatRecherche>> RechercherAsync(string texte, int limite = 40)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<ResultatRecherche>)(await c.QueryAsync<ResultatRecherche>(
            """
            (select 'Dossier' as type, d.id, d.numero || ' — ' || coalesce(o.code, '?') as titre,
                    concat_ws(' · ', 'réf. ' || d.ref_enlevement, coalesce(e.ville, d.expediteur_ponctuel->>'Ville') || ' → ' || coalesce(x.ville, d.destinataire_ponctuel->>'Ville'),
                              to_char(d.date_enlevement, 'DD/MM/YYYY')) as detail
               from fg.dossiers d
               left join fg.tiers o on o.id = d.donneur_ordre_id
               left join fg.tiers e on e.id = d.expediteur_id
               left join fg.tiers x on x.id = d.destinataire_id
              where d.numero like @t || '%' or d.ref_enlevement ilike '%' || @t || '%'
                 or o.code like upper(@t) || '%' or e.code like upper(@t) || '%' or x.code like upper(@t) || '%'
                 or e.ville_norm like fg.compacter(@t) || '%' or x.ville_norm like fg.compacter(@t) || '%'
              order by d.numero desc limit @limite)
            union all
            (select 'Tiers', t.id, t.code || ' — ' || t.raison_sociale, t.code_postal || ' ' || t.ville
               from fg.tiers t
              where t.fusionne_dans_id is null and (t.code like upper(@t) || '%' or t.raison_sociale_norm like '%' || fg.normaliser(@t) || '%')
              order by t.code limit 15)
            """, new { t = texte.Trim(), limite })).AsList());
}
