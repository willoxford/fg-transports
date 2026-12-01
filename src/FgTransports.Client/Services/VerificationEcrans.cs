using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace FgTransports.Client.Services;

/// <summary>
/// Construit chaque fenêtre et chaque écran du logiciel sans se connecter à la base.
/// Lancé par l'intégration continue (FgTransports.Client.exe --verifier-ecrans) pour détecter une erreur de mise en page.
/// Chaque écran a pour cela un constructeur sans paramètre, réservé à cette vérification.
/// </summary>
public static class VerificationEcrans
{
    public static int Executer()
    {
        var erreurs = new List<string>();
        var types = typeof(VerificationEcrans).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && (typeof(Window).IsAssignableFrom(t) || typeof(UserControl).IsAssignableFrom(t)))
            .OrderBy(t => t.Name)
            .ToList();
        foreach (var t in types)
        {
            try
            {
                var o = Activator.CreateInstance(t, nonPublic: true);
                if (o is Window w) w.Close();
                Console.WriteLine($"OK      {t.Name}");
            }
            catch (Exception ex)
            {
                var e = ex.InnerException ?? ex;
                erreurs.Add($"{t.Name} : {e.GetType().Name} : {e.Message}");
                Console.WriteLine($"ÉCHEC   {t.Name} : {e.Message}");
            }
        }
        var rapport = Path.Combine(AppContext.BaseDirectory, "verification-ecrans.txt");
        File.WriteAllLines(rapport, types.Select(t => t.Name).Prepend($"{types.Count} écrans vérifiés, {erreurs.Count} erreur(s)").Concat(erreurs));
        return erreurs.Count == 0 ? 0 : 3;
    }
}
