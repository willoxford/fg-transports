namespace FgTransports.Domaine.Systeme;

/// <summary>Numéro de version « 1.2.3 ». Sert à refuser un poste qui n'est pas à jour.</summary>
public readonly record struct VersionLogiciel(int Majeure, int Mineure, int Correctif) : IComparable<VersionLogiciel>
{
    public static VersionLogiciel Lire(string texte)
    {
        if (!EssayerLire(texte, out var v)) throw new FormatException($"Version invalide : « {texte} ».");
        return v;
    }

    public static bool EssayerLire(string? texte, out VersionLogiciel version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(texte)) return false;
        var parties = texte.Trim().Split('.');
        if (parties.Length is < 1 or > 4) return false;
        var n = new int[3];
        for (var i = 0; i < Math.Min(3, parties.Length); i++)
            if (!int.TryParse(parties[i], out n[i]) || n[i] < 0) return false;
        version = new VersionLogiciel(n[0], n[1], n[2]);
        return true;
    }

    public int CompareTo(VersionLogiciel autre)
        => (Majeure, Mineure, Correctif).CompareTo((autre.Majeure, autre.Mineure, autre.Correctif));

    public static bool operator <(VersionLogiciel a, VersionLogiciel b) => a.CompareTo(b) < 0;
    public static bool operator >(VersionLogiciel a, VersionLogiciel b) => a.CompareTo(b) > 0;
    public static bool operator <=(VersionLogiciel a, VersionLogiciel b) => a.CompareTo(b) <= 0;
    public static bool operator >=(VersionLogiciel a, VersionLogiciel b) => a.CompareTo(b) >= 0;

    public override string ToString() => $"{Majeure}.{Mineure}.{Correctif}";
}
