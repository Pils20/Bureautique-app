using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace BureautiqueApp;

/// <summary>
/// Assistant du premier lancement (pour les amis ou un nouveau PC) : 3 écrans.
///  1. Thème : couleur d'accent + thème de saison.
///  2. Écran : sur quel écran ouvrir le launcher et poser les widgets, et passer à la fréquence max.
///  3. Widgets : horloge, météo, musique, post-it, rendus…, sur le bureau ou au premier plan.
/// Rien n'est obligatoire : « Passer » garde les réglages par défaut.
/// </summary>
public sealed class FirstRunWindow : Window
{
    private readonly AppController _app;
    private int _step;
    private readonly ContentControl _body = new();
    private readonly TextBlock _stepText = new() { FontSize = 12 };
    private readonly Button _back = new() { Content = "Retour", Padding = new Thickness(16, 7, 16, 7) };
    private readonly Button _next = new() { Content = "Suivant", Padding = new Thickness(18, 7, 18, 7) };
    private readonly Border[] _dots = new Border[3];

    // Choix de l'utilisateur
    private string _accent;
    private string _theme;
    private bool _themeAuto;
    private string _monitor = "";
    private bool _maxHz = true;
    private WidgetMode _widgetMode = WidgetMode.Desktop;
    private readonly HashSet<WidgetKind> _widgets = new() { WidgetKind.Clock, WidgetKind.Music };
    private readonly TextBox _cityBox = new() { Width = 220 };
    private readonly TextBlock _status = new() { FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0x70, 0x7A)), Margin = new Thickness(0, 8, 0, 0) };

    private static readonly string[] Accents =
    {
        "#8B5CF6", "#3B82F6", "#06B6D4", "#10B981", "#84CC16", "#F59E0B", "#F97316", "#EF4444", "#EC4899", "#A855F7",
    };

    public FirstRunWindow(AppController app)
    {
        _app = app;
        _accent = app.Config.Appearance.Accent;
        _theme = app.Config.Appearance.Theme;
        _themeAuto = app.Config.Appearance.ThemeAuto;
        _monitor = DisplayManager.GetMonitors().FirstOrDefault(m => m.IsPrimary)?.DeviceName ?? "";

        Title = "Bienvenue dans BlopbLauncher";
        Width = 760;
        Height = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize;
        Background = Brushes.Transparent;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        FontSize = 13;
        SetResourceReference(ForegroundProperty, "TextBrush");
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 40, GlassFrameThickness = new Thickness(-1), ResizeBorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false,
        });

        Content = BuildFrame();
        WindowEffects.Attach(this);
        _back.Click += (_, _) => Go(_step - 1);
        _next.Click += async (_, _) =>
        {
            if (_step < 2) Go(_step + 1);
            else await FinishAsync();
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Skip(); };
        Go(0);
    }

    // =====================================================================
    //  Cadre : titre, points d'étape, contenu, boutons
    // =====================================================================

    private UIElement BuildFrame()
    {
        var root = new DockPanel { Margin = new Thickness(30, 22, 30, 22) };

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
        var skip = new Button { Content = "Passer", Padding = new Thickness(12, 5, 12, 5), FontSize = 12 };
        WindowChrome.SetIsHitTestVisibleInChrome(skip, true);
        skip.Click += (_, _) => Skip();
        DockPanel.SetDock(skip, Dock.Right);
        header.Children.Add(skip);
        var titles = new StackPanel();
        var title = new TextBlock { Text = "Bienvenue dans BlopbLauncher 👋", FontSize = 24, FontWeight = FontWeights.SemiBold };
        title.SetResourceReference(TextBlock.FontFamilyProperty, "TitleFont");
        titles.Children.Add(title);
        _stepText.SetResourceReference(TextBlock.ForegroundProperty, "SubtleTextBrush");
        titles.Children.Add(_stepText);
        header.Children.Add(titles);
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);

        var footer = new DockPanel { Margin = new Thickness(0, 16, 0, 0) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        _next.SetResourceReference(StyleProperty, "AccentButton");
        _back.Margin = new Thickness(0, 0, 8, 0);
        buttons.Children.Add(_back);
        buttons.Children.Add(_next);
        DockPanel.SetDock(buttons, Dock.Right);
        footer.Children.Add(buttons);
        var dots = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        for (int i = 0; i < 3; i++)
        {
            _dots[i] = new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(4.5), Margin = new Thickness(0, 0, 8, 0) };
            dots.Children.Add(_dots[i]);
        }
        footer.Children.Add(dots);
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _body };
        root.Children.Add(scroll);

        var frame = new Border { Child = root };
        frame.SetResourceReference(Border.BackgroundProperty, "WindowTintBrush");
        return frame;
    }

    private void Go(int step)
    {
        _step = Math.Clamp(step, 0, 2);
        _status.Text = "";
        _stepText.Text = _step switch
        {
            0 => "Étape 1 sur 3 · Choisis ton style",
            1 => "Étape 2 sur 3 · Ton écran",
            _ => "Étape 3 sur 3 · Tes widgets",
        };
        _body.Content = _step switch { 0 => ThemeStep(), 1 => ScreenStep(), _ => WidgetsStep() };
        _back.Visibility = _step == 0 ? Visibility.Hidden : Visibility.Visible;
        _next.Content = _step == 2 ? "C'est parti !" : "Suivant";
        for (int i = 0; i < 3; i++)
        {
            if (i == _step) _dots[i].SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            else _dots[i].Background = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
            _dots[i].Width = i == _step ? 22 : 9;
        }
    }

    /// <summary>Ces contrôles sont réutilisés d'un écran à l'autre : on les retire de l'ancien avant de les remettre.</summary>
    private static T Detach<T>(T element) where T : FrameworkElement
    {
        if (element.Parent is Panel panel) panel.Children.Remove(element);
        return element;
    }

    private static TextBlock Section(string text) => new()
    {
        Text = text, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 10),
    };

    private TextBlock Hint(string text)
    {
        var t = new TextBlock { Text = text, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
        t.SetResourceReference(TextBlock.ForegroundProperty, "SubtleTextBrush");
        return t;
    }

    /// <summary>Une « tuile » cliquable (sélectionnée = bordure de la couleur d'accent).</summary>
    private Border Tile(string title, string subtitle, bool selected, Action onClick, double width = 200)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        if (subtitle.Length > 0)
        {
            var sub = new TextBlock { Text = subtitle, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) };
            sub.SetResourceReference(TextBlock.ForegroundProperty, "SubtleTextBrush");
            panel.Children.Add(sub);
        }
        var b = new Border
        {
            Width = width, Padding = new Thickness(14, 11, 14, 11), Margin = new Thickness(0, 0, 10, 10),
            CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(selected ? 2 : 1), Cursor = Cursors.Hand,
            Background = new SolidColorBrush(Color.FromArgb(selected ? (byte)0x26 : (byte)0x12, 0xFF, 0xFF, 0xFF)),
            Child = panel,
        };
        if (selected) b.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
        else b.BorderBrush = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
        b.MouseLeftButtonUp += (_, _) => onClick();
        return b;
    }

    // =====================================================================
    //  1. Thème
    // =====================================================================

    private UIElement ThemeStep()
    {
        var s = new StackPanel();
        s.Children.Add(Section("Couleur principale"));
        var swatches = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
        foreach (var hex in Accents)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            bool sel = string.Equals(hex, _accent, StringComparison.OrdinalIgnoreCase);
            var sw = new Border
            {
                Width = 38, Height = 38, CornerRadius = new CornerRadius(19), Margin = new Thickness(0, 0, 10, 0), Cursor = Cursors.Hand,
                Background = new SolidColorBrush(color),
                BorderBrush = Brushes.White, BorderThickness = new Thickness(sel ? 3 : 0),
            };
            sw.MouseLeftButtonUp += (_, _) => { _accent = hex; PreviewTheme(); Go(0); };
            swatches.Children.Add(sw);
        }
        s.Children.Add(swatches);

        s.Children.Add(Section("Thème"));
        s.Children.Add(Hint("Les thèmes de saison changent les couleurs et ajoutent des décors (neige, guirlandes, montagnes…). Tu pourras changer quand tu veux dans « Thèmes »."));
        var tiles = new WrapPanel();
        tiles.Children.Add(Tile("Automatique", "Suit la saison et les fêtes", _themeAuto, () => { _themeAuto = true; PreviewTheme(); Go(0); }, 210));
        foreach (var t in ThemeCatalog.All)
        {
            var theme = t;
            tiles.Children.Add(Tile(theme.Name, theme.Description, !_themeAuto && _theme == theme.Key,
                () => { _themeAuto = false; _theme = theme.Key; PreviewTheme(); Go(0); }, 210));
        }
        s.Children.Add(tiles);
        return s;
    }

    /// <summary>Applique le choix tout de suite (on voit le résultat sur cette fenêtre).</summary>
    private void PreviewTheme()
    {
        var a = _app.Config.Appearance;
        a.Accent = _accent;
        a.Theme = _theme;
        a.ThemeAuto = _themeAuto;
        ThemeManager.Apply(a);
    }

    // =====================================================================
    //  2. Écran
    // =====================================================================

    private UIElement ScreenStep()
    {
        var s = new StackPanel();
        var monitors = DisplayManager.GetMonitors();
        s.Children.Add(Section("Sur quel écran ?"));
        s.Children.Add(Hint("Le launcher s'ouvrira sur cet écran et tes widgets y seront posés."));
        var tiles = new WrapPanel();
        int i = 1;
        foreach (var m in monitors)
        {
            var mon = m;
            var mode = DisplayManager.GetCurrentMode(m.DeviceName);
            var best = DisplayManager.GetModes(m.DeviceName)
                .Where(x => mode == null || (x.Width == mode.Value.Width && x.Height == mode.Value.Height))
                .OrderByDescending(x => x.Frequency).FirstOrDefault();
            string info = mode is { } cur ? $"{cur.Width}×{cur.Height} · {cur.Frequency} Hz" : "";
            if (mode is { } c2 && best.Frequency > c2.Frequency) info += $" (jusqu'à {best.Frequency} Hz)";
            tiles.Children.Add(Tile($"Écran {i++}{(m.IsPrimary ? " · principal" : "")}", $"{m.Description}\n{info}",
                _monitor == m.DeviceName, () => { _monitor = mon.DeviceName; Go(1); }, 300));
        }
        s.Children.Add(tiles);

        if (GpuVendor.IsHybrid)
        {
            // Portable à deux cartes graphiques : changer les Hz ici peut figer l'appli au premier lancement.
            _maxHz = false;
            s.Children.Add(Hint("\nPC à deux cartes graphiques : tu pourras monter la fréquence (Hz) dans la page « Affichage »."));
        }
        else
        {
            var hz = new CheckBox { IsChecked = _maxHz, Margin = new Thickness(0, 10, 0, 0) };
            hz.SetResourceReference(StyleProperty, "SmallSwitch");
            hz.Content = new TextBlock { Text = "Passer cet écran à sa fréquence maximale (plus fluide, sans changer la résolution)", TextWrapping = TextWrapping.Wrap };
            hz.Click += (_, _) => _maxHz = hz.IsChecked == true;
            s.Children.Add(hz);
        }
        s.Children.Add(Hint("\nTa carte graphique a été détectée : " + (GpuVendor.Name.Length > 0 ? GpuVendor.Name : "inconnue") +
                            (GpuVendor.Current is GpuVendor.Kind.Amd or GpuVendor.Kind.Nvidia
                                ? ". Les réglages de couleurs (saturation comprise) marchent avec son pilote."
                                : ". Gamma, contraste et couleurs marcheront ; la saturation dépend du pilote AMD ou NVIDIA.")));
        return s;
    }

    // =====================================================================
    //  3. Widgets
    // =====================================================================

    private UIElement WidgetsStep()
    {
        var s = new StackPanel();
        s.Children.Add(Section("Quels widgets sur ton bureau ?"));
        s.Children.Add(Hint("Tu pourras les déplacer à la souris, les redimensionner et en ajouter d'autres (GIF, compte à rebours…) dans « Widgets »."));
        var tiles = new WrapPanel();
        void Add(WidgetKind kind, string name, string desc)
        {
            tiles.Children.Add(Tile(name, desc, _widgets.Contains(kind), () =>
            {
                if (!_widgets.Remove(kind)) _widgets.Add(kind);
                Go(2);
            }, 210));
        }
        Add(WidgetKind.Clock, "Horloge", "Heure et date");
        Add(WidgetKind.Weather, "Météo", "La ville de ton choix");
        Add(WidgetKind.Music, "Musique", "Titre en cours, pause, volume");
        Add(WidgetKind.Note, "Post-it", "Une note toujours visible");
        Add(WidgetKind.Deadlines, "Prochains rendus", "Tes deadlines avec compte à rebours");
        Add(WidgetKind.Cube, "Fidget cube", "Un jouet anti-stress en 3D");
        s.Children.Add(tiles);

        if (_widgets.Contains(WidgetKind.Weather))
        {
            var city = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 6) };
            city.Children.Add(new TextBlock { Text = "Ville pour la météo :", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
            city.Children.Add(Detach(_cityBox));
            s.Children.Add(city);
        }

        s.Children.Add(Section("Où les mettre ?"));
        var modes = new WrapPanel();
        modes.Children.Add(Tile("Sur le bureau", "Derrière tes fenêtres, comme des gadgets", _widgetMode == WidgetMode.Desktop,
            () => { _widgetMode = WidgetMode.Desktop; Go(2); }, 260));
        modes.Children.Add(Tile("Toujours au premier plan", "Par-dessus tout, même en jeu fenêtré", _widgetMode == WidgetMode.TopMost,
            () => { _widgetMode = WidgetMode.TopMost; Go(2); }, 260));
        s.Children.Add(modes);
        s.Children.Add(Detach(_status));
        return s;
    }

    // =====================================================================
    //  Fin
    // =====================================================================

    private async System.Threading.Tasks.Task FinishAsync()
    {
        _next.IsEnabled = false;
        try
        {
            PreviewTheme();
            _app.Config.StartMonitor = _monitor;

            if (_maxHz && !GpuVendor.IsHybrid && _monitor.Length > 0 && DisplayManager.GetCurrentMode(_monitor) is { } cur)
            {
                var best = DisplayManager.GetModes(_monitor)
                    .Where(x => x.Width == cur.Width && x.Height == cur.Height)
                    .OrderByDescending(x => x.Frequency).FirstOrDefault();
                if (best.Frequency > cur.Frequency) DisplayManager.Commit(_monitor, best);
            }

            // Widgets en colonne sur le bord droit de l'écran choisi.
            var screen = System.Windows.Forms.Screen.AllScreens.FirstOrDefault(sc => sc.DeviceName == _monitor)
                         ?? System.Windows.Forms.Screen.PrimaryScreen!;
            double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            var area = screen.WorkingArea;
            double x = area.Right / dpi - 380, y = area.Top / dpi + 30;

            foreach (var kind in new[] { WidgetKind.Clock, WidgetKind.Weather, WidgetKind.Music, WidgetKind.Note, WidgetKind.Deadlines, WidgetKind.Cube })
            {
                if (!_widgets.Contains(kind)) continue;
                var config = new WidgetConfig { Kind = kind, Mode = _widgetMode };
                if (kind == WidgetKind.Note) config.Text = "Clique ici pour écrire…";
                if (kind == WidgetKind.Weather)
                {
                    string city = _cityBox.Text.Trim();
                    if (city.Length == 0) continue;
                    var place = await WidgetContent.GeocodeAsync(city);
                    if (place is not { } p) { _status.Text = $"Ville « {city} » introuvable : la météo pourra être ajoutée plus tard dans « Widgets »."; continue; }
                    config.City = p.Name;
                    config.Latitude = p.Lat;
                    config.Longitude = p.Lon;
                    _app.Config.HomeWeatherCity = p.Name; // même ville pour la météo de l'accueil
                    _app.Config.HomeWeatherLat = p.Lat;
                    _app.Config.HomeWeatherLon = p.Lon;
                }
                config.X = (int)x;
                config.Y = (int)y;
                if (_app.AddWidget(config, keepPosition: true)) y += kind is WidgetKind.Cube ? 370 : 180;
                if (y > area.Bottom / dpi - 200) { y = area.Top / dpi + 30; x -= 360; }
            }

            _app.Config.FirstRunDone = true;
            _app.Config.Save();
            DialogResult = true;
        }
        catch (Exception ex)
        {
            // On ne bloque jamais le démarrage : on ferme, le reste se règle dans l'appli.
            System.Diagnostics.Debug.WriteLine(ex);
            _app.Config.FirstRunDone = true;
            _app.Config.Save();
            DialogResult = true;
        }
    }

    private void Skip()
    {
        _app.Config.FirstRunDone = true;
        _app.Config.Save();
        DialogResult = false;
    }
}
