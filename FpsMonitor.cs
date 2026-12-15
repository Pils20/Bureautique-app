using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Session;

namespace BureautiqueApp;

/// <summary>Résultat d'une mesure de FPS.</summary>
public sealed record FpsReading(string ProcessName, double Fps, double? OnePercentLow, double FrameTimeMs);

/// <summary>
/// Compte les images affichées par les jeux, comme PresentMon / l'overlay d'AMD :
/// Windows publie un événement « Present » à chaque image (journal ETW de DirectX).
/// On écoute ces événements de l'extérieur : rien n'est injecté dans le jeu (aucun risque anti-triche).
/// Fonctionne pour DirectX 9 / 10 / 11 / 12 (Valorant, CS2 en DX11, jeux Unity…).
/// Il faut être administrateur, ou membre du groupe « Utilisateurs du journal de performances ».
/// </summary>
public sealed class FpsMonitor : IDisposable
{
    private const string SessionName = "BureautiqueApp-FPS";
    private static readonly Guid DxgiProvider = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
    private static readonly Guid D3D9Provider = new("783ACA0A-790E-4D7F-8451-AA850511C6B9");
    private const int DxgiPresentStart = 42, DxgiPresentMpoStart = 55, D3D9PresentStart = 1;

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int processId);

    private readonly object _lock = new();
    private readonly Dictionary<int, Queue<double>> _presents = new();   // pid → instants des images (ms)
    private readonly Dictionary<int, string> _names = new();
    private readonly HashSet<int> _ignored = new();
    private TraceEventSession? _session;
    private Thread? _thread;
    private double _now;

    /// <summary>Message d'erreur si l'écoute n'a pas pu démarrer (droits manquants…).</summary>
    public string? Error { get; private set; }
    public bool Running => _session != null;

    public static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    /// <summary>Vrai si le compte fait partie du groupe « Utilisateurs du journal de performances ».</summary>
    public static bool IsPerformanceLogUser()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var sid = new SecurityIdentifier("S-1-5-32-559");
        return identity.Groups?.Any(g => g.Equals(sid)) == true;
    }

    public bool Start()
    {
        if (_session != null) return true;
        Error = null;
        try
        {
            _session = new TraceEventSession(SessionName) { StopOnDispose = true };
            _session.EnableProvider(DxgiProvider, TraceEventLevel.Verbose, ulong.MaxValue);
            _session.EnableProvider(D3D9Provider, TraceEventLevel.Verbose, ulong.MaxValue);
            _session.Source.AllEvents += OnEvent;
            _thread = new Thread(() =>
            {
                try { _session?.Source.Process(); }
                catch { /* session arrêtée */ }
            }) { IsBackground = true, Name = "FPS" };
            _thread.Start();
            _ignored.Add(Environment.ProcessId);
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            Error = "Droits manquants : il faut un réglage Windows une seule fois (voir la page Overlay).";
        }
        catch (Exception e)
        {
            Error = "Impossible de lire les FPS : " + e.Message;
        }
        _session?.Dispose();
        _session = null;
        return false;
    }

    public void Stop()
    {
        _session?.Dispose();
        _session = null;
        lock (_lock) _presents.Clear();
    }

    private void OnEvent(TraceEvent e)
    {
        bool present = (e.ProviderGuid == DxgiProvider && ((int)e.ID == DxgiPresentStart || (int)e.ID == DxgiPresentMpoStart))
                    || (e.ProviderGuid == D3D9Provider && (int)e.ID == D3D9PresentStart);
        if (!present) return;

        double t = e.TimeStampRelativeMSec;
        lock (_lock)
        {
            _now = Math.Max(_now, t);
            if (_ignored.Contains(e.ProcessID)) return;
            if (!_presents.TryGetValue(e.ProcessID, out var queue))
                _presents[e.ProcessID] = queue = new Queue<double>();
            queue.Enqueue(t);
            while (queue.Count > 0 && queue.Peek() < t - 10_000) queue.Dequeue(); // on garde 10 s
        }
    }

    /// <summary>FPS du jeu au premier plan (ou, à défaut, du programme qui affiche le plus d'images).</summary>
    public FpsReading? Read()
    {
        if (_session == null) return null;
        GetWindowThreadProcessId(GetForegroundWindow(), out int foreground);

        lock (_lock)
        {
            // Oublie les programmes qui n'affichent plus rien depuis 2 s.
            foreach (var pid in _presents.Where(kv => kv.Value.Count == 0 || kv.Value.Last() < _now - 2000).Select(kv => kv.Key).ToList())
                _presents.Remove(pid);

            int CountLastSecond(int pid) => _presents[pid].Count(t => t >= _now - 1000);
            int self = Environment.ProcessId;
            int chosen;
            if (foreground == self && _presents.ContainsKey(self) && CountLastSecond(self) >= 2)
            {
                chosen = self;   // le launcher est au premier plan : on mesure ses propres images
            }
            else
            {
                var candidates = _presents.Keys.Where(pid => !IsIgnored(pid)).ToList();
                if (candidates.Count == 0) return null;
                chosen = candidates.Contains(foreground) && CountLastSecond(foreground) >= 5
                    ? foreground
                    : candidates.OrderByDescending(CountLastSecond).First();
            }

            var times = _presents[chosen].ToArray();
            var lastSecond = times.Where(t => t >= _now - 1000).ToArray();
            if (lastSecond.Length < 2) return null;

            double fps = (lastSecond.Length - 1) * 1000.0 / (lastSecond[^1] - lastSecond[0]);

            // Temps entre deux images ; le « 1 % low » = FPS moyen sur le pire 1 % des images (10 dernières s).
            var frameTimes = new double[times.Length - 1];
            for (int i = 1; i < times.Length; i++) frameTimes[i - 1] = times[i] - times[i - 1];
            double? low = null;
            if (frameTimes.Length >= 50)
            {
                int worst = Math.Max(1, frameTimes.Length / 100);
                double average = frameTimes.OrderByDescending(f => f).Take(worst).Average();
                low = average > 0 ? 1000 / average : null;
            }
            double frameTime = fps > 0 ? 1000 / fps : 0;
            return new FpsReading(chosen == self ? "BlopbLauncher" : NameOf(chosen), fps, low, frameTime);
        }
    }

    private bool IsIgnored(int pid)
    {
        if (_ignored.Contains(pid)) return true;
        string name = NameOf(pid).ToLowerInvariant();
        // Fenêtres de Windows et navigateurs qui « présentent » aussi des images.
        if (name is "dwm" or "explorer" or "searchhost" or "shellexperiencehost" or "startmenuexperiencehost"
                 or "textinputhost" or "applicationframehost" or "lockapp"
                 or "msedgewebview2")   // navigateur intégré (terminal, webcams…) : jamais un jeu
        {
            _ignored.Add(pid);
            return true;
        }
        return false;
    }

    private string NameOf(int pid)
    {
        if (_names.TryGetValue(pid, out var name)) return name;
        try
        {
            using var process = Process.GetProcessById(pid);
            name = process.ProcessName;
        }
        catch
        {
            name = "pid " + pid;
        }
        _names[pid] = name;
        return name;
    }

    public void Dispose() => Stop();
}
