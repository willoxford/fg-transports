using System.Windows;
using System.Windows.Input;
using FgTransports.Client.Services;
using FgTransports.Donnees;

namespace FgTransports.Client.Vues;

public partial class FenetreConnexion : Window
{
    private readonly ParametresConnexion _parametres;

    public Base? BaseConnectee { get; private set; }

    private FenetreConnexion() : this(new ParametresConnexion()) { }

    public FenetreConnexion(ParametresConnexion parametres)
    {
        _parametres = parametres;
        InitializeComponent();
        TexteServeur.Text = $"Serveur : {parametres.Hote}";
        TexteVersion.Text = $"Version {Contexte.VersionLogiciel} — {Environment.MachineName}";
        Login.Text = DernierUtilisateur.Lire() ?? Environment.UserName.ToUpperInvariant();
        Loaded += (_, _) =>
        {
            if (string.IsNullOrEmpty(Login.Text)) Login.Focus();
            else MotDePasse.Focus();
        };
    }

    private void MotDePasse_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; Connexion_Click(sender, e); }
    }

    private async void Connexion_Click(object sender, RoutedEventArgs e)
    {
        BandeauErreur.Visibility = Visibility.Collapsed;
        if (string.IsNullOrWhiteSpace(Login.Text) || MotDePasse.Password.Length == 0)
        {
            AfficherErreur("Saisissez votre identifiant et votre mot de passe.");
            return;
        }
        BoutonConnexion.IsEnabled = false;
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            var b = await Base.ConnecterAsync(_parametres, Login.Text.Trim(), MotDePasse.Password, Contexte.VersionLogiciel, Environment.MachineName);
            if (b.Session.DoitChangerMotDePasse)
            {
                Mouse.OverrideCursor = null;
                var changement = new FenetreMotDePasse(b, MotDePasse.Password) { Owner = this };
                if (changement.ShowDialog() != true)
                {
                    await b.DisposeAsync();
                    AfficherErreur("Vous devez choisir un nouveau mot de passe pour continuer.");
                    return;
                }
            }
            DernierUtilisateur.Retenir(Login.Text);
            BaseConnectee = b;
            DialogResult = true;
        }
        catch (ErreurMetier ex)
        {
            AfficherErreur(ex.Message);
            MotDePasse.Clear();
            MotDePasse.Focus();
        }
        catch (Exception ex)
        {
            AfficherErreur("Connexion impossible : " + ex.Message);
        }
        finally
        {
            Mouse.OverrideCursor = null;
            BoutonConnexion.IsEnabled = true;
        }
    }

    private void AfficherErreur(string message)
    {
        TexteErreur.Text = message;
        BandeauErreur.Visibility = Visibility.Visible;
    }
}
