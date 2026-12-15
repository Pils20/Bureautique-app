using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace BureautiqueApp;

/// <summary>Réglages de l'autoclicker (enregistrés dans AppConfig.AutoClick).</summary>
public sealed class AutoClickSettings
{
    // ----- Souris -----
    public bool MouseOn { get; set; }
    public string MouseButton { get; set; } = "Left";     // Left | Right | Middle | WheelUp | WheelDown
    public string MouseMode { get; set; } = "toggle";     // toggle (une touche lance / arrête) | hold (tant que c'est appuyé)
    public string MouseTrigger { get; set; } = "K:117";   // F6 (voir AutoClicker.Code)
    public double MouseCps { get; set; } = 12;            // clics par seconde
    public int MouseJitter { get; set; } = 10;            // variation aléatoire (%)
    public bool MouseDouble { get; set; }
    public int MouseLimit { get; set; }                   // 0 = illimité

    // Où cliquer : là où est la souris, ou sur des points fixes placés à l'écran (cliqués l'un après l'autre).
    public string MouseTarget { get; set; } = "cursor";   // cursor | points
    public List<ClickPoint> MousePoints { get; set; } = new();
    public int ClicksPerPoint { get; set; } = 1;          // clics sur un point avant de passer au suivant
    public bool ReturnCursor { get; set; } = true;        // remettre la souris où elle était après chaque clic

    // Fenêtres « externes » (à poser sur un 2e écran) : ouvertes ou non, position, toujours devant.
    public bool PanelMouseOpen { get; set; }
    public bool PanelKeysOpen { get; set; }
    public double? PanelMouseX { get; set; }
    public double? PanelMouseY { get; set; }
    public double? PanelKeysX { get; set; }
    public double? PanelKeysY { get; set; }
    public bool PanelMouseTopmost { get; set; } = true;
    public bool PanelKeysTopmost { get; set; } = true;

    // ----- Clavier -----
    public bool KeyOn { get; set; }
    public int KeyVk { get; set; } = 0x45;                // touche répétée (E)
    public string KeyMode { get; set; } = "toggle";
    public string KeyTrigger { get; set; } = "K:118";     // F7
    public double KeyRate { get; set; } = 10;             // appuis par seconde
    public int KeyJitter { get; set; } = 10;
    public int KeyLimit { get; set; }
}

/// <summary>Un endroit de l'écran où cliquer (coordonnées écran de Windows).</summary>
public sealed class ClickPoint
{
    public int X { get; set; }
    public int Y { get; set; }
}

/// <summary>
/// Autoclicker souris + clavier.
/// - Un fil « crochet » écoute le clavier et la souris RÉELS (les clics envoyés par l'appli sont ignorés),
///   pour lancer / arrêter selon le déclencheur : touche à basculer, ou bouton à maintenir.
///   On peut maintenir le bouton qu'on fait cliquer (ex. maintenir Gauche = rafale de clics gauches).
/// - Un fil par répéteur envoie les clics / touches avec SendInput, au rythme demandé (précision ~1 ms).
/// Les crochets ne sont posés que quand la souris ou le clavier est « Activé » (ou pendant le choix d'une touche).
/// Codes d'entrée : « K:vk » pour une touche, « M:Left|Right|Middle|X1|X2 » pour un bouton de souris.
/// </summary>
public static class AutoClicker
{
    public static AutoClickSettings Settings { get; set; } = new();

    public static readonly Repeater Mouse = new(FireMouse, () => Settings.MouseCps, () => Settings.MouseJitter, () => Settings.MouseLimit);
    public static readonly Repeater Keys = new(FireKey, () => Settings.KeyRate, () => Settings.KeyJitter, () => Settings.KeyLimit);

    /// <summary>Vrai pendant le placement des points : les déclencheurs sont ignorés (on clique pour déplacer les ronds).</summary>
    public static volatile bool Paused;

    /// <summary>Un réglage a été changé (paramètre : qui l'a changé) : la page du launcher et les fenêtres externes se mettent à jour.</summary>
    public static event Action<object>? Edited;

    public static void NotifyEdited(object source) => Edited?.Invoke(source);

    /// <summary>Levé (sur le fil des crochets) quand un répéteur démarre ou s'arrête.</summary>
    public static event Action? StateChanged;

    /// <summary>Choix d'un déclencheur : la prochaine entrée réelle est envoyée ici (puis bloquée).</summary>
    private static Action<string>? _capture;

