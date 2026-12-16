namespace FgTransports.Domaine.Tiers;

/// <summary>Fiche d'un tiers (client, sous-traitant, chauffeur, correspondant, agence…).</summary>
public sealed class FicheTiers
{
    public long Id { get; set; }
    public int Version { get; set; }
    public string Code { get; set; } = "";
    public string RaisonSociale { get; set; } = "";
    public string? Adresse1 { get; set; }
    public string? Adresse2 { get; set; }
    public string? Adresse3 { get; set; }
    public string CodePostal { get; set; } = "";
    public string Ville { get; set; } = "";
    public string PaysCode { get; set; } = "FR";

    public string? FactRaisonSociale { get; set; }
    public string? FactAdresse1 { get; set; }
    public string? FactAdresse2 { get; set; }
    public string? FactAdresse3 { get; set; }
    public string? FactCodePostal { get; set; }
    public string? FactVille { get; set; }
    public string? FactPaysCode { get; set; }

    public string? Telephone { get; set; }
    public string? Portable { get; set; }
    public string? Fax { get; set; }
    public string? Email { get; set; }
    public string? EmailFacturation { get; set; }
    public string? SiteWeb { get; set; }
    public string? Siren { get; set; }
    public string? TvaIntra { get; set; }
    public string? Ape { get; set; }
    public string? Horaires { get; set; }
    public string? Contact { get; set; }
    public string? InfoDocuments { get; set; }
    public string? InfoInfobulle { get; set; }
    public string? MemoInterne { get; set; }

    // Facture électronique (nouveauté Winfret V.6 n°06)
    public string? DematAdresseVente { get; set; }
    public string? DematAdresseAchat { get; set; }
    public bool HorsReforme { get; set; }
    public string? HorsReformeMotif { get; set; }

    public bool EstDonneurOrdre { get; set; }
    public bool EstSousTraitant { get; set; }
    public bool EstChauffeur { get; set; }
    public bool EstCorrespondant { get; set; }
    public bool EstAgence { get; set; }

    public bool Actif { get; set; } = true;
    public bool Bloque { get; set; }
    /// <summary>Retour de test n°41 : vérifié, ce n'est pas un doublon (plus proposé dans la recherche de doublons).</summary>
    public bool PasDoublon { get; set; }
    public string? MotifBlocage { get; set; }

    public long? ServiceDefautId { get; set; }
    public bool FacturableDefaut { get; set; } = true;
    public string Langue { get; set; } = "FR";
    public bool RefFactureObligatoire { get; set; }
    public string? RefFactureLibelle { get; set; }
    public bool HayonDefaut { get; set; }
    public bool PalettesEuropeDefaut { get; set; }
    public bool AdrDefaut { get; set; }
    /// <summary>Description des marchandises reprise sur chaque nouvelle ligne quand ce tiers est l'expéditeur (retour de test n°4).</summary>
    public string? DescriptionMarchandises { get; set; }
    public bool CmrJointesFactureDefaut { get; set; } = true;
    /// <summary>Les CMR partent dans un mail à part, à l'adresse de contact (sinon avec la facture, à l'adresse de facturation).</summary>
    public bool CmrMailSepare { get; set; }

    public int DelaiPaiementJours { get; set; } = 30;   // 30 jours date de facture pour tous (la loi) ; 0 = à réception
    /// <summary>Régime de TVA : vide = déduit du pays et du n° de TVA ; sinon FRANCE, UE ou HORS_UE.</summary>
    public string? RegimeTva { get; set; }
    public bool FinDeMois { get; set; }
    public long? ModeReglementId { get; set; }
    public string? CompteGeneralClient { get; set; }
    public string? CompteAuxiliaireClient { get; set; }

