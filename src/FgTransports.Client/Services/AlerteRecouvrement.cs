using System.Windows;
using System.Windows.Threading;
using FgTransports.Client.Vues;
using FgTransports.Domaine.Facturation;
using FgTransports.Domaine.Securite;

namespace FgTransports.Client.Services;

/// <summary>
/// Alerte du matin : à l'heure réglée (paramètre « recouvrement.alerte_heure »), les comptes dont le type est coché
/// « Alerte recouvrement du matin » voient les relances à faire. Une fois par jour et par personne, même si le logiciel est ouvert avant l'heure.
/// </summary>
public static class AlerteRecouvrement
{
    private const string Preference = "alerte.recouvrement";

    public static async Task DemarrerAsync(Contexte ctx, Window fenetre)
    {
        if (!ctx.Droits.A(Droits.FacturesConsulter)) return;
        TimeSpan? heure;
        try { heure = await ctx.Facturation.HeureAlerteRecouvrementAsync(); }
        catch { return; }   // l'alerte n'empêche jamais de travailler
        if (heure is null) return;
        var enCours = false;
        async Task VerifierAsync()
        {
            if (enCours) return;
            enCours = true;
            try { await VerifierMaintenantAsync(ctx, fenetre, heure); }
            catch { /* réessayé à la prochaine minute */ }
            finally { enCours = false; }
        }
        var minuterie = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        minuterie.Tick += async (_, _) => await VerifierAsync();
        fenetre.Closed += (_, _) => minuterie.Stop();
        minuterie.Start();
        await VerifierAsync();
    }

    private static async Task VerifierMaintenantAsync(Contexte ctx, Window fenetre, TimeSpan? heure)
    {
        var maintenant = DateTime.Now;
        var derniere = DateTime.TryParse(await ctx.Systeme.LirePreferenceAsync(Preference), out var d) ? d : (DateTime?)null;
        if (!Recouvrement.AlerteAMontrer(heure, maintenant, derniere)) return;
        await ctx.Systeme.EcrirePreferenceAsync(Preference, maintenant.ToString("yyyy-MM-dd"));
        var relances = await ctx.Facturation.RelancesAsync(DateTime.Today);
        if (relances.Count == 0) return;
        var factures = relances.Sum(r => r.Factures.Count);
        var detail = string.Join("\n", relances.GroupBy(r => r.Etape.Libelle).Select(g => $"  • {g.Key} : {g.Count()} client(s)"));
        var texte = $"Recouvrement : {relances.Count} relance(s) à faire aujourd'hui, pour {factures} facture(s) "
                    + $"et {relances.Sum(r => r.Total):N2} € restant dus.\n\n{detail}";
        if (!ctx.Droits.A(Droits.FacturesSuivre)) { Dialogues.Info(texte); return; }
        if (Dialogues.Confirmer(texte + "\n\nOuvrir les relances maintenant ?", "Alerte du matin"))
            new FenetreRelances(ctx) { Owner = fenetre }.ShowDialog();
    }
}
