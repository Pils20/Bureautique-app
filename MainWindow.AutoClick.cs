using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace BureautiqueApp;

/// <summary>
/// Page « Autoclicker » (catégorie FREE) : souris et clavier, chacun avec son déclencheur
/// (une touche qui lance / arrête, ou un bouton à maintenir), sa vitesse, sa variation et sa limite.
/// Le moteur est dans AutoClicker.cs et continue de tourner quand la fenêtre est fermée.
/// </summary>
public partial class MainWindow
{
    private readonly DispatcherTimer _acTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private TextBlock? _acMouseStatus, _acKeyStatus, _acTestText;
    private Border? _acMouseLed, _acKeyLed;
    private readonly Queue<DateTime> _acTestClicks = new();
    private int _acTestTotal;

    private readonly DispatcherTimer _acRebuild = new() { Interval = TimeSpan.FromMilliseconds(250) };

    private void InitAutoClick()
    {
        BuildAutoClickCards();
        // Réglage changé dans une fenêtre externe : on redessine la page (un peu plus tard, pour les curseurs qu'on fait glisser).
        AutoClicker.Edited += OnAutoClickEdited;
        _acRebuild.Tick += (_, _) => { _acRebuild.Stop(); BuildAutoClickCards(); };
        AutoClicker.StateChanged += OnAutoClickState;
        _acTimer.Tick += (_, _) => UpdateAutoClickStatus();
        AutoClickPage.IsVisibleChanged += (_, _) =>
        {
            if (AutoClickPage.IsVisible) { _acTimer.Start(); UpdateAutoClickStatus(); }
            else _acTimer.Stop();
        };
        UpdateAutoClickStatus();
    }

    private void OnAutoClickEdited(object source)
    {
        if (source == this) return;
        Dispatcher.BeginInvoke(new Action(() => { _acRebuild.Stop(); _acRebuild.Start(); }));
    }

    private void BuildAutoClickCards()
    {
        var s = _app.Config.AutoClick;
        AutoClickRoot.Children.Clear();

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        var mouse = BuildMouseCard(s);
        var keys = BuildKeyCard(s);
        Grid.SetColumn(keys, 2);
        grid.Children.Add(mouse);
        grid.Children.Add(keys);
        AutoClickRoot.Children.Add(grid);
        AutoClickRoot.Children.Add(BuildTestZone());
        UpdateAutoClickStatus();
    }

    private void CloseAutoClick()
    {
        AutoClicker.StateChanged -= OnAutoClickState;
        AutoClicker.Edited -= OnAutoClickEdited;
        _acTimer.Stop();
        _acRebuild.Stop();
    }

    private void OnAutoClickState() => Dispatcher.BeginInvoke(new Action(UpdateAutoClickStatus));

    // =====================================================================
    //  Cartes
    // =====================================================================

    private Border BuildMouseCard(AutoClickSettings s)
    {
        var stack = AcHeader("", "Souris", out _acMouseLed, out _acMouseStatus);
        stack.Children.Add(ExternalButton(mouse: true));

        stack.Children.Add(AcSwitch("Activé", s.MouseOn, v => { s.MouseOn = v; AutoClickChanged(); }));

        stack.Children.Add(AcLabel("Bouton à cliquer"));
        stack.Children.Add(AcPills("acbtn", new[] { ("Left", "Gauche"), ("Right", "Droit"), ("Middle", "Molette"), ("WheelUp", "Molette ↑"), ("WheelDown", "Molette ↓") },
            s.MouseButton, v => { s.MouseButton = v; _app.ScheduleSave(); }));

        // Où cliquer : sous la souris, ou sur des points fixes placés à l'écran.
        stack.Children.Add(AcLabel("Où cliquer"));
        var pointsPanel = BuildPointsPanel(s);
        stack.Children.Add(AcPills("actarget", new[] { ("cursor", "Là où est la souris"), ("points", "Points fixes sur l'écran") },
            s.MouseTarget, v =>
            {
                s.MouseTarget = v;
                pointsPanel.Visibility = v == "points" ? Visibility.Visible : Visibility.Collapsed;
                _app.ScheduleSave();
            }));
        pointsPanel.Visibility = s.MouseTarget == "points" ? Visibility.Visible : Visibility.Collapsed;
        stack.Children.Add(pointsPanel);

        stack.Children.Add(AcLabel("Mode"));
        stack.Children.Add(AcPills("acmode", new[] { ("toggle", "Appuyer pour lancer / arrêter"), ("hold", "Rester appuyé") },
            s.MouseMode, v => { s.MouseMode = v; AutoClickChanged(); }));

        stack.Children.Add(AcLabel("Déclencheur"));
        stack.Children.Add(AcTrigger(() => s.MouseTrigger, v => { s.MouseTrigger = v; AutoClickChanged(); },
            "En mode « Rester appuyé », choisis le même bouton que celui à cliquer (ex. Clic gauche) pour une rafale tant que tu le maintiens."));

        stack.Children.Add(AcSlider("Vitesse", 1, 100, s.MouseCps, " clics/s", v => s.MouseCps = v));
        stack.Children.Add(AcSlider("Variation aléatoire", 0, 50, s.MouseJitter, " %", v => s.MouseJitter = (int)v));
        stack.Children.Add(AcSlider("Limite (0 = illimité)", 0, 1000, s.MouseLimit, " clics", v => s.MouseLimit = (int)v));
        stack.Children.Add(AcSwitch("Double-clic", s.MouseDouble, v => { s.MouseDouble = v; _app.ScheduleSave(); }));

        return new Border { Style = (Style)FindResource("Card"), Child = stack, VerticalAlignment = VerticalAlignment.Top };
    }

