using System.Text.Json;
using FgTransports.Sauvegarde;

var dossier = AppContext.BaseDirectory;
var cheminConfig = Path.Combine(dossier, "fgsauvegarde.json");
if (!File.Exists(cheminConfig))
{
    Console.Error.WriteLine($"Fichier de configuration absent : {cheminConfig}. Il est créé par « FgOutils installer ».");
    return 1;
}
var config = JsonSerializer.Deserialize<ConfigurationService>(File.ReadAllText(cheminConfig))
             ?? throw new InvalidDataException("fgsauvegarde.json illisible");

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(o => o.ServiceName = "FgTransportsSauvegarde");
builder.Services.AddSystemd();
builder.Services.AddSingleton(config);
builder.Services.AddSingleton<MoteurSauvegarde>();
builder.Services.AddHostedService<ServiceSauvegarde>();
builder.Build().Run();
return 0;