    // =====================================================================
    //  Armement : poser / retirer les crochets
    // =====================================================================

    public static void Refresh()
    {
        bool need = Settings.MouseOn || Settings.KeyOn || _capture != null;
        if (!Settings.MouseOn) Mouse.Stop();
        if (!Settings.KeyOn) Keys.Stop();
        if (need) StartHooks(); else StopHooks();
    }

    /// <summary>Attend la prochaine touche ou le prochain bouton de souris (Échap = « K:27 », pour annuler).</summary>
    public static void Capture(Action<string> onInput)
    {
        _capture = onInput;
        Refresh();
    }

    public static void CancelCapture()
    {
        _capture = null;
        Refresh();
    }

    public static void StopAll()
    {
        Mouse.Stop();
        Keys.Stop();
    }

    // =====================================================================
    //  Noms lisibles
    // =====================================================================

    public static string Name(string code)
    {
        if (code.StartsWith("M:"))
            return code[2..] switch
            {
                "Left" => "Clic gauche", "Right" => "Clic droit", "Middle" => "Clic molette",
                "X1" => "Souris 4 (côté)", "X2" => "Souris 5 (côté)", _ => code,
            };
        if (code.StartsWith("K:") && uint.TryParse(code[2..], out uint vk)) return HotkeyText.KeyName(vk);
        return "—";
    }

    public static string ButtonName(string button) => button switch
    {
        "Right" => "Clic droit", "Middle" => "Clic molette", "WheelUp" => "Molette ↑", "WheelDown" => "Molette ↓", _ => "Clic gauche",
    };

    // =====================================================================
    //  Envoi des clics / touches
    // =====================================================================

    private static int _pointIndex, _pointClicks;

    private static void FireMouse()
    {
        var s = Settings;
        // Mode « points fixes » : on va sur le point, on clique, puis (option) on remet la souris où elle était.
        var points = s.MousePoints;   // la liste est remplacée (jamais modifiée) quand on édite les points
        if (s.MouseTarget == "points" && points.Count > 0)
        {
            if (_pointIndex >= points.Count) { _pointIndex = 0; _pointClicks = 0; }
            var target = points[_pointIndex];
            GetCursorPos(out var before);
            SetCursorPos(target.X, target.Y);
            Thread.Sleep(1);   // laisse le temps à la fenêtre visée de « voir » la souris arriver
            ClickButton(s);
            if (s.ReturnCursor) SetCursorPos(before.X, before.Y);
            if (++_pointClicks >= Math.Max(1, s.ClicksPerPoint)) { _pointClicks = 0; _pointIndex = (_pointIndex + 1) % points.Count; }
            return;
        }
        ClickButton(s);
    }

    /// <summary>Repart du premier point au prochain lancement.</summary>
    public static void ResetPoints() { _pointIndex = 0; _pointClicks = 0; }

    private static void ClickButton(AutoClickSettings s)
    {
        switch (s.MouseButton)
        {
            case "WheelUp": SendMouse(MOUSEEVENTF_WHEEL, 120); return;
            case "WheelDown": SendMouse(MOUSEEVENTF_WHEEL, unchecked((uint)-120)); return;
        }
        (uint down, uint up) = s.MouseButton switch
        {
            "Right" => (MOUSEEVENTF_RIGHTDOWN, MOUSEEVENTF_RIGHTUP),
            "Middle" => (MOUSEEVENTF_MIDDLEDOWN, MOUSEEVENTF_MIDDLEUP),
            _ => (MOUSEEVENTF_LEFTDOWN, MOUSEEVENTF_LEFTUP),
        };
        SendMouse(down, 0);
        SendMouse(up, 0);
        if (s.MouseDouble)
        {
            SendMouse(down, 0);
            SendMouse(up, 0);
        }
    }

    private static void FireKey()
    {
        ushort vk = (ushort)Settings.KeyVk;
        ushort scan = (ushort)MapVirtualKey(vk, 0);
        uint ext = IsExtended(vk) ? KEYEVENTF_EXTENDEDKEY : 0;
        SendKey(vk, scan, ext);
        // Les jeux lisent souvent l'état de la touche à chaque image : on la garde enfoncée un court instant.
        double interval = 1000.0 / Math.Max(1, Settings.KeyRate);
        Thread.Sleep((int)Math.Clamp(interval / 3, 1, 15));
        SendKey(vk, scan, ext | KEYEVENTF_KEYUP);
    }

