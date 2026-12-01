using System.Windows;
using FgTransports.Client.Services;
using FgTransports.Donnees;

namespace FgTransports.Client.Vues;

public partial class FenetreMotDePasse : Window
{
    private readonly Base? _base;

    private FenetreMotDePasse() { InitializeComponent(); }

    public FenetreMotDePasse(Base b, string? motDePasseActuel = null)
    {
        _base = b;
        InitializeComponent();
        if (motDePasseActuel is not null)
        {
            Ancien.Password = motDePasseActuel;
            Explication.Text = "Votre mot de passe est provisoire. Choisissez votre mot de passe personnel (8 caractères au moins).";
            Loaded += (_, _) => Nouveau.Focus();
        }
        else Loaded += (_, _) => Ancien.Focus();
    }

    private async void Valider_Click(object sender, RoutedEventArgs e)
    {
        TexteErreur.Text = "";
        if (Nouveau.Password != Confirmation.Password) { TexteErreur.Text = "Les deux saisies du nouveau mot de passe sont différentes."; return; }
        if (Nouveau.Password.Length < 8) { TexteErreur.Text = "Le mot de passe doit faire au moins 8 caractères."; return; }
        if (Nouveau.Password == Ancien.Password) { TexteErreur.Text = "Choisissez un mot de passe différent de l'actuel."; return; }
        try
        {
            await _base!.ChangerMotDePasseAsync(Ancien.Password, Nouveau.Password);
            Notifications.Afficher("Mot de passe changé.");
            DialogResult = true;
        }
        catch (ErreurMetier ex) { TexteErreur.Text = ex.Message; }
        catch (Exception ex) { Dialogues.Erreur(ex); }
    }
}
