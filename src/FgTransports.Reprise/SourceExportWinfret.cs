using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using ExcelDataReader;
using FgTransports.Domaine.Securite;
using FgTransports.Donnees;

namespace FgTransports.Reprise;

/// <summary>Ce que les fichiers d'export contenaient, pour l'afficher avant et après la reprise.</summary>
public sealed record ResumeExport(int Fichiers, int Lignes, int Dossiers, int EnDouble, int SansNumero, decimal ChiffreAffaires,
                                  int? TotalDossiersWinfret, decimal? TotalCaWinfret, DateTime? PremiereDate, DateTime? DerniereDate)
{
    /// <summary>Vrai si les lignes de total de Winfret (en bas de chaque fichier) correspondent à ce qui a été lu.</summary>
    public bool TotauxConformes => TotalDossiersWinfret is null
        || (TotalDossiersWinfret == Lignes && TotalCaWinfret is { } ca && Math.Abs(ca - CaToutesLignes) < 0.01m);
    /// <summary>Chiffre d'affaires de toutes les lignes lues, doublons compris (à comparer aux totaux de Winfret).</summary>
    public decimal CaToutesLignes { get; init; }

    /// <summary>Fiches de l'export des tiers (une par code), codes présents deux fois, total donné par Winfret en bas du fichier.</summary>
    public int Tiers { get; init; }
    public int TiersEnDouble { get; init; }
    public int? TotalTiersWinfret { get; init; }
    public bool TiersConformes => TotalTiersWinfret is null || TotalTiersWinfret == Tiers + TiersEnDouble;
    /// <summary>Colonnes attendues absentes de l'export des tiers : les champs correspondants ne sont pas changés.</summary>
    public IReadOnlyList<string> ColonnesTiersAbsentes { get; init; } = [];
}

/// <summary>
/// Reprise de l'historique depuis les exports Excel de Winfret (liste des dossiers, « exporte.xls »).
/// Winfret coupe ses exports .xls à 65 536 lignes : on peut donner plusieurs fichiers (un par période) ;
/// un dossier présent dans deux fichiers n'est repris qu'une fois. Les fichiers sont seulement lus.
/// </summary>
public sealed class SourceExportWinfret(IReadOnlyList<string> fichiers) : ISourceReprise
{
    private Dictionary<string, List<LigneSource>>? _donnees;

    public string Nom => "Winfret (exports Excel)";
    // Les sortes de données dépendent des fichiers donnés (lus par VerifierAsync, avant la reprise) :
    // export des tiers, exports des dossiers, ou les deux.
    public IReadOnlyList<Entite> EntitesLues =>
        !AvecTiers ? Entites.Exports
        : !AvecDossiers ? [Entites.Par("tiers"), Entites.Par("controles")]
        : [Entites.Par("tiers"), .. Entites.Exports];

    public IReadOnlyList<string> EtapesIntegration =>
        !AvecTiers ? Entites.IntegrationExports
        : !AvecDossiers ? Entites.IntegrationTiersExport
        : [.. Entites.IntegrationTiersExport, .. Entites.IntegrationExports];

    private bool AvecTiers => Resume is { Tiers: > 0 };
    private bool AvecDossiers => Resume is null || Resume.Lignes > 0 || Resume.Tiers == 0;
    public bool UtiliseRequetes => false;
    public ResumeExport? Resume { get; private set; }

    public async Task<VerificationSource> VerifierAsync(CancellationToken ct = default)
    {
        await ChargerAsync(ct);
        return new VerificationSource(true, "fichiers", string.Join(", ", fichiers.Select(Path.GetFileName)), []);
    }

    public async IAsyncEnumerable<LigneSource> LireAsync(Entite entite, string requete, [EnumeratorCancellation] CancellationToken ct = default)
    {
        var d = await ChargerAsync(ct);
        if (!d.TryGetValue(entite.Code, out var lignes)) yield break;
        foreach (var l in lignes) { ct.ThrowIfCancellationRequested(); yield return l; }
    }

    public Task<IReadOnlyList<string>> ColonnesAsync(Entite entite, string requete, CancellationToken ct = default)
        => Task.FromResult(entite.Champs);

    /// <summary>Lit les fichiers (une seule fois) et prépare les lignes de chaque sorte de données.</summary>
    public async Task<ResumeExport> AnalyserAsync(CancellationToken ct = default)
    {
        await ChargerAsync(ct);
        return Resume!;
    }

