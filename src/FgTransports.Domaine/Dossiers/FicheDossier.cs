using FgTransports.Domaine.Tiers;

namespace FgTransports.Domaine.Dossiers;

/// <summary>Un dossier = un lot = un transport (D-ROUTE).</summary>
public sealed class FicheDossier
{
    public long Id { get; set; }
    public int Version { get; set; }
    public string Numero { get; set; } = "";
    public long? AgenceId { get; set; }
    public long? SensId { get; set; }
    public long? ServiceId { get; set; }
    public bool Facturable { get; set; } = true;
    public long? DonneurOrdreId { get; set; }
    public long? ExpediteurId { get; set; }
    public AdressePonctuelle? ExpediteurPonctuel { get; set; }
    public long? DestinataireId { get; set; }
    public AdressePonctuelle? DestinatairePonctuel { get; set; }

    public decimal Quantite { get; set; }
    public decimal? PoidsKg { get; set; }
    public decimal? PoidsTaxableKg { get; set; }
    public decimal Ml { get; set; }
    public bool MlForce { get; set; }
    public decimal? VolumeM3 { get; set; }
    public bool Hayon { get; set; }
    public bool PalettesConsignees { get; set; }
    public int? PalettesNombre { get; set; }
    public bool Adr { get; set; }
    public string? AdrOnu { get; set; }
    public string? AdrClasse { get; set; }
    public string? AdrGroupe { get; set; }
    public string? AdrDesignation { get; set; }
    public string? AdrQuantite { get; set; }

    public DateTime? DateEnlevement { get; set; }
    public string? ImperatifEnlevement { get; set; }
    public string? RefEnlevement { get; set; }
    public DateTime? DateLivraison { get; set; }
    public string? ImperatifLivraison { get; set; }
    public string? RefLivraison { get; set; }
    public string? Immatriculation { get; set; }
    public bool EnlOnTruck { get; set; }
    public bool LivOnTruck { get; set; }
    public long? EnlevementParId { get; set; }
    public long? LivraisonParId { get; set; }
    public bool Transbordement { get; set; }
    public long? QuaiTransbordementAgenceId { get; set; }
    /// <summary>Texte libre des instructions (les cases cochées sont à part, cf. InstructionsCochees).</summary>
    public string? Commentaires { get; set; }
    /// <summary>Codes des instructions rapides cochées (retour de test n°18).</summary>
    public string[] InstructionsCochees { get; set; } = [];

    public decimal? Km { get; set; }
    public long? ProfilCo2Id { get; set; }
    public decimal? Co2Kg { get; set; }

    public string? NatureMarchandise { get; set; }
    public decimal? ValeurMarchandise { get; set; }
    public bool AssuranceAdValorem { get; set; }
    public decimal? ContreRemboursement { get; set; }

    public decimal TotalVente { get; set; }
    public decimal TotalAchat { get; set; }
    public long? StatutId { get; set; }
    public DateTime? LivreLe { get; set; }
    public DateTime? FactureLe { get; set; }
    public bool Verrouille { get; set; }

    public long? CreePar { get; set; }
    public DateTime CreeLe { get; set; }
    public long? ModifiePar { get; set; }
    public DateTime? ModifieLe { get; set; }

    public List<MarchandiseDossier> Marchandises { get; set; } = [];
    public List<PrefacturationDossier> Prefacturation { get; set; } = [];
}

public sealed class MarchandiseDossier
{
    public long Id { get; set; }
    public int Version { get; set; }
    public int Ordre { get; set; }
    public decimal Quantite { get; set; } = 1;
    public long? EmballageId { get; set; }
    public string? Description { get; set; }
}

public sealed class PrefacturationDossier
{
    public long Id { get; set; }
    public int Version { get; set; }
    public int Ordre { get; set; }
    public long ArticleId { get; set; }
    public string? Libelle { get; set; }
    public decimal Quantite { get; set; } = 1;
    public decimal? PrixVente { get; set; }
    public long? TauxTvaId { get; set; }
    public decimal? PrixAchat { get; set; }
    public long? SousTraitantId { get; set; }
    /// <summary>Ligne ajoutée par une hausse gasoil : calculée par le logiciel, pas à saisir à la main.</summary>
    public long? HausseGasoilId { get; set; }
    public bool EstHausseGasoil => HausseGasoilId is not null;
    public decimal Vente => Math.Round(Quantite * (PrixVente ?? 0m), 2, MidpointRounding.AwayFromZero);
    public decimal Achat => Math.Round(Quantite * (PrixAchat ?? 0m), 2, MidpointRounding.AwayFromZero);
}
