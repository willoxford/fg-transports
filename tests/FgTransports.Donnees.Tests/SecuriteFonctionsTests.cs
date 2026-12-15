namespace FgTransports.Donnees.Tests;

/// <summary>
/// Droits d'appel des fonctions de la base (version 1.42.0, migration 0049) : aucune fonction n'est ouverte
/// à tous les comptes ; le logiciel et le service de sauvegarde n'ont que ce qui leur est donné nommément.
/// </summary>
[Collection("base")]
public class SecuriteFonctionsTests(BaseDeTest bdd) : AuditNuit2Outils(bdd)
{
    [Fact]
    public void Aucune_fonction_de_la_base_n_est_ouverte_a_tous()
    {
        var ouvertes = Valeur<string?>("""
            select string_agg(p.oid::regprocedure::text, ', ')
              from pg_proc p
             where p.pronamespace = 'fg'::regnamespace and has_function_privilege('public', p.oid, 'execute')
            """);
        Assert.Null(ouvertes);
    }

    [Fact]
    public void Une_fonction_creee_plus_tard_n_est_pas_ouverte_a_tous()
    {
        // Le réglage par défaut du propriétaire doit valoir pour toutes les futures fonctions.
        Executer("""
            begin;
            set local role fg_proprietaire;
            create or replace function fg.essai_droits_par_defaut() returns int language sql as 'select 1';
            commit;
            """);
        try
        {
            Assert.False(Valeur<bool>("select has_function_privilege('public', 'fg.essai_droits_par_defaut()', 'execute')"));
            Assert.False(Valeur<bool>("select has_function_privilege('fg_app', 'fg.essai_droits_par_defaut()', 'execute')"));
        }
        finally
        {
            Executer("drop function if exists fg.essai_droits_par_defaut()");
        }
    }

    [Fact]
    public void Le_service_de_sauvegarde_ne_peut_pas_appeler_les_fonctions_du_logiciel()
    {
        foreach (var f in new[] { "fg.fusionner_tiers(bigint, bigint)", "fg.prochain_numero(text)", "fg.reprise_code(text)" })
            Assert.False(Valeur<bool>($"select has_function_privilege('fg_sauvegarde', '{f}', 'execute')"), f);
        // Le logiciel, lui, garde ce qu'il appelait.
        Assert.True(Valeur<bool>("select has_function_privilege('fg_app', 'fg.fusionner_tiers(bigint, bigint)', 'execute')"));
        Assert.True(Valeur<bool>("select has_function_privilege('fg_app', 'fg.cp_france(text, text)', 'execute')"));
        // Les procédures internes des migrations ne sont données à personne.
        Assert.False(Valeur<bool>("""
            select bool_or(has_function_privilege('fg_app', p.oid, 'execute'))
              from pg_proc p where p.pronamespace = 'fg'::regnamespace and p.prokind = 'p'
            """));
    }
}
