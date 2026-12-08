namespace FgTransports.Client.Services;

/// <summary>Un écran qui a des modifications à enregistrer (fiche, liste de paramètres…). Sert à « Enregistrer » et « Tout enregistrer ».</summary>
public interface IEnregistrable
{
    bool ADesModifications { get; }
    Task<bool> EnregistrerAsync();
    string Nom { get; }
}
