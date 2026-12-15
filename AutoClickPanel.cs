using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace BureautiqueApp;

/// <summary>
/// Petite fenêtre « externe » de l'autoclicker (souris ou clavier), à poser sur un deuxième écran.
/// Elle vit sans la fenêtre du launcher (fermer le launcher ne la ferme pas), reste au premier plan si on veut,
/// et se rouvre au même endroit au prochain démarrage si elle était ouverte.
/// </summary>
public sealed class AutoClickPanel : Window
{
    private readonly AppController _app;
    private readonly bool _mouse;
    private AutoClickSettings S => _app.Config.AutoClick;
    private AutoClicker.Repeater Repeater => _mouse ? AutoClicker.Mouse : AutoClicker.Keys;

    private readonly StackPanel _body = new();
    private readonly Border _led = new() { Width = 9, Height = 9, CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _status = new() { FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private Button? _go;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly DispatcherTimer _rebuild = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private DispatcherTimer? _countdown;
    private int _countLeft;
    private bool _forgetOnClose = true;

    public bool IsMouse => _mouse;

    public AutoClickPanel(AppController app, bool mouse)
    {
        _app = app;
        _mouse = mouse;
        Title = mouse ? "Autoclicker · Souris" : "Autoclicker · Clavier";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.Height;
        Width = 320;
        ShowInTaskbar = true;
        Topmost = mouse ? S.PanelMouseTopmost : S.PanelKeysTopmost;
        Foreground = (Brush)FindResource("TextBrush");
        FontFamily = (FontFamily)FindResource("TitleFont");
        Icon = null;

        var frame = new Border
        {
            CornerRadius = new CornerRadius(14), Padding = new Thickness(16, 10, 16, 16), Child = BuildLayout(),
            Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x14, 0x14, 0x18)), BorderThickness = new Thickness(1),
        };
        frame.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
        Content = frame;

        PlaceWindow();
        _tick.Tick += (_, _) => UpdateStatus();
        _rebuild.Tick += (_, _) => { _rebuild.Stop(); BuildBody(); };
        AutoClicker.StateChanged += OnState;
        AutoClicker.Edited += OnEdited;
        Loaded += (_, _) => { _tick.Start(); UpdateStatus(); };
        LocationChanged += (_, _) => RememberPosition();
        Closed += (_, _) =>
        {
            _tick.Stop();
            _countdown?.Stop();
            AutoClicker.StateChanged -= OnState;
            AutoClicker.Edited -= OnEdited;
            if (_forgetOnClose)
            {
                if (_mouse) S.PanelMouseOpen = false; else S.PanelKeysOpen = false;
                _app.ScheduleSave();
            }
        };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }

    /// <summary>Fermeture par l'appli qui quitte : la fenêtre se rouvrira au prochain démarrage.</summary>
    public void CloseKeepingState()
    {
        _forgetOnClose = false;
        Close();
    }

    // =====================================================================
    //  Mise en page
    // =====================================================================

