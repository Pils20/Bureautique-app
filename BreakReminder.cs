using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using BureautiqueApp.PcTools;

namespace BureautiqueApp;

/// <summary>
/// Rappel de pause : après 1 h passée sur le PC (réglable), une petite fenêtre propose 5 min de pause.
/// On peut l'esquiver sans problème. Si tu t'es déjà absenté 5 min, le compteur repart de zéro.
/// Pendant un jeu en plein écran, le rappel attend la fin de la partie.
/// </summary>
public static class BreakReminder
{
    private static double s_active;
    private static BreakReminderWindow? s_window;

    /// <summary>Appelé par WorkTracker toutes les quelques secondes.</summary>
    public static void Tick(double idleSeconds, int tickSeconds)
    {
        var s = ClassNet.Settings;
        if (!s.BreakReminder || idleSeconds >= 300) { s_active = 0; return; }   // déjà en pause (ou rappel coupé)
        if (s_window != null) return;
        s_active += tickSeconds;
        if (s_active >= Math.Max(10, s.BreakEvery) * 60 && !GameWatch.InGame) ShowNow();
    }

    public static void Reset() => s_active = 0;

    /// <summary>Affiche le rappel tout de suite (bouton « Tester »).</summary>
    public static void ShowNow()
    {
        if (s_window != null) return;
        var s = ClassNet.Settings;
        s_window = new BreakReminderWindow(Math.Max(1, s.BreakMinutes), Math.Max(10, s.BreakEvery));
        s_window.Closed += (_, _) =>
        {
            s_active = s_window?.Snoozed == true ? Math.Max(0, Math.Max(10, s.BreakEvery) * 60 - 600) : 0;   // « Dans 10 min »
            s_window = null;
        };
        s_window.Show();
    }
}

/// <summary>La fenêtre du rappel : en bas à droite, devant les autres, sans voler le clavier.</summary>
public sealed class BreakReminderWindow : Window
{
    private readonly int _minutes;
    private readonly TextBlock _title = new() { FontSize = 16, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _text = new() { FontSize = 13, Opacity = 0.8, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 12) };
    private readonly WrapPanel _buttons = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private DateTime _end;

    public bool Snoozed { get; private set; }

    public BreakReminderWindow(int minutes, int every)
    {
        _minutes = minutes;
        Title = "Pause";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        ShowActivated = false;   // ne prend pas le clavier à l'appli en cours
        SizeToContent = SizeToContent.WidthAndHeight;
        Background = new SolidColorBrush(Color.FromRgb(0x18, 0x18, 0x1E));
        BorderThickness = new Thickness(1);
        SetResourceReference(BorderBrushProperty, "AccentBrush");
        Foreground = Brushes.White;
        FontFamily = new FontFamily("Segoe UI");

        var stack = new StackPanel { Width = 330, Margin = new Thickness(18, 16, 18, 16) };
        stack.Children.Add(_title);
        stack.Children.Add(_text);
        stack.Children.Add(_buttons);
        Content = stack;

        _title.Text = "☕ Petite pause ?";
        _text.Text = $"Ça fait {(every >= 60 && every % 60 == 0 ? every / 60 + " h" : every + " min")} que tu es sur le PC. Lève-toi, bois un verre d'eau, repose tes yeux {minutes} min.";
        AddButton($"Pause {minutes} min", true, StartBreak);
        AddButton("Dans 10 min", false, () => { Snoozed = true; Close(); });
        AddButton("Esquiver", false, Close);

        _timer.Tick += (_, _) => UpdateCountdown();
        SourceInitialized += (_, _) =>
        {
            try
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                int round = 2;
                DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));   // coins arrondis (Windows 11)
            }
            catch { }
        };
        Loaded += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            Left = area.Right - ActualWidth - 16;
            Top = area.Bottom - ActualHeight - 16;
        };
        Closed += (_, _) => _timer.Stop();
    }

    private void AddButton(string text, bool accent, Action click)
    {
        var button = new Button { Content = text, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 8, 0), Cursor = System.Windows.Input.Cursors.Hand };
        if (accent && TryFindResource("AccentButton") is Style style) button.Style = style;
        button.Click += (_, _) => click();
        _buttons.Children.Add(button);
    }

    private void StartBreak()
    {
        _end = DateTime.Now.AddMinutes(_minutes);
        _buttons.Children.Clear();
        AddButton("J'ai fini", false, Close);
        _title.Text = "☕ Pause en cours";
        UpdateCountdown();
        _timer.Start();
    }

    private void UpdateCountdown()
    {
        var left = _end - DateTime.Now;
        if (left <= TimeSpan.Zero)
        {
            _timer.Stop();
            _title.Text = "✅ Pause terminée";
            _text.Text = "C'est reparti, bon courage !";
            var close = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            close.Tick += (_, _) => { close.Stop(); Close(); };
            close.Start();
            return;
        }
        _text.Text = $"Encore {left:mm\\:ss}. Éloigne-toi un peu de l'écran.";
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
