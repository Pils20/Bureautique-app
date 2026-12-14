using System;
using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace BureautiqueApp;

/// <summary>
/// Fenêtre transparente, toujours devant, au centre de l'écran principal.
/// Les clics passent à travers (on ne touche jamais au jeu : on dessine juste par-dessus).
/// </summary>
public sealed class CrosshairOverlay : Window
{
    private readonly CrosshairView _view = new();
    private IntPtr _hwnd;

    public CrosshairOverlay()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        Focusable = false;
        IsHitTestVisible = false;
        Width = 400;
        Height = 400;
        Content = _view;

        SourceInitialized += (_, _) => OnHandleCreated();
        Loaded += (_, _) => Recenter();
        SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.BeginInvoke(new Action(Recenter));
    }

    /// <summary>Crée la fenêtre Windows sans l'afficher.</summary>
    public void Prepare() => new WindowInteropHelper(this).EnsureHandle();

    public void SetCrosshair(CrosshairStyle style) => _view.Crosshair = style.Clone();

    /// <summary>Écran où afficher le crosshair (nom Windows, ex. \\.\DISPLAY2) ; vide = écran principal.</summary>
    public string MonitorDevice { get; set; } = "";

    public void Recenter()
    {
        // 1 unité du crosshair = 1 vrai pixel, quel que soit le zoom Windows (125 %, 150 %…).
        var dpi = VisualTreeHelper.GetDpi(this);
        _view.UnitSize = 1.0 / dpi.DpiScaleX;

        var screen = System.Windows.Forms.Screen.AllScreens.FirstOrDefault(s => s.DeviceName == MonitorDevice)
                     ?? System.Windows.Forms.Screen.PrimaryScreen;
        if (_hwnd != IntPtr.Zero && screen != null)
        {
            // Placement en vrais pixels au centre exact de l'écran choisi (marche aussi avec des zooms différents par écran).
            var b = screen.Bounds;
            int w = (int)Math.Round(Width * dpi.DpiScaleX), h = (int)Math.Round(Height * dpi.DpiScaleY);
            Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, b.Left + b.Width / 2 - w / 2, b.Top + b.Height / 2 - h / 2, 0, 0,
                                Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            return;
        }
        Left = SystemParameters.PrimaryScreenWidth / 2 - Width / 2;
        Top = SystemParameters.PrimaryScreenHeight / 2 - Height / 2;
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Recenter();
    }

    /// <summary>Repasse devant (certains jeux en plein écran fenêtré passent par-dessus).</summary>
    public void KeepOnTop()
    {
        if (_hwnd != IntPtr.Zero)
            Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    private void OnHandleCreated()
    {
        _hwnd = new WindowInteropHelper(this).Handle;

        // Clics qui traversent + invisible dans Alt+Tab + ne prend jamais le focus.
        int ex = Native.GetWindowLong(_hwnd, Native.GWL_EXSTYLE);
        Native.SetWindowLong(_hwnd, Native.GWL_EXSTYLE,
            ex | Native.WS_EX_TRANSPARENT | Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
    }
}
