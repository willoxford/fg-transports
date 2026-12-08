using System.Security.Cryptography;
using System.Windows;
using FgTransports.Client.Services;
using FgTransports.Donnees;

namespace FgTransports.Client.Vues;

/// <summary>L'administrateur donne un nouveau mot de passe à un utilisateur (visible pendant la saisie).</summary>
public partial class FenetreMotDePasseAdmin : Window
{
    private readonly Contexte? _ctx;
    private readonly long _id;
    private readonly string _login = "";

    private FenetreMotDePasseAdmin() { InitializeComponent(); }

    public FenetreMotDePasseAdmin(Contexte ctx, long utilisateurId, string login) : this()
    {
        _ctx = ctx;
        _id = utilisateurId;
        _login = login;
        Titre.Text = $"Mot de passe de {login}";
        Loaded += (_, _) => Nouveau.Focus();
    }

    /// <summary>Mot de passe facile à lire et à dicter (pas de 0/O, 1/l…), par exemple « Camion-4827-Route ».</summary>
    public static string Generer()
    {
        string[] mots = ["Camion", "Route", "Quai", "Palette", "Semi", "Fret", "Trajet", "Remorque", "Tournee", "Depot", "Lille", "Bordeaux"];
        return $"{mots[RandomNumberGenerator.GetInt32(mots.Length)]}-{RandomNumberGenerator.GetInt32(1000, 9999)}-{mots[RandomNumberGenerator.GetInt32(mots.Length)]}";
    }

    private void Generer_Click(object sender, RoutedEventArgs e)
    {
        Nouveau.Text = Generer();
        Provisoire.IsChecked = true;
    }

    private void Nouveau_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        var n = Nouveau.Text.Length;
        Force.Text = n == 0 ? "" : n < 8 ? $"Trop court ({n} caractères)" : n < 12 ? "Correct" : "Solide";
        Force.Foreground = (System.Windows.Media.Brush)FindResource(n < 8 ? "Danger" : n < 12 ? "Alerte" : "Succes");
    }

    private async void Valider_Click(object sender, RoutedEventArgs e)
    {
        Erreur.Text = "";
        if (_ctx is null) return;
        if (Nouveau.Text.Length < 8) { Erreur.Text = "Le mot de passe doit faire au moins 8 caractères."; return; }
        try
        {
            await _ctx.Systeme.DefinirMotDePasseAsync(_id, Nouveau.Text, Provisoire.IsChecked == true);
            Notifications.Afficher($"Nouveau mot de passe enregistré pour {_login}.");
            DialogResult = true;
        }
        catch (ErreurMetier ex) { Erreur.Text = ex.Message; }
        catch (Exception ex) { Dialogues.Erreur(ex); }
    }
}
