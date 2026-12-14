using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace FgTransports.Client.Services;

/// <summary>
/// Lecture de caractères (OCR) fournie par Windows lui-même : tout se fait sur le PC, rien n'est envoyé sur internet.
/// Sert à lire le numéro de dossier écrit en haut d'une CMR scannée quand il n'y a pas de code-barres lisible.
/// </summary>
public static class LectureCaracteres
{
    public static async Task<string?> LireAsync(byte[] png)
    {
        try
        {
            var moteur = OcrEngine.TryCreateFromUserProfileLanguages() ?? OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("fr"));
            if (moteur is null) return null;
            using var flux = new InMemoryRandomAccessStream();
            using (var ecriture = new DataWriter(flux))
            {
                ecriture.WriteBytes(png);
                await ecriture.StoreAsync();
                ecriture.DetachStream();
            }
            flux.Seek(0);
            var decodeur = await BitmapDecoder.CreateAsync(flux);
            using var image = await decodeur.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
            return (await moteur.RecognizeAsync(image)).Text;
        }
        catch
        {
            return null; // pas de lecture de caractères sur ce PC : la page reste à ranger à la main
        }
    }
}