    private UIElement BuildLayout()
    {
        var stack = new StackPanel();

        // Barre de titre (on la tient pour déplacer la fenêtre) : nom, épingle « toujours devant », fermer.
        var bar = new DockPanel { Margin = new Thickness(0, 0, -8, 10), Background = Brushes.Transparent, Cursor = Cursors.SizeAll };
        bar.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        var close = new Button { Style = (Style)FindResource("CloseCaptionButton"), Content = "", Cursor = Cursors.Hand, ToolTip = "Fermer" };
        close.Click += (_, _) => Close();
        var pin = new Button { Style = (Style)FindResource("CaptionButton"), Cursor = Cursors.Hand };
        void ShowPin()
        {
            pin.Content = Topmost ? "" : "";
            pin.ToolTip = Topmost ? "Toujours devant (cliquer pour désactiver)" : "Garder devant les autres fenêtres";
            pin.Opacity = Topmost ? 1 : 0.55;
        }
        ShowPin();
        pin.Click += (_, _) =>
        {
            Topmost = !Topmost;
            if (_mouse) S.PanelMouseTopmost = Topmost; else S.PanelKeysTopmost = Topmost;
            _app.ScheduleSave();
            ShowPin();
        };
        DockPanel.SetDock(close, Dock.Right);
        DockPanel.SetDock(pin, Dock.Right);
        bar.Children.Add(close);
        bar.Children.Add(pin);
        var icon = new TextBlock { Text = _mouse ? "" : "", FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 15, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        icon.SetResourceReference(TextBlock.ForegroundProperty, "AccentLightBrush");
        var title = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        title.Children.Add(icon);
        title.Children.Add(new TextBlock { Text = _mouse ? "Autoclicker souris" : "Autoclicker clavier", FontWeight = FontWeights.SemiBold, FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
        bar.Children.Add(title);
        stack.Children.Add(bar);

        // État en direct.
        var status = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        status.Children.Add(_led);
        status.Children.Add(_status);
        stack.Children.Add(status);

        stack.Children.Add(_body);
        BuildBody();
        return stack;
    }

    /// <summary>Les réglages (reconstruits si on les change ailleurs, ex. dans la page du launcher).</summary>
    private void BuildBody()
    {
        _body.Children.Clear();

        // Gros bouton : lancer (après 3 s, le temps de mettre la souris où il faut) / arrêter.
        _go = new Button { Style = (Style)FindResource("AccentButton"), Padding = new Thickness(14, 10, 14, 10), FontSize = 14, Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Stretch };
        _go.Click += (_, _) => StartOrStop();
        _body.Children.Add(_go);

        _body.Children.Add(Switch($"Activé (déclencheur : {AutoClicker.Name(_mouse ? S.MouseTrigger : S.KeyTrigger)})", _mouse ? S.MouseOn : S.KeyOn, v =>
        {
            if (_mouse) S.MouseOn = v; else S.KeyOn = v;
            Changed(refresh: true);
        }));

        if (_mouse)
        {
            _body.Children.Add(Label("Bouton"));
            _body.Children.Add(Pills(new[] { ("Left", "Gauche"), ("Right", "Droit"), ("Middle", "Molette") }, S.MouseButton, v => { S.MouseButton = v; Changed(); }));
            _body.Children.Add(Label("Où cliquer"));
            _body.Children.Add(Pills(new[] { ("cursor", "Sous la souris"), ("points", $"Points fixes ({S.MousePoints.Count})") }, S.MouseTarget, v => { S.MouseTarget = v; Changed(); BuildBody(); }));
            if (S.MouseTarget == "points")
            {
                var place = new Button { Content = "Placer les points…", Padding = new Thickness(12, 6, 12, 6), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 0) };
                place.Click += (_, _) => PlacePoints();
                _body.Children.Add(place);
            }
            _body.Children.Add(Slider("Vitesse", 1, 100, S.MouseCps, " clics/s", v => S.MouseCps = v));
        }
        else
        {
            _body.Children.Add(Label("Touche répétée"));
            var key = new Button { Content = AutoClicker.Name("K:" + S.KeyVk), Padding = new Thickness(12, 6, 12, 6), HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 140 };
            key.Click += (_, _) =>
            {
                key.Content = "Appuie sur une touche…";
                AutoClicker.Capture(input => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (input.StartsWith("K:") && input != "K:27" && int.TryParse(input[2..], out int vk)) { S.KeyVk = vk; Changed(); }
                    key.Content = AutoClicker.Name("K:" + S.KeyVk);
                    AutoClicker.Refresh();
                })));
            };
            _body.Children.Add(key);
            _body.Children.Add(Slider("Vitesse", 1, 50, S.KeyRate, " appuis/s", v => S.KeyRate = v));
        }

