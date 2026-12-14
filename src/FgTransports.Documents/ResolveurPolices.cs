using System.Reflection;
using PdfSharp.Fonts;

namespace FgTransports.Documents;

/// <summary>Polices intégrées au logiciel (Liberation, métriquement identiques à Arial et Courier New).</summary>
internal sealed class ResolveurPolices : IFontResolver
{
    private static readonly Lazy<ResolveurPolices> Instance = new(() => new ResolveurPolices());

    public static void Installer()
    {
        if (GlobalFontSettings.FontResolver is ResolveurPolices) return;
        lock (Instance)
        {
            if (GlobalFontSettings.FontResolver is null) GlobalFontSettings.FontResolver = Instance.Value;
        }
    }

    public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic)
    {
        var mono = familyName.Contains("Mono", StringComparison.OrdinalIgnoreCase) || familyName.Contains("Courier", StringComparison.OrdinalIgnoreCase);
        var nom = mono ? (bold ? "LiberationMono-Bold" : "LiberationMono-Regular")
            : (bold, italic) switch
            {
                (true, true) => "LiberationSans-BoldItalic",
                (true, false) => "LiberationSans-Bold",
                (false, true) => "LiberationSans-Italic",
                _ => "LiberationSans-Regular",
            };
        return new FontResolverInfo(nom);
    }

    public byte[]? GetFont(string faceName)
    {
        var asm = Assembly.GetExecutingAssembly();
        using var s = asm.GetManifestResourceStream($"FgTransports.Documents.Polices.{faceName}.ttf");
        if (s is null) return null;
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }
}

/// <summary>Installe les polices du logiciel avant tout dessin PDFsharp fait hors des gabarits (outils, tests).</summary>
public static class Polices
{
    public static void Installer() => ResolveurPolices.Installer();
}
