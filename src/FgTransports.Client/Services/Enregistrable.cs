namespace FgTransports.Client.Services;

/// <summary>Un écran qui a des modifications à enregistrer (fiche, liste de paramètres…). Sert à « Enregistrer » et « Tout enregistrer ».</summary>
public interface IEnregistrable
{
    bool ADesModifications { get; }
    Task<bool> EnregistrerAsync();
    string Nom { get; }
}

/// <summary>
/// Regarde si une saisie est en cours dans une fenêtre (cellule de tableau ouverte, case de texte pas encore validée)
/// <b>sans rien valider</b>. À utiliser pour tout ce qui tourne tout seul (indicateur « modifications non
/// enregistrées », proposition de prix…) : valider la saisie à la place de l'utilisateur fermait sous ses doigts
/// la cellule ou le menu déroulant qu'il était en train d'utiliser.
/// </summary>
public static class SaisieEnCours
{
    public static bool Dans(System.Windows.Window fenetre, params System.Windows.Controls.DataGrid[] grilles)
    {
        foreach (var g in grilles)
            if (g.Items is System.ComponentModel.IEditableCollectionView v && (v.IsEditingItem || v.IsAddingNew)) return true;
        return fenetre.IsKeyboardFocusWithin
               && System.Windows.Input.Keyboard.FocusedElement is System.Windows.Controls.TextBox tb
               && tb.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.IsDirty == true;
    }

    /// <summary>Vrai si une cellule d'un des tableaux est ouverte en saisie.</summary>
    public static bool DansTableau(params System.Windows.Controls.DataGrid[] grilles) =>
        grilles.Any(g => g.Items is System.ComponentModel.IEditableCollectionView v && (v.IsEditingItem || v.IsAddingNew));
}
