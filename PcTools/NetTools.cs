using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace BureautiqueApp.PcTools;

/// <summary>Résumé d'un test de ping.</summary>
public sealed record PingSummary(double? Last, double? Average, double? Min, double? Max, double? Jitter, double LossPercent, int Count);

/// <summary>
/// Test de stabilité : un ping toutes les 500 ms vers un serveur, on garde les 2 dernières minutes.
/// Jitter = écart moyen entre deux pings successifs (ce qui fait « sauter » les jeux en ligne).
/// </summary>
public sealed class PingSession
{
    public const int Capacity = 240;
    private readonly List<double?> _samples = new();   // null = paquet perdu
    private CancellationTokenSource? _cts;

    public string Host { get; private set; } = "";
    public bool Running => _cts != null;

    /// <summary>Levé (hors du fil de l'interface) après chaque ping.</summary>
    public event Action? Updated;

    public double?[] Samples { get { lock (_samples) return _samples.ToArray(); } }

    public void Start(string host)
    {
        Stop();
        Host = host;
        lock (_samples) _samples.Clear();
        var cts = new CancellationTokenSource();
        _cts = cts;
        _ = Task.Run(() => Loop(host, cts.Token));
    }

    public void Stop()
    {
        _cts?.Cancel();
        _cts = null;
    }

    private async Task Loop(string host, CancellationToken token)
    {
        using var ping = new Ping();
        var clock = Stopwatch.StartNew();
        while (!token.IsCancellationRequested)
        {
            long start = clock.ElapsedMilliseconds;
            double? ms = null;
            try
            {
                var reply = await ping.SendPingAsync(host, 1000);
                if (reply.Status == IPStatus.Success) ms = reply.RoundtripTime;
            }
            catch { /* hôte introuvable ou pas de réseau : compté comme perdu */ }
            lock (_samples)
            {
                _samples.Add(ms);
                if (_samples.Count > Capacity) _samples.RemoveAt(0);
            }
            Updated?.Invoke();
            int wait = (int)Math.Max(0, 500 - (clock.ElapsedMilliseconds - start));
            try { await Task.Delay(wait, token); } catch (TaskCanceledException) { break; }
        }
    }

    public PingSummary Summary()
    {
        var all = Samples;
        if (all.Length == 0) return new(null, null, null, null, null, 0, 0);
        var ok = all.Where(s => s != null).Select(s => s!.Value).ToArray();
        double loss = 100.0 * (all.Length - ok.Length) / all.Length;
        if (ok.Length == 0) return new(null, null, null, null, null, loss, all.Length);
        double jitter = 0;
        for (int i = 1; i < ok.Length; i++) jitter += Math.Abs(ok[i] - ok[i - 1]);
        jitter = ok.Length > 1 ? jitter / (ok.Length - 1) : 0;
        return new(all[^1], ok.Average(), ok.Min(), ok.Max(), jitter, loss, all.Length);
    }

    /// <summary>Phrase simple pour juger la connexion pour le jeu.</summary>
    public static string Verdict(PingSummary s)
    {
        if (s.Count < 6) return "Mesure en cours…";
        if (s.Average == null) return "Aucune réponse : serveur injoignable ou pas d'Internet.";
        if (s.LossPercent >= 2) return "Des paquets se perdent : tu auras des téléportations / rollbacks en jeu.";
        if (s.Jitter >= 15) return "Ping instable (jitter élevé) : sensations de lag par moments.";
        if (s.Average >= 80) return "Stable mais ping élevé : correct, pas idéal pour les FPS compétitifs.";
        if (s.Average >= 40) return "Bonne connexion pour jouer.";
        return "Excellente connexion pour jouer.";
    }

    /// <summary>Passerelle (la box) de la connexion active.</summary>
    public static string? Gateway() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().GatewayAddresses)
            .Select(g => g.Address)
            .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any))?.ToString();
}

public sealed record DnsProvider(string Name, string Primary, string Secondary, string Note);