    private async Task<Dictionary<string, List<LigneSource>>> ChargerAsync(CancellationToken ct)
    {
        if (_donnees is not null) return _donnees;
        if (fichiers.Count == 0) throw new ErreurMetier("Choisissez au moins un fichier d'export Winfret.");
        var analyse = new AnalyseExport();
        await Task.Run(() =>
        {
            foreach (var f in fichiers)
            {
                ct.ThrowIfCancellationRequested();
                if (!File.Exists(f)) throw new ErreurMetier($"Fichier introuvable : {f}");
                analyse.AjouterFichier(LireFichier(f), Path.GetFileName(f));
            }
        }, ct);
        (_donnees, Resume) = analyse.Terminer();
        return _donnees;
    }

    // ------------------------------------------------------------------ lecture des fichiers

    /// <summary>Lignes d'un fichier .xls, .xlsx ou .csv : nom de colonne → valeur.</summary>
    public static List<Dictionary<string, object?>> LireFichier(string chemin)
    {
        var ext = Path.GetExtension(chemin).ToLowerInvariant();
        if (File.Exists(chemin) && LimitesFichiers.ControlerTaille(Path.GetFileName(chemin), new FileInfo(chemin).Length,
                                                                     LimitesFichiers.ImportOctets) is { } tropGros)
            throw new ErreurMetier(tropGros);
        try
        {
            return ext is ".csv" or ".txt" ? LireCsv(File.ReadAllBytes(chemin)) : LireExcel(chemin);
        }
        catch (IOException ex)
        {
            throw new ErreurMetier($"Le fichier {Path.GetFileName(chemin)} ne peut pas être lu : {ex.Message}");
        }
        catch (Exception ex) when (ex is not ErreurMetier && ex.GetType().Namespace?.StartsWith("ExcelDataReader") == true)
        {
            throw new ErreurMetier($"Le fichier {Path.GetFileName(chemin)} n'est pas un classeur Excel lisible : {ex.Message}");
        }
    }

    private static readonly Lazy<bool> PagesDeCode = new(() => { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); return true; });

    private static List<Dictionary<string, object?>> LireExcel(string chemin)
    {
        _ = PagesDeCode.Value;
        using var flux = new FileStream(chemin, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var r = ExcelReaderFactory.CreateReader(flux);
        do
        {
            if (!r.Read()) continue;
            var entetes = Enumerable.Range(0, r.FieldCount).Select(i => Convert.ToString(r.GetValue(i), CultureInfo.InvariantCulture)?.Trim() ?? "").ToList();
            if (!EstExport(entetes) && !EstExportTiers(entetes)) continue;
            var lignes = new List<Dictionary<string, object?>>();
            while (r.Read())
            {
                var l = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < entetes.Count && i < r.FieldCount; i++)
                    if (entetes[i].Length > 0 && !l.ContainsKey(entetes[i])) l[entetes[i]] = r.GetValue(i);
                lignes.Add(l);
            }
            return lignes;
        } while (r.NextResult());
        throw new ErreurMetier($"Le fichier {Path.GetFileName(chemin)} n'est ni un export de la liste des dossiers de Winfret (colonnes Dossier, Do_Code, Enlevement), " +
                               "ni un export des tiers (colonnes Tiers, Nom, DO, Correspondant).");
    }

    public static List<Dictionary<string, object?>> LireCsv(byte[] octets)
    {
        string texte;
        try { texte = new UTF8Encoding(false, true).GetString(octets); }
        catch (DecoderFallbackException) { _ = PagesDeCode.Value; texte = Encoding.GetEncoding(1252).GetString(octets); }
        if (texte.Length > 0 && texte[0] == '﻿') texte = texte[1..];
        var premiere = texte.Split('\n', 2)[0];
        var sep = new[] { ';', '\t', ',' }.OrderByDescending(c => premiere.Count(x => x == c)).First();
        var lignes = ChampsCsv(texte, sep).ToList();
        if (lignes.Count == 0 || (!EstExport(lignes[0]) && !EstExportTiers(lignes[0])))
            throw new ErreurMetier("Ce fichier n'est ni un export de la liste des dossiers de Winfret (colonnes Dossier, Do_Code, Enlevement), " +
                                   "ni un export des tiers (colonnes Tiers, Nom, DO, Correspondant).");
        var entetes = lignes[0].Select(e => e.Trim()).ToList();
        var res = new List<Dictionary<string, object?>>(lignes.Count);
        foreach (var champs in lignes.Skip(1))
        {
            if (champs.Count == 1 && string.IsNullOrWhiteSpace(champs[0])) continue;
            var l = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < entetes.Count && i < champs.Count; i++)
                if (entetes[i].Length > 0 && !l.ContainsKey(entetes[i])) l[entetes[i]] = champs[i];
            res.Add(l);
        }
        return res;
    }

    private static IEnumerable<List<string>> ChampsCsv(string t, char sep)
    {
        var champs = new List<string>();
        var sb = new StringBuilder();
        var guillemets = false;
        for (var i = 0; i < t.Length; i++)
        {
            var c = t[i];
            if (guillemets)
            {
                if (c == '"' && i + 1 < t.Length && t[i + 1] == '"') { sb.Append('"'); i++; }
                else if (c == '"') guillemets = false;
                else sb.Append(c);
            }
            else if (c == '"') guillemets = true;
            else if (c == sep) { champs.Add(sb.ToString()); sb.Clear(); }
            else if (c == '\r') { }
            else if (c == '\n') { champs.Add(sb.ToString()); sb.Clear(); yield return champs; champs = []; }
            else sb.Append(c);
        }
        if (sb.Length > 0 || champs.Count > 0) { champs.Add(sb.ToString()); yield return champs; }
    }

    private static bool EstExport(IEnumerable<string> entetes)
    {
        var e = new HashSet<string>(entetes.Select(x => x.Trim()), StringComparer.OrdinalIgnoreCase);
        return e.Contains("Dossier") && e.Contains("Do_Code") && e.Contains("Enlevement");
    }

    /// <summary>Export de la liste des tiers de Winfret (feuille « TmpExportXLSTiers »).</summary>
    public static bool EstExportTiers(IEnumerable<string> entetes)
    {
        var e = new HashSet<string>(entetes.Select(x => x.Trim()), StringComparer.OrdinalIgnoreCase);
        return e.Contains("Tiers") && e.Contains("Nom") && e.Contains("DO") && e.Contains("Correspondant") && !e.Contains("Dossier");
    }
}

