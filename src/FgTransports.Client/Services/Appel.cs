using System.ComponentModel;
using System.Diagnostics;
using FgTransports.Domaine.Systeme;

namespace FgTransports.Client.Services;

/// <summary>Appel en un clic (nouveauté Winfret V.6 n°13) : le numéro part vers le logiciel de téléphone du poste (Webex…).</summary>
public static class Appel
{
    public static async Task AppelerAsync(Contexte ctx, string? numero)
    {
        if (!string.Equals((await ctx.Systeme.ParametreAsync("telephonie.actif"))?.Trim(), "oui", StringComparison.OrdinalIgnoreCase))
        {
            Dialogues.Info("L'appel en un clic est coupé. L'administrateur peut l'allumer dans Paramètres (« telephonie.actif » = oui).");
            return;
        }
        var lien = Telephonie.Lien(await ctx.Systeme.ParametreAsync("telephonie.lien"), numero);
        if (lien is null) { Dialogues.Info("Pas de numéro à appeler."); return; }
        try { Process.Start(new ProcessStartInfo(lien) { UseShellExecute = true }); }
        catch (Win32Exception)
        {
            Dialogues.Erreur("Aucun logiciel de téléphone ne prend les appels sur ce poste. Dans Webex, choisissez Webex comme application "
                             + "d'appel par défaut (ou réglez le lien dans Paramètres, « telephonie.lien »).");
        }
    }
}