/// <summary>DNS : serveurs connus, test de rapidité (vraies requêtes DNS), changement en un clic.</summary>
public static class DnsTools
{
    public static readonly DnsProvider[] Providers =
    {
        new("Cloudflare", "1.1.1.1", "1.0.0.1", "Souvent le plus rapide, respecte la vie privée"),
        new("Google", "8.8.8.8", "8.8.4.4", "Très fiable partout"),
        new("Quad9", "9.9.9.9", "149.112.112.112", "Bloque les sites malveillants connus"),
        new("AdGuard", "94.140.14.14", "94.140.15.15", "Bloque aussi les publicités et traqueurs"),
    };

    private static readonly string[] TestDomains = { "google.com", "youtube.com", "discord.com", "steampowered.com", "twitch.tv", "riotgames.com" };

    /// <summary>Serveurs DNS utilisés en ce moment par la connexion active.</summary>
    public static string[] Current() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback
                        && n.GetIPProperties().GatewayAddresses.Count > 0)
            .SelectMany(n => n.GetIPProperties().DnsAddresses)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork)
            .Select(a => a.ToString()).Distinct().ToArray();

    /// <summary>Temps de réponse médian (ms) du serveur sur quelques domaines connus, ou null s'il ne répond pas.</summary>
    public static async Task<double?> MeasureAsync(string server)
    {
        var times = new List<double>();
        foreach (var domain in TestDomains)
        {
            var t = await QueryAsync(server, domain);
            if (t != null) times.Add(t.Value);
        }
        if (times.Count == 0) return null;
        times.Sort();
        return times[times.Count / 2];
    }

    private static async Task<double?> QueryAsync(string server, string domain)
    {
        try
        {
            using var udp = new UdpClient();
            udp.Connect(IPAddress.Parse(server), 53);
            var packet = BuildQuery(domain, (ushort)Random.Shared.Next(1, 65535));
            var clock = Stopwatch.StartNew();
            await udp.SendAsync(packet, packet.Length);
            var receive = udp.ReceiveAsync();
            if (await Task.WhenAny(receive, Task.Delay(1500)) != receive) return null;
            return clock.Elapsed.TotalMilliseconds;
        }
        catch { return null; }
    }

    /// <summary>Requête DNS minimale : « quelle est l'adresse (A) de ce domaine ? ».</summary>
    internal static byte[] BuildQuery(string domain, ushort id)
    {
        var bytes = new List<byte> { (byte)(id >> 8), (byte)id, 0x01, 0x00, 0, 1, 0, 0, 0, 0, 0, 0 };
        foreach (var label in domain.Split('.'))
        {
            bytes.Add((byte)label.Length);
            bytes.AddRange(System.Text.Encoding.ASCII.GetBytes(label));
        }
        bytes.AddRange(new byte[] { 0, 0, 1, 0, 1 });
        return bytes.ToArray();
    }

    /// <summary>
    /// Change le DNS de toutes les connexions actives (null = automatique, celui de la box).
    /// Windows demande une autorisation administrateur. Renvoie vrai si c'est fait.
    /// </summary>
    public static async Task<bool> ApplyAsync(DnsProvider? provider)
    {
        string set = provider == null
            ? "Set-DnsClientServerAddress -InterfaceIndex $_.ifIndex -ResetServerAddresses"
            : $"Set-DnsClientServerAddress -InterfaceIndex $_.ifIndex -ServerAddresses ('{provider.Primary}','{provider.Secondary}')";
        string script = $"Get-NetAdapter | Where-Object {{ $_.Status -eq 'Up' }} | ForEach-Object {{ {set} }}; Clear-DnsClientCache";
        try
        {
            var psi = new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -Command \"{script}\"")
            {
                UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
            };
            using var process = Process.Start(psi);
            if (process == null) return false;
            await process.WaitForExitAsync();
            return process.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception) { return false; }   // autorisation refusée
    }
}