/// <summary>
/// Transforme les lignes des exports Winfret en lignes de reprise (noms de champs de FG Transports).
/// Une ligne de l'export = un dossier. La dernière ligne de chaque fichier est le total de Winfret
/// (nombre de dossiers et chiffre d'affaires) : elle sert de contrôle.
/// </summary>
public sealed partial class AnalyseExport
{
    private readonly Dictionary<string, LigneSource> _tiers = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _vus = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<LigneSource> _dossiers = [], _marchandises = [], _prefacturation = [];
    private readonly SortedDictionary<int, decimal> _caParAnnee = [];
    private int _fichiers, _lignes, _doublons, _sansNumero;
    private decimal _ca, _caLignes;
    private int? _totalDossiers;
    private decimal? _totalCa;
    private DateTime? _premiere, _derniere;

    public void AjouterFichier(IReadOnlyList<Dictionary<string, object?>> lignes, string nom = "")
    {
        _fichiers++;
        if (lignes.Count > 0 && SourceExportWinfret.EstExportTiers(lignes[0].Keys))
        {
            foreach (var col in ColonnesTiersAbsentes(lignes[0].Keys)) _colonnesTiersAbsentes.Add(col);
            foreach (var l in lignes) AjouterTiers(l);
            return;
        }
        var moisDabord = MoisDabord(lignes);
        foreach (var l in lignes) Ajouter(l, moisDabord);
    }

