using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace BureautiqueApp;

/// <summary>
/// Petit panneau toujours au premier plan avec les FPS, le 1 % low, la VRAM, le CPU et le GPU.
/// C'est une fenêtre Windows séparée posée par-dessus le jeu (rien n'est injecté dedans).
/// Déplaçable à la souris ; une fois verrouillé, les clics passent au travers.
/// Visible par-dessus un jeu en plein écran « fenêtré » / sans bordure, et sur le 2e écran
/// quand le jeu est en plein écran exclusif sur le 1er.
/// </summary>
public sealed class FpsOverlay : Window
{
    private readonly OverlaySettings _settings;
    private readonly Action _onChanged;
    private readonly FpsMonitor _fps;
    private readonly SystemMonitor _monitor = new(light: true);
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly Panel _rows;
    private readonly Border _card;
    private readonly ScaleTransform _scale = new();
    private readonly Dictionary<string, (FrameworkElement Box, TextBlock Value)> _items = new();
    private IntPtr _hwnd;
    private int _tick;
    private SystemSnapshot? _last;
    private bool _reading;
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    public FpsOverlay(OverlaySettings settings, FpsMonitor fps, Action onChanged)
    {
        _settings = settings;
        _fps = fps;
        _onChanged = onChanged;

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = settings.X;
        Top = settings.Y;
        Title = "Overlay FPS";

        _rows = new StackPanel();
        _card = new Border
        {
            CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(Color.FromArgb(0xC8, 0x10, 0x12, 0x18)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(8),
            Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 2, Opacity = 0.5 },
            LayoutTransform = _scale,
            Child = _rows
        };
        Content = _card;

        MouseLeftButtonDown += (_, e) =>
        {
            if (_settings.Locked || e.ButtonState != MouseButtonState.Pressed) return;
            DragMove();
            _settings.X = (int)Left;
            _settings.Y = (int)Top;
            _onChanged();
        };

        SourceInitialized += (_, _) =>
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            ApplyClickThrough();
        };
        _timer.Tick += (_, _) => Refresh();
        Loaded += (_, _) =>
        {
            Rebuild();
            Refresh();
            _timer.Start();
        };
        Closed += (_, _) =>
        {
            _timer.Stop();
            _monitor.Dispose();
            if (_pinging) PingMonitor.Release();
            _pinging = false;
        };
    }

    /// <summary>À appeler après un changement de réglage (infos affichées, taille, verrou…).</summary>
    public void ApplySettings()
    {
        Rebuild();
        ApplyClickThrough();
        Refresh();
    }

    private void Rebuild()
    {
        _scale.ScaleX = _scale.ScaleY = Math.Clamp(_settings.Scale, 0.6, 2.0);
        Opacity = Math.Clamp(_settings.Opacity, 0.3, 1.0);
        _card.Cursor = _settings.Locked ? null : Cursors.SizeAll;
        _card.ToolTip = _settings.Locked ? null : "Glisse pour déplacer · verrouille-le depuis l'appli pour que les clics passent au travers";

        Panel rows = _settings.Horizontal ? new WrapPanel { MaxWidth = 900 } : new StackPanel();
        _card.Child = rows;
        _items.Clear();

        void Add(string key, string label, bool show, Color color)
        {
            if (!show) return;
            var value = new TextBlock
            {
                FontSize = 15, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
                FontFamily = new FontFamily("Cascadia Mono, Consolas"), Text = "--",
                HorizontalAlignment = HorizontalAlignment.Right
            };
            var name = new TextBlock
            {
                Text = label, FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(color), Margin = new Thickness(0, 0, 14, 0)
            };
            var grid = new Grid { Margin = _settings.Horizontal ? new Thickness(0, 1, 16, 1) : new Thickness(0, 1, 0, 1), MinWidth = 150 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.Children.Add(name);
            Grid.SetColumn(value, 1);
            grid.Children.Add(value);
            rows.Children.Add(grid);
            _items[key] = (grid, value);
        }

        if (_settings.ShowGame)
        {
            var game = new TextBlock { FontSize = 11, Foreground = new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF)), Margin = new Thickness(0, 0, 16, 3) };
            rows.Children.Add(game);
            _items["game"] = (game, game);
        }
        Add("fps", "FPS", _settings.ShowFps, Color.FromRgb(0x4A, 0xDE, 0x80));
        Add("low", "1 % low", _settings.ShowLow, Color.FromRgb(0xA3, 0xE6, 0x35));
        Add("ft", "Frame time", _settings.ShowFrameTime, Color.FromRgb(0xFA, 0xCC, 0x15));
        Add("gpu", "GPU", _settings.ShowGpu, Color.FromRgb(0xF8, 0x71, 0x71));
        Add("gtemp", "GPU temp", _settings.ShowGpuTemp, Color.FromRgb(0xFB, 0x92, 0x3C));
        Add("vram", "VRAM", _settings.ShowVram, Color.FromRgb(0xC0, 0x84, 0xFC));
        Add("cpu", "CPU", _settings.ShowCpu, Color.FromRgb(0x60, 0xA5, 0xFA));
        Add("ctemp", "CPU temp", _settings.ShowCpuTemp, Color.FromRgb(0x38, 0xBD, 0xF8));
        Add("ping", "Ping", _settings.ShowPing, Color.FromRgb(0x2D, 0xD4, 0xBF));
        Add("jitter", "Gigue", _settings.ShowJitter, Color.FromRgb(0x5E, 0xEA, 0xD4));
        Add("loss", "Perte", _settings.ShowLoss, Color.FromRgb(0xF4, 0x72, 0xB6));
        Add("wifi", "Wi-Fi", _settings.ShowWifi, Color.FromRgb(0xA7, 0x8B, 0xFA));

        // La mesure du ping ne tourne que si une info réseau est affichée.
        bool wantPing = _settings.ShowPing || _settings.ShowJitter || _settings.ShowLoss;
        if (wantPing && !_pinging) { PingMonitor.Acquire(); _pinging = true; }
        else if (!wantPing && _pinging) { PingMonitor.Release(); _pinging = false; }
    }

    private bool _pinging;
    private WifiLink? _wifi;

    /// <summary>Couleur selon la valeur : vert = bien, orange = moyen, rouge = mauvais.</summary>
    private void SetColored(string key, string text, double? value, double warn, double bad)
    {
        if (!_items.TryGetValue(key, out var item)) return;
        item.Value.Text = text;
        item.Value.Foreground = value >= bad ? new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71))
                              : value >= warn ? new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24))
                              : Brushes.White;
    }

    private void Set(string key, string text)
    {
        if (_items.TryGetValue(key, out var item)) item.Value.Text = text;
    }

    private void Refresh()
    {
        var fps = _fps.Read();
        // FPS 2 fois par seconde, le reste 1 fois par seconde (suffisant et plus léger).
        // Mesure système en arrière-plan : le jeu et l'overlay ne subissent jamais l'attente des pilotes.
        if (_last == null) _last = _monitor.Read();
        else if (_tick % 2 == 0 && !_reading)
        {
            _reading = true;
            _monitor.ReadAsync().ContinueWith(t =>
            {
                if (t.Status == System.Threading.Tasks.TaskStatus.RanToCompletion) _last = t.Result;
                _reading = false;
            }, System.Threading.Tasks.TaskScheduler.FromCurrentSynchronizationContext());
        }
        var s = _last;

        if (_items.TryGetValue("game", out var game))
            ((TextBlock)game.Box).Text = fps != null ? fps.ProcessName : _fps.Running ? "En attente d'un jeu…" : "FPS indisponibles";
        Set("fps", fps != null ? $"{fps.Fps:0}" : "--");
        Set("low", fps?.OnePercentLow is { } low ? $"{low:0}" : "--");
        Set("ft", fps != null ? string.Format(Fr, "{0:0.0} ms", fps.FrameTimeMs) : "--");
        Set("gpu", s.GpuPercent is { } g ? $"{g:0} %" : "--");
        Set("gtemp", s.GpuTemperature is { } t ? $"{t:0} °C" : "--");
        Set("vram", s.VramUsedGb is { } v ? string.Format(Fr, "{0:0.00} Go", v) : "--");
        Set("cpu", s.CpuPercent is { } c ? $"{c:0} %" : "--");
        SetColored("ctemp", s.CpuTemperature is { } ct ? $"{ct:0} °C" : "--", s.CpuTemperature, 80, 90);
        var ping = PingMonitor.InternetStats;
        SetColored("ping", ping.LastMs is { } pm ? $"{pm:0} ms" : ping.Samples > 0 ? "perdu" : "--", ping.LastMs ?? (ping.Samples > 0 ? 999 : null), 60, 120);
        SetColored("jitter", ping.JitterMs is { } j ? string.Format(Fr, "{0:0.0} ms", j) : "--", ping.JitterMs, 10, 25);
        SetColored("loss", ping.Samples > 0 ? $"{ping.LossPercent:0} %" : "--", ping.LossPercent, 1, 5);
        if (_settings.ShowWifi && _tick % 4 == 0) _wifi = WifiService.GetLink();
        Set("wifi", _wifi != null ? $"{_wifi.SignalPercent} %" : "--");

        // Toutes les 2 s : on se remet tout devant (certains jeux passent au premier plan après nous)
        // et on se cache si Valorant tourne et que l'option est cochée.
        if (++_tick % 4 == 0)
        {
            bool hide = _settings.HideInValorant && ValorantRunning();
            Visibility = hide ? Visibility.Hidden : Visibility.Visible;
            if (_hwnd != IntPtr.Zero && !hide)
                Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }
    }

    private static bool ValorantRunning()
    {
        var processes = Process.GetProcessesByName("VALORANT-Win64-Shipping");
        foreach (var p in processes) p.Dispose();
        return processes.Length > 0;
    }

    private void ApplyClickThrough()
    {
        if (_hwnd == IntPtr.Zero) return;
        int ex = Native.GetWindowLong(_hwnd, Native.GWL_EXSTYLE) | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
        ex = _settings.Locked ? ex | Native.WS_EX_TRANSPARENT : ex & ~Native.WS_EX_TRANSPARENT;
        Native.SetWindowLong(_hwnd, Native.GWL_EXSTYLE, ex);
    }
}