        var full = new Button { Style = (Style)FindResource("LinkButton"), Content = "Tous les réglages dans le launcher", Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Cursor = Cursors.Hand };
        full.Click += (_, _) => _app.ShowMainWindow("NavAutoClick", fromBigPicture: false);
        _body.Children.Add(full);
        UpdateStatus();
    }

    // =====================================================================
    //  Actions
    // =====================================================================

    private void StartOrStop()
    {
        if (_countdown != null) { _countdown.Stop(); _countdown = null; UpdateStatus(); return; }   // annuler le compte à rebours
        if (Repeater.Running) { Repeater.Stop(); return; }

        // Activé automatiquement : le déclencheur pourra l'arrêter.
        if (_mouse && !S.MouseOn) { S.MouseOn = true; Changed(refresh: true); }
        if (!_mouse && !S.KeyOn) { S.KeyOn = true; Changed(refresh: true); }

        _countLeft = 3;
        _countdown = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _countdown.Tick += (_, _) =>
        {
            if (--_countLeft > 0) { UpdateStatus(); return; }
            _countdown?.Stop();
            _countdown = null;
            Repeater.Start();
            UpdateStatus();
        };
        _countdown.Start();
        UpdateStatus();
    }

    private void PlacePoints()
    {
        AutoClicker.Mouse.Stop();
        var editor = new ClickPointsEditor(S.MousePoints);
        AutoClicker.Paused = true;
        try { editor.ShowDialog(); }
        finally { AutoClicker.Paused = false; }
        S.MousePoints = editor.Points;
        AutoClicker.ResetPoints();
        Changed();
        BuildBody();
    }

    private void Changed(bool refresh = false)
    {
        if (refresh) AutoClicker.Refresh();
        _app.ScheduleSave();
        _app.UpdateBackgroundMode();
        AutoClicker.NotifyEdited(this);
        UpdateStatus();
    }

    private void OnState() => Dispatcher.BeginInvoke(new Action(UpdateStatus));

    /// <summary>Réglage changé ailleurs (page du launcher, autre fenêtre) : on se met à jour (un peu plus tard, pour les curseurs).</summary>
    private void OnEdited(object source)
    {
        if (source == this) return;
        Dispatcher.BeginInvoke(new Action(() => { _rebuild.Stop(); _rebuild.Start(); }));
    }

    private void UpdateStatus()
    {
        bool on = _mouse ? S.MouseOn : S.KeyOn;
        string unit = _mouse ? "clics" : "appuis";
        string key = AutoClicker.Name(_mouse ? S.MouseTrigger : S.KeyTrigger);
        (Color color, string text) = _countdown != null ? (Color.FromRgb(0x38, 0xBD, 0xF8), $"Démarrage dans {_countLeft} s…")
            : Repeater.Running ? (Color.FromRgb(0x22, 0xC5, 0x5E), $"En cours · {Repeater.Count} {unit}")
            : !on ? (Color.FromRgb(0x6B, 0x72, 0x80), "Désactivé")
            : (Color.FromRgb(0xF5, 0x9E, 0x0B), $"Prêt · {key} pour lancer");
        _led.Background = new SolidColorBrush(color);
        _status.Text = text;
        if (_go != null)
            _go.Content = _countdown != null ? $"Annuler ({_countLeft})" : Repeater.Running ? "Arrêter" : "Lancer dans 3 s";
    }

    // =====================================================================
    //  Position (souvenue, et sur le 2e écran la première fois)
    // =====================================================================

    private void PlaceWindow()
    {
        double? px = _mouse ? S.PanelMouseX : S.PanelKeysX, py = _mouse ? S.PanelMouseY : S.PanelKeysY;
        double x = px ?? 0, y = py ?? 0;
        bool known = px.HasValue && py.HasValue
                     && x > SystemParameters.VirtualScreenLeft - 100 && x < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 60
                     && y > SystemParameters.VirtualScreenTop - 20 && y < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 60;
        WindowStartupLocation = WindowStartupLocation.Manual;
        if (known) { Left = x; Top = y; return; }

        // Première ouverture : en haut à droite du 2e écran s'il y en a un, sinon de l'écran principal.
        var screens = System.Windows.Forms.Screen.AllScreens;
        var target = screens.FirstOrDefault(s => !s.Primary) ?? System.Windows.Forms.Screen.PrimaryScreen;
        if (target == null) { Left = 100; Top = 100; return; }
        double scale = 1;
        try { scale = System.Windows.Forms.Screen.PrimaryScreen!.Bounds.Width / SystemParameters.PrimaryScreenWidth; } catch { }
        var area = target.WorkingArea;
        Left = (area.Right / scale) - Width - 24 - (_mouse ? 0 : Width + 12);
        Top = area.Top / scale + 24;
    }

    private void RememberPosition()
    {
        if (!IsLoaded) return;
        if (_mouse) { S.PanelMouseX = Left; S.PanelMouseY = Top; }
        else { S.PanelKeysX = Left; S.PanelKeysY = Top; }
        _app.ScheduleSave();
    }

    // =====================================================================
    //  Petits éléments
    // =====================================================================

    private TextBlock Label(string text) => new()
    {
        Text = text, FontSize = 12, Margin = new Thickness(0, 12, 0, 6), Foreground = (Brush)FindResource("SubtleTextBrush"),
    };

    private CheckBox Switch(string text, bool value, Action<bool> onChange)
    {
        var box = new CheckBox { Style = (Style)FindResource("SmallSwitch"), Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, IsChecked = value, Margin = new Thickness(0, 12, 0, 0) };
        box.Click += (_, _) => onChange(box.IsChecked == true);
        return box;
    }

    private WrapPanel Pills((string Value, string Text)[] options, string current, Action<string> onChange)
    {
        var panel = new WrapPanel();
        string group = Guid.NewGuid().ToString("N");
        foreach (var (value, text) in options)
        {
            var pill = new RadioButton { Style = (Style)FindResource("TabPill"), Content = text, GroupName = group, IsChecked = value == current, Margin = new Thickness(0, 0, 6, 6), FontSize = 12 };
            pill.Checked += (_, _) => onChange(value);
            panel.Children.Add(pill);
        }
        return panel;
    }

    private FrameworkElement Slider(string text, double min, double max, double value, string unit, Action<double> set)
    {
        var head = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        head.Children.Add(new TextBlock { Text = text, FontSize = 12, Foreground = (Brush)FindResource("SubtleTextBrush") });
        var shown = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right };
        head.Children.Add(shown);
        var slider = new Slider { Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max), IsSnapToTickEnabled = true, TickFrequency = 1, Margin = new Thickness(0, 6, 0, 0) };
        shown.Text = slider.Value.ToString("0") + unit;
        slider.ValueChanged += (_, _) => { set(slider.Value); shown.Text = slider.Value.ToString("0") + unit; Changed(); };
        var stack = new StackPanel();
        stack.Children.Add(head);
        stack.Children.Add(slider);
        return stack;
    }
}