    private void Ajouter(Dictionary<string, object?> l, bool moisDabord)
    {
        var cle = Texte(l, "Dossier");
        var donneur = Texte(l, "Do_Code");
        var enlevement = Date(l, "Enlevement", moisDabord);
        if (donneur is null && enlevement is null && Texte(l, "Livraison") is null)
        {
            // Ligne de total de Winfret : nombre de dossiers dans « Dossier », chiffre d'affaires dans « CA ».
            if (cle is not null && int.TryParse(cle, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
            {
                _totalDossiers = (_totalDossiers ?? 0) + n;
                _totalCa = (_totalCa ?? 0) + (Nombre(l, "CA") ?? 0);
            }
            return;
        }
        _lignes++;
        var ca = Math.Round(Nombre(l, "CA") ?? 0, 2);
        _caLignes += ca;
        if (cle is null) { _sansNumero++; return; }
        if (!_vus.Add(cle)) { _doublons++; return; }

        var creation = Date(l, "Date_C", moisDabord);
        var livraison = Date(l, "Livraison", moisDabord);
        var jour = enlevement ?? creation;
        if (jour is { } dj)
        {
            if (_premiere is null || dj < _premiere) _premiere = dj;
            if (_derniere is null || dj > _derniere) _derniere = dj;
        }
        _ca += ca;
        var annee = (jour ?? DateTime.Today).Year;
        _caParAnnee[annee] = _caParAnnee.GetValueOrDefault(annee) + ca;

        // Tiers : le donneur d'ordre a sa ville complète ; l'expéditeur et le destinataire seulement si on ne les connaît pas encore.
        Tiers(donneur, Texte(l, "Do_Nom"), Texte(l, "DO_CP"), Texte(l, "DO_Ville"), Texte(l, "DO_Pays"), true);
        var exp = Texte(l, "Exp_Code");
        var des = Texte(l, "Des_Code");
        Tiers(exp, Texte(l, "Exp_Nom"), Texte(l, "Exp_CP"), Texte(l, "Exp_Ville"), Texte(l, "Exp_Pays"), false);
        Tiers(des, Texte(l, "Des_Nom"), Texte(l, "Des_CP"), Texte(l, "Des_Ville"), Texte(l, "Des_Pays"), false);

        var quantite = Nombre(l, "Quantite") ?? Nombre(l, "Qte") ?? 0;
        var ml = Nombre(l, "MetreL");
        var volume = Nombre(l, "Volume");
        var cout = Math.Round(Nombre(l, "Cout") ?? 0, 2);
        var transporteur = Texte(l, "Transporteur");
        var groupages = new[] { "Grp1", "Grp2", "Grp3" }.Select(c => Texte(l, c)).Where(g => g is not null)
            .SelectMany(g => g!.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).Distinct().ToList();
        var notes = new List<string> { "Repris des exports Winfret." };
        if (Texte(l, "Poste") is { } poste) notes.Add($"Saisi par {poste}.");
        if (transporteur is not null) notes.Add($"Transporteur : {transporteur}.");
        if (Texte(l, "Correspondant") is { } corr) notes.Add($"Correspondant : {corr}.");
        if (Texte(l, "Traite_Par") is { } tp) notes.Add($"Traité par : {tp}.");
        if (groupages.Count > 0) notes.Add($"Groupages Winfret : {string.Join(", ", groupages)}.");

        var d = new LigneSource
        {
            ["cle"] = cle,
            ["numero"] = cle,
            ["agence"] = Texte(l, "Dossier_Agence"),
            ["sens"] = Texte(l, "Type"),
            ["service"] = Texte(l, "Service"),
            ["terme"] = Texte(l, "Terme"),
            ["donneur_code"] = donneur ?? "",
            ["expediteur_code"] = exp,
            ["exp_nom"] = Texte(l, "Exp_Nom"),
            ["exp_cp"] = CodePostal(Texte(l, "Exp_CP")),
            ["exp_ville"] = Texte(l, "Exp_Ville"),
            ["exp_pays"] = Pays(Texte(l, "Exp_CP"), Texte(l, "Exp_Pays")),
            ["destinataire_code"] = des,
            ["des_nom"] = Texte(l, "Des_Nom"),
            ["des_cp"] = CodePostal(Texte(l, "Des_CP")),
            ["des_ville"] = Texte(l, "Des_Ville"),
            ["des_pays"] = Pays(Texte(l, "Des_CP"), Texte(l, "Des_Pays")),
            ["quantite"] = quantite,
            ["poids_kg"] = Nombre(l, "Poids"),
            ["ml"] = ml is { } m && m != 0 ? m : null,
            ["volume_m3"] = volume is { } v && v != 0 ? v : null,
            ["date_enlevement"] = enlevement,
            ["imperatif_enlevement"] = Texte(l, "Enl_Imperatif"),
            ["ref_enlevement"] = Texte(l, "Enl_Ref"),
            ["date_livraison"] = livraison,
            ["imperatif_livraison"] = Texte(l, "Liv_Imperatif"),
            ["ref_livraison"] = Texte(l, "Liv_Ref"),
            ["nature_marchandise"] = Texte(l, "MarchNature"),
            ["statut"] = Texte(l, "Evenement"),
            ["commentaires"] = string.Join(" ", notes),
            ["date_creation"] = creation,
            // D-ROUTE (route) ou autre nature Winfret (C-ROUTE…) qui a sa propre série de numéros.
            ["nature_winfret"] = Texte(l, "Dossier_Nature"),
        };
        _dossiers.Add(d);

        var emballage = Texte(l, "Type_Colis");
        if (quantite != 0 || emballage is not null)
            _marchandises.Add(new LigneSource
            {
                ["dossier_cle"] = cle,
                ["ordre"] = 1,
                ["quantite"] = quantite,
                ["emballage"] = emballage,
                ["description"] = Texte(l, "MarchNature")
            });
        if (ca != 0 || cout != 0)
            _prefacturation.Add(new LigneSource
            {
                ["dossier_cle"] = cle,
                ["article"] = "TRANSPORT",
                ["ordre"] = 1,
                ["libelle"] = "TRANSPORT",
                ["quantite"] = 1,
                ["prix_vente"] = ca,
                ["prix_achat"] = cout != 0 ? cout : null,
                ["sous_traitant_code"] = cout != 0 ? transporteur : null
            });
    }

    private void Tiers(string? code, string? nom, string? cp, string? ville, string? pays, bool donneur)
    {
        if (code is null) return;
        // Winfret met parfois le code à la place du nom : ce n'est pas un vrai nom.
        if (nom is not null && string.Equals(nom, code, StringComparison.OrdinalIgnoreCase)) nom = null;
        if (_tiers.TryGetValue(code, out var t))
        {
            var dejaDonneur = Equals(t["est_donneur_ordre"], true);
            if (donneur && !dejaDonneur)
            {
                // Le donneur d'ordre a sa ville en entier (celle de l'expéditeur est coupée à 10 lettres).
                t["est_donneur_ordre"] = true;
                if (ville is not null) { t["code_postal"] = CodePostal(cp); t["ville"] = ville; t["pays"] = Pays(cp, pays) ?? t["pays"]; }
            }
            if (nom is not null && Equals(t["raison_sociale"], code)) t["raison_sociale"] = nom;
            return;
        }
        _tiers[code] = new LigneSource
        {
            ["cle"] = code,
            ["raison_sociale"] = nom ?? code,
            ["code_postal"] = CodePostal(cp),
            ["ville"] = ville,
            ["pays"] = Pays(cp, pays),
            ["est_donneur_ordre"] = donneur,
        };
    }

    public (Dictionary<string, List<LigneSource>> Donnees, ResumeExport Resume) Terminer()
    {
        var controles = new List<LigneSource>();
        if (_lignes > 0 || _fiches.Count == 0) controles.Add(new() { ["indicateur"] = "NB_DOSSIERS", ["valeur"] = _dossiers.Count });
        if (_fiches.Count > 0) controles.Add(new() { ["indicateur"] = "NB_TIERS", ["valeur"] = _fiches.Count });
        controles.AddRange(_caParAnnee.Select(kv => new LigneSource
        {
            ["indicateur"] = "CA_DOSSIERS",
            ["cle"] = kv.Key.ToString(CultureInfo.InvariantCulture),
            ["valeur"] = kv.Value,
        }));
        var donnees = new Dictionary<string, List<LigneSource>>
        {
            ["tiers"] = _fiches.Values.ToList(),
            ["tiers_partiels"] = _tiers.Values.ToList(),
            ["dossiers"] = _dossiers,
            ["dossiers_marchandises"] = _marchandises,
            ["dossiers_prefacturation"] = _prefacturation,
            ["controles"] = controles,
        };
        var resume = new ResumeExport(_fichiers, _lignes, _dossiers.Count, _doublons, _sansNumero, _ca, _totalDossiers, _totalCa, _premiere, _derniere)
        {
            CaToutesLignes = _caLignes,
            Tiers = _fiches.Count,
            TiersEnDouble = _tiersEnDouble,
            TotalTiersWinfret = _totalTiers,
            ColonnesTiersAbsentes = [.. _colonnesTiersAbsentes.Order(StringComparer.OrdinalIgnoreCase)],
        };
        return (donnees, resume);
    }

    // ------------------------------------------------------------------ export des tiers

    private readonly Dictionary<string, LigneSource> _fiches = new(StringComparer.OrdinalIgnoreCase);
    private int _tiersEnDouble;
    private int? _totalTiers;
    private readonly HashSet<string> _colonnesTiersAbsentes = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Une ligne de l'export des tiers = une fiche complète. La dernière ligne (seulement la colonne « Tiers ») est le
    /// nombre de tiers donné par Winfret. Les colonnes sans équivalent dans FG Transports sont laissées de côté.
    /// </summary>
    private void AjouterTiers(Dictionary<string, object?> l)
    {
        var code = Texte(l, "Tiers");
        if (code is null) return;
        if (Texte(l, "Nom") is null && Texte(l, "Pays") is null && Texte(l, "DO") is null && Texte(l, "Ville") is null)
        {
            if (int.TryParse(code, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) _totalTiers = (_totalTiers ?? 0) + n;
            return;
        }
        if (_fiches.ContainsKey(code)) { _tiersEnDouble++; return; }

        var nom = Texte(l, "Nom");
        if (nom is not null && string.Equals(nom, code, StringComparison.OrdinalIgnoreCase)) nom = null;
        var cp = Texte(l, "CP");
        // Une cellule Excel numérique perd ses zéros de tête (01000 → 1000, SIREN 0xx xxx xxx → 8 chiffres).
        if (l.TryGetValue("CP", out var cpBrut) && cpBrut is double && cp is { Length: 4 } && cp.All(char.IsAsciiDigit)) cp = "0" + cp;
        var sirenBrut = Texte(l, "Siren");
        if (l.TryGetValue("Siren", out var sb) && sb is double && sirenBrut is { Length: 8 or 13 } && sirenBrut.All(char.IsAsciiDigit))
            sirenBrut = "0" + sirenBrut;
        var bloque = Oui(l, "Fiche_Bloque");
        var etat = Texte(l, "Etat_Tiers");
        var memo = Texte(l, "Memo_Interne");
        // Remarque d'état d'un tiers non bloqué (ex. « PAS D ECHANGE PALETTE ») : gardée dans le mémo interne.
        if (!bloque && etat is not null) memo = memo is null ? $"État Winfret : {etat}" : $"{memo}\nÉtat Winfret : {etat}";
        // Seul le moyen de paiement est repris : le délai est de 30 jours date de facture pour tous (décision du 16/12/2026).
        var (modeC, _, _) = Reglement(Texte(l, "Mode_ReglC"));
        var (modeF, _, _) = Reglement(Texte(l, "Mode_ReglF"));

        _fiches[code] = new LigneSource
        {
            ["cle"] = code,
            ["code"] = code,
            ["raison_sociale"] = nom ?? code,
            ["adresse1"] = Texte(l, "Adresse1"),
            ["adresse2"] = Texte(l, "Adresse2"),
            ["adresse3"] = Texte(l, "Adresse3"),
            ["code_postal"] = CodePostal(cp),
            ["ville"] = Texte(l, "Ville"),
            // Code ISO quand Winfret le donne (« BELGIUM (BE) », lettre devant le code postal), sinon le nom (converti par la base).
            ["pays"] = Pays(cp, Texte(l, "Pays")) ?? Texte(l, "Pays"),
            ["telephone"] = Texte(l, "Tel"),
            ["portable"] = Texte(l, "Portable"),
            ["fax"] = Texte(l, "Fax"),
            ["email"] = Texte(l, "Email"),
            ["site_web"] = Texte(l, "Http"),
            ["siren"] = Siren(sirenBrut),
            ["tva_intra"] = Texte(l, "NTVA")?.Replace(" ", "").Replace(".", "").ToUpperInvariant(),
            ["memo_interne"] = memo,
            ["info_documents"] = Texte(l, "Memo_BL"),
            ["est_donneur_ordre"] = Oui(l, "DO"),
            ["est_sous_traitant"] = Oui(l, "Fournisseur"),
            ["est_chauffeur"] = Oui(l, "Chauffeur"),
            ["est_correspondant"] = Oui(l, "Correspondant"),
            ["ref_facture_obligatoire"] = Oui(l, "Ref_Sur_Facture"),
            ["mode_reglement"] = modeC,
            ["compte_auxiliaire_client"] = Texte(l, "cpt_Cauxil"),
            ["compte_auxiliaire_fournisseur"] = Texte(l, "cpt_Fauxil"),
            ["bloque"] = bloque,
            ["motif_blocage"] = bloque ? etat : null,
            ["hayon_defaut"] = Oui(l, "Tiers_Hayon"),
            ["palettes_europe_defaut"] = Oui(l, "Tiers_PalEur"),
            ["adr_defaut"] = Oui(l, "Marchandises_ADR"),
            ["service_defaut"] = Texte(l, "Service_Pdf"),
            ["mode_reglement_fournisseur"] = modeF,
        };
        // Une colonne absente du fichier (export réglé autrement, autre version de Winfret) ne change rien à la fiche :
        // sans cela, une case absente serait lue « non » et, par exemple, débloquerait tous les tiers.
        foreach (var (champ, colonne) in ColonnesDesChamps)
            if (!l.ContainsKey(colonne)) _fiches[code].Remove(champ);
    }

    /// <summary>Colonne de l'export des tiers d'où vient chaque champ repris (sauf le code et le nom, obligatoires).</summary>
    private static readonly (string Champ, string Colonne)[] ColonnesDesChamps =
    [
        ("adresse1", "Adresse1"), ("adresse2", "Adresse2"), ("adresse3", "Adresse3"), ("code_postal", "CP"), ("ville", "Ville"),
        ("pays", "Pays"), ("telephone", "Tel"), ("portable", "Portable"), ("fax", "Fax"), ("email", "Email"), ("site_web", "Http"),
        ("siren", "Siren"), ("tva_intra", "NTVA"), ("memo_interne", "Memo_Interne"), ("info_documents", "Memo_BL"),
        ("est_donneur_ordre", "DO"), ("est_sous_traitant", "Fournisseur"), ("est_chauffeur", "Chauffeur"),
        ("est_correspondant", "Correspondant"), ("ref_facture_obligatoire", "Ref_Sur_Facture"),
        ("mode_reglement", "Mode_ReglC"),
        ("compte_auxiliaire_client", "cpt_Cauxil"), ("compte_auxiliaire_fournisseur", "cpt_Fauxil"),
        ("bloque", "Fiche_Bloque"), ("motif_blocage", "Fiche_Bloque"),
        ("hayon_defaut", "Tiers_Hayon"), ("palettes_europe_defaut", "Tiers_PalEur"), ("adr_defaut", "Marchandises_ADR"),
        ("service_defaut", "Service_Pdf"), ("mode_reglement_fournisseur", "Mode_ReglF"),
    ];

    /// <summary>Colonnes de l'export des tiers attendues mais absentes du fichier (affichées dans le résumé).</summary>
    public static IReadOnlyList<string> ColonnesTiersAbsentes(IEnumerable<string> entetes)
    {
        var e = new HashSet<string>(entetes.Select(x => x.Trim()), StringComparer.OrdinalIgnoreCase);
        return ColonnesDesChamps.Select(c => c.Colonne).Distinct().Where(c => !e.Contains(c)).ToList();
    }

    private static bool Oui(Dictionary<string, object?> l, string col)
        => l.TryGetValue(col, out var v) && v switch
        {
            bool b => b,
            double d => d != 0,
            _ => Texte(l, col) is { } s && (s.Equals("True", StringComparison.OrdinalIgnoreCase) || s.Equals("Vrai", StringComparison.OrdinalIgnoreCase)
                                             || s == "1" || s == "-1" || s.Equals("Oui", StringComparison.OrdinalIgnoreCase)
                                             || s.Equals("O", StringComparison.OrdinalIgnoreCase)),
        };

    /// <summary>
    /// Code de règlement Winfret « C030F00T » : lettre du moyen de paiement (C chèque, V virement, L LCR, T traite —
    /// convertie par la table des conversions), nombre de jours (030), « F » = fin de mois (« 0 » = date de facture).
    /// </summary>
    public static (string? Mode, int? Jours, bool? FinDeMois) Reglement(string? code)
    {
        if (code is null) return (null, null, null);
        var m = CodeReglement().Match(code.Trim().ToUpperInvariant());
        if (!m.Success) return (null, null, null);
        return (m.Groups[1].Value, int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), m.Groups[3].Value == "F");
    }

    /// <summary>SIREN (9 chiffres) ; un SIRET (14 chiffres) donne son SIREN. Sinon la valeur est gardée telle quelle.</summary>
    public static string? Siren(string? brut)
    {
        if (brut is null) return null;
        var chiffres = new string(brut.Where(char.IsDigit).ToArray());
        return chiffres.Length switch { 9 => chiffres, 14 => chiffres[..9], _ => brut.Trim() };
    }

    // ------------------------------------------------------------------ petites conversions

    public static string? Texte(Dictionary<string, object?> l, string col)
    {
        if (!l.TryGetValue(col, out var v) || v is null or DBNull) return null;
        var s = v switch
        {
            double d => d == Math.Floor(d) && Math.Abs(d) < 1e15 ? ((long)d).ToString(CultureInfo.InvariantCulture) : d.ToString(CultureInfo.InvariantCulture),
            DateTime dt => dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => v.ToString(),
        };
        s = s?.Trim();
        return string.IsNullOrEmpty(s) ? null : s;
    }

    public static decimal? Nombre(Dictionary<string, object?> l, string col)
    {
        if (!l.TryGetValue(col, out var v) || v is null or DBNull) return null;
        if (v is double d) return (decimal)d;
        if (v is decimal m) return m;
        if (v is int or long or float) return Convert.ToDecimal(v, CultureInfo.InvariantCulture);
        var s = v.ToString()?.Replace(" ", "").Replace(" ", "").Replace(',', '.');
        return decimal.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var r) ? r : null;
    }

    private static readonly string[] FormatsMoisDabord = ["MM/dd/yyyy", "M/d/yyyy", "MM/dd/yyyy HH:mm:ss", "M/d/yyyy H:mm:ss", "yyyy-MM-dd", "yyyy-MM-dd HH:mm:ss"];
    private static readonly string[] FormatsJourDabord = ["dd/MM/yyyy", "d/M/yyyy", "dd/MM/yyyy HH:mm:ss", "d/M/yyyy H:mm:ss", "yyyy-MM-dd", "yyyy-MM-dd HH:mm:ss"];

    public static DateTime? Date(Dictionary<string, object?> l, string col, bool moisDabord)
    {
        if (!l.TryGetValue(col, out var v) || v is null or DBNull) return null;
        if (v is DateTime dt) return dt.Date;
        if (v is double d) return d is > 1 and < 2958465 ? DateTime.FromOADate(d).Date : null;
        var s = v.ToString()?.Trim();
        if (string.IsNullOrEmpty(s)) return null;
        return DateTime.TryParseExact(s, moisDabord ? FormatsMoisDabord : FormatsJourDabord, CultureInfo.InvariantCulture, DateTimeStyles.None, out var r)
            || DateTime.TryParseExact(s, moisDabord ? FormatsJourDabord : FormatsMoisDabord, CultureInfo.InvariantCulture, DateTimeStyles.None, out r)
            ? r.Date : null;
    }

    /// <summary>Winfret écrit ses dates en texte « mois/jour/année » : on le vérifie sur le fichier (un jour au-delà de 12 tranche).</summary>
    public static bool MoisDabord(IEnumerable<Dictionary<string, object?>> lignes)
    {
        int md = 0, jm = 0;
        foreach (var l in lignes.Take(5000))
            foreach (var c in new[] { "Enlevement", "Livraison", "Date_C" })
            {
                if (!l.TryGetValue(c, out var v) || v is not string s) continue;
                var m = DateTexte().Match(s.Trim());
                if (!m.Success) continue;
                int a = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), b = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                if (a > 12 && b <= 12) jm++;
                else if (b > 12 && a <= 12) md++;
            }
        return md >= jm;
    }

