using FgTransports.Domaine.Facturation;

namespace FgTransports.Domaine.Tests;

/// <summary>1.34.0 — répartition des pièces jointes sur plusieurs mails (idée de l'outil « Envoi CMR »).</summary>
public class RepartitionMailsTests
{
    private const long Mo = 1024 * 1024;

    private static PiecesFacture F(string n, params long[] mo) => new(n, mo.Select((m, i) => new PieceMail($"{n}-{i}.pdf", m * Mo)).ToList());

    [Fact]
    public void Tout_tient_dans_un_seul_mail()
    {
        var lots = RepartitionMails.Repartir([F("F1", 1, 2), F("F2", 1)], 15 * Mo);
        var lot = Assert.Single(lots);
        Assert.Equal(["F1", "F2"], lot.Factures);
        Assert.Equal(3, lot.Pieces.Count);
    }

    [Fact]
    public void Une_facture_reste_avec_ses_cmr_dans_le_mail_suivant()
    {
        var lots = RepartitionMails.Repartir([F("F1", 1, 8), F("F2", 1, 6), F("F3", 1)], 15 * Mo);
        Assert.Equal(2, lots.Count);
        Assert.Equal(["F1"], lots[0].Factures);
        Assert.Equal(["F2", "F3"], lots[1].Factures);
        Assert.All(lots, l => Assert.True(l.Octets <= 15 * Mo));
    }

    [Fact]
    public void Une_facture_trop_lourde_est_repartie_piece_par_piece()
    {
        var lots = RepartitionMails.Repartir([F("F1", 1, 10, 10)], 15 * Mo);
        Assert.Equal(2, lots.Count);
        Assert.All(lots, l => Assert.Equal(["F1"], l.Factures));
        Assert.Equal(3, lots.Sum(l => l.Pieces.Count));
    }

    [Fact]
    public void Sans_limite_un_seul_mail_et_objet_numerote_seulement_s_il_y_en_a_plusieurs()
    {
        Assert.Single(RepartitionMails.Repartir([F("F1", 40), F("F2", 40)], 0));
        Assert.Equal("Facture 12", RepartitionMails.Objet("Facture 12", 1, 1));
        Assert.Equal("Facture 12 (2/3)", RepartitionMails.Objet("Facture 12", 2, 3));
    }
}
