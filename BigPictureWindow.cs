using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using BureautiqueApp.PcTools;

namespace BureautiqueApp;

/// <summary>
/// Mode « Big Picture » : le launcher en plein écran, façon console.
/// Jeux, launchers et applis détectés tout seuls et rangés par onglets, pilotable à la manette, au clavier ou à la souris.
/// </summary>
public sealed class BigPictureWindow : Window
{
    private const string HomeTab = "Accueil";
    private const string QuitTab = "Quitter";
    private const string LauncherTab = "Launcher";

    private readonly AppController _app;
    private BigPictureSettings S => _app.Config.BigPicture;

    private List<BpItem> _items = new();

    /// <summary>Dernière liste trouvée, gardée pour la session : le mode Big Picture se rouvre instantanément (on revérifie derrière).</summary>
    private static List<BpItem>? s_lastItems;
    private string _tab = HomeTab;
    private readonly Dictionary<string, Button> _tabButtons = new();
    private readonly StackPanel _tabStrip = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly StackPanel _page = new() { Margin = new Thickness(70, 10, 70, 40) };
    private readonly ScrollViewer _scroll;
    private readonly Grid _main = new();
    private readonly Grid _overlay = new() { Visibility = Visibility.Collapsed };
    private readonly Border _toast;
    private readonly TextBlock _toastText = new() { FontSize = 17, Foreground = Brushes.White };
    private readonly TextBox _search;
    private readonly TextBlock _clock = new() { FontSize = 26, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _date = new() { FontSize = 13, Opacity = 0.65, Foreground = Brushes.White };
    private readonly TextBlock _battery = new() { FontSize = 15, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 22, 0) };
    private readonly TextBlock _padIcon = new() { Text = "", FontSize = 20, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 22, 0), Opacity = 0.3, ToolTip = "Manette" };
    private readonly TextBlock _hints = new() { FontSize = 14, Opacity = 0.6, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly System.Windows.Shapes.Ellipse _glow;
    private readonly GamepadInput _pad = new();
    private readonly ScaleTransform _scale = new(1, 1);
    private readonly DispatcherTimer _clockTimer = new() { Interval = TimeSpan.FromSeconds(10) };
    private AppCatalog.Watcher? _watcher;
    private Storyboard? _glowStory;
    private bool _wasInGame;
    private bool _scanning;
    private bool _closed;
    private Action? _overlayBack;

    // Page du launcher affichée ici (la vraie, prêtée par la fenêtre du launcher qui reste invisible).
    private readonly Grid _hostArea = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(70, 0, 70, 16) };
    private readonly Border _hostSlot = new();
    private readonly TextBlock _hostTitle = new() { FontSize = 15, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center };
    private MainWindow? _hostWindow;
    private FrameworkElement? _hostedPage;
    private string? _hostedTitle;
    private Adorner? _focusRing;

    // Thème du launcher (décor, lueurs, particules, guirlande, accessoire, décor des tuiles).
    private readonly Image _bgImage = new() { Stretch = Stretch.UniformToFill, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    private readonly Image _scene = new() { Stretch = Stretch.UniformToFill, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false, CacheMode = new BitmapCache() };
    private readonly Border _dim = new() { Background = Brushes.Black, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    private readonly Grid _glows = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed, CacheMode = new BitmapCache() };
    private readonly Border _glowA = new(), _glowB = new();
    private readonly ParticleLayer _particles = new();
    private readonly GarlandLayer _garland = new() { Height = 90, VerticalAlignment = VerticalAlignment.Top };
    private readonly Image _badge = new() { Width = 30, Height = 30, Margin = new Thickness(-6, -22, 0, 0), VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
    private bool _snowDecor;
    private bool _stitchDecor;     // ce que fait « Retour » quand un menu est ouvert
    private IInputElement? _focusBeforeOverlay;

    private static readonly ControlTemplate s_bare = (ControlTemplate)XamlReader.Parse(
        "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><ContentPresenter /></ControlTemplate>");

    private readonly FontFamily _icons;
    private Color Accent => (Application.Current.TryFindResource("AccentBrush") as SolidColorBrush)?.Color ?? Color.FromRgb(0xE5, 0x48, 0x4D);

    public BigPictureWindow(AppController app)
    {
        _app = app;
        _icons = (FontFamily)Application.Current.FindResource("IconFont");
        Title = "BlopbLauncher · Big Picture";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = true;
        Background = new SolidColorBrush(Color.FromRgb(8, 8, 11));
        Foreground = Brushes.White;
        FontFamily = (FontFamily)Application.Current.FindResource("TitleFont");
        UseLayoutRounding = true;
        KeyboardNavigation.SetDirectionalNavigation(this, KeyboardNavigationMode.Contained);
        // Plein écran sur l'écran principal, barre des tâches comprise.
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = 0;
        Top = 0;
        Width = SystemParameters.PrimaryScreenWidth;
        Height = SystemParameters.PrimaryScreenHeight;
        SourceInitialized += (_, _) => WindowState = WindowState.Maximized;   // prend exactement la taille de l'écran

        // ----- Fond : dégradé sombre + halo de la couleur d'accent qui dérive doucement -----
        var root = new Grid();
        var accent = Accent;
        root.Children.Add(new Border
        {
            Background = new LinearGradientBrush(Color.FromRgb(14, 12, 16), Color.FromRgb(4, 4, 6), 90),
        });
        _glow = new System.Windows.Shapes.Ellipse
        {
            Width = 1400, Height = 1000, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(-300, -450, 0, 0), IsHitTestVisible = false,
            Fill = new RadialGradientBrush(Color.FromArgb(0x55, accent.R, accent.G, accent.B), Color.FromArgb(0, accent.R, accent.G, accent.B)),
            RenderTransform = new TranslateTransform(),
            CacheMode = new BitmapCache(0.5),
        };
        root.Children.Add(_glow);
        root.Children.Add(_bgImage);
        root.Children.Add(_scene);
        root.Children.Add(_dim);
        _glows.Children.Add(_glowA);
        _glows.Children.Add(_glowB);
        root.Children.Add(_glows);

        // ----- Haut : logo, onglets, recherche, manette, batterie, heure -----
        _main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _main.RowDefinitions.Add(new RowDefinition());
        _main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Ligne 1 : logo à gauche, recherche + état à droite. Ligne 2 : les onglets (ils ont toute la largeur, rien ne se chevauche).
        var header = new Grid { Margin = new Thickness(60, 26, 60, 10) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        header.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var logo = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var blopb = new TextBlock { Text = "BLOPB", FontSize = 28, FontWeight = FontWeights.Black, VerticalAlignment = VerticalAlignment.Center };
        blopb.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
        logo.Children.Add(blopb);
        logo.Children.Add(_badge);   // accessoire du thème (bonnet, chapeau de sorcière…)
        logo.Children.Add(new TextBlock { Text = "  BIG PICTURE", FontSize = 16, FontWeight = FontWeights.SemiBold, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center });
        header.Children.Add(logo);

        var tabsScroll = new ScrollViewer
        {
            Content = _tabStrip, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false, Margin = new Thickness(0, 18, 0, 0),
        };
        Grid.SetRow(tabsScroll, 1);
        Grid.SetColumnSpan(tabsScroll, 2);
        header.Children.Add(tabsScroll);

        _search = new TextBox
        {
            Width = 260, Height = 38, FontSize = 15, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(12, 0, 12, 0),
            Background = new SolidColorBrush(Color.FromArgb(0x22, 255, 255, 255)), Foreground = Brushes.White, CaretBrush = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 255, 255, 255)), BorderThickness = new Thickness(1),
            ToolTip = "Rechercher (tape directement, ou X à la manette)", Margin = new Thickness(0, 0, 22, 0), VerticalAlignment = VerticalAlignment.Center,
        };
        _search.TextChanged += (_, _) => ShowTab(_tab, keepFocus: true);
        var searchHint = new TextBlock { Text = "  Rechercher", FontSize = 14, Opacity = 0.45, IsHitTestVisible = false, Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        searchHint.FontFamily = new FontFamily(_icons.Source + ", Segoe UI");
        _search.TextChanged += (_, _) => searchHint.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var searchBox = new Grid();
        searchBox.Children.Add(_search);
        searchBox.Children.Add(searchHint);

        _padIcon.FontFamily = _icons;
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        right.Children.Add(searchBox);
        right.Children.Add(_padIcon);
        right.Children.Add(_battery);
        var time = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        time.Children.Add(_clock);
        time.Children.Add(_date);
        right.Children.Add(time);
        Grid.SetColumn(right, 1);
        header.Children.Add(right);
        _main.Children.Add(header);

        // ----- Contenu de l'onglet -----
        _scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _page, Focusable = false, PanningMode = PanningMode.VerticalOnly,
        };
        Grid.SetRow(_scroll, 1);
        _main.Children.Add(_scroll);

        // Zone où s'affiche une page du launcher (Crosshair, Overlay, Paramètres…), avec un bouton retour.
        _hostArea.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _hostArea.RowDefinitions.Add(new RowDefinition());
        var backRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        var back = MenuButton("\uE72B", "Retour", () => { string? t = _hostedTitle; ShowTab(LauncherTab, keepFocus: true); FocusTile("tile:" + t); });
        back.Margin = new Thickness(0, 0, 14, 0);
        backRow.Children.Add(back);
        backRow.Children.Add(_hostTitle);
        _hostArea.Children.Add(backRow);
        _hostSlot.HorizontalAlignment = HorizontalAlignment.Stretch;
        _hostSlot.MaxWidth = 1500;
        Grid.SetRow(_hostSlot, 1);
        _hostArea.Children.Add(_hostSlot);
        Grid.SetRow(_hostArea, 1);
        _main.Children.Add(_hostArea);

        // ----- Bas : aide des touches -----
        var footer = new Border { Padding = new Thickness(0, 12, 0, 18), Child = _hints, Background = new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0)) };
        Grid.SetRow(footer, 2);
        _main.Children.Add(footer);
        // Toute l'interface est dessinée pour du 1920 × 1080, puis agrandie ou réduite pour remplir l'écran
        // (portable, 1440p, 4K, ultra-large…) : mêmes proportions partout.
        _main.LayoutTransform = _scale;
        SizeChanged += (_, _) => FitToScreen();
        root.Children.Add(_main);
        // Particules et guirlande du thème : par-dessus le contenu, sans gêner les clics.
        root.Children.Add(_particles);
        _garland.LayoutTransform = _scale;
        root.Children.Add(_garland);

        // ----- Menus (options d'une tuile, confirmation…) et notification -----
        _overlay.Background = new SolidColorBrush(Color.FromArgb(0xB0, 0, 0, 0));
        _overlay.LayoutTransform = _scale;
        root.Children.Add(_overlay);

        _toast = new Border
        {
            Child = _toastText, Padding = new Thickness(22, 12, 22, 12), CornerRadius = new CornerRadius(12), Opacity = 0,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 80),
            Background = new SolidColorBrush(Color.FromArgb(0xE6, 24, 24, 30)), IsHitTestVisible = false,
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, accent.R, accent.G, accent.B)), BorderThickness = new Thickness(1),
        };
        _toast.LayoutTransform = _scale;
        root.Children.Add(_toast);
        Content = root;

        BuildTabs();
        UpdateHints();
        UpdateClock();
        _clockTimer.Tick += (_, _) => UpdateClock();

        _pad.Pressed += OnPad;
        _pad.ConnectionChanged += connected =>
        {
            _padIcon.Opacity = connected ? 1 : 0.3;
            UpdateHints();
            Toast(connected ? "Manette connectée" : "Manette déconnectée");
        };

        PreviewKeyDown += OnKey;
        PreviewGotKeyboardFocus += OnFocusMoved;
        PreviewTextInput += OnText;
        Activated += (_, _) => { UiFrameRate.Active = true; _pad.Start(); _clockTimer.Start(); UpdateClock(); _glowStory?.Resume(this); };
        Deactivated += (_, _) => { UiFrameRate.Active = false; _pad.Stop(); _clockTimer.Stop(); _glowStory?.Pause(this); };
        GameWatch.Changed += OnGameChanged;
        ThemeManager.Applied += OnThemeApplied;
        ApplyBpTheme();
        Loaded += async (_, _) =>
        {
            StartGlow();
            if (s_lastItems != null) _items = s_lastItems;   // affichage immédiat, puis nouvelle recherche en arrière-plan
            ShowTab(HomeTab);
            await RescanAsync(announce: false);
            _watcher = new AppCatalog.Watcher();
            _watcher.Changed += () => Dispatcher.BeginInvoke(new Action(async () => await RescanAsync(announce: true)));
        };
        Closing += (_, _) => ReleaseHostedPage();   // la page retourne au launcher avant la fermeture
        Closed += (_, _) =>
        {
            _closed = true;
            if (_hostWindow != null) _hostWindow.HostedNavigation -= OnHostedNavigation;
            GameWatch.Changed -= OnGameChanged;
            ThemeManager.Applied -= OnThemeApplied;
            _particles.Configure("none", 0, false);
            _garland.Configure("none", false);
            _pad.Dispose();
            _clockTimer.Stop();
            _watcher?.Dispose();
            _glowStory?.Stop(this);
        };
    }

    private void FitToScreen()
    {
        if (ActualWidth < 100 || ActualHeight < 100) return;
        // Sur un écran très large on se cale sur la hauteur, sur un écran étroit sur la largeur.
        double k = Math.Clamp(Math.Min(ActualWidth / 1920.0, ActualHeight / 1080.0), 0.55, 2.5);
        _scale.ScaleX = _scale.ScaleY = k;
    }

    // =====================================================================
    //  Thème du launcher
    // =====================================================================

    private void OnThemeApplied() => Dispatcher.BeginInvoke(new Action(() =>
    {
        if (_closed) return;
        ApplyBpTheme();
        // Couleur ou décor des tuiles peut-être changés : on redessine la page (une page du launcher se met à jour seule).
        if (_hostedPage == null && IsLoaded) ShowTab(_tab, keepFocus: true);
        PaintTabs();
    }));

    /// <summary>Le même thème que le launcher : décor, lueurs, image de fond, particules, guirlande, accessoire.</summary>
    private void ApplyBpTheme()
    {
        var a = _app.Config.Appearance;
        var theme = ThemeManager.CurrentTheme(a);   // mode Performance : thème Classique

        // Grand décor dessiné (montagnes, arène…) ou image de fond perso, avec le voile sombre réglé dans le launcher.
        _scene.Source = theme.Scene == "none" ? null : ThemeArt.Scene(theme.Scene);
        _scene.Visibility = _scene.Source != null ? Visibility.Visible : Visibility.Collapsed;
        _bgImage.Source = null;
        if (_scene.Source == null && !ThemeManager.Lightweight && a.BackgroundPath.Length > 0 && File.Exists(a.BackgroundPath))
        {
            try { using var frames = GifFrames.Load(a.BackgroundPath, 1920); _bgImage.Source = frames?.GetFrame(0); } catch { }
        }
        _bgImage.Visibility = _bgImage.Source != null ? Visibility.Visible : Visibility.Collapsed;
        bool picture = _scene.Source != null || _bgImage.Source != null;
        _dim.Visibility = picture ? Visibility.Visible : Visibility.Collapsed;
        _dim.Opacity = Math.Clamp(Math.Max(a.BackgroundDim, 35), 0, 90) / 100.0;   // au moins 35 % : les tuiles restent lisibles

        // Lueurs de couleur dans les coins (thèmes de saison), sinon le halo d'accent qui dérive.
        bool seasonal = theme.Key != "none" && theme.Scene == "none";
        if (seasonal)
        {
            _glowA.Background = CornerGlow(theme.GlowA, new Point(0, 0));
            _glowB.Background = CornerGlow(theme.GlowB, new Point(1, 1));
        }
        _glows.Visibility = seasonal ? Visibility.Visible : Visibility.Collapsed;
        _glow.Visibility = theme.Key == "none" ? Visibility.Visible : Visibility.Collapsed;
        var accent = Accent;
        _glow.Fill = new RadialGradientBrush(Color.FromArgb(0x55, accent.R, accent.G, accent.B), Color.FromArgb(0, accent.R, accent.G, accent.B));

        // Accessoire sur le logo.
        var badge = ThemeArt.Badge(theme.Badge);
        _badge.Source = badge;
        _badge.Visibility = badge != null ? Visibility.Visible : Visibility.Collapsed;

        // Particules et guirlande, avec la densité et l'interrupteur « animations » du launcher.
        _particles.Configure(theme.Particles, a.ThemeDensity / 100.0, a.ThemeAnimations);
        _garland.Configure(theme.Garland, a.ThemeAnimations);
        UpdateDecorVisibility();

        _snowDecor = theme.SnowCaps;
        _stitchDecor = !theme.SnowCaps && theme.CardDecor == "stitch";
    }

    /// <summary>Particules cachées pendant un jeu, ou si l'allègement automatique les a coupées.</summary>
    private void UpdateDecorVisibility()
    {
        bool show = !GameWatch.InGame && MainWindow.ParticlesAllowedNow;
        _particles.Visibility = show ? Visibility.Visible : Visibility.Hidden;
        _garland.Visibility = GameWatch.InGame ? Visibility.Hidden : Visibility.Visible;
    }

    private static RadialGradientBrush CornerGlow(string hex, Point center)
    {
        var c = ThemeArt.C(hex);
        var brush = new RadialGradientBrush { Center = center, GradientOrigin = center, RadiusX = 0.75, RadiusY = 0.85 };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(105, c.R, c.G, c.B), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
        brush.Freeze();
        return brush;
    }

    /// <summary>Neige posée (thèmes d'hiver) ou coutures (Atelier) sur une tuile ou un titre, comme dans le launcher.</summary>
    private void Decorate(FrameworkElement element, bool isTitle)
    {
        if (!_snowDecor && (!_stitchDecor || isTitle)) return;
        AdornerLayer? layer = null;
        Adorner? adorner = null;
        element.Loaded += (_, _) =>
        {
            if (adorner != null) return;
            layer = AdornerLayer.GetAdornerLayer(element);
            if (layer == null) return;
            adorner = _snowDecor ? new SnowCapAdorner(element) : new StitchAdorner(element);
            layer.Add(adorner);
        };
        element.Unloaded += (_, _) =>
        {
            if (adorner != null) layer?.Remove(adorner);
            adorner = null;
        };
    }

    private void StartGlow()
    {
        if (ThemeManager.Lightweight) return;   // mode Performance : fond fixe
        var t = (TranslateTransform)_glow.RenderTransform;
        var x = new DoubleAnimation(0, 700, TimeSpan.FromSeconds(28)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() };
        var y = new DoubleAnimation(0, 320, TimeSpan.FromSeconds(19)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() };
        Timeline.SetDesiredFrameRate(x, 30);
        Timeline.SetDesiredFrameRate(y, 30);
        Storyboard.SetTarget(x, _glow);
        Storyboard.SetTargetProperty(x, new PropertyPath("RenderTransform.X"));
        Storyboard.SetTarget(y, _glow);
        Storyboard.SetTargetProperty(y, new PropertyPath("RenderTransform.Y"));
        _glowStory = new Storyboard { Children = { x, y } };
        _glowStory.Begin(this, true);
    }

    // =====================================================================
    //  Catalogue
    // =====================================================================

    private async Task RescanAsync(bool announce)
    {
        if (_scanning) return;
        _scanning = true;
        try
        {
            var settings = S;
            var custom = _app.Config.CustomGames.ToList();
            var snapshot = new BigPictureSettings
            {
                Custom = settings.Custom.ToList(),
                Categories = new Dictionary<string, string>(settings.Categories),
            };
            List<BpItem> found;
            try { found = await Task.Run(() => AppCatalog.Scan(snapshot, custom)); }
            catch { return; }

            var known = new HashSet<string>(settings.Known, StringComparer.OrdinalIgnoreCase);
            bool firstTime = known.Count == 0;
            var previous = _items.Where(i => i.IsNew).Select(i => i.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var fresh = new List<BpItem>();
            foreach (var item in found)
            {
                if (previous.Contains(item.Id)) item.IsNew = true;
                else if (!firstTime && !known.Contains(item.Id)) { item.IsNew = true; fresh.Add(item); }
            }
            settings.Known = found.Select(i => i.Id).ToList();
            // Rien n'a changé (cas le plus courant) : on ne redessine pas la page (pas de saut ni de calcul inutile).
            static string Signature(IEnumerable<BpItem> list) => string.Join("|", list.Select(i => i.Id + ":" + i.Category + ":" + i.Name));
            bool same = Signature(found) == Signature(_items);
            _items = found;
            s_lastItems = found;
            _app.ScheduleSave();

            if (announce && fresh.Count > 0)
            {
                var first = fresh[0];
                Toast(fresh.Count == 1 ? $"Nouveau : « {first.Name} » rangé dans {first.Category}" : $"{fresh.Count} nouveautés détectées et rangées");
            }
            else if (fresh.Count > 0) Toast(fresh.Count == 1 ? $"Nouveau depuis la dernière fois : « {fresh[0].Name} »" : $"{fresh.Count} nouveautés depuis la dernière fois");
            // (pas pendant qu'une page du launcher est affichée : on ne la referme pas sous les doigts de l'utilisateur)
            if ((!same || fresh.Count > 0) && _hostedPage == null) ShowTab(_tab, keepFocus: true);
        }
        finally { _scanning = false; }
    }

    private IEnumerable<BpItem> Visible => _items.Where(i => !S.Hidden.Contains(i.Id, StringComparer.OrdinalIgnoreCase));

    private bool IsFavorite(BpItem item) => S.Favorites.Contains(item.Id, StringComparer.OrdinalIgnoreCase);

    // =====================================================================
    //  Onglets
    // =====================================================================

    private static readonly (string Name, string Icon)[] Tabs =
    {
        (HomeTab, ""), (BpCategory.Games, ""), (BpCategory.Launchers, ""), (BpCategory.Office, ""),
        (BpCategory.Create, ""), (BpCategory.Media, ""), (BpCategory.Other, ""), (LauncherTab, ""), (QuitTab, ""),
    };

    private void BuildTabs()
    {
        foreach (var (name, icon) in Tabs)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock { Text = icon, FontFamily = _icons, FontSize = 15, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            row.Children.Add(new TextBlock { Text = name, FontSize = 16, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            var pill = new Border { Padding = new Thickness(16, 9, 16, 9), CornerRadius = new CornerRadius(20), Child = row, Margin = new Thickness(3, 0, 3, 0), BorderThickness = new Thickness(1.5) };
            var button = new Button { Template = s_bare, Content = pill, Cursor = Cursors.Hand, FocusVisualStyle = null, Tag = name };
            string tab = name;
            button.Click += (_, _) => { ShowTab(tab); FocusFirstTile(); };
            button.GotKeyboardFocus += (_, _) => { if (_tab != tab) ShowTab(tab, keepFocus: true); PaintTabs(); };
            button.LostKeyboardFocus += (_, _) => PaintTabs();
            button.MouseEnter += (_, _) => PaintTabs();
            button.MouseLeave += (_, _) => PaintTabs();
            _tabButtons[name] = button;
            _tabStrip.Children.Add(button);
        }
        PaintTabs();
    }

    private void PaintTabs()
    {
        var accent = Accent;
        foreach (var (name, button) in _tabButtons)
        {
            var pill = (Border)button.Content;
            bool selected = name == _tab;
            bool focused = button.IsKeyboardFocused || button.IsMouseOver;
            pill.Background = selected ? new SolidColorBrush(accent) : focused ? new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)) : Brushes.Transparent;
            pill.BorderBrush = button.IsKeyboardFocused ? Brushes.White : Brushes.Transparent;
            pill.Opacity = selected || focused ? 1 : 0.7;
        }
    }

    private void SwitchTab(int delta)
    {
        int i = Array.FindIndex(Tabs, t => t.Name == _tab);
        int next = (i + delta + Tabs.Length) % Tabs.Length;
        ShowTab(Tabs[next].Name);
        FocusFirstTile();
        Sound(FidgetSound.Detent);
    }

    /// <summary>Vrai si le focus n'est nulle part d'utile (on le met alors sur la première tuile).</summary>
    private bool ShouldAutoFocus => !_overlay.IsVisible && !_page.IsKeyboardFocusWithin && !_hostArea.IsKeyboardFocusWithin && !_tabStrip.IsKeyboardFocusWithin && !_search.IsKeyboardFocused;

    private static string? FocusKey(IInputElement? element) => element switch
    {
        Button { DataContext: BpItem item } => "item:" + item.Id,
        Button { Tag: string tag } when tag.StartsWith("tile") => tag,
        _ => null,
    };

    private void ShowTab(string tab, bool keepFocus = false)
    {
        // Après un nouveau scan ou un changement (favori, catégorie…), on garde le focus sur la même tuile.
        ReleaseHostedPage();
        string? focusKey = keepFocus && _page.IsKeyboardFocusWithin ? FocusKey(Keyboard.FocusedElement) : null;
        double offset = _scroll.VerticalOffset;
        _tab = tab;
        PaintTabs();
        _page.Children.Clear();

        if (_search.Text.Trim().Length > 0) BuildSearch(_search.Text.Trim());
        else if (tab == HomeTab) BuildHome();
        else if (tab == QuitTab) BuildQuit();
        else if (tab == LauncherTab) BuildLauncher();
        else BuildCategory(tab);

        if (!keepFocus) { SmoothScroll.Stop(_scroll); _scroll.ScrollToTop(); }
        UpdateHints();
        if (!keepFocus) FadeIn(_page);
        if (focusKey != null)
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                SmoothScroll.Stop(_scroll);
                _scroll.ScrollToVerticalOffset(offset);
                var same = FindTiles(_page).FirstOrDefault(b => FocusKey(b) == focusKey) ?? FindTiles(_page).FirstOrDefault();
                same?.Focus();
            }));
    }

    private static void FadeIn(UIElement element)
    {
        element.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
        var shift = new TranslateTransform(0, 14);
        element.RenderTransform = shift;
        shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(240)) { EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut } });
    }

    private void FocusFirstTile()
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (_hostedPage != null) { _hostedPage.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)); return; }
            var first = FindTiles(_page).FirstOrDefault();
            first?.Focus();
        }));
    }

    private static IEnumerable<Button> FindTiles(DependencyObject parent)
    {
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is Button b && b.Tag is string { } t && t.StartsWith("tile")) { yield return b; continue; }
            foreach (var inner in FindTiles(child)) yield return inner;
        }
    }

    // ----- Accueil -----

    private void BuildHome()
    {
        int hour = DateTime.Now.Hour;
        string hello = hour < 6 ? "Bonne nuit" : hour < 18 ? "Bonjour" : "Bonsoir";
        _page.Children.Add(new TextBlock { Text = hello, FontSize = 42, FontWeight = FontWeights.Bold, Margin = new Thickness(6, 6, 0, 2) });
        int games = Visible.Count(i => i.Category == BpCategory.Games);
        _page.Children.Add(new TextBlock
        {
            Text = _items.Count == 0 ? "Recherche de tes jeux et applis…" : $"{games} jeu{(games > 1 ? "x" : "")} et {Visible.Count() - games} applis prêts à lancer",
            FontSize = 16, Opacity = 0.6, Margin = new Thickness(8, 0, 0, 18),
        });

        var byId = Visible.GroupBy(i => i.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var recent = S.Recent.Select(id => byId.GetValueOrDefault(id)).Where(i => i != null).Take(8).Cast<BpItem>().ToList();
        var favorites = Visible.Where(IsFavorite).Take(12).ToList();
        var fresh = Visible.Where(i => i.IsNew).Take(8).ToList();

        if (recent.Count > 0) AddSection("Reprendre", recent, large: true);
        if (favorites.Count > 0) AddSection("Favoris", favorites);
        if (fresh.Count > 0) AddSection("Nouveau sur ton PC", fresh);
        if (recent.Count == 0)
        {
            var some = Visible.Where(i => i.Category == BpCategory.Games).Take(10).ToList();
            if (some.Count > 0) AddSection("Tes jeux", some);
        }

        // Accès aux catégories
        AddTitle("Catégories");
        var cats = NewWrap();
        foreach (var (name, icon) in Tabs.Where(t => BpCategory.All.Contains(t.Name)))
        {
            int n = Visible.Count(i => i.Category == name);
            string tab = name;
            cats.Children.Add(ActionTile(icon, name, $"{n} élément{(n > 1 ? "s" : "")}", () => { ShowTab(tab); FocusFirstTile(); }));
        }
        _page.Children.Add(cats);
        if (ShouldAutoFocus) FocusFirstTile();
    }

    private void AddTitle(string text)
    {
        var title = new TextBlock { Text = text, FontSize = 22, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 22, 0, 12), HorizontalAlignment = HorizontalAlignment.Left };
        Decorate(title, isTitle: true);
        _page.Children.Add(title);
    }

    private void AddSection(string title, List<BpItem> items, bool large = false)
    {
        AddTitle(title);
        var wrap = NewWrap();
        foreach (var item in items) wrap.Children.Add(Tile(item, large));
        _page.Children.Add(wrap);
    }

    private static WrapPanel NewWrap() => new() { Orientation = Orientation.Horizontal };

    // ----- Catégorie -----

    private void BuildCategory(string category)
    {
        var list = Visible.Where(i => i.Category == category)
                          .OrderByDescending(IsFavorite).ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        _page.Children.Add(new TextBlock { Text = category, FontSize = 38, FontWeight = FontWeights.Bold, Margin = new Thickness(6, 6, 0, 2) });
        _page.Children.Add(new TextBlock
        {
            Text = list.Count == 0 ? "Rien ici pour l'instant. Ajoute un élément, ou déplace-en un depuis un autre onglet (bouton Y / clic droit)."
                                   : $"{list.Count} élément{(list.Count > 1 ? "s" : "")} · détectés automatiquement",
            FontSize = 15, Opacity = 0.6, Margin = new Thickness(8, 0, 0, 18), TextWrapping = TextWrapping.Wrap,
        });
        var wrap = NewWrap();
        foreach (var item in list) wrap.Children.Add(Tile(item));
        wrap.Children.Add(ActionTile("", "Ajouter", "Un exe, un raccourci…", () => AddManually(category)));
        _page.Children.Add(wrap);
        if (ShouldAutoFocus) FocusFirstTile();
    }

    // ----- Recherche -----

    private void BuildSearch(string query)
    {
        var words = query.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var list = Visible.Where(i => words.All(w => i.Name.ToLowerInvariant().Contains(w)))
                          .OrderBy(i => i.Name.ToLowerInvariant().StartsWith(words[0]) ? 0 : 1).ThenBy(i => i.Name).Take(40).ToList();
        _page.Children.Add(new TextBlock { Text = $"Résultats pour « {query} »", FontSize = 32, FontWeight = FontWeights.Bold, Margin = new Thickness(6, 6, 0, 18) });

        // Les pages du launcher aussi (« cross » → Crosshair, « wifi » → Wi-Fi…).
        var pages = LauncherPages.SelectMany(sec => sec.Pages).Where(pg => words.All(w => pg.Title.ToLowerInvariant().Contains(w))).ToList();
        if (pages.Count > 0)
        {
            var pageWrap = NewWrap();
            foreach (var (nav, icon, title) in pages)
            {
                string target = nav, name = title;
                pageWrap.Children.Add(ActionTile(icon, title, "Page du launcher", () => { _search.Clear(); OpenLauncherPage(target, name); }));
            }
            _page.Children.Add(pageWrap);
        }
        if (list.Count == 0 && pages.Count > 0) return;
        if (list.Count == 0)
        {
            _page.Children.Add(new TextBlock { Text = "Aucun résultat.", FontSize = 16, Opacity = 0.6, Margin = new Thickness(8, 0, 0, 0) });
            return;
        }
        var wrap = NewWrap();
        foreach (var item in list) wrap.Children.Add(Tile(item));
        _page.Children.Add(wrap);
    }

    // ----- Quitter / réglages -----

    private void BuildQuit()
    {
        _page.Children.Add(new TextBlock { Text = "Quitter et réglages", FontSize = 38, FontWeight = FontWeights.Bold, Margin = new Thickness(6, 6, 0, 18) });
        var wrap = NewWrap();
        wrap.Children.Add(ActionTile("", "Retour au launcher", "Quitter le mode Big Picture", () => ExitToLauncher()));
        wrap.Children.Add(ActionTile("", "Bureau", "Fermer le mode Big Picture", Close));
        wrap.Children.Add(ActionTile("", "Veille", "Mettre le PC en veille", () => Confirm("Mettre le PC en veille ?", () => PowerAction("sleep"))));
        wrap.Children.Add(ActionTile("", "Redémarrer", "Redémarrer le PC", () => Confirm("Redémarrer le PC ?", () => PowerAction("restart"))));
        wrap.Children.Add(ActionTile("", "Éteindre", "Éteindre le PC", () => Confirm("Éteindre le PC ?", () => PowerAction("shutdown"))));
        _page.Children.Add(wrap);

        AddTitle("Réglages du mode Big Picture");
        var settings = NewWrap();
        settings.Children.Add(ToggleTile("", "Au démarrage du PC", () => S.OpenAtStartup, v =>
        {
            S.OpenAtStartup = v;
            if (v) _app.StartWithWindows = true;   // il faut que le launcher démarre avec Windows
        }, "S'ouvre en plein écran quand tu allumes le PC"));
        settings.Children.Add(ToggleTile("", "Revenir ici après un jeu", () => S.ReturnAfterGame, v => S.ReturnAfterGame = v, "Le mode Big Picture repasse devant"));
        settings.Children.Add(ToggleTile("", "Sons", () => S.Sounds, v => S.Sounds = v, "Petits sons de navigation"));
        settings.Children.Add(ActionTile("", "Rechercher à nouveau", "Relire jeux et applis installés", async () => { Toast("Recherche…"); await RescanAsync(announce: true); Toast($"{_items.Count} éléments trouvés"); }));
        int hidden = S.Hidden.Count;
        settings.Children.Add(ActionTile("", "Éléments masqués", hidden == 0 ? "Aucun" : $"Réafficher les {hidden}", () =>
        {
            if (S.Hidden.Count == 0) return;
            S.Hidden.Clear();
            _app.ScheduleSave();
            Toast("Éléments masqués réaffichés");
            ShowTab(QuitTab, keepFocus: true);
        }));
        _page.Children.Add(settings);
        if (ShouldAutoFocus) FocusFirstTile();
    }

    // ----- Launcher : tout le launcher de base -----

    /// <summary>Toutes les pages du launcher normal, rangées comme dans son menu (nom du bouton, icône, titre).</summary>
    private static readonly (string Section, (string Nav, string Icon, string Title)[] Pages)[] LauncherPages =
    {
        ("Jeu", new[] { ("NavHome", "\uE80F", "Accueil du launcher"), ("NavModes", "\uE945", "Modes"), ("NavGames", "\uE7FC", "Mes jeux"), ("NavCrosshair", "\uE81D", "Crosshair"), ("NavOverlay", "\uE9D9", "Overlay FPS"), ("NavAim", "\uE7FC", "Aim trainer") }),
        ("Écran", new[] { ("NavDisplay", "\uE7F4", "Affichage"), ("NavColors", "\uE790", "Couleurs") }),
        ("Personnalisation", new[] { ("NavWidgets", "\uEB9F", "Widgets"), ("NavThemes", "\uE790", "Thèmes") }),
        ("Système & réseau", new[] { ("NavMonitoring", "\uE7F4", "Monitoring"), ("NavWifi", "\uE701", "Wi-Fi"), ("NavNetwork", "\uE968", "Réseau"), ("NavRemote", "\uE8AF", "Accès à distance"), ("NavSleep", "\uE708", "Veille") }),
        ("Outils PC", new[] { ("NavOptimize", "\uE9F5", "Optimisation PC"), ("NavTools", "\uE90F", "Outils") }),
        ("École", new[] { ("NavDeadlines", "\uE787", "Rendus ISART"), ("NavClass", "\uE716", "Ma classe"), ("NavShop", "\uE719", "Boutique"), ("NavProfile", "\uE77B", "Mon profil"), ("NavHouse", "\uE80F", "Ma maison"), ("NavVillage", "\uE707", "Village") }),
        ("IA", new[] { ("NavLocalAi", "\uE99A", "IA locale"), ("NavImageGen", "\uEB9F", "IA Image Gen") }),
        ("Détente", new[] { ("NavLiveNature", "\uE909", "Live Nature"), ("NavBonus", "\uE899", "Bonus") }),
        ("Private, Free et réglages", new[] { ("NavPrivate", "\uE72E", "Private Client"), ("NavAutoClick", "\uE962", "Autoclicker"), ("NavSettings", "\uE713", "Paramètres") }),
    };

    private void BuildLauncher()
    {
        _page.Children.Add(new TextBlock { Text = "Launcher", FontSize = 38, FontWeight = FontWeights.Bold, Margin = new Thickness(6, 6, 0, 2) });
        _page.Children.Add(new TextBlock
        {
            Text = "Tout ton launcher de base, ici même : chaque page s'ouvre dans le mode Big Picture (B ou Échap pour revenir).",
            FontSize = 15, Opacity = 0.6, Margin = new Thickness(8, 0, 0, 8), TextWrapping = TextWrapping.Wrap,
        });

        AddTitle("Actions rapides");
        var quick = NewWrap();
        quick.Children.Add(ToggleTile("\uE81D", "Crosshair", () => _app.Config.Crosshair.Enabled, v => _app.SetCrosshairEnabled(v), "Viseur à l'écran"));
        quick.Children.Add(ToggleTile("\uE9D9", "Overlay FPS", () => _app.Config.Overlay.Enabled, v => _app.SetFpsOverlayEnabled(v), "Images/s en jeu"));
        quick.Children.Add(ToggleTile("\uEB9F", "Widgets", () => !_app.WidgetsHidden, v => { if (v == _app.WidgetsHidden) _app.ToggleWidgets(); }, "Affichés sur le bureau"));
        foreach (var mode in AppModes.All)
        {
            string m = mode;
            quick.Children.Add(ActionTile(AppModes.Icon(m), "Mode " + AppModes.Name(m), _app.Config.PerfMode == m ? "Actif" : "Activer", () =>
            {
                _app.SetPerfMode(m);
                Toast("Mode " + AppModes.Name(m) + " activé");
                ShowTab(LauncherTab, keepFocus: true);
            }));
        }
        quick.Children.Add(ActionTile("\uE722", "Capture d'écran", "Enregistrée et copiée", () =>
        {
            var shot = ScreenCapture.CapturePrimary();
            Toast(shot != null ? "Capture enregistrée et copiée" : "Capture impossible");
        }));
        _page.Children.Add(quick);

        foreach (var (section, pages) in LauncherPages)
        {
            AddTitle(section);
            var wrap = NewWrap();
            foreach (var (nav, icon, title) in pages)
            {
                string target = nav;
                string name = title;
                wrap.Children.Add(ActionTile(icon, title, "Ouvrir", () => OpenLauncherPage(target, name)));
            }
            _page.Children.Add(wrap);
        }
        if (ShouldAutoFocus) FocusFirstTile();
    }

    /// <summary>Affiche ici la vraie page du launcher (mêmes réglages, mêmes boutons).</summary>
    private void OpenLauncherPage(string nav, string title)
    {
        ReleaseHostedPage();
        var window = _app.GetHostWindow();
        if (_hostWindow != window)
        {
            if (_hostWindow != null) _hostWindow.HostedNavigation -= OnHostedNavigation;
            _hostWindow = window;
            window.HostedNavigation += OnHostedNavigation;
        }
        var page = window.TakePage(nav);
        if (page == null) { Toast("Page introuvable."); return; }

        _hostedPage = page;
        _hostedTitle = title;
        _hostTitle.Text = "Launcher  ›  " + title;
        _hostSlot.Child = page;
        _tab = LauncherTab;
        PaintTabs();
        _scroll.Visibility = Visibility.Collapsed;
        _hostArea.Visibility = Visibility.Visible;
        UpdateHints();
        FocusFirstTile();
    }

    /// <summary>Une page prêtée a demandé une autre page du launcher : on l'affiche à sa place.</summary>
    private void OnHostedNavigation(string nav)
    {
        if (_hostedPage == null) return;
        var match = LauncherPages.SelectMany(s => s.Pages).FirstOrDefault(p => p.Nav == nav);
        if (match.Nav == null) return;
        OpenLauncherPage(match.Nav, match.Title);
    }

    /// <summary>Rend la page au launcher (appelé en changeant d'onglet, en revenant au launcher ou en fermant).</summary>
    public void ReleaseHostedPage()
    {
        if (_hostedPage == null) return;
        var page = _hostedPage;
        _hostedPage = null;
        RemoveFocusRing();
        _hostSlot.Child = null;
        _hostWindow?.ReturnPage(page);
        _hostArea.Visibility = Visibility.Collapsed;
        _scroll.Visibility = Visibility.Visible;
        UpdateHints();
    }

    private void FocusTile(string key)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            (FindTiles(_page).FirstOrDefault(b => FocusKey(b) == key) ?? FindTiles(_page).FirstOrDefault())?.Focus()));
    }

    // ----- Contour de focus dans les pages du launcher (leurs boutons n'en ont pas de visible à la manette) -----

    private void OnFocusMoved(object sender, KeyboardFocusChangedEventArgs e)
    {
        RemoveFocusRing();
        if (_hostedPage == null || e.NewFocus is not FrameworkElement element || !_hostedPage.IsAncestorOf(element)) return;
        var layer = AdornerLayer.GetAdornerLayer(element);
        if (layer == null) return;
        _focusRing = new FocusRingAdorner(element, Accent);
        layer.Add(_focusRing);
    }

    private void RemoveFocusRing()
    {
        if (_focusRing == null) return;
        AdornerLayer.GetAdornerLayer(_focusRing.AdornedElement)?.Remove(_focusRing);
        _focusRing = null;
    }

    private sealed class FocusRingAdorner : Adorner
    {
        private readonly Pen _pen;

        public FocusRingAdorner(UIElement element, Color accent) : base(element)
        {
            IsHitTestVisible = false;
            _pen = new Pen(new SolidColorBrush(accent), 2.5);
            _pen.Freeze();
        }

        protected override void OnRender(DrawingContext dc)
        {
            var size = AdornedElement.RenderSize;
            dc.DrawRoundedRectangle(null, _pen, new Rect(-4, -4, size.Width + 8, size.Height + 8), 8, 8);
        }
    }

    // =====================================================================
    //  Tuiles
    // =====================================================================

    private Button Tile(BpItem item, bool large = false)
    {
        double w = large ? 250 : 200, h = large ? 250 : 200;
        var accent = Accent;

        var art = new Border { Height = h - 62, CornerRadius = new CornerRadius(14, 14, 0, 0), ClipToBounds = true };
        art.Background = new LinearGradientBrush(Color.FromArgb(0x55, accent.R, accent.G, accent.B), Color.FromArgb(0x22, 255, 255, 255), 45);
        var letter = new TextBlock
        {
            Text = item.Name.Length > 0 ? item.Name[..1].ToUpperInvariant() : "?", FontSize = 54, FontWeight = FontWeights.Bold, Opacity = 0.35,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        var image = new Image { Width = large ? 110 : 88, Height = large ? 110 : 88, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        var artGrid = new Grid();
        artGrid.Children.Add(letter);
        artGrid.Children.Add(image);
        art.Child = artGrid;

        // Image choisie à la main > jaquette détectée > icône de l'appli > lettre.
        string? cover = S.Images.TryGetValue(item.Id, out var chosen) && File.Exists(chosen) ? chosen : item.Cover;
        if (cover != null)
        {
            ShellIcons.Request(cover, cover: true, picture =>
            {
                if (picture == null) { LoadIcon(); return; }
                letter.Visibility = Visibility.Collapsed;
                art.Background = new ImageBrush(picture) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top };
            });
        }
        else LoadIcon();

        void LoadIcon()
        {
            string? path = item.IconPath;
            if (path == null || !(File.Exists(path) || Directory.Exists(path))) return;
            ShellIcons.Request(path, cover: false, picture =>
            {
                if (picture == null) return;
                image.Source = picture;
                letter.Visibility = Visibility.Collapsed;
            });
        }

        var name = new TextBlock
        {
            Text = item.Name, FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(12, 9, 12, 0),
        };
        var origin = new TextBlock { Text = item.Source, FontSize = 12, Opacity = 0.5, Margin = new Thickness(12, 1, 12, 0) };
        var stack = new StackPanel();
        stack.Children.Add(art);
        stack.Children.Add(name);
        stack.Children.Add(origin);

        var layers = new Grid();
        layers.Children.Add(stack);
        if (item.IsNew) layers.Children.Add(Badge("NOUVEAU", HorizontalAlignment.Left, accent));
        if (IsFavorite(item))
            layers.Children.Add(new TextBlock { Text = "", FontFamily = _icons, FontSize = 18, Foreground = Brushes.Gold, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10, 12, 0) });

        var card = new Border
        {
            Width = w, Height = h, CornerRadius = new CornerRadius(14), Child = layers, BorderThickness = new Thickness(2),
            Background = new SolidColorBrush(Color.FromArgb(0x1E, 255, 255, 255)), BorderBrush = Brushes.Transparent,
        };
        Decorate(card, isTitle: false);
        var button = MakeTile(card, w, h);
        button.ToolTip = item.Name;
        button.Click += (_, _) => Launch(item);
        button.MouseRightButtonUp += (_, e) => { e.Handled = true; ShowOptions(item); };
        button.DataContext = item;
        return button;
    }

    private Border Badge(string text, HorizontalAlignment side, Color accent) => new()
    {
        Child = new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.Bold, Foreground = Brushes.White },
        Background = new SolidColorBrush(accent), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3, 8, 3),
        HorizontalAlignment = side, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(10, 10, 10, 0),
    };

    /// <summary>Tuile d'action (icône + titre + détail), même look que les tuiles d'applis.</summary>
    private Button ActionTile(string icon, string title, string detail, Action action)
    {
        var accent = Accent;
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 18, 0) };
        stack.Children.Add(new TextBlock { Text = icon, FontFamily = _icons, FontSize = 34, Foreground = new SolidColorBrush(Mix(accent, Colors.White, 0.3)), Margin = new Thickness(0, 0, 0, 14) });
        stack.Children.Add(new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        var detailText = new TextBlock { Text = detail, FontSize = 13, Opacity = 0.55, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        stack.Children.Add(detailText);
        var card = new Border
        {
            Width = 200, Height = 200, CornerRadius = new CornerRadius(14), Child = stack, BorderThickness = new Thickness(2),
            Background = new SolidColorBrush(Color.FromArgb(0x1E, 255, 255, 255)), BorderBrush = Brushes.Transparent,
        };
        Decorate(card, isTitle: false);
        var button = MakeTile(card, 200, 200);
        button.Click += (_, _) => action();
        button.Tag = "tile:" + title;
        return button;
    }

    private Button ToggleTile(string icon, string title, Func<bool> get, Action<bool> set, string detail)
    {
        Button? tile = null;
        tile = ActionTile(icon, title, (get() ? "Oui · " : "Non · ") + detail, () =>
        {
            set(!get());
            _app.ScheduleSave();
            Sound(FidgetSound.Switch);
            if (tile?.Content is Border { Child: StackPanel s } && s.Children[^1] is TextBlock t) t.Text = (get() ? "Oui · " : "Non · ") + detail;
        });
        return tile;
    }

    /// <summary>Bouton-tuile : grossit, s'entoure de la couleur d'accent et brille quand il a le focus (manette, clavier) ou la souris.</summary>
    private Button MakeTile(Border card, double w, double h)
    {
        var scale = new ScaleTransform(1, 1);
        var button = new Button
        {
            Template = s_bare, Content = card, FocusVisualStyle = null, Cursor = Cursors.Hand, Margin = new Thickness(8),
            RenderTransform = scale, RenderTransformOrigin = new Point(0.5, 0.5), Tag = "tile",
        };
        var accent = Accent;
        var glow = new DropShadowEffect { Color = accent, BlurRadius = 34, ShadowDepth = 0, Opacity = 0 };

        void Highlight(bool on)
        {
            var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
            var to = on ? 1.07 : 1.0;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease });
            card.BorderBrush = on ? new SolidColorBrush(accent) : Brushes.Transparent;
            card.Effect = on ? glow : null;
            if (on) glow.BeginAnimation(DropShadowEffect.OpacityProperty, new DoubleAnimation(0, 0.75, TimeSpan.FromMilliseconds(200)));
            Panel.SetZIndex(button, on ? 10 : 0);
        }

        button.GotKeyboardFocus += (_, _) =>
        {
            Highlight(true);
            button.BringIntoView(new Rect(-40, -90, w + 80, h + 180));
        };
        button.LostKeyboardFocus += (_, _) => Highlight(button.IsMouseOver);
        button.MouseEnter += (_, _) => Highlight(true);
        button.MouseLeave += (_, _) => Highlight(button.IsKeyboardFocused);
        return button;
    }

    private static Color Mix(Color a, Color b, double t) =>
        Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    // =====================================================================
    //  Actions
    // =====================================================================

    private void Launch(BpItem item, bool asAdmin = false)
    {
        try
        {
            AppCatalog.Start(item, asAdmin);
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return;   // fenêtre « Autoriser l'administrateur » annulée
        }
        catch (Exception ex)
        {
            Toast($"Impossible de lancer « {item.Name} » : {ex.Message}");
            return;
        }
        S.Recent.RemoveAll(id => string.Equals(id, item.Id, StringComparison.OrdinalIgnoreCase));
        S.Recent.Insert(0, item.Id);
        if (S.Recent.Count > 20) S.Recent.RemoveRange(20, S.Recent.Count - 20);
        item.IsNew = false;
        _app.ScheduleSave();
        _pad.Rumble();
        Sound(FidgetSound.Press);
        Toast($"Lancement de « {item.Name} »…");
    }

    private void ShowOptions(BpItem item)
    {
        var actions = new List<(string Icon, string Text, Action Do)>
        {
            ("", "Lancer", () => { CloseOverlay(); Launch(item); }),
        };
        if (item.CanRunAsAdmin) actions.Add(("", "Lancer en administrateur", () => { CloseOverlay(); Launch(item, asAdmin: true); }));
        bool fav = IsFavorite(item);
        actions.Add(("", fav ? "Retirer des favoris" : "Ajouter aux favoris", () =>
        {
            if (fav) S.Favorites.RemoveAll(id => string.Equals(id, item.Id, StringComparison.OrdinalIgnoreCase));
            else S.Favorites.Add(item.Id);
            _app.ScheduleSave();
            CloseOverlay();
            ShowTab(_tab, keepFocus: true);
            Toast(fav ? "Retiré des favoris" : "Ajouté aux favoris");
        }));
        actions.Add(("", $"Déplacer vers… (actuellement : {item.Category})", () => ChooseCategory(item.Name, item.Category, category =>
        {
            item.Category = category;
            S.Categories[item.Id] = category;
            var custom = S.Custom.FirstOrDefault(c => "custom:" + c.Path.ToLowerInvariant() == item.Id);
            if (custom != null) custom.Category = category;
            _app.ScheduleSave();
            ShowTab(_tab, keepFocus: true);
            Toast($"« {item.Name} » rangé dans {category}");
        })));
        actions.Add(("\uEB9F", "Changer l'image…", () => ChooseImage(item)));
        if (item.Folder != null && Directory.Exists(item.Folder))
            actions.Add(("", "Ouvrir l'emplacement", () => { CloseOverlay(); OpenShell(item.Folder); }));
        actions.Add(("", "Masquer", () =>
        {
            S.Hidden.Add(item.Id);
            _app.ScheduleSave();
            CloseOverlay();
            ShowTab(_tab, keepFocus: true);
            FocusFirstTile();
            Toast($"« {item.Name} » masqué (réaffichable dans Quitter → Éléments masqués)");
        }));
        if (item.Source == "Perso")
            actions.Add(("", "Retirer de la liste", () =>
            {
                S.Custom.RemoveAll(c => "custom:" + c.Path.ToLowerInvariant() == item.Id);
                _items.Remove(item);
                _app.ScheduleSave();
                CloseOverlay();
                ShowTab(_tab, keepFocus: true);
                FocusFirstTile();
            }));
        actions.Add(("", "Fermer", CloseOverlay));
        OpenMenu(item.Name, $"{item.Category} · {item.Source}", actions, CloseOverlay);
    }

    // ----- Images personnalisées -----

    private static string ImagesFolder => Path.Combine(AppConfig.Folder, "bigpicture-images");

    private void ChooseImage(BpItem item)
    {
        bool hasCustom = S.Images.ContainsKey(item.Id);
        var actions = new List<(string Icon, string Text, Action Do)>
        {
            ("\uE8B9", "Choisir un fichier image…", () =>
            {
                CloseOverlay();
                var dialog = new Microsoft.Win32.OpenFileDialog
                {
                    Title = $"Image pour « {item.Name} »",
                    Filter = "Images (*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp)|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp",
                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                };
                if (dialog.ShowDialog(this) == true) SaveImage(item, dialog.FileName, null);
            }),
        };
        if (ClipboardHasImage())
            actions.Add(("\uE77F", "Coller l'image copiée", () =>
            {
                CloseOverlay();
                try
                {
                    if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } bitmap) SaveImage(item, null, bitmap);
                    else if (Clipboard.GetFileDropList() is { Count: > 0 } files && files[0] is string file) SaveImage(item, file, null);
                }
                catch (Exception ex) { Toast("Presse-papiers illisible : " + ex.Message); }
            }));
        actions.Add(("\uE721", "Chercher une image sur le web", () =>
        {
            CloseOverlay();
            OpenShell("https://www.google.com/search?tbm=isch&q=" + Uri.EscapeDataString(item.Name + " cover art"));
            Toast("Copie l'image qui te plaît (clic droit → Copier l'image), puis « Changer l'image » → « Coller l'image copiée »");
        }));
        if (hasCustom)
            actions.Add(("\uE7A7", "Revenir à l'image d'origine", () =>
            {
                CloseOverlay();
                DeleteImage(item.Id);
                _app.ScheduleSave();
                ShowTab(_tab, keepFocus: true);
            }));
        actions.Add(("\uE711", "Annuler", CloseOverlay));
        OpenMenu("Image de « " + item.Name + " »", "Format portrait conseillé (comme une jaquette), sinon l'image est recadrée.", actions, CloseOverlay);
    }

    private static bool ClipboardHasImage()
    {
        try { return Clipboard.ContainsImage() || (Clipboard.ContainsFileDropList() && Clipboard.GetFileDropList().Count > 0); }
        catch { return false; }
    }

    /// <summary>Copie l'image dans le dossier du launcher (elle reste même si l'original est supprimé).</summary>
    private void SaveImage(BpItem item, string? file, System.Windows.Media.Imaging.BitmapSource? bitmap)
    {
        try
        {
            Directory.CreateDirectory(ImagesFolder);
            // Nom unique : la nouvelle image remplace bien l'ancienne à l'écran (pas de vieille version en cache).
            string stem = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(item.Id)))[..16]
                          + "-" + DateTime.Now.Ticks.ToString("x");
            string target;
            if (file != null)
            {
                string ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext is not (".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".webp")) { Toast("Ce fichier n'est pas une image."); return; }
                target = Path.Combine(ImagesFolder, stem + ext);
                File.Copy(file, target, overwrite: true);
            }
            else if (bitmap != null)
            {
                target = Path.Combine(ImagesFolder, stem + ".png");
                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
                using var stream = File.Create(target);
                encoder.Save(stream);
            }
            else return;

            DeleteImage(item.Id);
            S.Images[item.Id] = target;
            _app.ScheduleSave();
            ShowTab(_tab, keepFocus: true);
            Toast($"Nouvelle image pour « {item.Name} »");
        }
        catch (Exception ex) { Toast("Image impossible à enregistrer : " + ex.Message); }
    }

    private void DeleteImage(string id)
    {
        if (!S.Images.Remove(id, out var old)) return;
        try { if (old.StartsWith(ImagesFolder, StringComparison.OrdinalIgnoreCase)) File.Delete(old); } catch { }
    }

    private void ChooseCategory(string title, string? current, Action<string> chosen)
    {
        var actions = BpCategory.All.Select(c => (Icon: Tabs.First(t => t.Name == c).Icon, Text: c == current ? c + "  ✓" : c,
                                                  Do: (Action)(() => { CloseOverlay(); chosen(c); }))).ToList();
        actions.Add(("", "Annuler", CloseOverlay));
        OpenMenu(title, "Ranger dans quelle catégorie ?", actions, CloseOverlay);
    }

    private void AddManually(string category)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Ajouter un jeu, un launcher ou une appli",
            Filter = "Programmes et raccourcis (*.exe;*.lnk;*.url;*.bat;*.cmd)|*.exe;*.lnk;*.url;*.bat;*.cmd|Tous les fichiers (*.*)|*.*",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        };
        if (dialog.ShowDialog(this) != true) return;
        string path = dialog.FileName;
        if (S.Custom.Any(c => string.Equals(c.Path, path, StringComparison.OrdinalIgnoreCase))) { Toast("Déjà dans la liste"); return; }

        string name = Path.GetFileNameWithoutExtension(path);
        if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var info = FileVersionInfo.GetVersionInfo(path);
                string product = (info.FileDescription ?? "").Trim();
                if (product.Length > 1 && product.Length < 50) name = product;
            }
            catch { }
        }
        var custom = new BpCustomItem { Name = name, Path = path, Category = BpCategory.All.Contains(category) ? category : AppCatalog.Guess(name, path) };
        S.Custom.Add(custom);
        _app.ScheduleSave();
        _items.Add(new BpItem
        {
            Id = "custom:" + path.ToLowerInvariant(), Name = name, Category = custom.Category, Source = "Perso",
            Launch = path, IconPath = path, Folder = Path.GetDirectoryName(path),
        });
        ShowTab(_tab, keepFocus: true);
        Toast($"« {name} » ajouté dans {custom.Category}");
    }

    private void ExitToLauncher()
    {
        ReleaseHostedPage();
        _app.ShowMainWindow();
        Close();
    }

    private void PowerAction(string what)
    {
        try
        {
            switch (what)
            {
                case "sleep":
                    System.Windows.Forms.Application.SetSuspendState(System.Windows.Forms.PowerState.Suspend, false, false);
                    break;
                case "restart":
                    Process.Start(new ProcessStartInfo("shutdown", "/r /t 0") { CreateNoWindow = true, UseShellExecute = false })?.Dispose();
                    break;
                case "shutdown":
                    Process.Start(new ProcessStartInfo("shutdown", "/s /t 0") { CreateNoWindow = true, UseShellExecute = false })?.Dispose();
                    break;
            }
        }
        catch (Exception ex) { Toast("Impossible : " + ex.Message); }
    }

    private static void OpenShell(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); } catch { }
    }

    // =====================================================================
    //  Menus par-dessus (options, catégorie, confirmation)
    // =====================================================================

    private void OpenMenu(string title, string subtitle, List<(string Icon, string Text, Action Do)> actions, Action back)
    {
        if (!_overlay.IsVisible) _focusBeforeOverlay = Keyboard.FocusedElement;
        _overlay.Children.Clear();
        var list = new StackPanel { Width = 520 };
        list.Children.Add(new TextBlock { Text = title, FontSize = 26, FontWeight = FontWeights.Bold, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(6, 0, 6, 2) });
        list.Children.Add(new TextBlock { Text = subtitle, FontSize = 14, Opacity = 0.55, Margin = new Thickness(6, 0, 6, 16), TextWrapping = TextWrapping.Wrap });
        Button? first = null;
        foreach (var (icon, text, act) in actions)
        {
            var b = MenuButton(icon, text, act);
            first ??= b;
            list.Children.Add(b);
        }
        var card = new Border
        {
            Child = list, Padding = new Thickness(26), CornerRadius = new CornerRadius(18), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Color.FromArgb(0xF2, 20, 20, 26)), BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 255, 255, 255)), BorderThickness = new Thickness(1),
        };
        _overlay.Children.Add(card);
        _overlayBack = back;
        _main.IsEnabled = false;
        _overlay.Visibility = Visibility.Visible;
        FadeIn(card);
        UpdateHints();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => first?.Focus()));
    }

    private Button MenuButton(string icon, string text, Action act)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = icon, FontFamily = _icons, FontSize = 18, Width = 34, VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock { Text = text, FontSize = 17, VerticalAlignment = VerticalAlignment.Center });
        var bg = new Border { Child = row, Padding = new Thickness(16, 12, 16, 12), CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 2, 0, 2), BorderThickness = new Thickness(1.5), BorderBrush = Brushes.Transparent };
        var b = new Button { Template = s_bare, Content = bg, FocusVisualStyle = null, Cursor = Cursors.Hand };
        var accent = Accent;
        void Paint() => bg.Background = b.IsKeyboardFocused || b.IsMouseOver ? new SolidColorBrush(Color.FromArgb(0x55, accent.R, accent.G, accent.B)) : Brushes.Transparent;
        b.GotKeyboardFocus += (_, _) => { Paint(); bg.BorderBrush = new SolidColorBrush(accent); };
        b.LostKeyboardFocus += (_, _) => { Paint(); bg.BorderBrush = Brushes.Transparent; };
        b.MouseEnter += (_, _) => Paint();
        b.MouseLeave += (_, _) => Paint();
        b.Click += (_, _) => act();
        return b;
    }

    private void Confirm(string question, Action yes)
    {
        OpenMenu(question, "Confirme avec A / Entrée.", new List<(string, string, Action)>
        {
            ("", "Annuler", CloseOverlay),
            ("", "Oui", () => { CloseOverlay(); yes(); }),
        }, CloseOverlay);
    }

    private void CloseOverlay()
    {
        if (!_overlay.IsVisible) return;
        _overlay.Visibility = Visibility.Collapsed;
        _overlay.Children.Clear();
        _overlayBack = null;
        _main.IsEnabled = true;
        UpdateHints();
        var target = _focusBeforeOverlay as UIElement;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (target != null && target.IsVisible && PresentationSource.FromVisual(target) != null) target.Focus();
            else FocusFirstTile();
        }));
    }

    // =====================================================================
    //  Manette et clavier
    // =====================================================================

    private void OnPad(PadButton button)
    {
        switch (button)
        {
            case PadButton.Up: Move(FocusNavigationDirection.Up); break;
            case PadButton.Down: Move(FocusNavigationDirection.Down); break;
            case PadButton.Left: Move(FocusNavigationDirection.Left); break;
            case PadButton.Right: Move(FocusNavigationDirection.Right); break;
            case PadButton.A: Press(Keyboard.FocusedElement); break;
            case PadButton.B: Back(); break;
            case PadButton.X: FocusSearch(); break;
            case PadButton.Y: OptionsForFocused(); break;
            case PadButton.LB: if (!_overlay.IsVisible) SwitchTab(-1); break;
            case PadButton.RB: if (!_overlay.IsVisible) SwitchTab(1); break;
            case PadButton.LT: SmoothScroll.Stop(_scroll); _scroll.ScrollToTop(); FocusFirstTile(); break;
            case PadButton.RT: _scroll.ScrollToBottom(); break;
            case PadButton.ScrollUp: ScrollBy(-60); break;
            case PadButton.ScrollDown: ScrollBy(60); break;
            case PadButton.Start: if (!_overlay.IsVisible) { ShowTab(QuitTab); FocusFirstTile(); } break;
            case PadButton.View: if (!_overlay.IsVisible) { _search.Clear(); ShowTab(HomeTab); FocusFirstTile(); } break;
        }
    }

    private void Move(FocusNavigationDirection direction)
    {
        if (Keyboard.FocusedElement is not UIElement current || current == this || !IsKeyboardFocusWithin)
        {
            if (_overlay.IsVisible) FindMenuFirst()?.Focus();
            else FocusFirstTile();
            return;
        }
        // Dans la recherche : bas = vers les résultats.
        if (current == _search && direction != FocusNavigationDirection.Down) return;
        if (NudgeSlider(direction)) return;
        // En remontant des tuiles vers les onglets, on arrive sur l'onglet actuel (et pas sur celui qui est juste au-dessus,
        // ce qui changerait de page sans le vouloir).
        if (direction == FocusNavigationDirection.Up && (_page.IsKeyboardFocusWithin || _hostArea.IsKeyboardFocusWithin)
            && current.PredictFocus(direction) is DependencyObject next && next is Visual v && v.IsDescendantOf(_tabStrip))
        {
            _tabButtons[_tab].Focus();
            Sound(FidgetSound.Tick);
            return;
        }
        if (current.MoveFocus(new TraversalRequest(direction))) Sound(FidgetSound.Tick);
    }

    private Button? FindMenuFirst() =>
        (_overlay.Children.OfType<Border>().FirstOrDefault()?.Child as StackPanel)?.Children.OfType<Button>().FirstOrDefault();

    /// <summary>Bouton A / Entrée : « utilise » le contrôle qui a le focus, quel qu'il soit (bouton, interrupteur, liste, champ…).</summary>
    private void Press(IInputElement? element)
    {
        switch (element)
        {
            case null: return;
            case TextBox box:
                box.SelectAll();
                if (_pad.Connected) OpenTouchKeyboard();
                return;
            case ComboBox combo:
                combo.IsDropDownOpen = !combo.IsDropDownOpen;
                return;
            case ComboBoxItem item:
                item.IsSelected = true;
                if (ItemsControl.ItemsControlFromItemContainer(item) is ComboBox owner) { owner.IsDropDownOpen = false; owner.Focus(); }
                return;
        }
        if (element is not UIElement ui) return;
        var peer = UIElementAutomationPeer.CreatePeerForElement(ui);
        try
        {
            if (peer?.GetPattern(PatternInterface.Toggle) is IToggleProvider toggle) { toggle.Toggle(); return; }
            if (peer?.GetPattern(PatternInterface.Invoke) is IInvokeProvider invoke) { invoke.Invoke(); return; }
            if (peer?.GetPattern(PatternInterface.SelectionItem) is ISelectionItemProvider select) { select.Select(); return; }
            if (peer?.GetPattern(PatternInterface.ExpandCollapse) is IExpandCollapseProvider expand)
            {
                if (expand.ExpandCollapseState == ExpandCollapseState.Collapsed) expand.Expand(); else expand.Collapse();
                return;
            }
        }
        catch (ElementNotEnabledException) { return; }
        if (ui is ButtonBase b) b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    /// <summary>Gauche / droite sur un curseur : on change sa valeur au lieu de changer de contrôle.</summary>
    private static bool NudgeSlider(FocusNavigationDirection direction)
    {
        if (Keyboard.FocusedElement is not Slider slider || direction is not (FocusNavigationDirection.Left or FocusNavigationDirection.Right)) return false;
        double step = slider.SmallChange > 0 ? slider.SmallChange : (slider.Maximum - slider.Minimum) / 50;
        if (slider.IsSnapToTickEnabled && slider.TickFrequency > 0) step = slider.TickFrequency;
        slider.Value = Math.Clamp(slider.Value + (direction == FocusNavigationDirection.Right ? step : -step), slider.Minimum, slider.Maximum);
        return true;
    }

    /// <summary>Stick droit : fait défiler la zone sous le focus (ou la page).</summary>
    private void ScrollBy(double delta)
    {
        ScrollViewer? viewer = null;
        for (DependencyObject? d = Keyboard.FocusedElement as DependencyObject; d != null; d = VisualTreeHelper.GetParent(d))
            if (d is ScrollViewer sv && sv.ScrollableHeight > 0 && sv != _scroll) { viewer = sv; break; }
        if (viewer == null && _hostedPage != null) viewer = FindScrollViewer(_hostedPage);
        viewer ??= _scroll;
        SmoothScroll.ScrollBy(viewer, delta);   // glisse en douceur au lieu de sauter
    }

    private static ScrollViewer? FindScrollViewer(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is ScrollViewer sv && sv.ScrollableHeight > 0) return sv;
            if (FindScrollViewer(child) is { } inner) return inner;
        }
        return null;
    }

    private void OptionsForFocused()
    {
        if (_overlay.IsVisible) return;
        if (Keyboard.FocusedElement is Button { DataContext: BpItem item }) ShowOptions(item);
    }

    private void FocusSearch()
    {
        if (_overlay.IsVisible) return;
        _search.Focus();
        _search.SelectAll();
        // Pas de clavier physique en mode manette : on propose le clavier tactile de Windows.
        if (_pad.Connected) OpenTouchKeyboard();
    }

    private static void OpenTouchKeyboard()
    {
        try
        {
            string tabtip = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles), @"microsoft shared\ink\TabTip.exe");
            if (File.Exists(tabtip)) Process.Start(new ProcessStartInfo(tabtip) { UseShellExecute = true })?.Dispose();
        }
        catch { }
    }

    private void Back()
    {
        if (_overlay.IsVisible) { (_overlayBack ?? CloseOverlay)(); return; }
        // Liste déroulante ouverte dans une page : on la referme.
        if (Keyboard.FocusedElement is DependencyObject focused)
        {
            var combo = focused as ComboBox ?? (focused is ComboBoxItem ci ? ItemsControl.ItemsControlFromItemContainer(ci) as ComboBox : null);
            if (combo is { IsDropDownOpen: true }) { combo.IsDropDownOpen = false; combo.Focus(); return; }
        }
        if (_hostedPage != null) { string? t = _hostedTitle; ShowTab(LauncherTab, keepFocus: true); FocusTile("tile:" + t); Sound(FidgetSound.Detent); return; }
        if (_search.Text.Length > 0) { _search.Clear(); FocusFirstTile(); return; }
        if (_search.IsKeyboardFocused) { FocusFirstTile(); return; }
        if (_tab != HomeTab) { ShowTab(HomeTab); FocusFirstTile(); Sound(FidgetSound.Detent); return; }
        _tabButtons[HomeTab].Focus();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        // Dans une page du launcher, les champs de texte, curseurs et listes gardent leurs touches habituelles.
        var focused = Keyboard.FocusedElement;
        bool textField = focused is TextBox && focused != _search || focused is PasswordBox;
        bool comboOpen = focused is ComboBoxItem || focused is ComboBox { IsDropDownOpen: true };
        if (textField && e.Key is Key.Left or Key.Right or Key.Enter or Key.Back or Key.Home or Key.End) return;
        if (focused is Slider && e.Key is Key.Left or Key.Right) return;
        if (comboOpen && e.Key is Key.Up or Key.Down or Key.Enter) return;
        bool inSearch = _search.IsKeyboardFocused;
        switch (e.Key)
        {
            case Key.Up: Move(FocusNavigationDirection.Up); e.Handled = true; break;
            case Key.Down: Move(FocusNavigationDirection.Down); e.Handled = true; break;
            case Key.Left when !inSearch: Move(FocusNavigationDirection.Left); e.Handled = true; break;
            case Key.Right when !inSearch: Move(FocusNavigationDirection.Right); e.Handled = true; break;
            case Key.Enter when !inSearch: Press(Keyboard.FocusedElement); e.Handled = true; break;
            case Key.Enter when inSearch: FocusFirstTile(); e.Handled = true; break;
            case Key.Escape: Back(); e.Handled = true; break;
            case Key.Back when !inSearch: Back(); e.Handled = true; break;
            case Key.Apps: OptionsForFocused(); e.Handled = true; break;
            case Key.PageUp when !_overlay.IsVisible: SwitchTab(-1); e.Handled = true; break;
            case Key.PageDown when !_overlay.IsVisible: SwitchTab(1); e.Handled = true; break;
            case Key.F5: _ = RescanAsync(announce: true); e.Handled = true; break;
        }
    }

    /// <summary>Taper des lettres n'importe où lance la recherche (sauf dans un champ d'une page du launcher).</summary>
    private void OnText(object sender, TextCompositionEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBox or PasswordBox) return;
        if (_hostedPage != null || _overlay.IsVisible || _search.IsKeyboardFocused || string.IsNullOrWhiteSpace(e.Text) || char.IsControl(e.Text[0])) return;
        _search.Focus();
        _search.Text += e.Text;
        _search.CaretIndex = _search.Text.Length;
        e.Handled = true;
    }

    private void UpdateHints()
    {
        bool pad = _pad.Connected;
        if (_hostedPage != null && !_overlay.IsVisible)
        {
            _hints.Text = pad ? "Ⓐ Utiliser     Ⓑ Retour     ← → Régler un curseur     Stick droit  Défiler     LB / RB  Onglets"
                              : "Souris ou flèches + Entrée     Échap  Retour     Page ↑ / ↓  Onglets";
            return;
        }
        _hints.Text = _overlay.IsVisible
            ? (pad ? "Ⓐ Choisir     Ⓑ Retour" : "Entrée  Choisir     Échap  Retour")
            : (pad ? "Ⓐ Lancer     Ⓑ Retour     Ⓨ Options     Ⓧ Rechercher     LB / RB  Onglets     ☰ Quitter"
                   : "Flèches  Se déplacer     Entrée  Lancer     Échap  Retour     Clic droit / Menu  Options     Page ↑ / ↓  Onglets     Tape pour rechercher");
    }

    // =====================================================================
    //  Divers
    // =====================================================================

    private void UpdateClock()
    {
        var now = DateTime.Now;
        _clock.Text = now.ToString("HH:mm");
        _date.Text = now.ToString("dddd d MMMM");
        try
        {
            var power = System.Windows.Forms.SystemInformation.PowerStatus;
            if (power.BatteryChargeStatus.HasFlag(System.Windows.Forms.BatteryChargeStatus.NoSystemBattery)) _battery.Text = "";
            else
            {
                int pct = (int)Math.Round(power.BatteryLifePercent * 100);
                bool plugged = power.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online;
                _battery.Text = $"{(plugged ? "⚡ " : "")}{pct} %";
            }
        }
        catch { _battery.Text = ""; }
    }

    private void Toast(string message)
    {
        _toastText.Text = message;
        var show = new DoubleAnimationUsingKeyFrames();
        show.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(180))));
        show.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(2800))));
        show.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(3300))));
        _toast.BeginAnimation(OpacityProperty, show);
    }

    private void Sound(FidgetSound sound)
    {
        if (S.Sounds) FidgetSounds.Play(sound);
    }

    /// <summary>Fin d'un jeu lancé d'ici : le mode Big Picture repasse devant (comme sur console).</summary>
    private void OnGameChanged()
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            bool inGame = GameWatch.InGame;
            UpdateDecorVisibility();
            if (inGame) { _glowStory?.Pause(this); }
            else if (_wasInGame && S.ReturnAfterGame && IsLoaded)
            {
                if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                Topmost = true;
                Activate();
                Topmost = false;
                FocusFirstTile();
            }
            _wasInGame = inGame;
        }));
    }

    /// <summary>Réaffiche la fenêtre (ex. raccourci ou icône près de l'horloge pendant qu'elle est déjà ouverte).</summary>
    public void BringToFront()
    {
        if (_closed) return;
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Show();
        Topmost = true;
        Activate();
        Topmost = false;
    }
}
