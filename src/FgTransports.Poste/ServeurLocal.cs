using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Npgsql;

namespace FgTransports.Poste;

/// <summary>
/// La base de données privée du PC de test : un PostgreSQL fourni avec le logiciel, qui tourne avec les droits
/// de l'utilisateur (pas de service Windows, pas de droits d'administrateur), et n'écoute que le PC lui-même.
/// </summary>
public sealed class ServeurLocal(InstallationLocale inst, Func<ProcessStartInfo, ProcessStartInfo>? adaptation = null)
{
    /// <summary>Permet aux tests sous Linux (exécutés en « root ») de lancer PostgreSQL avec un autre compte.</summary>
    private readonly Func<ProcessStartInfo, ProcessStartInfo> _adapter = adaptation ?? (p => p);

    private string Exe(string nom) => Path.Combine(inst.DossierBinPostgres, OperatingSystem.IsWindows() ? nom + ".exe" : nom);

    public async Task<(int Code, string Sortie)> ExecuterAsync(string programme, IEnumerable<string> args, string? motDePasse = null,
        CancellationToken ct = default, bool attendreSortie = true)
    {
        var psi = new ProcessStartInfo(Exe(programme))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = attendreSortie,
            RedirectStandardError = attendreSortie,
            StandardOutputEncoding = attendreSortie ? Encoding.UTF8 : null,
            StandardErrorEncoding = attendreSortie ? Encoding.UTF8 : null,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        if (motDePasse is not null) psi.Environment["PGPASSWORD"] = motDePasse;
        psi.Environment["PGCLIENTENCODING"] = "UTF8";
        psi = _adapter(psi);
        using var p = Process.Start(psi) ?? throw new InvalidOperationException($"Impossible de lancer {programme}");
        if (!attendreSortie)
        {
            await p.WaitForExitAsync(ct);
            return (p.ExitCode, "");
        }
        var o = p.StandardOutput.ReadToEndAsync(ct);
        var e = p.StandardError.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        var sortie = (await o + Environment.NewLine + await e).Trim();
        inst.Noter($"{programme} {string.Join(' ', args.Where(x => !x.Contains("pwfile")))} → {p.ExitCode} {Tronquer(sortie)}");
        return (p.ExitCode, sortie);
    }

    private static string Tronquer(string s) => s.Length > 400 ? s[..400] + "…" : s;

    /// <summary>Un port TCP libre sur le PC (en partant de 55432).</summary>
    public static int TrouverPortLibre(int depart = 55432)
    {
        for (var port = depart; port < depart + 200; port++)
        {
            try
            {
                using var l = new TcpListener(IPAddress.Loopback, port);
                l.Start();
                l.Stop();
                return port;
            }
            catch (SocketException) { }
        }
        throw new InvalidOperationException("Aucun port libre trouvé pour la base de test.");
    }

    /// <summary>Crée la base vide (une seule fois, à l'installation).</summary>
    public async Task InitialiserAsync(int port, string motDePasseAdmin, CancellationToken ct = default)
    {
        Directory.CreateDirectory(inst.DossierJournaux);
        var fichierMdp = Path.Combine(inst.DossierJournaux, "initdb.pwfile");
        await File.WriteAllTextAsync(fichierMdp, motDePasseAdmin, ct);
        try
        {
            var locale = OperatingSystem.IsWindows() ? "French_France.1252" : "C.UTF-8";
            var (code, sortie) = await ExecuterAsync("initdb",
                ["-D", inst.DossierDonnees, "-U", "postgres", "--pwfile=" + fichierMdp, "-A", "scram-sha-256", "-E", "UTF8",
                 "--locale=" + locale, "--lc-messages=C"], ct: ct);
            if (code != 0) throw new InvalidOperationException("La création de la base a échoué : " + sortie);
        }
        finally { File.Delete(fichierMdp); }

        // Réglages : la base n'écoute que le PC lui-même.
        var conf = Path.Combine(inst.DossierDonnees, "postgresql.conf");
        await File.AppendAllTextAsync(conf, $"""

            # --- FG Transports (installation de test locale) ---
            listen_addresses = 'localhost'
            unix_socket_directories = ''
            port = {port}
            max_connections = 60
            shared_buffers = 128MB
            logging_collector = off
            log_min_messages = warning
            """ + Environment.NewLine, ct);
    }

    public async Task<bool> EstDemarreAsync(CancellationToken ct = default)
    {
        if (!Directory.Exists(inst.DossierDonnees)) return false;
        var (code, _) = await ExecuterAsync("pg_ctl", ["status", "-D", inst.DossierDonnees], ct: ct);
        return code == 0;
    }

    public async Task DemarrerAsync(CancellationToken ct = default)
    {
        if (await EstDemarreAsync(ct)) return;
        Directory.CreateDirectory(inst.DossierJournaux);
        // pg_ctl lance PostgreSQL en arrière-plan ; on ne lit pas sa sortie (elle resterait ouverte).
        var (code, _) = await ExecuterAsync("pg_ctl", ["start", "-D", inst.DossierDonnees, "-l", inst.JournalPostgres, "-w", "-t", "90"],
            ct: ct, attendreSortie: false);
        if (code != 0 && !await EstDemarreAsync(ct))
        {
            var fin = File.Exists(inst.JournalPostgres) ? string.Join(Environment.NewLine, (await File.ReadAllLinesAsync(inst.JournalPostgres, ct)).TakeLast(8)) : "";
            throw new InvalidOperationException("La base de test n'a pas pu démarrer.\n" + fin);
        }
    }

    public async Task ArreterAsync(CancellationToken ct = default)
    {
        if (!await EstDemarreAsync(ct)) return;
        await ExecuterAsync("pg_ctl", ["stop", "-D", inst.DossierDonnees, "-m", "fast", "-w", "-t", "60"], ct: ct);
    }

    public string ChaineAdmin(EtatInstallation e, string baseNom = InstallationLocale.NomBase) => new NpgsqlConnectionStringBuilder
    {
        Host = "localhost",
        Port = e.Port,
        Username = "postgres",
        Password = e.MotDePasseAdmin,
        Database = baseNom,
        Pooling = false,
        IncludeErrorDetail = true,
        Timeout = 15,
        CommandTimeout = 0,
    }.ConnectionString;

    public static string Port(int p) => p.ToString(CultureInfo.InvariantCulture);
}
