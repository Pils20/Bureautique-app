using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace BureautiqueApp;

/// <summary>
/// Grand compte à rebours plein écran (pour le 2e écran). Échap ou double-clic : fermer la fenêtre
/// (le minuteur continue). Bouton « Annuler » : annule vraiment l'extinction.
/// </summary>
public sealed class SleepCountdownWindow : Window
{
    private readonly AppController _app;
    private readonly TextBlock _time;
    private readonly TextBlock _label;
    private readonly Border _barFill;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly TimeSpan _total;

    public SleepCountdownWindow(AppController app, WinForms.Screen screen)
    {
        _app = app;
        _total = (app.PowerTarget ?? DateTime.Now) - DateTime.Now;

        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Background = new SolidColorBrush(Color.FromRgb(0x08, 0x08, 0x0C));
        Title = "Compte à rebours";
        ShowInTaskbar = true;
        WindowStartupLocation = WindowStartupLocation.Manual;

        // On place la fenêtre sur l'écran choisi, puis on l'agrandit en plein écran là-bas.
        var dpi = VisualTreeHelper.GetDpi(Application.Current.MainWindow ?? this);
        Left = screen.Bounds.Left / dpi.DpiScaleX + 40;
        Top = screen.Bounds.Top / dpi.DpiScaleY + 40;
        Width = 800;
        Height = 500;
        Loaded += (_, _) => WindowState = WindowState.Maximized;

        _label = new TextBlock
        {
            FontSize = 34, Foreground = new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF)),
            FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), HorizontalAlignment = HorizontalAlignment.Center
        };
        _time = new TextBlock
        {
            FontSize = 200, Foreground = Brushes.White, FontWeight = FontWeights.Light,
            FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"), HorizontalAlignment = HorizontalAlignment.Center
        };
        var accent = (Application.Current.TryFindResource("AccentBrush") as Brush) ?? Brushes.MediumPurple;
        _barFill = new Border { Background = accent, CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Left };
        var bar = new Grid { Height = 8, Margin = new Thickness(0, 30, 0, 40), Width = 900 };
        bar.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), CornerRadius = new CornerRadius(4) });
        bar.Children.Add(_barFill);

        var cancel = new Button { Content = "Annuler l'extinction", HorizontalAlignment = HorizontalAlignment.Center, Padding = new Thickness(28, 12, 28, 12), FontSize = 16 };
        cancel.Click += (_, _) => { _app.CancelPowerTimer(); Close(); };
        var hint = new TextBlock
        {
            Text = "Échap ou double-clic : fermer cette fenêtre (le compte à rebours continue)", Margin = new Thickness(0, 18, 0, 0),
            Foreground = new SolidColorBrush(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF)), HorizontalAlignment = HorizontalAlignment.Center, FontSize = 14
        };

        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(_label);
        stack.Children.Add(new Viewbox { Child = _time, MaxWidth = 1400, StretchDirection = StretchDirection.DownOnly });
        stack.Children.Add(bar);
        stack.Children.Add(cancel);
        stack.Children.Add(hint);
        Content = stack;

        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        MouseDoubleClick += (_, _) => Close();
        _timer.Tick += (_, _) => Update();
        _timer.Start();
        Closed += (_, _) => _timer.Stop();
        Update();
    }

    private void Update()
    {
        if (_app.PowerTarget is not { } target)
        {
            Close();
            return;
        }
        var left = target - DateTime.Now;
        if (left < TimeSpan.Zero) left = TimeSpan.Zero;
        _time.Text = left.ToString(@"hh\:mm\:ss");
        _label.Text = $"{AppController.PowerLabel(_app.PowerActionKind)} à {target:HH:mm}";
        double ratio = _total.TotalSeconds <= 0 ? 0 : left.TotalSeconds / _total.TotalSeconds;
        _barFill.Width = 900 * Math.Clamp(ratio, 0, 1);
    }
}