    public int DelaiPaiementFournisseurJours { get; set; } = 30;
    public long? ModeReglementFournisseurId { get; set; }
    public string? CompteGeneralFournisseur { get; set; }
    public string? CompteAuxiliaireFournisseur { get; set; }

    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }

    public long? FusionneDansId { get; set; }

    public long? CreePar { get; set; }
    public DateTime CreeLe { get; set; }
    public long? ModifiePar { get; set; }
    public DateTime? ModifieLe { get; set; }

    public EmpreinteTiers Empreinte() => new(Id, Code, RaisonSociale, Adresse1, CodePostal, Ville, PaysCode, Siren, TvaIntra);

    /// <summary>Champs obligatoires manquants : raison sociale, code postal, ville, pays.</summary>
    public IReadOnlyList<string> ChampsObligatoiresManquants()
    {
        var l = new List<string>();
        if (string.IsNullOrWhiteSpace(RaisonSociale)) l.Add("raison sociale");
        if (string.IsNullOrWhiteSpace(CodePostal)) l.Add("code postal");
        if (string.IsNullOrWhiteSpace(Ville)) l.Add("ville");
        if (string.IsNullOrWhiteSpace(PaysCode)) l.Add("pays");
        return l;
    }

    /// <summary>Conseils (jamais bloquants) : SIREN, TVA, e-mail…</summary>
    public IReadOnlyList<string> Conseils()
    {
        var l = new List<string>();
        if (!string.IsNullOrWhiteSpace(Siren) && !Identifiants.SirenValide(Siren)) l.Add("Le SIREN semble incorrect (clé de contrôle).");
        if (!string.IsNullOrWhiteSpace(TvaIntra) && !Identifiants.TvaValide(TvaIntra)) l.Add("Le n° de TVA semble incorrect.");
        if (!string.IsNullOrWhiteSpace(Siren) && !string.IsNullOrWhiteSpace(TvaIntra)
            && Identifiants.SirenDepuisTva(TvaIntra) is { Length: 9 } s && s != Identifiants.NormaliserSiren(Siren))
            l.Add("Le SIREN et le n° de TVA ne correspondent pas.");
        if (PaysCode != "FR" && EstDonneurOrdre && string.IsNullOrWhiteSpace(TvaIntra))
            l.Add("Client étranger sans n° de TVA : nécessaire pour facturer hors taxe.");
        foreach (var (nom, mail) in new[] { ("e-mail", Email), ("e-mail de facturation", EmailFacturation) })
            if (!string.IsNullOrWhiteSpace(mail) && !mail.Contains('@')) l.Add($"L'{nom} semble incorrect.");
        if (RefFactureObligatoire && string.IsNullOrWhiteSpace(RefFactureLibelle))
            l.Add("Référence obligatoire sur la facture : précisez laquelle.");
        return l;
    }

    public string Roles()
    {
        var r = new List<string>();
        if (EstDonneurOrdre) r.Add("Donneur d'ordre");
        if (EstSousTraitant) r.Add("Sous-traitant");
        if (EstChauffeur) r.Add("Chauffeur");
        if (EstCorrespondant) r.Add("Correspondant");
        if (EstAgence) r.Add("Agence");
        return string.Join(", ", r);
    }
}

/// <summary>Ligne de RIB d'un tiers.</summary>
public sealed class RibTiers
{
    public long Id { get; set; }
    public int Version { get; set; }
    public long TiersId { get; set; }
    public string? Titulaire { get; set; }
    public string Iban { get; set; } = "";
    public string? Bic { get; set; }
    public string? Banque { get; set; }
    public bool ParDefaut { get; set; } = true;
}

/// <summary>Ligne de préfacturation reprise par défaut dans les nouveaux dossiers du donneur d'ordre.</summary>
public sealed class LignePrefacturationDefaut
{
    public long Id { get; set; }
    public int Version { get; set; }
    public long TiersId { get; set; }
    public long ArticleId { get; set; }
    public int Ordre { get; set; }
    public string? Libelle { get; set; }
    public decimal Quantite { get; set; } = 1;
    public decimal? PrixVente { get; set; }
    public decimal? PrixAchat { get; set; }
}