    private Border BuildKeyCard(AutoClickSettings s)
    {
        var stack = AcHeader("", "Clavier", out _acKeyLed, out _acKeyStatus);
        stack.Children.Add(ExternalButton(mouse: false));

        stack.Children.Add(AcSwitch("Activé", s.KeyOn, v => { s.KeyOn = v; AutoClickChanged(); }));

        stack.Children.Add(AcLabel("Touche à répéter"));
        stack.Children.Add(AcTrigger(() => "K:" + s.KeyVk, v =>
        {
            if (v.StartsWith("K:") && int.TryParse(v[2..], out int vk)) { s.KeyVk = vk; AutoClickChanged(); }
            else ToastWindow.Notify("Choisis une touche du clavier pour la répétition.");
        }, null));

        stack.Children.Add(AcLabel("Mode"));
        stack.Children.Add(AcPills("ackmode", new[] { ("toggle", "Appuyer pour lancer / arrêter"), ("hold", "Rester appuyé") },
            s.KeyMode, v => { s.KeyMode = v; AutoClickChanged(); }));

        stack.Children.Add(AcLabel("Déclencheur"));
        stack.Children.Add(AcTrigger(() => s.KeyTrigger, v => { s.KeyTrigger = v; AutoClickChanged(); },
            "En mode « Rester appuyé », choisis la même touche que celle à répéter pour qu'elle se répète tant que tu la maintiens."));

        stack.Children.Add(AcSlider("Vitesse", 1, 50, s.KeyRate, " appuis/s", v => s.KeyRate = v));
        stack.Children.Add(AcSlider("Variation aléatoire", 0, 50, s.KeyJitter, " %", v => s.KeyJitter = (int)v));
        stack.Children.Add(AcSlider("Limite (0 = illimité)", 0, 1000, s.KeyLimit, " appuis", v => s.KeyLimit = (int)v));

        return new Border { Style = (Style)FindResource("Card"), Child = stack, VerticalAlignment = VerticalAlignment.Top };
    }

