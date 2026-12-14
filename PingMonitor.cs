using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;

namespace BureautiqueApp;

/// <summary>Latence mesurée : dernière valeur, moyenne, gigue (variations) et paquets perdus.</summary>
public sealed record PingStats(double? LastMs, double? AverageMs, double? JitterMs, double LossPercent, int Samples)
{
    public static readonly PingStats Empty = new(null, null, null, 0, 0);
}

/// <summary>
/// Mesure la latence en continu (1 ping par seconde, comme ping.exe) vers ta box et vers Internet.
/// Partagé par l'onglet Wi-Fi et l'overlay ; il ne tourne que si quelqu'un l'utilise.
/// </summary>
public static class PingMonitor
{
    private const int Window = 30;                  // statistiques sur les 30 dernières secondes
    public const string InternetHost = "1.1.1.1";   // serveur Cloudflare, très stable

    private static readonly object Lock = new();
    private static readonly Queue<double?> Internet = new();
    private static readonly Queue<double?> Box = new();
    private static int _users;
    private static CancellationTokenSource? _cts;
    private static string? _gateway;

    public static PingStats InternetStats => Compute(Internet);
    public static PingStats BoxStats => Compute(Box);

    /// <summary>Démarre (ou garde) la mesure ; à appeler une fois par utilisateur (page, overlay).</summary>
    public static void Acquire()
    {
        lock (Lock)
        {
            _users++;
            if (_cts != null) return;
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _ = Task.Run(() => Loop(token));
        }
    }

    public static void Release()
    {
        lock (Lock)
        {
            _users = Math.Max(0, _users - 1);
            if (_users > 0 || _cts == null) return;
            _cts.Cancel();
            _cts = null;
            Internet.Clear();
            Box.Clear();
        }
    }

    private static async Task Loop(CancellationToken token)
    {
        int tick = 0;
        while (!token.IsCancellationRequested)
        {
            if (tick++ % 10 == 0) _gateway = WifiService.GetActiveAdapter()?.Gateway; // la box peut changer
            var internet = PingOnce(InternetHost);
            var box = _gateway != null ? PingOnce(_gateway) : Task.FromResult<double?>(null);
            await Task.WhenAll(internet, box);
            lock (Lock)
            {
                Push(Internet, internet.Result);
                if (_gateway != null) Push(Box, box.Result);
            }
            try { await Task.Delay(1000, token); }
            catch (TaskCanceledException) { break; }
        }
    }

    private static void Push(Queue<double?> queue, double? value)
    {
        queue.Enqueue(value);
        while (queue.Count > Window) queue.Dequeue();
    }

    private static async Task<double?> PingOnce(string host)
    {
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(host, 1500);
            return reply.Status == IPStatus.Success ? Math.Max(0.5, reply.RoundtripTime) : null;
        }
        catch
        {
            return null;
        }
    }

    private static PingStats Compute(Queue<double?> queue)
    {
        lock (Lock)
        {
            if (queue.Count == 0) return PingStats.Empty;
            var all = queue.ToArray();
            var ok = all.Where(v => v.HasValue).Select(v => v!.Value).ToArray();
            double loss = 100.0 * (all.Length - ok.Length) / all.Length;
            if (ok.Length == 0) return new PingStats(null, null, null, loss, all.Length);
            double jitter = 0;
            for (int i = 1; i < ok.Length; i++) jitter += Math.Abs(ok[i] - ok[i - 1]);
            jitter = ok.Length > 1 ? jitter / (ok.Length - 1) : 0;
            return new PingStats(all[^1], ok.Average(), jitter, loss, all.Length);
        }
    }
}
