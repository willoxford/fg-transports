namespace FgTransports.Domaine.Facturation;

/// <summary>Une pièce jointe d'un mail (chemin du fichier et taille en octets).</summary>
public sealed record PieceMail(string Chemin, long Octets);

/// <summary>Les pièces d'une facture : son PDF et les CMR signées de ses dossiers (si le client les veut).</summary>
public sealed record PiecesFacture(string Numero, IReadOnlyList<PieceMail> Pieces);

/// <summary>Un mail préparé : les factures qu'il concerne et ses pièces jointes.</summary>
public sealed record LotMail(IReadOnlyList<string> Factures, IReadOnlyList<PieceMail> Pieces)
{
    public long Octets => Pieces.Sum(p => p.Octets);
}

/// <summary>
/// Répartition des pièces jointes d'un client sur plusieurs mails quand elles dépassent la taille maximale (idée reprise
/// de l'outil « Envoi CMR » de Ludovic, 14/12/2026). Une facture reste avec ses CMR dans le même mail quand c'est
/// possible ; une facture trop lourde à elle seule est répartie pièce par pièce. L'ordre des factures est gardé.
/// </summary>
public static class RepartitionMails
{
    public const int TailleMaxMoParDefaut = 15;

    public static IReadOnlyList<LotMail> Repartir(IReadOnlyList<PiecesFacture> factures, long limiteOctets)
    {
        var lots = new List<LotMail>();
        var numeros = new List<string>();
        var pieces = new List<PieceMail>();
        long taille = 0;

        void Fermer()
        {
            if (pieces.Count == 0 && numeros.Count == 0) return;
            lots.Add(new LotMail(numeros.Distinct().ToList(), pieces.ToList()));
            numeros.Clear(); pieces.Clear(); taille = 0;
        }

        foreach (var f in factures)
        {
            var poids = f.Pieces.Sum(p => p.Octets);
            if (limiteOctets <= 0 || taille + poids <= limiteOctets)
            {
                numeros.Add(f.Numero); pieces.AddRange(f.Pieces); taille += poids;
                continue;
            }
            if (poids <= limiteOctets)
            {
                Fermer();
                numeros.Add(f.Numero); pieces.AddRange(f.Pieces); taille = poids;
                continue;
            }
            // Facture trop lourde à elle seule : ses pièces sont réparties une par une (une pièce trop lourde part seule).
            Fermer();
            foreach (var p in f.Pieces)
            {
                if (pieces.Count > 0 && taille + p.Octets > limiteOctets) Fermer();
                numeros.Add(f.Numero); pieces.Add(p); taille += p.Octets;
            }
        }
        Fermer();
        return lots;
    }

    /// <summary>Objet du mail n° <paramref name="rang"/> sur <paramref name="total"/> : « … (2/3) » quand il y en a plusieurs.</summary>
    public static string Objet(string objet, int rang, int total) => total > 1 ? $"{objet} ({rang}/{total})" : objet;

    public static long Octets(decimal mo) => (long)(mo * 1024 * 1024);
}
