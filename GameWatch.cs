using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;

namespace BureautiqueApp;

/// <summary>
/// Détecte quand un jeu (ou toute appli en plein écran) est au premier plan.
/// Pendant ce temps le launcher se fait discret : décorations en pause, priorité basse,
/// mode efficacité de Windows (voir AppController.UpdateBackgroundMode et MainWindow.OnGameFocusChanged).
/// Une vérification par seconde, très légère (aucune liste de processus).
/// </summary>
public static class GameWatch
{
    public static bool InGame { get; private set; }

    /// <summary>Nom du processus du jeu au premier plan (ex. « cs2 »), ou null.</summary>
    public static string? GameProcess { get; private set; }

    /// <summary>Levé chaque seconde pendant qu'un jeu est au premier plan (temps de jeu).</summary>
    public static event Action<string>? PlayingSecond;

    private static int _lastPid;
    private static string? _lastName;

    /// <summary>Levé (sur le fil de l'interface) quand on entre dans un jeu ou qu'on en sort.</summary>
    public static event Action? Changed;

    private static readonly DispatcherTimer Timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };

    public static void Start()
    {
        Timer.Tick += (_, _) => Check();
        Timer.Start();
    }

    private static void Check()
    {
        int pid = FullscreenProcess();
        bool game = pid != 0;
        string? name = game ? NameOf(pid) : null;
        if (game && name != null) PlayingSecond?.Invoke(name);
        if (game == InGame && name == GameProcess) return;
        InGame = game;
        GameProcess = name;
        Changed?.Invoke();
    }

    private static string? NameOf(int pid)
    {
        if (pid == _lastPid) return _lastName;
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(pid);
            _lastName = process.ProcessName;
        }
        catch { _lastName = null; }
        _lastPid = pid;
        return _lastName;
    }

    /// <summary>Identifiant du processus en plein écran au premier plan, ou 0.</summary>
    private static int FullscreenProcess()
    {
        IntPtr window = GetForegroundWindow();
        if (window == IntPtr.Zero) return 0;
        GetWindowThreadProcessId(window, out int pid);
        if (pid == Environment.ProcessId) return 0;

        // Bureau et barre des tâches : pas des jeux.
        var cls = new StringBuilder(64);
        GetClassName(window, cls, cls.Capacity);
        string name = cls.ToString();
        if (name is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return 0;

        if (!GetWindowRect(window, out var rect)) return 0;
        var monitor = MonitorFromWindow(window, 2 /* le plus proche */);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref info)) return 0;
        var m = info.rcMonitor;
        // La fenêtre couvre tout l'écran (plein écran ou « fenêtré sans bordure »).
        bool full = rect.Left <= m.Left && rect.Top <= m.Top && rect.Right >= m.Right && rect.Bottom >= m.Bottom;
        return full ? pid : 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
}
