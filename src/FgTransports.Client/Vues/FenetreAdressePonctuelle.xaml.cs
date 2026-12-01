using System.Windows;
using FgTransports.Domaine.Tiers;

namespace FgTransports.Client.Vues;

/// <summary>Saisie d'une adresse ponctuelle (« * » puis Entrée dans un champ expéditeur ou destinataire).</summary>
public partial class FenetreAdressePonctuelle : Window
{
    public AdressePonctuelle? Adresse { get; private set; }

    private FenetreAdressePonctuelle() { InitializeComponent(); }

    public FenetreAdressePonctuelle(AdressePonctuelle? existante) : this()
    {
        if (existante is not null)
        {
            Nom.Text = existante.Nom; Adresse1.Text = existante.Adresse1; Adresse2.Text = existante.Adresse2;
            CodePostal.Text = existante.CodePostal; Ville.Text = existante.Ville; Pays.Text = existante.PaysCode;
            Telephone.Text = existante.Telephone; Contact.Text = existante.Contact;
        }
        Loaded += (_, _) => Nom.Focus();
    }

    private void Valider_Click(object sender, RoutedEventArgs e)
    {
        var a = new AdressePonctuelle(Nom.Text.Trim(), Vide(Adresse1.Text), Vide(Adresse2.Text), null, CodePostal.Text.Trim(),
            Ville.Text.Trim(), string.IsNullOrWhiteSpace(Pays.Text) ? "FR" : Pays.Text.Trim(), Vide(Telephone.Text), Vide(Contact.Text));
        var manquants = a.ChampsManquants();
        if (manquants.Count > 0) { Erreur.Text = "À compléter : " + string.Join(", ", manquants) + "."; return; }
        Adresse = a;
        DialogResult = true;
    }

    private static string? Vide(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
