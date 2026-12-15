using System;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace BureautiqueApp;

/// <summary>Boutons de manette utilisés par le mode Big Picture.</summary>
public enum PadButton { Up, Down, Left, Right, A, B, X, Y, LB, RB, Start, View, LT, RT, ScrollUp, ScrollDown }

/// <summary>
/// Manette Xbox (ou toute manette vue comme telle : la plupart des manettes PC, et les manettes PlayStation via Steam ou DS4Windows).
/// Lecture XInput 60 fois par seconde, seulement quand on l'active (le mode Big Picture l'arrête dès qu'il n'est plus au premier plan,
/// pour ne jamais réagir pendant un jeu). Les directions se répètent quand on les garde appuyées.
/// </summary>
public sealed class GamepadInput : IDisposable
{
    public event Action<PadButton>? Pressed;
    public event Action<bool>? ConnectionChanged;
    public bool Connected { get; private set; }

    private readonly DispatcherTimer _timer;
    private int _slot = -1;
    private ushort _previous;
    private byte _prevLt, _prevRt;
    private PadButton? _held;
    private DateTime _nextRepeat;
    private DateTime _nextSearch;
    private bool _available = true;
    private DateTime _nextScroll;

    public GamepadInput()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += (_, _) => Poll();
    }

    public void Start()
    {
        if (_available) _timer.Start();
    }

    public void Stop()
    {
        _timer.Stop();
        _held = null;
    }

    private void Poll()
    {
        // Les emplacements vides sont lents à interroger : on cherche une manette une fois par seconde seulement.
        if (_slot < 0)
        {
            if (DateTime.UtcNow < _nextSearch) return;
            _nextSearch = DateTime.UtcNow.AddSeconds(1);
            for (int i = 0; i < 4 && _slot < 0; i++)
                if (TryRead(i, out var first)) { _slot = i; _previous = first.Gamepad.wButtons; SetConnected(true); }
            return;
        }

        if (!TryRead(_slot, out var state))
        {
            _slot = -1;
            _held = null;
            SetConnected(false);
            return;
        }

        var pad = state.Gamepad;
        ushort buttons = pad.wButtons;
        // Le stick gauche compte comme la croix.
        const short dead = 16000;
        if (pad.sThumbLY > dead) buttons |= UP;
        if (pad.sThumbLY < -dead) buttons |= DOWN;
        if (pad.sThumbLX < -dead) buttons |= LEFT;
        if (pad.sThumbLX > dead) buttons |= RIGHT;

        ushort down = (ushort)(buttons & ~_previous);
        _previous = buttons;

        Fire(down, A, PadButton.A);
        Fire(down, B, PadButton.B);
        Fire(down, X, PadButton.X);
        Fire(down, Y, PadButton.Y);
        Fire(down, LB, PadButton.LB);
        Fire(down, RB, PadButton.RB);
        Fire(down, START, PadButton.Start);
        Fire(down, BACK, PadButton.View);
        if (pad.bLeftTrigger > 120 && _prevLt <= 120) Pressed?.Invoke(PadButton.LT);
        if (pad.bRightTrigger > 120 && _prevRt <= 120) Pressed?.Invoke(PadButton.RT);
        _prevLt = pad.bLeftTrigger;
        _prevRt = pad.bRightTrigger;

        // Stick droit : défilement continu (plus il est poussé, plus ça défile vite).
        if (Math.Abs((int)pad.sThumbRY) > dead && DateTime.UtcNow >= _nextScroll)
        {
            Pressed?.Invoke(pad.sThumbRY > 0 ? PadButton.ScrollUp : PadButton.ScrollDown);
            _nextScroll = DateTime.UtcNow.AddMilliseconds(Math.Abs((int)pad.sThumbRY) > 30000 ? 30 : 70);
        }

        // Directions : un appui, puis répétition après 0,35 s, toutes les 0,11 s.
        PadButton? direction = (buttons & UP) != 0 ? PadButton.Up : (buttons & DOWN) != 0 ? PadButton.Down
                             : (buttons & LEFT) != 0 ? PadButton.Left : (buttons & RIGHT) != 0 ? PadButton.Right : null;
        var now = DateTime.UtcNow;
        if (direction != _held)
        {
            _held = direction;
            if (direction != null) { Pressed?.Invoke(direction.Value); _nextRepeat = now.AddMilliseconds(350); }
        }
        else if (direction != null && now >= _nextRepeat)
        {
            Pressed?.Invoke(direction.Value);
            _nextRepeat = now.AddMilliseconds(110);
        }
    }

    private void Fire(ushort down, ushort mask, PadButton button)
    {
        if ((down & mask) != 0) Pressed?.Invoke(button);
    }

    private void SetConnected(bool value)
    {
        if (Connected == value) return;
        Connected = value;
        ConnectionChanged?.Invoke(value);
    }

    private bool TryRead(int slot, out XINPUT_STATE state)
    {
        state = default;
        try { return XInputGetState(slot, out state) == 0; }
        catch (DllNotFoundException) { _available = false; _timer.Stop(); return false; }
        catch (EntryPointNotFoundException) { _available = false; _timer.Stop(); return false; }
    }

    /// <summary>Petite vibration (confirmation d'un lancement).</summary>
    public void Rumble(int milliseconds = 120)
    {
        if (_slot < 0) return;
        int slot = _slot;
        try
        {
            var v = new XINPUT_VIBRATION { wLeftMotorSpeed = 20000, wRightMotorSpeed = 30000 };
            XInputSetState(slot, ref v);
            var stop = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
            stop.Tick += (_, _) =>
            {
                stop.Stop();
                var off = new XINPUT_VIBRATION();
                try { XInputSetState(slot, ref off); } catch { }
            };
            stop.Start();
        }
        catch { }
    }

    public void Dispose() => Stop();

    private const ushort UP = 0x0001, DOWN = 0x0002, LEFT = 0x0004, RIGHT = 0x0008, START = 0x0010, BACK = 0x0020,
                         LB = 0x0100, RB = 0x0200, A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000;

    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_GAMEPAD
    {
        public ushort wButtons;
        public byte bLeftTrigger;
        public byte bRightTrigger;
        public short sThumbLX, sThumbLY, sThumbRX, sThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_STATE
    {
        public uint dwPacketNumber;
        public XINPUT_GAMEPAD Gamepad;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_VIBRATION
    {
        public ushort wLeftMotorSpeed;
        public ushort wRightMotorSpeed;
    }

    [DllImport("xinput1_4.dll")] private static extern int XInputGetState(int index, out XINPUT_STATE state);
    [DllImport("xinput1_4.dll")] private static extern int XInputSetState(int index, ref XINPUT_VIBRATION vibration);
}
