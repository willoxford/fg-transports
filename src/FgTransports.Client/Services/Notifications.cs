using System.Windows;
using System.Windows.Threading;

namespace FgTransports.Client.Services;

/// <summary>Messages discrets dans la barre d'état : ils ne bloquent rien et disparaissent seuls.</summary>
public static class Notifications
{
    public static event Action<string, bool>? Message;

    private static readonly DispatcherTimer Effacement = new() { Interval = TimeSpan.FromSeconds(6) };

    static Notifications()
    {
        Effacement.Tick += (_, _) => { Effacement.Stop(); Message?.Invoke("", false); };
    }

    public static void Afficher(string texte, bool alerte = false)
    {
        Application.Current?.Dispatcher.Invoke(() =>
        {
            Message?.Invoke(texte, alerte);
            Effacement.Stop();
            Effacement.Start();
        });
    }
}
