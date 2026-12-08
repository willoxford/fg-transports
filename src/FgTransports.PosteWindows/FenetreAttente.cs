using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FgTransports.PosteWindows;

/// <summary>Petite fenêtre « patientez » sans bouton.</summary>
public sealed class FenetreAttente : Window
{
    public FenetreAttente(string message)
    {
        Title = "FG Transports";
        Width = 380; Height = 110; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen; Topmost = true;
        Background = new SolidColorBrush(Color.FromRgb(0x17, 0x40, 0x73));
        var p = new StackPanel { Margin = new Thickness(20), VerticalAlignment = VerticalAlignment.Center };
        p.Children.Add(new TextBlock { Text = "FG Transports", Foreground = Brushes.White, FontSize = 20, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Segoe UI") });
        p.Children.Add(new TextBlock { Text = message, Foreground = Brushes.Gainsboro, Margin = new Thickness(0, 6, 0, 0), FontFamily = new FontFamily("Segoe UI") });
        p.Children.Add(new ProgressBar { IsIndeterminate = true, Height = 4, Margin = new Thickness(0, 10, 0, 0) });
        Content = p;
    }
}
