namespace FgTransports.Domaine.Ecrans;

/// <summary>
/// Retour de debug n°16 (16/12/2026) : dans un champ de nombre, le point vaut la virgule (« 0.40 » = « 0,40 »).
/// Le point tapé est remplacé par la virgule à la frappe ; l'utilisateur n'a rien à changer à ses habitudes.
/// </summary>
public static class SaisieNombre
{
    /// <summary>Vrai pour un type à virgule (décimal, réel), nullable ou non. Les entiers ne prennent ni point ni virgule.</summary>
    public static bool EstAVirgule(Type? type)
    {
        if (type is null) return false;
        var t = Nullable.GetUnderlyingType(type) ?? type;
        return t == typeof(decimal) || t == typeof(double) || t == typeof(float);
    }

    /// <summary>Texte tapé dans un champ à virgule : le point (clavier ou pavé numérique) devient une virgule.</summary>
    public static string Normaliser(string tape) => tape.Replace('.', ',');
}
