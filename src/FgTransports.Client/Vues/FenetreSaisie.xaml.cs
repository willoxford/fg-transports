using System.Windows;

namespace FgTransports.Client.Vues;

/// <summary>Petite fenêtre qui demande un texte.</summary>
public partial class FenetreSaisie : Window
{
    private FenetreSaisie() { InitializeComponent(); }

    public FenetreSaisie(string titre, string question, string valeur = "") : this()
    {
        Title = titre;
        Question.Text = question;
        Reponse.Text = valeur;
        Loaded += (_, _) => { Reponse.Focus(); Reponse.SelectAll(); };
    }

    public string Valeur => Reponse.Text;

    private void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    public static string? Demander(Window? proprietaire, string titre, string question, string valeur = "")
    {
        var f = new FenetreSaisie(titre, question, valeur) { Owner = proprietaire };
        return f.ShowDialog() == true ? f.Valeur : null;
    }
}
