using System.Windows;
using System.Windows.Controls;
using FgTransports.Client.Services;
using FgTransports.Donnees.Depots;

namespace FgTransports.Client.Vues;

public partial class FenetreFusion : Window
{
    private readonly Contexte? _ctx;

    private FenetreFusion() { InitializeComponent(); }

    public FenetreFusion(Contexte ctx, TiersLigne? premier, TiersLigne? second) : this()
    {
        _ctx = ctx;
        Conserve.Contexte = ctx;
        Absorbe.Contexte = ctx;
        Conserve.TiersChange += () => Decrire(Conserve.TiersChoisi, DetailConserve);
        Absorbe.TiersChange += () => Decrire(Absorbe.TiersChoisi, DetailAbsorbe);
        // Par défaut on conserve le plus ancien (souvent celui qui a l'historique).
        var tries = new[] { premier, second }.Where(t => t is not null).OrderBy(t => t!.CreeLe).ToList();
        if (tries.Count > 0) Conserve.Choisir(tries[0]);
        if (tries.Count > 1) Absorbe.Choisir(tries[1]);
    }

    private static void Decrire(TiersLigne? t, TextBlock cible)
        => cible.Text = t is null ? "" :
            $"{t.RaisonSociale} — {t.Adresse1} {t.CodePostal} {t.Ville} ({t.PaysCode})" +
            (t.Siren is null ? "" : $" — SIREN {t.Siren}") + $" — {t.Roles} — créé le {t.CreeLeLocal:dd/MM/yyyy}";

    private void Inverser_Click(object sender, RoutedEventArgs e)
    {
        var a = Conserve.TiersChoisi;
        var b = Absorbe.TiersChoisi;
        Conserve.Choisir(b);
        Absorbe.Choisir(a);
    }

    private async void Fusionner_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        if (Conserve.TiersChoisi is not { } c || Absorbe.TiersChoisi is not { } a) { Dialogues.Erreur("Choisissez les deux tiers."); return; }
        if (c.Id == a.Id) { Dialogues.Erreur("Choisissez deux tiers différents."); return; }
        // Fusion avec une fiche bloquée : la fiche gardée devient bloquée (décision du 16/12/2026), on prévient avant.
        var bloquees = new[] { c, a }.Where(t => t.Bloque).Select(t => t.Code).ToList();
        if (!Dialogues.Confirmer(AvertissementBloquees(bloquees, c.Code) +
                                 $"Fusionner {a.Code} ({a.RaisonSociale}) dans {c.Code} ({c.RaisonSociale}) ?\n\n" +
                                 $"Tout ce qui concerne {a.Code} sera rattaché à {c.Code}, et {a.Code} sera désactivé.", "Confirmer la fusion")) return;
        await Dialogues.EssayerAsync(async () =>
        {
            var bilan = await _ctx.Tiers.FusionnerAsync(c.Id, a.Id);
            var detail = bilan.Count == 0 ? "Aucun élément à rattacher." : string.Join("\n", bilan.Select(b => $"  • {b.Table} : {b.Lignes}"));
            Dialogues.Info($"Fusion faite : {a.Code} est absorbé dans {c.Code}.\n\nÉléments rattachés :\n{detail}");
            DialogResult = true;
        });
    }

    /// <summary>« Attention : fusion avec une fiche bloquée » en tête de la confirmation (rien si aucune ne l'est).</summary>
    internal static string AvertissementBloquees(IReadOnlyCollection<string> bloquees, string garde)
        => bloquees.Count == 0 ? ""
           : $"⚠ ATTENTION : fusion avec une fiche bloquée ({string.Join(", ", bloquees)}).\n" +
             $"La fiche gardée {garde} sera bloquée : elle ne pourra plus être prise dans une nouvelle commande tant que la Compta ou le Secrétariat ne l'aura pas débloquée.\n\n";
}
