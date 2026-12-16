using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using FgTransports.Domaine.Ecrans;

namespace FgTransports.Client.Controles;

/// <summary>
/// Retour de debug n°16 : dans toute case liée à un nombre à virgule (poids, métrage, prix, quantité de marchandise…),
/// le point tapé s'écrit virgule. Branché une fois pour toutes les fenêtres du logiciel.
/// </summary>
public static class SaisieDecimale
{
    public static void Brancher()
        => EventManager.RegisterClassHandler(typeof(TextBox), UIElement.PreviewTextInputEvent, new TextCompositionEventHandler(Frappe));

    private static void Frappe(object sender, TextCompositionEventArgs e)
    {
        if (sender is not TextBox { IsReadOnly: false } case_ || !e.Text.Contains('.') || !EstAVirgule(case_)) return;
        e.Handled = true;
        var texte = SaisieNombre.Normaliser(e.Text);
        case_.SelectedText = texte;
        case_.CaretIndex = case_.SelectionStart + case_.SelectionLength;
        case_.SelectionLength = 0;
    }

    private static bool EstAVirgule(TextBox t)
    {
        if (BindingOperations.GetBindingExpression(t, TextBox.TextProperty) is not { ResolvedSource: { } source } liaison) return false;
        // Listes de paramètres : la ligne est une ligne de table, la colonne donne son type (chemin « [nom] »).
        if (source is System.Data.DataRowView ligne)
        {
            var colonne = liaison.ParentBinding.Path?.Path.Trim('[', ']');
            return colonne is not null && ligne.Row.Table.Columns.Contains(colonne) && SaisieNombre.EstAVirgule(ligne.Row.Table.Columns[colonne]!.DataType);
        }
        return liaison.ResolvedSourcePropertyName is { } nom && SaisieNombre.EstAVirgule(source.GetType().GetProperty(nom)?.PropertyType);
    }
}
