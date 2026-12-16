using ClosedXML.Excel;

namespace FgTransports.Reprise;

/// <summary>
/// Analyse de la base Winfret, en lecture seule : tables, colonnes, codes utilisés, quelques exemples,
/// et l'essai de chaque requête de lecture. Le résultat est un classeur Excel à transmettre pour régler la reprise.
/// Ni adresse de serveur, ni identifiant, ni mot de passe dans le fichier.
/// </summary>
public static class AnalyseWinfret
{
    /// <summary>Tables dont on décrit les codes et quelques lignes d'exemple.</summary>
    public static readonly string[] TablesUtiles =
    [
        "Tiers", "Dossiers", "Dossiers_Detail", "Dossiers_Sous", "Groupages", "LiensTD", "LiensGD", "Factures", "Factures_Detail",
        "Factures_TVA", "TaxationsD", "Param_Societes", "Param_Numerotation", "Param_Postes", "Param_Mode_Regl", "Numeros",
    ];

    private static string Q(string nom) => "[" + nom.Replace("]", "]]") + "]";

    public static async Task<XLWorkbook> ProduireAsync(SourceSqlServer source, IReadOnlyDictionary<string, string> requetesAdaptees,
                                                       IProgress<string>? progression = null, CancellationToken ct = default)
    {
        void Dire(string m) => progression?.Report(m);
        var wb = new XLWorkbook();
        Dire("Vérification du compte…");
        var v = await source.VerifierAsync(ct);
        var resume = wb.AddWorksheet("Résumé");
        resume.Cell(1, 1).Value = "Analyse de la base Winfret";
        resume.Cell(1, 1).Style.Font.Bold = true;
        resume.Cell(2, 1).Value = "Date"; resume.Cell(2, 2).Value = DateTime.Now;
        resume.Cell(3, 1).Value = "Base"; resume.Cell(3, 2).Value = v.Base;
        resume.Cell(4, 1).Value = "Compte en lecture seule"; resume.Cell(4, 2).Value = v.LectureSeule ? "Oui" : "NON";
        for (var i = 0; i < v.Refus.Count; i++) resume.Cell(5 + i, 2).Value = v.Refus[i];
        if (!v.LectureSeule)
        {
            resume.Cell(6 + v.Refus.Count, 1).Value = "Analyse arrêtée : demandez un compte en lecture seule.";
            return wb;
        }

        Dire("Liste des tables…");
        var tables = await source.RequeteAsync(
            """
            SELECT s.name AS schema_nom, t.name AS table_nom, SUM(p.rows) AS lignes
            FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id
            JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0, 1)
            GROUP BY s.name, t.name ORDER BY s.name, t.name
            """, ct);
        Feuille(wb, "Tables", ["Schéma", "Table", "Lignes"], tables.Select(t => new object?[] { t["schema_nom"], t["table_nom"], t["lignes"] }));

        Dire("Liste des colonnes…");
        var colonnes = await source.RequeteAsync(
            """
            SELECT TABLE_SCHEMA AS schema_nom, TABLE_NAME AS table_nom, COLUMN_NAME AS colonne, DATA_TYPE AS type_donnee,
                   CHARACTER_MAXIMUM_LENGTH AS longueur, IS_NULLABLE AS vide_permis, ORDINAL_POSITION AS position
            FROM INFORMATION_SCHEMA.COLUMNS ORDER BY TABLE_SCHEMA, TABLE_NAME, ORDINAL_POSITION
            """, ct);
        Feuille(wb, "Colonnes", ["Schéma", "Table", "Colonne", "Type", "Longueur", "Vide permis"],
            colonnes.Select(c => new object?[] { c["schema_nom"], c["table_nom"], c["colonne"], c["type_donnee"], c["longueur"], c["vide_permis"] }));

        var utiles = tables.Where(t => TablesUtiles.Contains((string)t["table_nom"]!, StringComparer.OrdinalIgnoreCase)
                                       || ((string)t["table_nom"]!).StartsWith("Param_", StringComparison.OrdinalIgnoreCase)).ToList();
        var valeurs = new List<object?[]>();
        var exemples = wb.AddWorksheet("Exemples");
        var ligneEx = 1;
        foreach (var t in utiles)
        {
            ct.ThrowIfCancellationRequested();
            var schema = (string)t["schema_nom"]!; var table = (string)t["table_nom"]!;
            var nomComplet = Q(schema) + "." + Q(table);
            Dire($"Analyse de {table}…");
            var cols = colonnes.Where(c => (string)c["schema_nom"]! == schema && (string)c["table_nom"]! == table).ToList();
            foreach (var c in cols.Where(c => c["type_donnee"] is "char" or "varchar" or "nchar" or "nvarchar"
                                                 && c["longueur"] is int l && l is > 0 and <= 40))
            {
                var col = Q((string)c["colonne"]!);
                try
                {
                    var dist = await source.RequeteAsync($"SELECT COUNT(DISTINCT {col}) AS n FROM {nomComplet}", ct, 300);
                    var n = Convert.ToInt64(dist[0]["n"]);
                    if (n is 0 or > 60) { valeurs.Add([table, c["colonne"], n, n == 0 ? "(vide)" : "(trop de valeurs différentes)", null]); continue; }
                    var vals = await source.RequeteAsync(
                        $"SELECT TOP 60 CAST({col} AS nvarchar(200)) AS valeur, COUNT(*) AS n FROM {nomComplet} GROUP BY {col} ORDER BY COUNT(*) DESC", ct, 300);
                    foreach (var x in vals) valeurs.Add([table, c["colonne"], n, x["valeur"] ?? "(vide)", x["n"]]);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    valeurs.Add([table, c["colonne"], null, "Erreur : " + ex.Message, null]);
                }
            }
            try
            {
                var lignes = await source.RequeteAsync($"SELECT TOP 5 * FROM {nomComplet}", ct, 300);
                exemples.Cell(ligneEx, 1).Value = table;
                exemples.Cell(ligneEx, 1).Style.Font.Bold = true;
                ligneEx++;
                for (var i = 0; i < cols.Count; i++) exemples.Cell(ligneEx, i + 1).Value = (string)cols[i]["colonne"]!;
                exemples.Row(ligneEx).Style.Font.Italic = true;
                ligneEx++;
                foreach (var l in lignes)
                {
                    for (var i = 0; i < cols.Count; i++)
                        exemples.Cell(ligneEx, i + 1).Value = DepotReprise.Texte(l.TryGetValue((string)cols[i]["colonne"]!, out var x) ? x : null) ?? "";
                    ligneEx++;
                }
                ligneEx++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                exemples.Cell(ligneEx++, 1).Value = $"{table} : {ex.Message}";
            }
        }
        Feuille(wb, "Valeurs", ["Table", "Colonne", "Nb de valeurs différentes", "Valeur", "Nb de lignes"], valeurs);

        Dire("Essai des requêtes de lecture…");
        var essais = new List<object?[]>();
        foreach (var e in Entites.Toutes)
        {
            var requete = requetesAdaptees.TryGetValue(e.Code, out var a) ? a : e.RequeteParDefaut;
            try
            {
                var c = await source.ColonnesAsync(e, requete, ct);
                var manquants = Entites.Manquants(e, c);
                essais.Add([e.Libelle, manquants.Count == 0 ? "OK" : "À adapter",
                            manquants.Count == 0 ? "" : "Champs absents : " + string.Join(", ", manquants), string.Join(", ", c),
                            requetesAdaptees.ContainsKey(e.Code) ? "adaptée" : "par défaut"]);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                essais.Add([e.Libelle, "À adapter", ex.Message, "", requetesAdaptees.ContainsKey(e.Code) ? "adaptée" : "par défaut"]);
            }
        }
        Feuille(wb, "Requêtes", ["Données", "État", "Problème", "Colonnes lues", "Requête"], essais);
        exemples.Columns().AdjustToContents(1, 50, 5, 40);
        resume.Columns().AdjustToContents();
        Dire("Analyse terminée.");
        return wb;
    }

