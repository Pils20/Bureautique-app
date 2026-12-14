using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Session;

namespace BureautiqueApp;

/// <summary>Consommation réseau d'une appli ou d'une adresse (octets reçus / envoyés).</summary>
public sealed record NetUsage(string Key, string Label, long Down, long Up)
{
    public long Total => Down + Up;
}

/// <summary>
/// Qui utilise la connexion sur CE PC : chaque paquet TCP/UDP est annoncé par Windows (journal « Kernel-Network »),
/// avec le programme et l'adresse distante. On additionne, c'est tout (lecture seule, rien n'est bloqué).
/// Mêmes droits que les FPS (groupe « Utilisateurs du journal de performances » ou admin).
/// </summary>
public sealed class NetUsageMonitor : IDisposable
{
    private static readonly Guid KernelNetwork = new("7DD42A49-5329-4832-8DFD-43D979153A88");
    private static readonly HashSet<int> SendIds = new() { 10, 26, 42, 58 };
    private static readonly HashSet<int> RecvIds = new() { 11, 27, 43, 59 };

    private readonly object _lock = new();
    private readonly Dictionary<int, (long Down, long Up)> _byProcess = new();
    private readonly Dictionary<string, (long Down, long Up)> _byRemote = new();
    private readonly Dictionary<int, string> _names = new();
    private readonly Dictionary<string, string> _hostNames = new();
    private readonly HashSet<string> _resolving = new();
    private TraceEventSession? _session;

    public string? Error { get; private set; }
    public bool Running => _session != null;
    public DateTime Since { get; private set; } = DateTime.Now;

    public bool Start()
    {
        if (_session != null) return true;
        try
        {
            _session = new TraceEventSession("BlopbLauncher-NET") { StopOnDispose = true };
            _session.EnableProvider(KernelNetwork, TraceEventLevel.Informational, ulong.MaxValue);
            var parser = new RegisteredTraceEventParser(_session.Source);
            parser.All += OnEvent;
            new Thread(() =>
            {
                try { _session?.Source.Process(); }
                catch { }
            }) { IsBackground = true, Name = "NET" }.Start();
            Since = DateTime.Now;
            Error = null;
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            Error = "Droits manquants (même réglage que pour les FPS, page Overlay FPS).";
        }
        catch (Exception e)
        {
            Error = e.Message;
        }
        _session?.Dispose();
        _session = null;
        return false;
    }

    public void Stop()
    {
        _session?.Dispose();
        _session = null;
    }

    public void Reset()
    {
        lock (_lock)
        {
            _byProcess.Clear();
            _byRemote.Clear();
            Since = DateTime.Now;
        }
    }

    private void OnEvent(TraceEvent e)
    {
        int id = (int)e.ID;
        bool send = SendIds.Contains(id), recv = RecvIds.Contains(id);
        if (!send && !recv) return;
        try
        {
            long size = Convert.ToInt64(e.PayloadByName("size"));
            int pid = Convert.ToInt32(e.PayloadByName("PID"));
            string remote = Address(e.PayloadByName("daddr"));
            lock (_lock)
            {
                _byProcess.TryGetValue(pid, out var p);
                _byProcess[pid] = recv ? (p.Down + size, p.Up) : (p.Down, p.Up + size);
                _byRemote.TryGetValue(remote, out var r);
                _byRemote[remote] = recv ? (r.Down + size, r.Up) : (r.Down, r.Up + size);
            }
        }
        catch
        {
            // champ manquant sur cette version de Windows : on ignore l'événement
        }
    }

    private static string Address(object? value) => value switch
    {
        IPAddress ip => ip.ToString(),
        int i => new IPAddress(BitConverter.GetBytes(i)).ToString(),
        uint u => new IPAddress(BitConverter.GetBytes(u)).ToString(),
        byte[] bytes when bytes.Length is 4 or 16 => new IPAddress(bytes).ToString(),
        null => "?",
        _ => value.ToString() ?? "?"
    };

    /// <summary>Programmes qui ont le plus utilisé le réseau depuis l'ouverture (ou le dernier « remettre à zéro »).</summary>
    public List<NetUsage> TopProcesses(int count)
    {
        List<KeyValuePair<int, (long Down, long Up)>> items;
        lock (_lock) items = _byProcess.ToList();
        return items.OrderByDescending(kv => kv.Value.Down + kv.Value.Up).Take(count)
            .Select(kv => new NetUsage(kv.Key.ToString(), ProcessName(kv.Key), kv.Value.Down, kv.Value.Up)).ToList();
    }

    /// <summary>Adresses (serveurs) avec qui ce PC échange le plus, avec leur nom quand on le trouve.</summary>
    public List<NetUsage> TopRemotes(int count)
    {
        List<KeyValuePair<string, (long Down, long Up)>> items;
        lock (_lock) items = _byRemote.ToList();
        var top = items.OrderByDescending(kv => kv.Value.Down + kv.Value.Up).Take(count).ToList();
        foreach (var (ip, _) in top) Resolve(ip);
        return top.Select(kv => new NetUsage(kv.Key, HostLabel(kv.Key), kv.Value.Down, kv.Value.Up)).ToList();
    }

    private string HostLabel(string ip)
    {
        lock (_hostNames) return _hostNames.TryGetValue(ip, out var name) && name.Length > 0 ? $"{name} ({ip})" : ip;
    }

    private void Resolve(string ip)
    {
        lock (_hostNames)
        {
            if (_hostNames.ContainsKey(ip) || !_resolving.Add(ip)) return;
        }
        _ = Task.Run(async () =>
        {
            string name = "";
            try
            {
                var lookup = Dns.GetHostEntryAsync(ip);
                if (await Task.WhenAny(lookup, Task.Delay(2000)) == lookup) name = lookup.Result.HostName;
            }
            catch { }
            lock (_hostNames) _hostNames[ip] = name == ip ? "" : name;
        });
    }

    public string ProcessName(int pid)
    {
        lock (_names)
        {
            if (_names.TryGetValue(pid, out var cached)) return cached;
            string name;
            try
            {
                using var p = Process.GetProcessById(pid);
                name = p.ProcessName;
            }
            catch
            {
                name = pid == 0 || pid == 4 ? "Windows (système)" : $"Programme fermé ({pid})";
            }
            _names[pid] = name;
            return name;
        }
    }

    public void Dispose() => Stop();
}
