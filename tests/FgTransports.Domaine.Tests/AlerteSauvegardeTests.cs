using FgTransports.Domaine.Systeme;
using Xunit;

namespace FgTransports.Domaine.Tests;

/// <summary>Alerte « pas de sauvegarde réussie depuis N heures » (version 1.58.0).</summary>
public class AlerteSauvegardeTests
{
    private static readonly DateTime Maintenant = new(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Installation = new(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Pas_d_alerte_si_une_sauvegarde_a_reussi_recemment()
    {
        Assert.Null(AlerteSauvegarde.Message(26, Maintenant, Maintenant.AddHours(-8), Installation));
        Assert.Null(AlerteSauvegarde.Message(26, Maintenant, Maintenant.AddHours(-25.9), Installation));
    }

    [Fact]
    public void Alerte_au_dela_du_nombre_d_heures_avec_la_date_de_la_derniere_reussie()
    {
        var m = AlerteSauvegarde.Message(26, Maintenant, Maintenant.AddHours(-31), Installation);
        Assert.NotNull(m);
        Assert.Contains("depuis 31 heures", m);
        Assert.Contains("dernière réussie le", m);
        Assert.Contains("3 jours", AlerteSauvegarde.Message(26, Maintenant, Maintenant.AddDays(-3.5), Installation));
    }

    [Fact]
    public void Sans_aucune_sauvegarde_on_compte_depuis_l_installation()
    {
        Assert.Null(AlerteSauvegarde.Message(26, Maintenant, null, Maintenant.AddHours(-2)));
        Assert.Contains("aucune depuis l'installation", AlerteSauvegarde.Message(26, Maintenant, null, Installation));
    }

    [Fact]
    public void Zero_heure_eteint_cette_alerte()
        => Assert.Null(AlerteSauvegarde.Message(0, Maintenant, null, Installation));

    [Fact]
    public void Valeur_par_defaut_validee_le_18_12_2026()
        => Assert.Equal(26, AlerteSauvegarde.HeuresParDefaut);
}