    private static bool IsExtended(ushort vk) => vk is >= 0x21 and <= 0x2E or 0x5B or 0x5C or 0x6F or 0x90 or 0xA3 or 0xA5;

    private static void SendMouse(uint flags, uint data)
    {
        var input = new INPUT { type = INPUT_MOUSE, U = new InputUnion { mi = new MOUSEINPUT { dwFlags = flags, mouseData = data } } };
        SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
    }

    private static void SendKey(ushort vk, ushort scan, uint flags)
    {
        var input = new INPUT { type = INPUT_KEYBOARD, U = new InputUnion { ki = new KEYBDINPUT { wVk = vk, wScan = scan, dwFlags = flags } } };
        SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
    }

    // =====================================================================
    //  Répéteur : un fil qui « tire » à intervalle régulier
    // =====================================================================

    public sealed class Repeater
    {
        private readonly Action _fire;
        private readonly Func<double> _rate;
        private readonly Func<int> _jitter, _limit;
        private volatile bool _running;
        private long _count;

        public Repeater(Action fire, Func<double> rate, Func<int> jitter, Func<int> limit)
        {
            _fire = fire; _rate = rate; _jitter = jitter; _limit = limit;
        }

        public bool Running => _running;
        public long Count => Interlocked.Read(ref _count);

        public void Toggle() { if (_running) Stop(); else Start(); }

        public void Start()
        {
            if (_running) return;
            _running = true;
            if (this == Mouse) ResetPoints();
            Interlocked.Exchange(ref _count, 0);
            new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "Autoclick" }.Start();
            StateChanged?.Invoke();
        }

        public void Stop()
        {
            if (!_running) return;
            _running = false;
            StateChanged?.Invoke();
        }

        private void Loop()
        {
            bool fineTimer = TrySetTimer(true);   // minuteur Windows à 1 ms pendant que ça tourne
            try
            {
                var random = new Random();
                var clock = Stopwatch.StartNew();
                double next = 0;
                while (_running)
                {
                    int limit = _limit();
                    if (limit > 0 && Count >= limit) { Stop(); break; }
                    _fire();
                    Interlocked.Increment(ref _count);

                    double interval = 1000.0 / Math.Clamp(_rate(), 0.5, 200);
                    double jitter = _jitter() / 100.0;
                    interval *= 1 + (random.NextDouble() * 2 - 1) * jitter;
                    next = Math.Max(next + interval, clock.Elapsed.TotalMilliseconds);
                    // Attente précise : on dort presque tout le temps, puis on « tourne » la dernière milliseconde.
                    while (_running)
                    {
                        double left = next - clock.Elapsed.TotalMilliseconds;
                        if (left <= 0) break;
                        if (left > 2) Thread.Sleep(1); else Thread.SpinWait(50);
                    }
                }
            }
            finally { if (fineTimer) TrySetTimer(false); }
        }

