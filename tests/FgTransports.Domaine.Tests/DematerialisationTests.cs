using FgTransports.Domaine.Tiers;
using Xunit;

namespace FgTransports.Domaine.Tests;

public class DematerialisationTests
{
    [Fact] public void Siren_juste_pas_d_anomalie() => Assert.Null(Dematerialisation.Anomalie("FR", "347 574 857", "FR94347574857", false));
    [Fact] public void Siret_accepte() => Assert.Null(Dematerialisation.Anomalie("FR", "34757485700046", null, false));
    [Fact] public void Etranger_hors_controle() => Assert.Null(Dematerialisation.Anomalie("BE", null, null, false));
    [Fact] public void Hors_reforme_coche() => Assert.Null(Dematerialisation.Anomalie("FR", null, null, true));
    [Fact] public void Pays_vide_compte_comme_france() => Assert.Equal("SIREN manquant", Dematerialisation.Anomalie(null, "", null, false));

    [Fact]
    public void Manquant_avec_tva_propose_le_siren()
        => Assert.Equal("SIREN manquant (celui du n° de TVA : 347574857)", Dematerialisation.Anomalie("FR", null, "FR 94 347574857", false));

    [Fact]
    public void Manquant_mais_adresse_electronique_suffit()
        => Assert.Null(Dematerialisation.Anomalie("FR", null, null, false, "347574857_FACT@plateforme"));

    [Fact] public void Cle_fausse() => Assert.Equal("SIREN faux (clé de contrôle)", Dematerialisation.Anomalie("FR", "347574858", null, false));
    [Fact] public void Longueur_fausse() => Assert.Equal("SIREN faux (il faut 9 chiffres)", Dematerialisation.Anomalie("FR", "3475748", null, false));
    [Fact] public void Fictif() => Assert.Equal("SIREN fictif", Dematerialisation.Anomalie("FR", "000000000", null, false));

    [Fact]
    public void Different_de_la_tva()
        => Assert.Equal("SIREN différent de celui du n° de TVA (552100554)", Dematerialisation.Anomalie("FR", "347574857", "FR96552100554", false));
}
