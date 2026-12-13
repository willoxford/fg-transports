using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace FgTransports.Client.Services;

/// <summary>Zone de travail (sans la barre des tâches) de l'écran où se trouve une fenêtre — y compris un second écran.</summary>
public static class ZoneEcran
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Gauche, Haut, Droite, Bas; }

    [StructLayout(LayoutKind.Sequential)]
    private struct InfoEcran { public int Taille; public Rect Ecran; public Rect Travail; public uint Options; }

    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint options);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr ecran, ref InfoEcran info);

    private const uint EcranLePlusProche = 2;

    /// <summary>Zone de travail en unités WPF ; à défaut, celle de l'écran principal.</summary>
    public static System.Windows.Rect De(Window w)
    {
        try
        {
            var hwnd = new WindowInteropHelper(w).Handle;
            if (hwnd == IntPtr.Zero) return SystemParameters.WorkArea;
            var info = new InfoEcran { Taille = Marshal.SizeOf<InfoEcran>() };
            if (!GetMonitorInfo(MonitorFromWindow(hwnd, EcranLePlusProche), ref info)) return SystemParameters.WorkArea;
            var vers = PresentationSource.FromVisual(w)?.CompositionTarget?.TransformFromDevice ?? System.Windows.Media.Matrix.Identity;
            var a = vers.Transform(new Point(info.Travail.Gauche, info.Travail.Haut));
            var b = vers.Transform(new Point(info.Travail.Droite, info.Travail.Bas));
            return new System.Windows.Rect(a, b);
        }
        catch { return SystemParameters.WorkArea; }
    }
}
