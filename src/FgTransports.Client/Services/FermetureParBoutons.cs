using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace FgTransports.Client.Services;

/// <summary>
/// Fenêtres de saisie (dossier, groupage, tiers…) : on ne les ferme que par leurs boutons
/// « Enregistrer » ou « Annuler ». La croix de la barre de titre n'apparaît plus (décision de Ludovic du 14/12/2026 :
/// les boutons réduire / agrandir disparaissent avec elle), et Alt+F4 ou « Fermer la fenêtre » depuis la barre des
/// tâches sont ignorés. On agrandit encore par un double-clic sur la barre de titre.
/// La fermeture demandée par le programme (bouton, fermeture du logiciel) reste possible.
/// </summary>
public static class FermetureParBoutons
{
    private const int WmSysCommand = 0x0112;
    private const int WmSize = 0x0005;
    private const int WmInitMenuPopup = 0x0117;
    private const int ScClose = 0xF060;
    private const uint MfByCommand = 0x0;
    private const uint MfGrayed = 0x1;

    [DllImport("user32.dll")] private static extern IntPtr GetSystemMenu(IntPtr hwnd, bool revert);
    [DllImport("user32.dll")] private static extern bool EnableMenuItem(IntPtr menu, uint item, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr valeur);
    private const int GwlStyle = -16;
    private const long WsSysMenu = 0x00080000;

    public static readonly DependencyProperty ActiveProperty = DependencyProperty.RegisterAttached(
        "Active", typeof(bool), typeof(FermetureParBoutons), new PropertyMetadata(false, Change));

    public static bool GetActive(DependencyObject o) => (bool)o.GetValue(ActiveProperty);
    public static void SetActive(DependencyObject o, bool v) => o.SetValue(ActiveProperty, v);

    private static void Change(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Window w || !(bool)e.NewValue) return;
        if (new WindowInteropHelper(w).Handle != IntPtr.Zero) Brancher(w);
        else w.SourceInitialized += (_, _) => Brancher(w);
    }

    private static void Brancher(Window w)
    {
        var hwnd = new WindowInteropHelper(w).Handle;
        if (hwnd == IntPtr.Zero) return;
        Griser(hwnd);
        // Sans menu système, Windows ne dessine plus la croix (ni réduire / agrandir).
        var style = GetWindowLongPtr(hwnd, GwlStyle).ToInt64();
        SetWindowLongPtr(hwnd, GwlStyle, new IntPtr(style & ~WsSysMenu));
        HwndSource.FromHwnd(hwnd)?.AddHook((IntPtr h, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
        {
            if (msg == WmSysCommand && (wParam.ToInt64() & 0xFFF0) == ScClose)
                handled = true;                       // croix, Alt+F4, barre des tâches : ignorés
            else if (msg is WmSize or WmInitMenuPopup)
                Griser(h);                            // Windows peut réactiver la croix : on la regrise
            return IntPtr.Zero;
        });
    }

    private static void Griser(IntPtr hwnd)
    {
        var menu = GetSystemMenu(hwnd, false);
        if (menu != IntPtr.Zero) EnableMenuItem(menu, ScClose, MfByCommand | MfGrayed);
    }
}