    /// <summary>
    /// Réglages du mode « points fixes » : placer les ronds à l'écran, clics par point, souris remise en place.
    /// </summary>
    private FrameworkElement BuildPointsPanel(AutoClickSettings s)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        var info = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8), Foreground = (Brush)FindResource("SubtleTextBrush") };
        void ShowInfo() => info.Text = s.MousePoints.Count switch
        {
            0 => "Aucun point placé : clique sur « Placer les points » et glisse les ronds là où il faut cliquer.",
            1 => "1 point placé. Les clics se font dessus, ta souris reste libre.",
            int n => $"{n} points placés, cliqués dans l'ordre (1, 2, 3…) puis on recommence.",
        };
        ShowInfo();
        panel.Children.Add(info);

        var place = UiButton("Placer les points…", "\uE7C9", (_, _) =>
        {
            AutoClicker.Mouse.Stop();   // pas de clics pendant qu'on déplace les ronds
            var editor = new ClickPointsEditor(s.MousePoints);
            AutoClicker.Paused = true;
            try { editor.ShowDialog(); }
            finally { AutoClicker.Paused = false; }
            s.MousePoints = editor.Points;   // nouvelle liste (le fil des clics n'est jamais gêné)
            AutoClicker.ResetPoints();
            _app.ScheduleSave();
            AutoClicker.NotifyEdited(this);
            ShowInfo();
        });
        place.HorizontalAlignment = HorizontalAlignment.Left;
        panel.Children.Add(place);

        panel.Children.Add(AcSlider("Clics sur chaque point avant de passer au suivant", 1, 50, Math.Max(1, s.ClicksPerPoint), " clic(s)", v => s.ClicksPerPoint = (int)v));
        panel.Children.Add(AcSwitch("Remettre la souris à sa place après chaque clic", s.ReturnCursor, v => { s.ReturnCursor = v; _app.ScheduleSave(); }));
        return panel;
    }

    /// <summary>Zone de test : clique (ou fais défiler) dedans pour mesurer la vitesse réelle.</summary>
    private FrameworkElement BuildTestZone()
    {
        _acTestText = new TextBlock
        {
            Text = "Zone de test : place la souris ici et lance l'autoclicker", FontSize = 14, FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center,
        };
        var zone = new ContentControl
        {
            Style = (Style)FindResource("HoverCard"), Content = _acTestText, Height = 120, Margin = new Thickness(0, 14, 0, 0),
            Cursor = Cursors.Cross, ToolTip = "Compte les clics et la molette reçus ici (clic droit = remise à zéro)",
        };
        void Count()
        {
            var now = DateTime.Now;
            _acTestClicks.Enqueue(now);
            _acTestTotal++;
            UpdateTestZone();
        }
        zone.PreviewMouseDown += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Right && !AutoClicker.Mouse.Running) { _acTestTotal = 0; _acTestClicks.Clear(); UpdateTestZone(); }
            else Count();
            e.Handled = true;
        };
        zone.PreviewMouseWheel += (_, e) => { Count(); e.Handled = true; };
        return zone;
    }

    private void UpdateTestZone()
    {
        if (_acTestText == null) return;
        var limit = DateTime.Now.AddSeconds(-1);
        while (_acTestClicks.Count > 0 && _acTestClicks.Peek() < limit) _acTestClicks.Dequeue();
        _acTestText.Text = _acTestTotal == 0
            ? "Zone de test : place la souris ici et lance l'autoclicker"
            : $"{_acTestClicks.Count} clics/s   ·   {_acTestTotal} au total";
    }

    // =====================================================================
    //  Petits éléments
    // =====================================================================

    private StackPanel AcHeader(string icon, string title, out Border led, out TextBlock status)
    {
        var stack = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var badge = new Border
        {
            Width = 30, Height = 30, CornerRadius = new CornerRadius(8),
            Child = new TextBlock { Text = icon, FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        badge.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
        ((TextBlock)badge.Child).SetResourceReference(TextBlock.ForegroundProperty, "AccentLightBrush");
        head.Children.Add(badge);

        led = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        status = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        right.Children.Add(led);
        right.Children.Add(status);
        DockPanel.SetDock(right, Dock.Right);
        head.Children.Add(right);
        head.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 15, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        // ordre du DockPanel : badge à gauche, statut à droite, titre au milieu
        head.Children.Remove(right);
        head.Children.Insert(1, right);
        DockPanel.SetDock(badge, Dock.Left);
        stack.Children.Add(head);
        return stack;
    }

    /// <summary>« Fenêtre externe » : la petite fenêtre à poser sur un 2e écran, utilisable sans le launcher.</summary>
    private FrameworkElement ExternalButton(bool mouse)
    {
        var b = UiButton("Fenêtre externe", "\uE8A7", (_, _) => _app.ShowAutoClickPanel(mouse));
        b.HorizontalAlignment = HorizontalAlignment.Left;
        b.Margin = new Thickness(0, 0, 0, 6);
        b.ToolTip = "Ouvre une petite fenêtre à part (à mettre sur ton 2e écran). Elle reste ouverte même si tu fermes le launcher.";
        return b;
    }

    private TextBlock AcLabel(string text) => new()
    {
        Text = text, FontSize = 12, Margin = new Thickness(0, 12, 0, 6), Foreground = (Brush)FindResource("SubtleTextBrush"),
    };

    private CheckBox AcSwitch(string text, bool value, Action<bool> onChange)
    {
        var box = new CheckBox { Style = (Style)FindResource("Switch"), Content = new TextBlock { Text = text, FontWeight = FontWeights.SemiBold }, IsChecked = value, Margin = new Thickness(0, 4, 0, 0) };
        box.Click += (_, _) => { onChange(box.IsChecked == true); AutoClicker.NotifyEdited(this); };
        return box;
    }

    private WrapPanel AcPills(string group, (string Value, string Text)[] options, string current, Action<string> onChange)
    {
        var panel = new WrapPanel();
        string name = group + Guid.NewGuid().ToString("N");
        foreach (var (value, text) in options)
        {
            var pill = new RadioButton
            {
                Style = (Style)FindResource("TabPill"), Content = text, GroupName = name, IsChecked = value == current,
                Margin = new Thickness(0, 0, 6, 6), FontSize = 12,
            };
            pill.Checked += (_, _) => { onChange(value); AutoClicker.NotifyEdited(this); };
            panel.Children.Add(pill);
        }
        return panel;
    }

    /// <summary>Bouton qui affiche une touche ; clic = « appuie sur une touche ou un bouton de souris… ».</summary>
    private FrameworkElement AcTrigger(Func<string> get, Action<string> set, string? hint)
    {
        var button = new Button { HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 180, Padding = new Thickness(14, 7, 14, 7) };
        void Show() => button.Content = AutoClicker.Name(get());
        Show();
        button.Click += (_, _) =>
        {
            button.Content = "Appuie sur une touche ou un bouton…";
            AutoClicker.Capture(input => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (input != "K:27") set(input);   // Échap = annuler
                Show();
                AutoClicker.Refresh();
            })));
        };
        if (hint == null) return button;
        var stack = new StackPanel();
        stack.Children.Add(button);
        stack.Children.Add(new TextBlock
        {
            Text = hint, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0),
            Foreground = (Brush)FindResource("SubtleTextBrush"),
        });
        return stack;
    }

    private FrameworkElement AcSlider(string text, double min, double max, double value, string unit, Action<double> set)
    {
        var row = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        row.Children.Add(new TextBlock { Text = text, FontSize = 12, Foreground = (Brush)FindResource("SubtleTextBrush") });
        var shown = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right };
        row.Children.Add(shown);
        var slider = new Slider { Minimum = min, Maximum = max, Value = value, IsSnapToTickEnabled = true, TickFrequency = 1, Margin = new Thickness(0, 6, 0, 0) };
        void Show() => shown.Text = (slider.Value == 0 && text.StartsWith("Limite") ? "illimité" : slider.Value.ToString("0") + unit);
        Show();
        slider.ValueChanged += (_, _) => { set(slider.Value); Show(); _app.ScheduleSave(); AutoClicker.NotifyEdited(this); };
        var stack = new StackPanel();
        stack.Children.Add(row);
        stack.Children.Add(slider);
        return stack;
    }

    private void AutoClickChanged()
    {
        AutoClicker.NotifyEdited(this);
        AutoClicker.Refresh();
        _app.ScheduleSave();
        _app.UpdateBackgroundMode();   // autoclicker actif : pas de mode économie (il doit rester précis)
        UpdateAutoClickStatus();
    }

    private void UpdateAutoClickStatus()
    {
        var s = _app.Config.AutoClick;
        Show(_acMouseLed, _acMouseStatus, s.MouseOn, AutoClicker.Mouse, s.MouseTrigger, s.MouseMode, "clics");
        Show(_acKeyLed, _acKeyStatus, s.KeyOn, AutoClicker.Keys, s.KeyTrigger, s.KeyMode, "appuis");
        UpdateTestZone();

        static void Show(Border? led, TextBlock? status, bool on, AutoClicker.Repeater r, string trigger, string mode, string unit)
        {
            if (led == null || status == null) return;
            string key = AutoClicker.Name(trigger);
            (Color color, string text) = !on ? (Color.FromRgb(0x6B, 0x72, 0x80), "Désactivé")
                : r.Running ? (Color.FromRgb(0x22, 0xC5, 0x5E), $"En cours · {r.Count} {unit}")
                : (Color.FromRgb(0xF5, 0x9E, 0x0B), mode == "hold" ? $"Prêt · maintiens {key}" : $"Prêt · {key} pour lancer");
            led.Background = new SolidColorBrush(color);
            status.Text = text;
        }
    }
}
