using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using BureautiqueApp.PcTools;

namespace BureautiqueApp;

/// <summary>
/// Temps de travail pour « Ma classe » :
/// - automatique : une appli de travail (Visual Studio, Godot, Blender…) est au premier plan et tu n'es pas inactif ;
/// - minuteur (Pomodoro) : tout le temps du minuteur compte, sauf si tu quittes le PC plus de 10 minutes.
/// Toutes les 60 s, un signe de vie part au serveur ; c'est le serveur qui ajoute le temps et les points (1 point / minute).
/// </summary>
public static class WorkTracker
{
    public static readonly string[] DefaultApps =
    {
        "devenv", "Godot", "rider64", "Code", "Unity", "blender", "aseprite", "krita", "Photoshop", "Illustrator",
        "WINWORD", "EXCEL", "POWERPNT", "ONENOTE", "notepad++", "idea64", "pycharm64", "Figma", "Obsidian", "Notion",
        "GitHubDesktop", "Tiled", "Acrobat", "AcroRd32", "LM Studio",
    };

    private const int TickSeconds = 5;
    private static readonly DispatcherTimer s_tick = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(TickSeconds) };
    private static int s_workedInMinute, s_elapsedInMinute;
    private static bool s_started;

    /// <summary>Ce qui compte en ce moment (« Godot », « Minuteur »…) ou null si tu ne travailles pas.</summary>
    public static string? CurrentActivity { get; private set; }
    public static bool Working => CurrentActivity != null;

    /// <summary>Temps de travail compté sur ce PC depuis le lancement (le total officiel est sur le serveur).</summary>
    public static int SessionSeconds { get; private set; }

    // ----- Minuteur -----
    public static DateTime? PomodoroEnd { get; private set; }
    public static bool PomodoroBreak { get; private set; }
    private static int s_pomoWork, s_pomoPause;
    public static event Action? Changed;

    public static void Start()
    {
        if (s_started) return;
        s_started = true;
        s_tick.Tick += (_, _) => Tick();
        s_tick.Start();
        CodeTracker.Restart();
    }

    public static void StartPomodoro(int workMinutes, int breakMinutes)
    {
        s_pomoWork = workMinutes;
        s_pomoPause = breakMinutes;
        PomodoroBreak = false;
        PomodoroEnd = DateTime.Now.AddMinutes(workMinutes);
        Changed?.Invoke();
    }

    public static void StopPomodoro()
    {
        PomodoroEnd = null;
        PomodoroBreak = false;
        Changed?.Invoke();
    }

    private static void Tick()
    {
        // Minuteur : travail → pause → travail…
        if (PomodoroEnd is { } end && DateTime.Now >= end)
        {
            PomodoroBreak = !PomodoroBreak;
            PomodoroEnd = DateTime.Now.AddMinutes(PomodoroBreak ? s_pomoPause : s_pomoWork);
            ToastWindow.Notify(PomodoroBreak ? $"Pause ! {s_pomoPause} min (le temps ne compte pas)." : $"C'est reparti : {s_pomoWork} min de travail.");
        }

        BreakReminder.Tick(IdleSeconds(), TickSeconds);

        // Liste commune des applis de travail (choisie par le dev) : relue toutes les 30 min.
        if (ClassNet.Ready && DateTime.UtcNow >= s_nextAppsFetch)
        {
            s_nextAppsFetch = DateTime.UtcNow.AddMinutes(30);
            _ = RefreshAppsAsync();
        }

        string? activity = Detect();
        if (activity != CurrentActivity) { CurrentActivity = activity; Changed?.Invoke(); }
        CodeTracker.Tick(activity != null);
        if (activity != null) { s_workedInMinute += TickSeconds; SessionSeconds += TickSeconds; }

        s_elapsedInMinute += TickSeconds;
        if (s_elapsedInMinute >= 60)
        {
            bool worked = s_workedInMinute >= 45;   // au moins 45 s de travail sur la minute
            s_elapsedInMinute = 0;
            s_workedInMinute = 0;
            if (ClassNet.Ready) _ = BeatAsync(worked && !GameWatch.InGame);   // en jeu : en ligne, mais pas en train de travailler
        }
    }

    private static bool s_profileSynced;
    private static DateTime s_nextAppsFetch = DateTime.UtcNow.AddSeconds(20);

    private static async System.Threading.Tasks.Task RefreshAppsAsync()
    {
        var apps = await ClassNet.WorkAppsAsync();
        if (apps != null && !apps.SequenceEqual(ClassNet.Settings.WorkApps)) { ClassNet.Settings.WorkApps = apps; ClassNet.RaiseSaveNeeded(); }
    }

    /// <summary>Le profil (pseudo, perso, records) est renvoyé une fois par lancement, puis signe de vie.</summary>
    private static async System.Threading.Tasks.Task BeatAsync(bool worked)
    {
        if (!s_profileSynced) s_profileSynced = await ClassNet.SaveProfileAsync(ClassStats.Build()) == null;
        await ClassNet.HeartbeatAsync(worked);
    }

    /// <summary>À appeler quand le profil change (perso modifié, nouveau record) : renvoyé au prochain signe de vie.</summary>
    public static void ProfileChanged() => s_profileSynced = false;

    private static string? Detect()
    {
        if (GameWatch.InGame) return null;
        double idle = IdleSeconds();
        if (PomodoroEnd != null && !PomodoroBreak && idle < 600) return "Minuteur";
        if (!ClassNet.Settings.AutoWork || idle > 120) return null;

        string? name = ForegroundProcess();
        if (name == null) return null;
        var apps = ClassNet.Settings.WorkApps.Count > 0 ? ClassNet.Settings.WorkApps : DefaultApps.ToList();
        var match = apps.FirstOrDefault(a => a.Length > 0 && name.StartsWith(a, StringComparison.OrdinalIgnoreCase));
        return match == null ? null : Pretty(match);
    }

    public static string Pretty(string app) => app.ToLowerInvariant() switch
    {
        "devenv" => "Visual Studio", "rider64" => "Rider", "code" => "VS Code", "winword" => "Word", "excel" => "Excel",
        "powerpnt" => "PowerPoint", "onenote" => "OneNote", "idea64" => "IntelliJ", "pycharm64" => "PyCharm",
        "githubdesktop" => "GitHub Desktop", "acrord32" => "Acrobat", _ => app,
    };

    private static string? ForegroundProcess()
    {
        try
        {
            IntPtr window = GetForegroundWindow();
            if (window == IntPtr.Zero) return null;
            GetWindowThreadProcessId(window, out int pid);
            if (pid == 0 || pid == Environment.ProcessId) return null;
            using var process = Process.GetProcessById(pid);
            return process.ProcessName;
        }
        catch { return null; }
    }

    /// <summary>Secondes depuis la dernière touche ou le dernier mouvement de souris.</summary>
    private static double IdleSeconds()
    {
        var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
        if (!GetLastInputInfo(ref info)) return 0;
        return unchecked((uint)Environment.TickCount - info.dwTime) / 1000.0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }

    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LASTINPUTINFO info);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int processId);
}

/// <summary>Les records envoyés avec le profil « Ma classe » (visibles en cliquant sur ton perso).</summary>
public static class ClassStats
{
    public static AppConfig? Config { get; set; }

    public static System.Text.Json.Nodes.JsonObject Build()
    {
        var aim = new System.Text.Json.Nodes.JsonObject();
        if (Config != null)
            foreach (var (board, score) in Config.AimOnlineBest)
                aim[board] = score;
        return new System.Text.Json.Nodes.JsonObject { ["aim"] = aim };
    }
}