        private static bool TrySetTimer(bool on)
        {
            try { if (on) timeBeginPeriod(1); else timeEndPeriod(1); return true; }
            catch (DllNotFoundException) { return false; }
        }
    }

    // =====================================================================
    //  Crochets clavier / souris (sur leur propre fil, avec leur boucle de messages)
    // =====================================================================

    private static Thread? _hookThread;
    private static uint _hookThreadId;
    private static readonly HookProc MouseProc = OnMouse, KeyProc = OnKey;
    private static readonly HashSet<string> Down = new();   // entrées réelles actuellement enfoncées

    private static void StartHooks()
    {
        if (_hookThread != null) return;
        var ready = new ManualResetEventSlim();
        _hookThread = new Thread(() =>
        {
            _hookThreadId = GetCurrentThreadId();
            IntPtr module = GetModuleHandle(null);
            IntPtr mouse = SetWindowsHookEx(WH_MOUSE_LL, MouseProc, module, 0);
            IntPtr keys = SetWindowsHookEx(WH_KEYBOARD_LL, KeyProc, module, 0);
            ready.Set();
            while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
            {
                TranslateMessage(ref msg);
                DispatchMessage(ref msg);
            }
            UnhookWindowsHookEx(mouse);
            UnhookWindowsHookEx(keys);
        }) { IsBackground = true, Name = "Autoclick hooks", Priority = ThreadPriority.Highest };
        _hookThread.Start();
        ready.Wait(1000);
    }

    private static void StopHooks()
    {
        if (_hookThread == null) return;
        PostThreadMessage(_hookThreadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        _hookThread = null;
        lock (Down) Down.Clear();
    }

    private static IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            var data = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
            bool injected = (data.flags & LLMHF_INJECTED) != 0;
            int msg = (int)wParam;
            string side = (data.mouseData >> 16) == 1 ? "M:X1" : "M:X2";
            string? input = msg switch
            {
                WM_LBUTTONDOWN or WM_LBUTTONUP => "M:Left",
                WM_RBUTTONDOWN or WM_RBUTTONUP => "M:Right",
                WM_MBUTTONDOWN or WM_MBUTTONUP => "M:Middle",
                WM_XBUTTONDOWN or WM_XBUTTONUP => side,
                _ => null,
            };
            bool? down = msg is WM_LBUTTONDOWN or WM_RBUTTONDOWN or WM_MBUTTONDOWN or WM_XBUTTONDOWN ? true
                       : msg is WM_LBUTTONUP or WM_RBUTTONUP or WM_MBUTTONUP or WM_XBUTTONUP ? false : null;
            if (!injected && input != null && down != null && Handle(input, down.Value)) return (IntPtr)1;
        }
        return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
    }

    private static IntPtr OnKey(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0)
        {
            var data = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            bool injected = (data.flags & LLKHF_INJECTED) != 0;
            int msg = (int)wParam;
            bool? down = msg is WM_KEYDOWN or WM_SYSKEYDOWN ? true : msg is WM_KEYUP or WM_SYSKEYUP ? false : null;
            if (!injected && down != null && Handle("K:" + data.vkCode, down.Value)) return (IntPtr)1;
        }
        return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
    }

    /// <returns>Vrai pour bloquer l'entrée (seulement pendant le choix d'un déclencheur).</returns>
    private static bool Handle(string input, bool down)
    {
        bool repeat;
        lock (Down)
        {
            repeat = down && Down.Contains(input);       // touche gardée enfoncée : Windows répète l'appui
            if (down) Down.Add(input); else Down.Remove(input);
        }

        if (_capture != null)
        {
            if (!down) return true;
            var callback = _capture;
            _capture = null;
            callback(input);
            return true;
        }
        if (repeat || Paused) return false;

        var s = Settings;
        if (s.MouseOn && input == s.MouseTrigger) Drive(Mouse, s.MouseMode, down);
        if (s.KeyOn && input == s.KeyTrigger) Drive(Keys, s.KeyMode, down);
        return false;
    }

    private static void Drive(Repeater repeater, string mode, bool down)
    {
        if (mode == "hold")
        {
            if (down) repeater.Start(); else repeater.Stop();
        }
        else if (down) repeater.Toggle();
    }

    // =====================================================================
    //  Windows
    // =====================================================================

    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    private const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14;
    private const uint WM_QUIT = 0x0012;
    private const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105;
    private const int WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202, WM_RBUTTONDOWN = 0x204, WM_RBUTTONUP = 0x205;
    private const int WM_MBUTTONDOWN = 0x207, WM_MBUTTONUP = 0x208, WM_XBUTTONDOWN = 0x20B, WM_XBUTTONUP = 0x20C;
    private const uint LLMHF_INJECTED = 0x1, LLKHF_INJECTED = 0x10;
    private const uint INPUT_MOUSE = 0, INPUT_KEYBOARD = 1;
    private const uint MOUSEEVENTF_LEFTDOWN = 0x2, MOUSEEVENTF_LEFTUP = 0x4, MOUSEEVENTF_RIGHTDOWN = 0x8, MOUSEEVENTF_RIGHTUP = 0x10;
    private const uint MOUSEEVENTF_MIDDLEDOWN = 0x20, MOUSEEVENTF_MIDDLEUP = 0x40, MOUSEEVENTF_WHEEL = 0x800;
    private const uint KEYEVENTF_EXTENDEDKEY = 0x1, KEYEVENTF_KEYUP = 0x2;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData; public uint flags; public uint time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT { public uint vkCode; public uint scanCode; public uint flags; public uint time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public uint type; public InputUnion U; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam; public IntPtr lParam; public uint time; public POINT pt; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern int GetMessage(out MSG lpMsg, IntPtr hWnd, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref MSG lpMsg);
    [DllImport("user32.dll")] private static extern IntPtr DispatchMessage(ref MSG lpMsg);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint threadId, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint uCode, uint uMapType);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint period);
    [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint period);
}
