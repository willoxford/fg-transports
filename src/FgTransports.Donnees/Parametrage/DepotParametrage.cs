using System.Data;
using Dapper;
using Npgsql;
using NpgsqlTypes;

namespace FgTransports.Donnees.Parametrage;

/// <summary>Élément d'une liste déroulante (référence vers une autre table).</summary>
public sealed record ElementListe(long Id, string Libelle)
{
    public override string ToString() => Libelle;
}

/// <summary>Résultat d'un enregistrement de table de paramétrage.</summary>
public sealed record BilanEnregistrement(int Ajouts, int Modifications, int Suppressions);

/// <summary>
/// Lecture et enregistrement des tables de paramétrage, à partir de leur description.
/// Toutes les modifications d'une table sont enregistrées ensemble (tout ou rien),
/// et une ligne modifiée entre-temps par quelqu'un d'autre n'est jamais écrasée.
/// </summary>
public sealed class DepotParametrage(Base b)
{
    public const string ColonneId = "id";
    public const string ColonneVersion = "version";

    public Task<DataTable> ChargerAsync(DescripteurTable d)
        => b.AvecConnexionAsync(async c =>
        {
            var cols = string.Join(", ", d.Colonnes.Select(x => Q(x.Nom)));
            await using var cmd = new NpgsqlCommand($"select id, version, {cols} from fg.{Q(d.Table)} order by {d.Tri}", c);
            await using var r = await cmd.ExecuteReaderAsync();
            var table = new DataTable(d.Table);
            table.Load(r);
            // DataTable.Load marque les colonnes en lecture seule si elles viennent d'une clé : on les rend modifiables.
            foreach (DataColumn col in table.Columns)
            {
                col.ReadOnly = col.ColumnName is ColonneId or ColonneVersion;
                col.AllowDBNull = true;
                col.Unique = false;
                col.AutoIncrement = false;
            }
            table.PrimaryKey = [];
            foreach (var x in d.Colonnes.Where(x => x.Type == TypeColonne.Booleen))
                table.Columns[x.Nom]!.DefaultValue = x.Nom is "actif" ? true : false;
            table.AcceptChanges();
            return table;
        });

    public Task<IReadOnlyList<ElementListe>> ListeReferenceAsync(DescripteurColonne col)
    {
        if (col.TableReference is null || col.ColonneReference is null) throw new ArgumentException("Colonne sans référence.");
        // Les noms viennent des descripteurs (code), jamais de la saisie.
        return b.AvecConnexionAsync(async c => (IReadOnlyList<ElementListe>)(await c.QueryAsync<ElementListe>(
            $"select id, {Q(col.ColonneReference)}::text as libelle from fg.{Q(col.TableReference)} order by 2")).AsList());
    }

    /// <summary>Vérifie les champs obligatoires avant d'enregistrer. Retourne la liste des problèmes.</summary>
    public static IReadOnlyList<string> Verifier(DescripteurTable d, DataTable t)
    {
        var problemes = new List<string>();
        var n = 0;
        foreach (DataRow row in t.Rows)
        {
            n++;
            if (row.RowState is DataRowState.Deleted or DataRowState.Unchanged) continue;
            foreach (var col in d.Colonnes.Where(c => c.Obligatoire))
            {
                var v = row[col.Nom];
                if (v is DBNull || v is string s && string.IsNullOrWhiteSpace(s))
                    problemes.Add($"Ligne {n} : « {col.Libelle} » est obligatoire.");
            }
        }
        return problemes;
    }

