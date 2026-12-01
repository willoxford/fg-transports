using System.Windows;
using System.Windows.Controls;
using FgTransports.Client.Services;
using FgTransports.Domaine.Systeme;

namespace FgTransports.Client.Vues;

public partial class EditeurSysteme : UserControl
{
    private readonly Contexte? _ctx;

    private EditeurSysteme() { InitializeComponent(); }

    public EditeurSysteme(Contexte ctx) : this()
    {
        _ctx = ctx;
        VersionPoste.Text = Contexte.VersionLogiciel;
        Loaded += async (_, _) => await Dialogues.EssayerAsync(async () => VersionMinimale.Text = await ctx.Systeme.VersionMinimaleAsync());
    }

    private async void Enregistrer_Click(object sender, RoutedEventArgs e)
    {
        if (_ctx is null) return;
        if (!VersionLogiciel.EssayerLire(VersionMinimale.Text, out var v)) { Dialogues.Erreur("Version invalide (exemple : 1.2.0)."); return; }
        if (v > VersionLogiciel.Lire(Contexte.VersionLogiciel)
            && !Dialogues.Confirmer($"Ce poste est en version {Contexte.VersionLogiciel}, plus ancienne que {v}. Il sera refusé lui aussi. Continuer ?"))
            return;
        if (await Dialogues.EssayerAsync(() => _ctx.Systeme.DefinirVersionMinimaleAsync(v.ToString())))
            Notifications.Afficher($"Version minimale des postes : {v}.");
    }
}
