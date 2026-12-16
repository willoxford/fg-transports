using Dapper;
using Npgsql;

namespace FgTransports.Donnees.Depots;

/// <summary>Une ligne de planning = une étape d'un dossier (ramasse, traction, livraison ou affrètement).</summary>
public sealed class LignePlanning
{
    public long EtapeId { get; set; }
    public long DossierId { get; set; }
    public string Nature { get; set; } = "";
    public long? TypePlanningId { get; set; }
    public string? Planning { get; set; }
    public long? GroupageId { get; set; }
    public string? Groupage { get; set; }
    public string? StatutLibelle { get; set; }
    public string? StatutCouleur { get; set; }
    public string Numero { get; set; } = "";
    public DateTime? DateEnlevement { get; set; }
    public DateTime? DateLivraison { get; set; }
    public DateTime? DateEtape { get; set; }
    public string? ImperatifEnlevement { get; set; }
    public string? ImperatifLivraison { get; set; }
    public string? RefEnlevement { get; set; }
    public string? DoCode { get; set; }
    public string? DoNom { get; set; }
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
    public long? AffecteId { get; set; }
    public string? Chauffeur { get; set; }
    public decimal Quantite { get; set; }
    public decimal? PoidsKg { get; set; }
    public decimal Ml { get; set; }
    public decimal TotalVente { get; set; }
    public DateTime CreeLe { get; set; }
    public string? Commentaires { get; set; }
    /// <summary>Première ligne non vide des instructions : le groupage n'affiche qu'elle, pour des lignes de même hauteur
    /// (retour de test n°27). Le texte complet reste en info-bulle.</summary>
    /// <summary>Retour de test n°34 : toutes les instructions sur une seule ligne, séparées par « • ».</summary>
    public string InstructionsSurUneLigne => SurUneLigne(Commentaires);
    public static string SurUneLigne(string? texte)
        => string.Join(" • ", (texte ?? "").Split('\n').Select(l => l.Trim()).Where(l => l != ""));

    public string? Service { get; set; }
    public string? Sens { get; set; }
    public int? OrdreEnlevement { get; set; }
    public int? OrdreLivraison { get; set; }
    public bool PalettesConsignees { get; set; }
    public bool Adr { get; set; }

    public string NatureLibelle => Nature switch { "RAMASSE" => "Ramasse", "TRACTION" => "Traction", "LIVRAISON" => "Livraison", _ => "Affrètement" };
    /// <summary>Retour de test n°47 : couleur discrète de l'étape, dans les plannings seulement (fond de la case « Étape »).</summary>
    public string NatureCouleur => CouleurNature(Nature);

    /// <summary>Couleur discrète d'une nature d'étape ou de groupage (plannings, « En attente de CMR »).</summary>
    public static string CouleurNature(string? nature) => nature switch { "RAMASSE" => "#DCEBFA", "TRACTION" => "#ECE3F7", "LIVRAISON" => "#DDF1E3", _ => "#FBEBD3" };
    public string Impératif => Nature == "LIVRAISON" ? ImperatifLivraison ?? "" : ImperatifEnlevement ?? "";
    public DateTime CreeLeLocal => CreeLe.ToLocalTime();
}

public sealed record FiltrePlanning(IReadOnlyCollection<long> Plannings, DateTime? Date = null, bool DateExacte = false, string? CpOuVille = null,
    string? Pays = null, long? SensId = null);

public sealed class TypePlanning
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string Libelle { get; set; } = "";
    public long? AgenceId { get; set; }
    public bool Affretement { get; set; }
    /// <summary>Sens mis par défaut sur un groupage créé depuis ce planning (retour de test n°10).</summary>
    public long? SensDefautId { get; set; }
    /// <summary>Coché d'office pour les comptes de l'agence du planning qui n'ont rien choisi (retour de debug n°7).</summary>
    public bool AfficheParDefaut { get; set; } = true;
    public override string ToString() => $"{Code} — {Libelle}";
}