    public async Task<BilanEnregistrement> EnregistrerAsync(DescripteurTable d, DataTable t)
    {
        var problemes = Verifier(d, t);
        if (problemes.Count > 0) throw new ErreurMetier(string.Join(Environment.NewLine, problemes));
        var colonnes = d.Colonnes;
        int ajouts = 0, modifs = 0, suppr = 0;

        var aPoser = new List<(DataRow Row, long? Id, object Version)>();
        await b.EnTransactionAsync(async (c, tx) =>
        {
            foreach (DataRow row in t.Rows)
            {
                switch (row.RowState)
                {
                    case DataRowState.Deleted:
                        {
                            if (!d.SuppressionPermise) throw new ErreurMetier($"On ne supprime pas de ligne dans « {d.Libelle} » : désactivez-la.");
                            await using var cmd = new NpgsqlCommand($"delete from fg.{Q(d.Table)} where id = @id and version = @version", c, tx);
                            cmd.Parameters.AddWithValue("id", row[ColonneId, DataRowVersion.Original]);
                            cmd.Parameters.AddWithValue("version", row[ColonneVersion, DataRowVersion.Original]);
                            if (await cmd.ExecuteNonQueryAsync() == 0) throw new ConflitModificationException($"Une ligne de « {d.Libelle} »", null, null);
                            suppr++;
                            break;
                        }
                    case DataRowState.Added:
                        {
                            if (!d.AjoutPermis) throw new ErreurMetier($"On n'ajoute pas de ligne dans « {d.Libelle} ».");
                            // Les champs laissés vides prennent la valeur par défaut de la base.
                            var remplies = colonnes.Where(x => row[x.Nom] is not DBNull).ToList();
                            await using var cmd = new NpgsqlCommand(
                                $"insert into fg.{Q(d.Table)} ({string.Join(", ", remplies.Select(x => Q(x.Nom)))}) values ({string.Join(", ", remplies.Select((_, i) => "@p" + i))}) returning id, version",
                                c, tx);
                            Parametres(cmd, remplies, row);
                            await using var r = await cmd.ExecuteReaderAsync();
                            await r.ReadAsync();
                            var id = r.GetInt64(0); var version = r.GetInt32(1);
                            await r.CloseAsync();
                            aPoser.Add((row, id, version));
                            ajouts++;
                            break;
                        }
                    case DataRowState.Modified:
                        {
                            await using var cmd = new NpgsqlCommand(
                                $"update fg.{Q(d.Table)} set {string.Join(", ", colonnes.Select((x, i) => $"{Q(x.Nom)} = @p{i}"))} where id = @id and version = @version returning version",
                                c, tx);
                            Parametres(cmd, colonnes, row);
                            cmd.Parameters.AddWithValue("id", row[ColonneId]);
                            cmd.Parameters.AddWithValue("version", row[ColonneVersion, DataRowVersion.Original]);
                            var v = await cmd.ExecuteScalarAsync();
                            if (v is null) throw new ConflitModificationException($"La ligne « {Resume(row, colonnes)} » de « {d.Libelle} »", null, null);
                            aPoser.Add((row, null, v));
                            modifs++;
                            break;
                        }
                }
            }
        });
        // Numéros et versions posés seulement une fois tout enregistré : si une ligne est refusée, rien n'est faussé à l'écran.
        t.Columns[ColonneId]!.ReadOnly = false; t.Columns[ColonneVersion]!.ReadOnly = false;
        foreach (var (row, id, version) in aPoser)
        {
            if (id is not null) row[ColonneId] = id;
            row[ColonneVersion] = version;
        }
        foreach (DataColumn col in t.Columns) col.ReadOnly = col.ColumnName is ColonneId or ColonneVersion;
        t.AcceptChanges();
        return new BilanEnregistrement(ajouts, modifs, suppr);
    }

    private static string Resume(DataRow row, IReadOnlyList<DescripteurColonne> colonnes)
        => Convert.ToString(row[colonnes[0].Nom]) ?? "";

    private static void Parametres(NpgsqlCommand cmd, IReadOnlyList<DescripteurColonne> colonnes, DataRow row)
    {
        for (var i = 0; i < colonnes.Count; i++)
        {
            var col = colonnes[i];
            var v = row[col.Nom];
            if (v is string s)
            {
                s = s.Trim();
                if (col.Majuscules) s = s.ToUpperInvariant();
                v = s.Length == 0 ? DBNull.Value : s;
            }
            var p = new NpgsqlParameter("p" + i, v ?? DBNull.Value);
            p.NpgsqlDbType = col.Type switch
            {
                TypeColonne.Entier => col.Nom == "prochain" ? NpgsqlDbType.Bigint : NpgsqlDbType.Integer,
                TypeColonne.Decimal => NpgsqlDbType.Numeric,
                TypeColonne.Booleen => NpgsqlDbType.Boolean,
                TypeColonne.Reference => NpgsqlDbType.Bigint,
                _ => NpgsqlDbType.Text,
            };
            cmd.Parameters.Add(p);
        }
    }

    private static string Q(string identifiant)
    {
        if (!identifiant.All(ch => ch is >= 'a' and <= 'z' or >= '0' and <= '9' or '_'))
            throw new ArgumentException($"Nom invalide : {identifiant}");
        return identifiant;
    }
}
