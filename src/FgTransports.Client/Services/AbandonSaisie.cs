using System.Windows;

namespace FgTransports.Client.Services;

/// <summary>
/// Fenêtre de saisie fermée par « Annuler » ou Échap : si quelque chose a été saisi depuis l'ouverture,
/// on demande « Abandonner la saisie ? » au lieu de tout perdre sans prévenir. Rien n'est demandé si rien n'a changé.
/// </summary>
public sealed class AbandonSaisie
{
    private readonly Func<string> _etat;
    private string? _initial;

    /// <param name="etat">Résumé texte de ce qui est saisi (comparé à celui de l'ouverture).</param>
    public AbandonSaisie(Window fenetre, Func<string> etat)
    {
        _etat = etat;
        fenetre.Closing += (_, e) =>
        {
            if (fenetre.DialogResult == true || _initial is null || Dialogues.JournalAutomatique is not null) return;
            if (_etat() != _initial && !Dialogues.Confirmer("Abandonner la saisie ?\n\nCe que vous avez saisi dans cette fenêtre ne sera pas enregistré.", "Abandonner"))
                e.Cancel = true;
        };
    }

    /// <summary>Mémorise l'état de départ (à appeler une fois la fenêtre remplie).</summary>
    public void Memoriser() => _initial = _etat();
}