/// <summary>Plannings : vues sur les étapes des dossiers, et actions du clic droit.</summary>
public sealed class DepotPlannings(Base b)
{
    public Task<IReadOnlyList<TypePlanning>> TypesAsync()
        => b.AvecConnexionAsync(async c => (IReadOnlyList<TypePlanning>)(await c.QueryAsync<TypePlanning>(
            "select id, code, libelle, agence_id, affretement, sens_defaut_id, affiche_par_defaut from fg.types_planning where actif order by ordre, code")).AsList());

    /// <summary>
    /// Lignes d'un ou plusieurs plannings. Filtre de date : sans « date exacte », toutes les étapes jusqu'à cette date
    /// (ce qui est en retard reste visible) ; avec « date exacte », seulement ce jour-là.
    /// </summary>
    public Task<IReadOnlyList<LignePlanning>> LignesAsync(FiltrePlanning f)
        => b.AvecConnexionAsync(async c => (IReadOnlyList<LignePlanning>)(await c.QueryAsync<LignePlanning>(
            """
            select * from fg.v_planning
             where type_planning_id = any(@plannings)
               and (@date::date is null or (case when @exacte then date_etape = @date else coalesce(date_etape, @date) <= @date end))
               and (@cpVille::text is null or concat_ws(' ', exp_cp, exp_ville, des_cp, des_ville) ilike '%' || @cpVille || '%')
               and (@pays::text is null or @pays in (exp_pays, des_pays))
               and (@sens::bigint is null or exists (select 1 from fg.dossiers d where d.id = dossier_id and d.sens_id = @sens))
             order by date_etape nulls first, numero
            """, new
            {
                plannings = f.Plannings.ToArray(), date = f.Date?.Date, exacte = f.DateExacte, cpVille = f.CpOuVille,
                pays = f.Pays, sens = f.SensId,
            })).AsList());

    public Task<LignePlanning?> LigneAsync(long etapeId)
        => b.AvecConnexionAsync(c => c.QuerySingleOrDefaultAsync<LignePlanning>("select * from fg.v_planning where etape_id = @etapeId", new { etapeId }));

    /// <summary>Statut des étapes choisies (À CHARGER…) : il ne concerne que ces étapes.</summary>
    public Task PoserStatutAsync(IReadOnlyCollection<long> etapes, long statutId)
        => b.AvecConnexionAsync(c => c.ExecuteAsync("select fg.poser_statut_etapes(@etapes, @statutId)", new { etapes = etapes.ToArray(), statutId }));

    /// <summary>
    /// Pré-planning : affecte un chauffeur ou un sous-traitant. Remplit « Enlèvement par » pour une ramasse,
    /// « Livraison par » pour une livraison (ou les deux pour un affrètement) ; pour une traction, l'étape elle-même.
    /// </summary>
    public Task AffecterAsync(IReadOnlyCollection<LignePlanning> lignes, long? tiersId)
        => b.EnTransactionAsync(async (c, tx) =>
        {
            foreach (var l in lignes)
            {
                var sql = l.Nature switch
                {
                    "RAMASSE" => "update fg.dossiers set enlevement_par_id = @t where id = @d",
                    "LIVRAISON" => "update fg.dossiers set livraison_par_id = @t where id = @d",
                    "AFFRETEMENT" => "update fg.dossiers set enlevement_par_id = @t, livraison_par_id = @t where id = @d",
                    // Une traction affectée entre-temps par un collègue n'est pas écrasée sans le dire.
                    _ => "update fg.etapes set affecte_id = @t where id = @e and affecte_id is not distinct from @ancien",
                };
                var n = await c.ExecuteAsync(sql, new { t = tiersId, d = l.DossierId, e = l.EtapeId, ancien = l.AffecteId }, tx);
                if (n == 0 && sql.StartsWith("update fg.etapes"))
                    throw new ErreurMetier($"L'étape du dossier {l.Numero} vient d'être affectée par un collègue : la liste a été rechargée, refaites l'affectation.");
            }
        });

    /// <summary>Le chauffeur commun à toutes les lignes du pré-planning, s'il y en a un seul.</summary>
    public static long? ChauffeurCommun(IReadOnlyCollection<LignePlanning> lignes)
    {
        var ids = lignes.Select(l => l.AffecteId).Distinct().ToList();
        return ids.Count == 1 ? ids[0] : null;
    }
}