    private static void Feuille(XLWorkbook wb, string nom, string[] titres, IEnumerable<object?[]> lignes)
    {
        var f = wb.AddWorksheet(nom);
        for (var i = 0; i < titres.Length; i++) f.Cell(1, i + 1).Value = titres[i];
        f.Row(1).Style.Font.Bold = true;
        var r = 2;
        foreach (var l in lignes)
        {
            for (var i = 0; i < l.Length; i++)
                f.Cell(r, i + 1).Value = l[i] switch
                {
                    null => Blank.Value,
                    long n => n,
                    int n => n,
                    decimal n => n,
                    double n => n,
                    var x => DepotReprise.Texte(x) ?? "",
                };
            r++;
        }
        f.SheetView.FreezeRows(1);
        f.Columns().AdjustToContents(1, 200, 5, 60);
    }

    /// <summary>Le rapport de contrôle d'une reprise en Excel (chiffres Winfret / FG Transports, anomalies).</summary>
    public static XLWorkbook RapportControle(IReadOnlyList<LigneControle> controle, IReadOnlyList<AnomalieReprise> anomalies)
    {
        var wb = new XLWorkbook();
        Feuille(wb, "Contrôle", ["Rubrique", "Libellé", "Winfret", "FG Transports", "Écart"],
            controle.Select(c => new object?[] { c.Rubrique, c.Libelle, c.Winfret, c.Fg, c.Ecart }));
        var f = wb.Worksheet("Contrôle");
        for (var i = 0; i < controle.Count; i++)
            if (controle[i].EnEcart) f.Row(i + 2).Style.Font.FontColor = XLColor.Red;
        Feuille(wb, "Anomalies", ["Gravité", "Données", "Fiche Winfret", "Message"],
            anomalies.Select(a => new object?[] { a.GraviteLibelle, a.Entite, a.Cle, a.Message }));
        return wb;
    }
}