    /// <summary>« F 40160 » → « 40160 ».</summary>
    public static string? CodePostal(string? brut)
    {
        if (brut is null) return null;
        var m = PrefixePays().Match(brut);
        var cp = (m.Success ? m.Groups[2].Value : brut).Trim();
        return cp.Length == 0 ? null : cp;
    }

    /// <summary>
    /// Code pays ISO : d'abord la lettre devant le code postal (« D 63450 » → DE), plus sûre que la colonne pays de l'export,
    /// ensuite le code entre parenthèses de la colonne pays (« FRANCE (FR) » → FR).
    /// </summary>
    public static string? Pays(string? cp, string? pays)
    {
        if (cp is not null && PrefixePays().Match(cp) is { Success: true } m
            && CodesVehicules.TryGetValue(m.Groups[1].Value.ToUpperInvariant(), out var iso)) return iso;
        if (pays is not null && ParenthesesPays().Match(pays) is { Success: true } p) return p.Groups[1].Value.ToUpperInvariant();
        if (pays is not null && pays.Trim().Length == 2) return pays.Trim().ToUpperInvariant();
        if (pays is not null && CodesVehicules.TryGetValue(pays.Trim().ToUpperInvariant(), out var iso2)) return iso2;
        return null;
    }

    /// <summary>Codes internationaux des véhicules (norme de la convention de Vienne), utilisés par Winfret devant les codes postaux.</summary>
    private static readonly Dictionary<string, string> CodesVehicules = new(StringComparer.OrdinalIgnoreCase)
    {
        ["F"] = "FR",
        ["D"] = "DE",
        ["B"] = "BE",
        ["E"] = "ES",
        ["I"] = "IT",
        ["L"] = "LU",
        ["NL"] = "NL",
        ["CH"] = "CH",
        ["GB"] = "GB",
        ["UK"] = "GB",
        ["P"] = "PT",
        ["A"] = "AT",
        ["PL"] = "PL",
        ["CZ"] = "CZ",
        ["SK"] = "SK",
        ["DK"] = "DK",
        ["S"] = "SE",
        ["N"] = "NO",
        ["FIN"] = "FI",
        ["IRL"] = "IE",
        ["H"] = "HU",
        ["RO"] = "RO",
        ["BG"] = "BG",
        ["GR"] = "GR",
        ["SLO"] = "SI",
        ["HR"] = "HR",
        ["EST"] = "EE",
        ["LV"] = "LV",
        ["LT"] = "LT",
        ["M"] = "MT",
        ["CY"] = "CY",
        ["MC"] = "MC",
        ["AND"] = "AD",
        ["MA"] = "MA",
        ["TN"] = "TN",
        ["DZ"] = "DZ",
        ["TR"] = "TR",
        ["SRB"] = "RS",
        ["UA"] = "UA",
    };

    [GeneratedRegex(@"^\s*([A-Za-z]{1,3})\s+(\S.*)$")]
    private static partial Regex PrefixePays();

    [GeneratedRegex(@"\(([A-Za-z]{2})\)")]
    private static partial Regex ParenthesesPays();

    [GeneratedRegex(@"^([A-Z])(\d{3})([F0])\d{2}[A-Z]$")]
    private static partial Regex CodeReglement();

    [GeneratedRegex(@"^(\d{1,2})/(\d{1,2})/\d{4}")]
    private static partial Regex DateTexte();
}
