using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace BureautiqueApp;

public partial class MainWindow : Window
{
    private readonly AppController _app;
    private readonly Dictionary<string, ImageSource?> _thumbnails = new();
    private List<DisplayMode> _modes = new();
    private bool _ready;          // devient vrai une fois la fenêtre construite
    private bool _loadingColors;  // évite d'appliquer les couleurs pendant qu'on remplit les curseurs
    private bool _loadingCrosshair;
    private CrosshairStyle _editing;  // le crosshair en cours de réglage

    public MainWindow(AppController app)
    {
        _app = app;
        InitializeComponent();
        WindowEffects.Attach(this);

        StartupSwitch.IsChecked = _app.StartWithWindows;
        ReapplySwitch.IsChecked = _app.Config.ReapplyColorsAtStartup;

        _app.WidgetsChanged += RefreshWidgets;
        RefreshWidgets();
        RefreshMonitors();
        _editing = _app.Config.Crosshair.Current.Clone();
        InitCrosshairPage();
        InitOverlayPage();
        InitSettingsPage();
        _deferred[BonusPage] = InitBonusPage;          // cube 3D : construit à la 1re ouverture de Bonus
        InitHomePage();
        InitLocalAiPage();
        InitDeadlinesPage();
        InitLiveNaturePage();
        InitImageGenPage();
        InitCategories();
        InitModesPage();
        InitHome();
        InitPrivateClient();
        _deferred[AutoClickPage] = InitAutoClick;
        GameWatch.Changed += OnGameFocusChanged;
        InitUpdatePanel();
        InitWidgetsExtras();
        InitAimPage();
        InitLeaderboard();
        InitSleepPage();
        ApplyBackground();
        InitThemesPage();
        InitAutoQuality();
        InitClassSettingsCard();

        // Un raccourci peut changer l'affichage ou les couleurs pendant que la fenêtre est ouverte.
        _app.DisplayChanged += LoadModes;
        _app.ColorsChanged += LoadColorSliders;

        _ready = true;
        LandingNav().IsChecked = true;   // l'accueil, ou la 1re page du mode Performance

        // Fenêtre active (cliquée) = animations à la fréquence de l'écran ; sinon économie.
        Activated += (_, _) => { UiFrameRate.Active = true; UpdateUiFpsMeter(); };
        Deactivated += (_, _) => { UiFrameRate.Active = false; UpdateUiFpsMeter(); };

        // Petite apparition en fondu à l'ouverture.
        RootBorder.Opacity = 0;
        Loaded += (_, _) => RootBorder.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(260)));
    }

    // =====================================================================
    //  Fenêtre : réduire / fermer / navigation
    // =====================================================================

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Quit_Click(object sender, RoutedEventArgs e) => _app.Quit();

    protected override void OnClosing(CancelEventArgs e)
    {
        // Fermer = cacher. L'appli reste près de l'horloge pour garder les widgets.
        // Fermer = la fenêtre est vraiment libérée (zéro mémoire / processeur gaspillé).
        // L'appli reste près de l'horloge pour garder les widgets ; un clic sur l'icône la rouvre.
        if (!_app.IsQuitting) _app.OnMainWindowHidden();
        base.OnClosing(e);
    }

    /// <summary>On se désabonne de tout et on arrête les minuteurs : rien ne garde la fenêtre en vie.</summary>
    protected override void OnClosed(EventArgs e)
    {
        _app.WidgetsChanged -= RefreshWidgets;
        _app.DisplayChanged -= LoadModes;
        _app.ColorsChanged -= LoadColorSliders;
        _app.CrosshairStatusChanged -= OnCrosshairStatusChanged;
        _app.FpsOverlayChanged -= OnFpsOverlayChanged;
        _app.PowerTimerChanged -= UpdateSleepState;

        if (_aimRunning || _aimCountdown != null || _aimFullscreen != null) AbortAim();
        _homeTimer.Stop();
        _sleepTimer.Stop();
        _bgTimer.Stop();
        _bgFrames?.Dispose();
        _bgFrames = null;
        CloseLocalAiPage();
        _deadlineTimer.Stop();
        CloseLiveNature();
        CloseImageGenView();
        CloseUpdatePanel();
        CloseModesPage();
        CloseAutoClick();
        GameWatch.Changed -= OnGameFocusChanged;
        _pingSession.Stop();
        _monitor.Dispose();
        UpdateWifiPage(false);
        _netUsage?.Dispose();
        _speedTest?.Cancel();
        UiFrameRate.Active = false;
        StopUiFpsMeter();
        SaveBonus();
        base.OnClosed(e);
    }

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        // En plein écran, Windows « déborde » de quelques pixels : on compense.
        RootBorder.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (!_ready) return;
        RelayHostedNavigation(sender);
        if (sender == NavHome) { ShowPage(HomePage); Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(PlayHomeIntro)); }
        else if (sender == NavWidgets) ShowPage(WidgetsPage);
        else if (sender == NavAim) ShowPage(AimPage);
        else if (sender == NavSleep) ShowPage(SleepPage);
        else if (sender == NavDisplay) { ShowPage(DisplayPage); LoadModes(); }
        else if (sender == NavColors) ShowPage(ColorsPage);
        else if (sender == NavCrosshair) ShowPage(CrosshairPage);
        else if (sender == NavOverlay) { ShowPage(OverlayPage); UpdateFpsStatus(); }
        else if (sender == NavWifi) ShowPage(WifiPage);
        else if (sender == NavMonitoring) ShowPage(MonitoringPage);
        else if (sender == NavLocalAi) ShowPage(LocalAiPage);
        else if (sender == NavDeadlines) ShowPage(DeadlinesPage);
        else if (sender == NavLiveNature) ShowPage(LiveNaturePage);
        else if (sender == NavImageGen) ShowPage(ImageGenPage);
        else if (sender == NavBonus) ShowPage(BonusPage);
        else if (sender == NavThemes) ShowPage(ThemesPage);
        else if (sender == NavSettings) ShowPage(SettingsPage);
        else if (sender == NavModes) ShowPage(ModesPage);
        else if (sender == NavPrivate) { ShowPage(PrivatePage); ShowPrivateState(); }
        else if (sender == NavAutoClick) ShowPage(AutoClickPage);
        else if (sender == NavOptimize) { ShowPage(OptimizePage); if (OptimizeTabs.Children.Count == 0) InitOptimizePage(); }
        else if (sender == NavNetwork) { ShowPage(NetworkPage); if (NetworkTabs.Children.Count == 0) InitNetworkPage(); }
        else if (sender == NavRemote) { ShowPage(RemotePage); if (RemoteTabs.Children.Count == 0) InitRemotePage(); }
        else if (sender == NavClass) { ShowPage(ClassPage); if (ClassTabs.Children.Count == 0) InitClassPage(); }
        else if (sender == NavHouse) { ShowPage(HousePage); if (HouseTabs.Children.Count == 0) InitHousePage(); }
        else if (sender == NavShop) { ShowPage(ShopPage); ShopContent.Child = ClassGate(BuildShopTab); }
        else if (sender == NavProfile) { ShowPage(ProfilePage); ProfileContent.Child = ClassGate(BuildClassProfileTab); }
        else if (sender == NavVillage) { ShowPage(VillagePage); VillageContent.Child = ClassGate(BuildVillage); }
        else if (sender == NavGames) { ShowPage(GamesPage); if (GamesTabs.Children.Count == 0) InitGamesPage(); }
        else if (sender == NavTools) { ShowPage(ToolsPage); if (ToolsTabs.Children.Count == 0) InitToolsPage(); }
    }

    /// <summary>
    /// Pages lourdes construites seulement à leur 1re ouverture (la fenêtre s'ouvre plus vite).
    /// Les pages à onglets (Optimisation, Réseau, Jeux, Outils) font pareil pour chaque onglet.
    /// </summary>
    private readonly Dictionary<FrameworkElement, Action> _deferred = new();

    private void ShowPage(FrameworkElement page)
    {
        if (_deferred.Remove(page, out var build)) build();
        if (page != AimPage && (_aimRunning || _aimCountdown != null)) AbortAim(); // on quitte une partie en cours
        foreach (var p in new FrameworkElement[] { HomePage, MonitoringPage, LocalAiPage, DeadlinesPage, LiveNaturePage, ImageGenPage, WidgetsPage, DisplayPage, ColorsPage, CrosshairPage, OverlayPage, WifiPage, AimPage, SleepPage, BonusPage, ThemesPage, SettingsPage, ModesPage, PrivatePage, AutoClickPage, OptimizePage, NetworkPage, RemotePage, ClassPage, HousePage, ShopPage, ProfilePage, VillagePage, GamesPage, ToolsPage })
            p.Visibility = p == page ? Visibility.Visible : Visibility.Collapsed;
        UpdateHomeTimer();
        UpdateWifiPage(page == WifiPage);
        UpdateLocalAiPage(page == LocalAiPage);
        UpdateDeadlinesPage(page == DeadlinesPage);
        UpdateLiveNaturePage(page == LiveNaturePage);
        UpdateImageGenPage(page == ImageGenPage);
        _settingsVisible = page == SettingsPage;
        UpdateUiFpsMeter();
        // Thèmes « neige » : les titres et cartes de la nouvelle page reçoivent leur neige.
        if (_snowCaps.Count > 0 || HasCardDecor(ThemeManager.CurrentTheme(_app.Config.Appearance)))
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(AddSnowCaps));

        // Glisse vers le haut + fondu. L'animation démarre APRÈS la mise en page de la nouvelle page :
        // sinon ses premières images sont « mangées » par le calcul de la page et elle saute.
        page.Opacity = 0;
        var move = page.RenderTransform as TranslateTransform;
        move?.BeginAnimation(TranslateTransform.YProperty, null);
        if (move != null) move.Y = 16;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
            var duration = TimeSpan.FromMilliseconds(380);
            page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
            move?.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(16, 0, duration) { EasingFunction = ease });
        }));
    }

    // =====================================================================
    //  PAGE WIDGETS
    // =====================================================================

    private sealed class WidgetItem
    {
        public required GifWidget Widget { get; init; }
        public required string Name { get; init; }
        public required string Info { get; init; }
        public ImageSource? Thumbnail { get; init; }
        public string Glyph { get; init; } = "";
        public Visibility GlyphVisibility => Thumbnail == null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshWidgets()
    {
        WidgetsList.ItemsSource = _app.Widgets.Select(w => new WidgetItem
        {
            Widget = w,
            Name = WidgetName(w.Config),
            Info = $"{w.Config.Scale * 100:0} % · {ModeText(w.Config.Mode)}{(w.Config.Locked ? " · verrouillé" : "")}",
            Thumbnail = w.Config.Kind == WidgetKind.Gif ? GetThumbnail(w.Config.ImagePath) : null,
            Glyph = WidgetContent.Glyph(w.Config.Kind)
        }).ToList();

        EmptyWidgets.Visibility = _app.Widgets.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ToggleWidgetsButton.Content = _app.WidgetsHidden ? "Afficher tout" : "Masquer tout";
        SyncPlacementChips();
    }

    private static string WidgetName(WidgetConfig c) => c.Kind switch
    {
        WidgetKind.Clock => "Horloge",
        WidgetKind.Weather => "Météo · " + c.City,
        WidgetKind.Note => "Post-it",
        WidgetKind.Countdown => "Compte à rebours" + (string.IsNullOrWhiteSpace(c.Text) ? "" : " · " + c.Text),
        WidgetKind.Music => "Musique",
        WidgetKind.Cube => "Fidget cube",
        WidgetKind.Spinner => "Hand spinner",
        WidgetKind.Drawing => "Dessin",
        WidgetKind.Deadlines => "Prochains rendus ISART",
        _ => Path.GetFileNameWithoutExtension(c.ImagePath)
    };

    private static string ModeText(WidgetMode mode) => mode switch
    {
        WidgetMode.Desktop => "sur le bureau",
        WidgetMode.TopMost => "toujours devant",
        _ => "normal"
    };

    private ImageSource? GetThumbnail(string path)
    {
        if (_thumbnails.TryGetValue(path, out var cached)) return cached;
        ImageSource? image = null;
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad; // ne bloque pas le fichier
            bitmap.UriSource = new Uri(path);
            bitmap.DecodePixelWidth = 320;
            bitmap.EndInit();
            bitmap.Freeze();
            image = bitmap;
        }
        catch
        {
            // Image illisible : la carte s'affiche sans aperçu.
        }
        _thumbnails[path] = image;
        return image;
    }

    private static GifWidget? WidgetOf(object sender) =>
        (sender as FrameworkElement)?.DataContext is WidgetItem item ? item.Widget : null;

    private void AddWidget_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choisir un GIF ou une image",
            Filter = "Images (*.gif;*.png;*.jpg;*.jpeg;*.bmp)|*.gif;*.png;*.jpg;*.jpeg;*.bmp|Tous les fichiers|*.*"
        };
        if (dialog.ShowDialog(this) != true) return;

        if (!_app.AddWidget(dialog.FileName))
            MessageBox.Show(this, "Impossible d'ouvrir cette image.", "BlopbLauncher", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void ToggleWidgets_Click(object sender, RoutedEventArgs e) => _app.ToggleWidgets();

    private void WidgetSmaller_Click(object sender, RoutedEventArgs e)
    {
        if (WidgetOf(sender) is { } w) _app.ResizeWidget(w, -1);
    }

    private void WidgetBigger_Click(object sender, RoutedEventArgs e)
    {
        if (WidgetOf(sender) is { } w) _app.ResizeWidget(w, +1);
    }

    private void WidgetMode_Click(object sender, RoutedEventArgs e)
    {
        if (WidgetOf(sender) is { } w) _app.CycleWidgetMode(w);
    }

    private void WidgetRemove_Click(object sender, RoutedEventArgs e)
    {
        if (WidgetOf(sender) is { } w) _app.RemoveWidget(w);
    }

    private void StartupSwitch_Click(object sender, RoutedEventArgs e) =>
        _app.StartWithWindows = StartupSwitch.IsChecked == true;

    // =====================================================================
    //  PAGE AFFICHAGE
    // =====================================================================

    private sealed record ResolutionItem(int Width, int Height)
    {
        public override string ToString() => $"{Width} × {Height}";
    }

    private sealed record FrequencyItem(int Hz)
    {
        public override string ToString() => $"{Hz} Hz";
    }

    private void RefreshMonitors()
    {
        var monitors = DisplayManager.GetMonitors();
        foreach (var box in new[] { DisplayMonitorBox, ColorMonitorBox })
        {
            string? previous = (box.SelectedItem as MonitorInfo)?.DeviceName;
            box.ItemsSource = monitors;
            int index = monitors.FindIndex(m => m.DeviceName == previous);
            if (monitors.Count > 0) box.SelectedIndex = Math.Max(0, index);
        }
    }

    private void RefreshDisplay_Click(object sender, RoutedEventArgs e) => RefreshMonitors();

    private void DisplayMonitorBox_SelectionChanged(object sender, SelectionChangedEventArgs e) => LoadModes();

    private void LoadModes()
    {
        if (DisplayMonitorBox.SelectedItem is not MonitorInfo monitor) return;

        var current = DisplayManager.GetCurrentMode(monitor.DeviceName);
        CurrentResText.Text = current is { } c ? $"{c.Width} × {c.Height}" : "inconnu";
        CurrentHzText.Text = current is { } c2 ? $"{c2.Frequency} Hz" : "";

        _modes = DisplayManager.GetModes(monitor.DeviceName);
        var resolutions = _modes.Select(m => new ResolutionItem(m.Width, m.Height)).Distinct().ToList();
        ResolutionBox.ItemsSource = resolutions;

        int index = current is { } cur ? resolutions.FindIndex(r => r.Width == cur.Width && r.Height == cur.Height) : 0;
        if (resolutions.Count > 0) ResolutionBox.SelectedIndex = Math.Max(0, index);
    }

    private void ResolutionBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ResolutionBox.SelectedItem is not ResolutionItem res || DisplayMonitorBox.SelectedItem is not MonitorInfo monitor) return;

        var current = DisplayManager.GetCurrentMode(monitor.DeviceName);
        var frequencies = _modes.Where(m => m.Width == res.Width && m.Height == res.Height)
                                .Select(m => m.Frequency).Distinct().OrderByDescending(f => f)
                                .Select(hz => new FrequencyItem(hz)).ToList();
        FrequencyList.ItemsSource = frequencies;

        int index = frequencies.FindIndex(f => f.Hz == current?.Frequency);
        if (frequencies.Count > 0) FrequencyList.SelectedIndex = Math.Max(0, index);
    }

    private void ApplyDisplay_Click(object sender, RoutedEventArgs e)
    {
        if (DisplayMonitorBox.SelectedItem is not MonitorInfo monitor
            || ResolutionBox.SelectedItem is not ResolutionItem res
            || FrequencyList.SelectedItem is not FrequencyItem freq) return;

        var mode = new DisplayMode(res.Width, res.Height, freq.Hz);
        _app.RequestDisplayChange(monitor.DeviceName, mode, this);
        LoadModes();
    }

    // =====================================================================
    //  PAGE COULEURS
    // =====================================================================

    private Slider[] AllSliders => new[] { SatSlider, BrightSlider, ContrastSlider, GammaSlider, RedSlider, GreenSlider, BlueSlider };

    private void ColorMonitorBox_SelectionChanged(object sender, SelectionChangedEventArgs e) => LoadColorSliders();

    private void LoadColorSliders()
    {
        if (ColorMonitorBox.SelectedItem is not MonitorInfo monitor) return;
        var s = _app.Config.GetColors(monitor.DeviceName);

        _loadingColors = true;
        SatSlider.Value = s.Saturation;
        BrightSlider.Value = s.Brightness;
        ContrastSlider.Value = s.Contrast;
        GammaSlider.Value = s.Gamma;
        RedSlider.Value = s.Red;
        GreenSlider.Value = s.Green;
        BlueSlider.Value = s.Blue;
        _loadingColors = false;

        bool saturation = _app.SaturationSupported(monitor.DeviceName);
        SatSlider.IsEnabled = saturation;
        var satDriver = GpuVendor.SaturationDriver(monitor.DeviceName);
        SatVendorText.Text = satDriver switch { GpuVendor.Kind.Amd => "AMD", GpuVendor.Kind.Nvidia => "NVIDIA", _ => GpuVendor.Name.Length > 0 ? GpuVendor.Name : "GPU" };
        string vendorHint = satDriver == GpuVendor.Kind.Nvidia
            ? " Sur NVIDIA, la saturation ne descend pas sous 100 (vibrance numérique)." : "";
        ColorStatus.Text = saturation
            ? "Les réglages s'appliquent en direct. Désactive l'éclairage nocturne et le HDR de Windows : ils écrasent ces couleurs." + vendorHint
            : $"Saturation indisponible sur cet écran (carte {(GpuVendor.Name.Length > 0 ? GpuVendor.Name : "inconnue")} : pilote AMD ou NVIDIA introuvable). Les autres réglages marchent quand même.";
        ColorStatus.Foreground = (Brush)FindResource("SubtleTextBrush");

        UpdateSliderLabels();
        HighlightPreset(s);
    }

    private void UpdateSliderLabels()
    {
        SatValue.Text = ((int)SatSlider.Value).ToString();
        int b = (int)BrightSlider.Value;
        BrightValue.Text = (b > 0 ? "+" : "") + b;
        ContrastValue.Text = $"{(int)ContrastSlider.Value} %";
        GammaValue.Text = (GammaSlider.Value / 100.0).ToString("0.00");
        RedValue.Text = $"{(int)RedSlider.Value} %";
        GreenValue.Text = $"{(int)GreenSlider.Value} %";
        BlueValue.Text = $"{(int)BlueSlider.Value} %";
    }

    private ColorSettings ReadSliders() => new()
    {
        Saturation = (int)Math.Round(SatSlider.Value),
        Brightness = (int)Math.Round(BrightSlider.Value),
        Contrast = (int)Math.Round(ContrastSlider.Value),
        Gamma = (int)Math.Round(GammaSlider.Value),
        Red = (int)Math.Round(RedSlider.Value),
        Green = (int)Math.Round(GreenSlider.Value),
        Blue = (int)Math.Round(BlueSlider.Value)
    };

    private void ColorSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready || _loadingColors) return;
        UpdateSliderLabels();
        ApplyColors(ReadSliders());
    }

    private void Preset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string key } || !ColorPresets.All.TryGetValue(key, out var preset)) return;
        if (ColorMonitorBox.SelectedItem is not MonitorInfo monitor) return;

        _app.Config.Colors[monitor.DeviceName] = preset.Clone();
        LoadColorSliders();
        ApplyColors(preset);
    }

    private void ApplyColors(ColorSettings settings)
    {
        if (ColorMonitorBox.SelectedItem is not MonitorInfo monitor) return;

        var (gammaOk, saturationOk) = _app.ApplyColors(monitor.DeviceName, settings);
        HighlightPreset(settings);

        if (gammaOk && saturationOk)
        {
            ColorStatus.Text = "✔ Appliqué.";
            ColorStatus.Foreground = (Brush)FindResource("SubtleTextBrush");
        }
        else
        {
            ColorStatus.Foreground = new SolidColorBrush(Color.FromRgb(0xFC, 0xA5, 0xA5));
            ColorStatus.Text = !gammaOk
                ? "Windows refuse ce réglage (trop fort par défaut). Pour débloquer : double-clic sur « activer-gamma-etendu.reg » dans le dossier de l'appli, accepte, puis redémarre le PC."
                : GpuVendor.SaturationDriver((ColorMonitorBox.SelectedItem as MonitorInfo)?.DeviceName ?? "") == GpuVendor.Kind.Nvidia
                    ? "La saturation n'a pas pu être appliquée. Dans le Panneau de configuration NVIDIA → Régler les paramètres de couleur du bureau, choisis « Utiliser les paramètres NVIDIA » puis réessaie."
                    : "La saturation n'a pas pu être appliquée. Dans AMD Adrenalin → Affichage, active « Couleur personnalisée » puis réessaie.";
        }
    }

    private void HighlightPreset(ColorSettings settings)
    {
        foreach (var tile in PresetPanel.Children.OfType<RadioButton>())
        {
            bool match = tile.Tag is string key
                         && ColorPresets.All.TryGetValue(key, out var preset)
                         && preset.SameAs(settings);
            tile.IsChecked = match;
        }
    }

    private void ReapplySwitch_Click(object sender, RoutedEventArgs e)
    {
        _app.Config.ReapplyColorsAtStartup = ReapplySwitch.IsChecked == true;
        _app.Config.Save();
    }

    // =====================================================================
    //  PAGE CROSSHAIR
    // =====================================================================

    private sealed record GameChip(string Game)
    {
        public override string ToString() => CrosshairPresets.GameLabel(Game);
    }

    private sealed class CrosshairItem
    {
        public required CrosshairStyle Crosshair { get; init; }
        public required string Name { get; init; }
        public required string Subtitle { get; init; }
        public bool IsSelected { get; init; }
    }

    private void OnCrosshairStatusChanged()
    {
        CrosshairStatusText.Text = _app.CrosshairStatus;
        CrosshairSwitch.IsChecked = _app.Config.Crosshair.Enabled; // si on a utilisé Ctrl+Maj+X
    }

    private void InitCrosshairPage()
    {
        CrosshairSwitch.IsChecked = _app.Config.Crosshair.Enabled;
        AutoHideSwitch.IsChecked = _app.Config.Crosshair.AutoHideInValorant;
        FillCrosshairMonitors();
        CrosshairStatusText.Text = _app.CrosshairStatus;
        _app.CrosshairStatusChanged += OnCrosshairStatusChanged;

        GameChips.ItemsSource = CrosshairPresets.Games.Select(g => new GameChip(g)).ToList();
        GameChips.SelectedIndex = Math.Max(0, Array.IndexOf(CrosshairPresets.Games, _editing.Game));
        LoadCrosshairEditor();
    }

    private void GameChips_SelectionChanged(object sender, SelectionChangedEventArgs e) => RefreshCrosshairTiles();

    private void RefreshCrosshairTiles()
    {
        string game = (GameChips.SelectedItem as GameChip)?.Game ?? "valorant";
        List<CrosshairStyle> list = game == "perso"
            ? _app.Config.Crosshair.Custom
            : CrosshairPresets.BuiltIn.Where(c => c.Game == game).ToList();

        CrosshairTiles.ItemsSource = list.Select(c => new CrosshairItem
        {
            Crosshair = c,
            Name = c.Name,
            Subtitle = c.Note.Length > 0 ? c.Note : "Preset perso",
            IsSelected = c.Id == _editing.Id
        }).ToList();

        NoCustomText.Visibility = game == "perso" && list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void CrosshairTile_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not CrosshairItem item) return;
        _editing = item.Crosshair.Clone();
        _app.SetCrosshair(_editing);
        LoadCrosshairEditor();
        RefreshCrosshairTiles();
    }

    /// <summary>Remplit les curseurs / interrupteurs avec le crosshair en cours.</summary>
    private void LoadCrosshairEditor()
    {
        _loadingCrosshair = true;
        XScaleSlider.Value = _editing.Scale;
        XLengthSlider.Value = _editing.Length;
        XThickSlider.Value = _editing.Thickness;
        XGapSlider.Value = _editing.Gap;
        XDotSlider.Value = _editing.DotSize;
        XOutlineSlider.Value = _editing.OutlineThickness;
        XCircleSlider.Value = _editing.CircleRadius;
        XOpacitySlider.Value = _editing.Opacity;
        LinesSwitch.IsChecked = _editing.Lines;
        DotSwitch.IsChecked = _editing.Dot;
        OutlineSwitch.IsChecked = _editing.Outline;
        CircleSwitch.IsChecked = _editing.Circle;
        TShapeSwitch.IsChecked = _editing.TShape;
        ColorHexBox.Text = _editing.Color;
        PresetNameBox.Text = _editing.IsCustom ? _editing.Name : _editing.Name + " perso";
        _loadingCrosshair = false;

        UpdateCrosshairLabels();
        EditorPreview.Crosshair = _editing.Clone();
        DeleteCrosshairButton.IsEnabled = _app.Config.Crosshair.Custom.Any(c => c.Id == _editing.Id);
        UpdateResetButton();
    }

    /// <summary>Le preset d'origine (intégré ou perso) du crosshair en cours, s'il existe.</summary>
    private CrosshairStyle? FindOriginal() =>
        CrosshairPresets.BuiltIn.FirstOrDefault(c => c.Id == _editing.Id)
        ?? _app.Config.Crosshair.Custom.FirstOrDefault(c => c.Id == _editing.Id);

    /// <summary>Le bouton n'est cliquable que si on a vraiment modifié quelque chose.</summary>
    private void UpdateResetButton()
    {
        var original = FindOriginal();
        ResetCrosshairButton.IsEnabled = original != null
            && System.Text.Json.JsonSerializer.Serialize(original) != System.Text.Json.JsonSerializer.Serialize(_editing);
    }

    private void ResetCrosshair_Click(object sender, RoutedEventArgs e)
    {
        if (FindOriginal() is not { } original) return;
        _editing = original.Clone();
        _app.SetCrosshair(_editing);
        LoadCrosshairEditor();
        RefreshCrosshairTiles();
    }

    private void UpdateCrosshairLabels()
    {
        XScaleValue.Text = $"{(int)XScaleSlider.Value} %";
        XLengthValue.Text = $"{(int)XLengthSlider.Value} px";
        XThickValue.Text = $"{(int)XThickSlider.Value} px";
        XGapValue.Text = $"{(int)XGapSlider.Value} px";
        XDotValue.Text = $"{(int)XDotSlider.Value} px";
        XOutlineValue.Text = $"{(int)XOutlineSlider.Value} px";
        XCircleValue.Text = $"{(int)XCircleSlider.Value} px";
        XOpacityValue.Text = $"{(int)XOpacitySlider.Value} %";
    }

    private void CrosshairSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => OnCrosshairEdited();

    private void CrosshairOption_Click(object sender, RoutedEventArgs e) => OnCrosshairEdited();

    private void OnCrosshairEdited()
    {
        if (!_ready || _loadingCrosshair) return;

        _editing.Scale = (int)Math.Round(XScaleSlider.Value);
        _editing.Length = (int)Math.Round(XLengthSlider.Value);
        _editing.Thickness = (int)Math.Round(XThickSlider.Value);
        _editing.Gap = (int)Math.Round(XGapSlider.Value);
        _editing.DotSize = (int)Math.Round(XDotSlider.Value);
        _editing.OutlineThickness = (int)Math.Round(XOutlineSlider.Value);
        _editing.CircleRadius = (int)Math.Round(XCircleSlider.Value);
        _editing.Opacity = (int)Math.Round(XOpacitySlider.Value);
        _editing.Lines = LinesSwitch.IsChecked == true;
        _editing.Dot = DotSwitch.IsChecked == true;
        _editing.Outline = OutlineSwitch.IsChecked == true;
        _editing.Circle = CircleSwitch.IsChecked == true;
        _editing.TShape = TShapeSwitch.IsChecked == true;

        UpdateCrosshairLabels();
        EditorPreview.Crosshair = _editing.Clone();
        _app.SetCrosshair(_editing);
        UpdateResetButton();
    }

    private static readonly Regex HexColor = new("^#?[0-9A-Fa-f]{6}$");

    private void ColorHexBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_ready || _loadingCrosshair) return;
        string text = ColorHexBox.Text.Trim();
        if (!HexColor.IsMatch(text)) return;
        _editing.Color = "#" + text.TrimStart('#').ToUpperInvariant();
        OnCrosshairEdited();
    }

    private void Swatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string color }) ColorHexBox.Text = color;
    }

    private void SaveCrosshair_Click(object sender, RoutedEventArgs e)
    {
        string name = PresetNameBox.Text.Trim();
        if (name.Length == 0) name = $"Perso {_app.Config.Crosshair.Custom.Count + 1}";

        var preset = _editing.Clone();
        preset.Id = Guid.NewGuid().ToString("N");
        preset.Name = name;
        preset.Game = "perso";
        preset.Note = "Preset perso";
        _app.SaveCustomCrosshair(preset);

        _editing = preset.Clone();
        _app.SetCrosshair(_editing);
        GameChips.SelectedIndex = Array.IndexOf(CrosshairPresets.Games, "perso"); // rafraîchit les tuiles
        RefreshCrosshairTiles();
        LoadCrosshairEditor();
    }

    private void DeleteCrosshair_Click(object sender, RoutedEventArgs e)
    {
        if (!_app.Config.Crosshair.Custom.Any(c => c.Id == _editing.Id)) return;
        var answer = MessageBox.Show(this, $"Supprimer le preset « {_editing.Name} » ?", "BlopbLauncher",
                                     MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        _app.DeleteCustomCrosshair(_editing.Id);
        RefreshCrosshairTiles();
        DeleteCrosshairButton.IsEnabled = false;
    }

    private void CrosshairSwitch_Click(object sender, RoutedEventArgs e) =>
        _app.SetCrosshairEnabled(CrosshairSwitch.IsChecked == true);

    private bool _crosshairMonitorsFilling;

    private void FillCrosshairMonitors()
    {
        _crosshairMonitorsFilling = true;
        var monitors = DisplayManager.GetMonitors();
        CrosshairMonitorBox.ItemsSource = monitors;
        CrosshairMonitorBox.SelectedItem = monitors.FirstOrDefault(m => m.DeviceName == _app.Config.Crosshair.Monitor)
                                           ?? monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors.FirstOrDefault();
        _crosshairMonitorsFilling = false;
    }

    private void CrosshairMonitorBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_crosshairMonitorsFilling || CrosshairMonitorBox.SelectedItem is not MonitorInfo m) return;
        _app.SetCrosshairMonitor(m.IsPrimary ? "" : m.DeviceName);
    }

    private void AutoHideSwitch_Click(object sender, RoutedEventArgs e) =>
        _app.SetCrosshairAutoHide(AutoHideSwitch.IsChecked == true);

    // =====================================================================
    //  PAGE PARAMÈTRES
    // =====================================================================

    private sealed record BackdropItem(string Key, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record ActionItem(HotkeyAction Action)
    {
        public override string ToString() => HotkeyText.ActionLabel(Action);
    }

    private sealed record ArgItem(string Value, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed class HotkeyItem
    {
        public required HotkeyBinding Binding { get; init; }
        public required string Description { get; init; }
        public required string Combo { get; init; }
    }

    private const string CaptureHint = "Cliquer ici, puis appuyer sur la combinaison voulue";
    private bool _loadingSettings;
    private bool _capturingKey;
    private uint _capturedMods;
    private uint _capturedKey;

    private void InitSettingsPage()
    {
        LoadAppearanceControls();

        BindActionBox.ItemsSource = new[]
        {
            HotkeyAction.Resolution, HotkeyAction.Frequency, HotkeyAction.ColorPreset, HotkeyAction.ConfirmDisplay,
            HotkeyAction.ToggleCrosshair, HotkeyAction.ToggleFpsOverlay, HotkeyAction.ToggleWidgets, HotkeyAction.OpenApp,
            HotkeyAction.Screenshot, HotkeyAction.SaveReplay, HotkeyAction.BigPicture
        }.Select(a => new ActionItem(a)).ToList();
        BindMonitorBox.ItemsSource = DisplayManager.GetMonitors();
        BindMonitorBox.SelectedIndex = 0;
        BindActionBox.SelectedIndex = 0;

        RefreshHotkeys();
    }

    // ---------- Apparence ----------

    private void LoadAppearanceControls()
    {
        var a = _app.Config.Appearance;
        _loadingSettings = true;
        TransparencySlider.Value = a.Transparency;
        var backdrops = new List<BackdropItem>
        {
            new("acrylic", "Acrylique (flou)"),
            new("mica", "Mica (teinté par le fond d'écran)"),
            new("none", "Aucun (fond uni)")
        };
        BackdropChips.ItemsSource = backdrops;
        BackdropChips.SelectedIndex = Math.Max(0, backdrops.FindIndex(b => b.Key == a.Backdrop));
        _loadingSettings = false;
        TransparencyValue.Text = $"{a.Transparency} %";
    }

    private void AccentSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string color }) return;
        _app.Config.Appearance.Accent = color;
        _app.ApplyAppearance();
    }

    private void TransparencySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready || _loadingSettings) return;
        int value = (int)Math.Round(TransparencySlider.Value);
        TransparencyValue.Text = $"{value} %";
        _app.Config.Appearance.Transparency = value;
        _app.ApplyAppearance();
    }

    private void BackdropChips_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || _loadingSettings || BackdropChips.SelectedItem is not BackdropItem item) return;
        _app.Config.Appearance.Backdrop = item.Key;
        _app.ApplyAppearance();
    }

    private void ResetAppearance_Click(object sender, RoutedEventArgs e)
    {
        _app.Config.Appearance = new AppearanceSettings();
        _app.ApplyAppearance();
        LoadAppearanceControls();
        ApplyBackground();
        ApplyTheme();
    }

    // ---------- Raccourcis ----------

    private static bool NeedsArgument(HotkeyAction action) =>
        action is HotkeyAction.Resolution or HotkeyAction.Frequency or HotkeyAction.ColorPreset;

    private void RefreshHotkeys()
    {
        var items = _app.Config.Hotkeys.Select(h => new HotkeyItem
        {
            Binding = h,
            Description = HotkeyText.Describe(h),
            Combo = HotkeyText.Combo(h)
        }).ToList();
        HotkeysList.ItemsSource = items;
        NoHotkeysText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RemoveHotkey_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not HotkeyItem item) return;
        _app.RemoveHotkey(item.Binding.Id);
        RefreshHotkeys();
    }

    private void BindActionBox_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateBindArguments();

    private void BindMonitorBox_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateBindArguments();

    /// <summary>Affiche « Écran » et « Valeur » seulement pour les actions qui en ont besoin, et remplit la liste.</summary>
    private void UpdateBindArguments()
    {
        if (BindActionBox.SelectedItem is not ActionItem action) return;

        bool needs = NeedsArgument(action.Action);
        var visibility = needs ? Visibility.Visible : Visibility.Collapsed;
        BindMonitorLabel.Visibility = visibility;
        BindMonitorBox.Visibility = visibility;
        BindArgLabel.Visibility = visibility;
        BindArgBox.Visibility = visibility;
        if (!needs) return;

        string? device = (BindMonitorBox.SelectedItem as MonitorInfo)?.DeviceName;
        var modes = device == null ? new List<DisplayMode>() : DisplayManager.GetModes(device);

        List<ArgItem> args = action.Action switch
        {
            HotkeyAction.Resolution => modes.Select(m => (m.Width, m.Height)).Distinct()
                                            .Select(r => new ArgItem($"{r.Width}x{r.Height}", $"{r.Width} × {r.Height}")).ToList(),
            HotkeyAction.Frequency => modes.Select(m => m.Frequency).Distinct().OrderByDescending(f => f)
                                           .Select(hz => new ArgItem(hz.ToString(), $"{hz} Hz")).ToList(),
            _ => ColorPresets.All.Keys.Select(k => new ArgItem(k, ColorPresets.Label(k))).ToList()
        };
        BindArgBox.ItemsSource = args;
        if (args.Count > 0) BindArgBox.SelectedIndex = 0;
    }

    private void CaptureKey_Click(object sender, RoutedEventArgs e)
    {
        _capturingKey = true;
        _app.SuspendHotkeys(); // sinon un raccourci existant se déclencherait au lieu d'être capturé
        CaptureKeyButton.Content = "Appuie sur la combinaison…  (Échap pour annuler)";
        BindStatus.Text = "";
    }

    private void StopCapture()
    {
        _capturingKey = false;
        _app.RegisterHotkeys();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && (_aimRunning || _aimCountdown != null))
        {
            e.Handled = true;
            AbortAim();
            return;
        }
        if (!_capturingKey)
        {
            // Ctrl+F : recherche dans le menu de gauche.
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            {
                e.Handled = true;
                NavSearchBox.Focus();
                NavSearchBox.SelectAll();
            }
            return;
        }
        e.Handled = true;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin or Key.ImeProcessed or Key.DeadCharProcessed)
            return; // on attend la « vraie » touche

        var modifiers = Keyboard.Modifiers;
        if (key == Key.Escape && modifiers == ModifierKeys.None)
        {
            StopCapture();
            CaptureKeyButton.Content = _capturedKey == 0 ? CaptureHint : HotkeyText.Combo(_capturedMods, _capturedKey);
            return;
        }

        uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        bool functionKey = key >= Key.F1 && key <= Key.F24;
        if (vk == 0) return;
        if (modifiers == ModifierKeys.None && !functionKey)
        {
            BindStatus.Text = "Ajoute Ctrl, Alt ou Maj (sauf pour F1 à F24) : sinon cette touche ne marcherait plus pour écrire.";
            return;
        }

        _capturedMods = (uint)modifiers;
        _capturedKey = vk;
        CaptureKeyButton.Content = HotkeyText.Combo(_capturedMods, _capturedKey);
        StopCapture();
    }

    private void AddHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (BindActionBox.SelectedItem is not ActionItem action) return;
        if (_capturedKey == 0)
        {
            BindStatus.Text = "Choisis d'abord les touches (bouton « Touches »).";
            return;
        }
        if (_app.Config.Hotkeys.Any(h => h.Modifiers == _capturedMods && h.Key == _capturedKey))
        {
            BindStatus.Text = "Cette combinaison est déjà utilisée par un autre raccourci de l'appli.";
            return;
        }

        var binding = new HotkeyBinding { Action = action.Action, Modifiers = _capturedMods, Key = _capturedKey };
        if (NeedsArgument(action.Action))
        {
            if (BindArgBox.SelectedItem is not ArgItem arg)
            {
                BindStatus.Text = "Choisis une valeur.";
                return;
            }
            binding.Argument = arg.Value;
            binding.Device = (BindMonitorBox.SelectedItem as MonitorInfo)?.DeviceName;
        }

        var failed = _app.AddHotkey(binding);
        BindStatus.Text = failed.Any(f => f.Id == binding.Id)
            ? "⚠ Ajouté, mais Windows refuse cette combinaison : un autre logiciel l'utilise déjà. Supprime-le et choisis-en une autre."
            : $"✔ « {HotkeyText.Describe(binding)} » sur {HotkeyText.Combo(binding)}.";

        _capturedKey = 0;
        _capturedMods = 0;
        CaptureKeyButton.Content = CaptureHint;
        RefreshHotkeys();
    }

    // =====================================================================
    //  PAGE BONUS (fidget cube)
    // =====================================================================

    private FidgetCube? _cube;

    private void InitBonusPage()
    {
        FidgetSounds.Enabled = _app.Config.FidgetSounds;
        FidgetSoundSwitch.IsChecked = _app.Config.FidgetSounds;
        _cube = new FidgetCube();
        CubeHost.Child = _cube;
        InitBonusTabs();
    }

    private void FidgetSoundSwitch_Click(object sender, RoutedEventArgs e)
    {
        bool on = FidgetSoundSwitch.IsChecked == true;
        FidgetSounds.Enabled = on;
        _app.Config.FidgetSounds = on;
        _app.Config.Save();
    }

    private void ResetCube_Click(object sender, RoutedEventArgs e) => _cube?.ResetView();

    // =====================================================================
    //  PAGE ACCUEIL (monitoring + musique)
    // =====================================================================

    private readonly SystemMonitor _monitor = new();
    private readonly MediaService _media = new();
    private readonly DispatcherTimer _homeTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private NowPlaying? _nowPlaying;
    private BitmapImage? _shownCover;
    private bool _homeBusy;

    private HardwareInfo? _hardware;
    private static HardwareInfo? s_hardware;

    private void InitHomePage()
    {
        BuildHardwareRows();
        _ = LoadHardwareAsync();
        _homeTimer.Tick += async (_, _) => await RefreshHome();
        IsVisibleChanged += (_, _) => UpdateHomeTimer();
        MusicProgress.SizeChanged += (_, _) => UpdateMusic();
    }

    /// <summary>On ne mesure le PC que quand l'accueil est affiché (inutile de consommer sinon).</summary>
    private void UpdateHomeTimer()
    {
        // Fenêtre visible, ou page prêtée au mode Big Picture (la fenêtre est alors cachée mais la page est à l'écran).
        bool shown = IsVisible || (_hostedNav != null && (_hostedNav == NavHome || _hostedNav == NavMonitoring));
        bool on = shown && !GameWatch.InGame && (HomePage.Visibility == Visibility.Visible || MonitoringPage.Visibility == Visibility.Visible);
        if (on && !_homeTimer.IsEnabled)
        {
            _homeTimer.Start();
            _ = RefreshHome();
        }
        else if (!on && _homeTimer.IsEnabled)
        {
            _homeTimer.Stop();
        }
    }

    private async Task RefreshHome()
    {
        if (_homeBusy) return;
        _homeBusy = true;
        try
        {
            var now = DateTime.Now;
            HomeGreeting.Text = now.Hour < 6 ? "Bonne nuit" : now.Hour < 18 ? "Bonjour" : "Bonsoir";
            string date = now.ToString("dddd d MMMM yyyy", System.Globalization.CultureInfo.GetCultureInfo("fr-FR"));
            HomeDate.Text = char.ToUpper(date[0]) + date[1..];
            HomeClock.Text = now.ToString("HH:mm");

            // Monitoring : seulement quand sa page est ouverte. Accueil : musique, son, météo.
            if (MonitoringPage.Visibility == Visibility.Visible) UpdateHardwareCards(await _monitor.ReadAsync());
            if (HomePage.Visibility == Visibility.Visible)
            {
                RefreshSound();
                _nowPlaying = await _media.GetAsync();
                UpdateMusic();
                if (_weather == null || DateTime.Now - _weather.Updated > TimeSpan.FromMinutes(30)) _ = LoadWeatherAsync();
            }
        }
        finally
        {
            _homeBusy = false;
        }
    }

    /// <summary>Nom et caractéristiques des composants (lus une fois, en arrière-plan).</summary>
    private async Task LoadHardwareAsync()
    {
        try
        {
            // Lu une seule fois par lancement de l'appli (WMI est lent), même si la fenêtre est rouverte.
            _hardware = s_hardware ??= await Task.Run(() => HardwareInfo.Detect());
        }
        catch
        {
            return;
        }
        _gpuRow!.Title.Text = _hardware.Gpu;
        _gpuRow.Detail.Text = _hardware.GpuDetail;
        _cpuRow!.Title.Text = _hardware.Cpu;
        _cpuRow.Detail.Text = _hardware.CpuDetail;
        _ramRow!.Title.Text = _hardware.Ram;
        _ramRow.Detail.Text = _hardware.RamDetail;
        _ssdRow!.Title.Text = _hardware.Disk;
        _ssdRow.Detail.Text = _hardware.DiskDetail;
    }

    // ---------- Lignes de matériel ----------

    private HardwareRow? _gpuRow, _cpuRow, _ramRow, _ssdRow, _psuRow;
    private readonly List<(TextBlock Label, Border Fill, TextBlock Value)> _coreBars = new();

    private void BuildHardwareRows()
    {
        _gpuRow = new HardwareRow("gpu", "Carte graphique");
        _gpuRow.Ring("load", "Utilisation");
        _gpuRow.Ring("temp", "Température");
        _gpuRow.Ring("hot", "Point chaud");
        _gpuRow.Ring("vram", "VRAM utilisée");
        _gpuRow.Ring("power", "Consommation");

        _cpuRow = new HardwareRow("cpu", "Processeur");
        _cpuRow.Ring("temp", "Température", 96);   // en premier et en grand : bien visible
        _cpuRow.Ring("load", "Utilisation");
        _cpuRow.Ring("freq", "Fréquence");
        _cpuRow.Ring("busiest", "Cœur le + chargé");
        _cpuRow.AddUnderRings(BuildHwInfoHint());

        _ramRow = new HardwareRow("ram", "Mémoire vive");
        _ramRow.Ring("pct", "Utilisée");
        _ramRow.Ring("used", "Go utilisés");
        _ramRow.Ring("commit", "Mémoire engagée");

        _ssdRow = new HardwareRow("ssd", "SSD");
        _ssdRow.Ring("space", "Espace utilisé");
        _ssdRow.Ring("activity", "Activité");
        _ssdRow.Ring("read", "Lecture");
        _ssdRow.Ring("write", "Écriture");

        _psuRow = new HardwareRow("psu", "Alimentation", expandable: false);
        var psuBox = new TextBox
        {
            Text = _app.Config.PsuName, Height = 30, FontSize = 12, Margin = new Thickness(0, 0, 0, 10),
            HorizontalAlignment = HorizontalAlignment.Left, Width = 320, ToolTip = "Tape la référence de ton alim (ex : Corsair RM850x)"
        };
        psuBox.TextChanged += (_, _) =>
        {
            _app.Config.PsuName = psuBox.Text;
            _app.SaveSoon();
            ShowPsuName();
        };
        _psuRow.AddUnderTitle(psuBox);
        _psuRow.Ring("gpuW", "Conso du GPU");
        ShowPsuName();

        foreach (var row in new[] { _gpuRow, _cpuRow, _ramRow, _ssdRow, _psuRow }) HardwarePanel.Children.Add(row.Root);
    }

    private Border? _hwInfoHint;

    /// <summary>Petit encadré qui explique comment avoir la vraie température du Ryzen (via HWiNFO).</summary>
    private Border BuildHwInfoHint()
    {
        var text = new TextBlock
        {
            FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("SubtleTextBrush"),
            Text = "Température du processeur : Windows ne la donne pas. Prends HWiNFO64 (gratuit, version portable = rien à installer), lance-le en « Sensors-only », " +
                   "clique sur l'engrenage (Settings) → coche « Shared Memory Support » → OK, et laisse-le ouvert (réduit). " +
                   "La température apparaît ici et dans l'overlay en 2 secondes. Version gratuite : à recocher toutes les 12 h."
        };
        // HWiNFO déjà installé → on propose de le lancer, sinon de le télécharger.
        string? exe = HwInfoReader.FindExe();
        var button = new Button
        {
            Content = exe != null ? "Lancer HWiNFO" : "Télécharger HWiNFO",
            Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 5, 12, 5)
        };
        button.Click += (_, _) =>
        {
            try
            {
                if (!HwInfoReader.Launch())
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://www.hwinfo.com/download/") { UseShellExecute = true });
            }
            catch { } // fenêtre admin refusée
        };
        // Version portable (dossier décompressé, rien à installer) : on montre où est HWiNFO64.exe.
        var portable = new Button { Content = "J'ai la version portable…", Margin = new Thickness(8, 8, 0, 0), Padding = new Thickness(12, 5, 12, 5) };
        portable.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Où est HWiNFO64.exe ?", Filter = "HWiNFO64|HWiNFO64.exe;HWiNFO64.EXE|Programmes|*.exe" };
            if (dialog.ShowDialog(this) != true) return;
            _app.Config.HwInfoPath = HwInfoReader.CustomPath = dialog.FileName;
            _app.SaveSoon();
            button.Content = "Lancer HWiNFO";
            HwInfoReader.Launch();
        };
        var auto = new CheckBox
        {
            Content = "Lancer HWiNFO en même temps que BlopbLauncher", Style = (Style)FindResource("SmallSwitch"),
            IsChecked = _app.Config.HwInfoAutoStart, Margin = new Thickness(0, 10, 0, 0)
        };
        auto.Click += (_, _) => { _app.Config.HwInfoAutoStart = auto.IsChecked == true; _app.SaveSoon(); };
        var buttons = new WrapPanel();
        buttons.Children.Add(button);
        buttons.Children.Add(portable);

        var panel = new StackPanel();
        panel.Children.Add(text);
        panel.Children.Add(buttons);
        panel.Children.Add(auto);
        _hwInfoHint = new Border
        {
            Margin = new Thickness(0, 6, 0, 0), Padding = new Thickness(12, 9, 12, 10), CornerRadius = new CornerRadius(9),
            Background = new SolidColorBrush(Color.FromArgb(0x22, 0xF5, 0x9E, 0x0B)), Child = panel, MaxWidth = 560,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        return _hwInfoHint;
    }

    private void ShowPsuName()
    {
        if (_psuRow == null) return;
        string name = _app.Config.PsuName.Trim();
        _psuRow.Title.Text = name.Length > 0 ? name : "Alimentation";
        _psuRow.Detail.Text = name.Length > 0
            ? "Alimentation · pas de capteur (non reliée à Windows)"
            : "Tape sa référence ci-dessous (elle n'est pas détectable par Windows)";
    }

    /// <summary>Grille des cœurs du processeur (créée au 1er passage, puis mise à jour).</summary>
    private void UpdateCoreBars(IReadOnlyList<CoreReading> cores, int baseMhz)
    {
        if (_cpuRow == null || cores.Count == 0) return;
        if (_coreBars.Count != cores.Count)
        {
            _coreBars.Clear();
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Margin = new Thickness(0, 6, 0, 0) };
            foreach (var core in cores)
            {
                var label = new TextBlock { FontSize = 11, Foreground = (Brush)FindResource("SubtleTextBrush") };
                var fill = new Border { CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
                fill.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
                var track = new Grid { Height = 4, Margin = new Thickness(0, 3, 0, 2) };
                track.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)), CornerRadius = new CornerRadius(2) });
                track.Children.Add(fill);
                var value = new TextBlock { FontSize = 11 };
                var cell = new StackPanel { Margin = new Thickness(0, 0, 14, 10) };
                cell.Children.Add(label);
                cell.Children.Add(track);
                cell.Children.Add(value);
                grid.Children.Add(cell);
                _coreBars.Add((label, fill, value));
            }
            _cpuRow.Extra.Children.Clear();
            _cpuRow.Extra.Children.Add(new TextBlock { Text = "Chaque thread du processeur", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 4) });
            _cpuRow.Extra.Children.Add(grid);
        }
        var fr = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
        for (int i = 0; i < cores.Count; i++)
        {
            var (label, fill, value) = _coreBars[i];
            label.Text = $"Thread {cores[i].Index + 1}";
            fill.Width = 150 * cores[i].Load / 100;
            value.Text = cores[i].PerformancePercent is { } perf && baseMhz > 0
                ? string.Format(fr, "{0:0} % · {1:0.00} GHz", cores[i].Load, baseMhz * perf / 100 / 1000)
                : $"{cores[i].Load:0} %";
        }
    }

    private void UpdateHardwareCards(SystemSnapshot s)
    {
        if (_gpuRow == null || _cpuRow == null || _ramRow == null || _ssdRow == null || _psuRow == null) return;
        var fr = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
        string N(double? v, string format) => v is { } x ? x.ToString(format, fr) : "--";
        static Color? Heat(double? t, double warm, double hot) =>
            t >= hot ? Color.FromRgb(0xEF, 0x44, 0x44) : t >= warm ? Color.FromRgb(0xF5, 0x9E, 0x0B) : null;

        // ---------- Carte graphique ----------
        var amd = s.Amd;
        double vramTotal = _hardware?.GpuVramGb ?? 16;
        _gpuRow.SetRing("load", (s.GpuPercent ?? 0) / 100, N(s.GpuPercent, "0"), "%");
        _gpuRow.SetRing("temp", (amd.Edge ?? 0) / 110, N(amd.Edge, "0"), "°C", Heat(amd.Edge, 75, 85));
        _gpuRow.SetRing("hot", (amd.Hotspot ?? 0) / 110, N(amd.Hotspot, "0"), "°C", Heat(amd.Hotspot, 90, 100));
        _gpuRow.SetRing("vram", (s.VramUsedGb ?? 0) / vramTotal, N(s.VramUsedGb, "0.0"), $"/ {vramTotal:0} Go");
        _gpuRow.SetRing("power", (amd.Power ?? 0) / 263, N(amd.Power, "0"), "W");
        _gpuRow.Fact("gclk", "Fréquence du GPU", amd.GfxClock is { } g ? $"{g:0} MHz" : "--");
        _gpuRow.Fact("mclk", "Fréquence mémoire", amd.MemClock is { } m ? $"{m:0} MHz" : "--");
        _gpuRow.Fact("fan", "Ventilateurs", amd.FanRpm is { } rpm ? $"{rpm:0} tr/min{(amd.FanPercent is { } fp ? $" ({fp:0} %)" : "")}" : "--");
        _gpuRow.Fact("mtemp", "Température mémoire", amd.MemoryTemp is { } mt ? $"{mt:0} °C" : "--");
        _gpuRow.Fact("volt", "Tension du GPU", amd.GfxVoltage is { } v ? string.Format(fr, "{0:0.000} V", v) : "--");
        _gpuRow.Fact("vramfree", "VRAM libre", s.VramUsedGb is { } vu ? string.Format(fr, "{0:0.0} Go", vramTotal - vu) : "--");

        // ---------- Processeur ----------
        int baseMhz = _hardware?.CpuBaseMhz ?? 0;
        double? ghz = s.CpuPerformancePercent is { } perf && baseMhz > 0 ? baseMhz * perf / 100 / 1000 : null;
        double? board = s.CpuTemperature; // HWiNFO (Tctl/Tdie) si lancé, sinon carte mère
        var busiest = s.Cores.OrderByDescending(c => c.Load).FirstOrDefault();
        _cpuRow.SetRing("load", (s.CpuPercent ?? 0) / 100, N(s.CpuPercent, "0"), "%");
        _cpuRow.SetRing("freq", (ghz ?? 0) / 5.4, N(ghz, "0.00"), "GHz");
        _cpuRow.SetRing("temp", (board ?? 0) / 95, N(board, "0"), "°C", Heat(board, 80, 90),
                        s.CpuTemps.Main != null ? "Température (Tctl/Tdie)" : board != null ? "Temp. (carte mère)" : "Temp. : lance HWiNFO");
        _hwInfoHint!.Visibility = s.CpuTemps.Main != null ? Visibility.Collapsed : Visibility.Visible;
        // Chaque point chaud du processeur (CCD, SoC…) dans « Plus de détails ».
        int hot = 0;
        foreach (var (label, value) in s.CpuTemps.All)
            _cpuRow.Fact($"hw{hot++}", label, string.Format(fr, "{0:0.0} °C", value));
        _cpuRow.SetRing("busiest", (busiest?.Load ?? 0) / 100, busiest != null ? $"{busiest.Load:0}" : "--", "%",
                        label: busiest != null ? $"Thread {busiest.Index + 1} (le + chargé)" : "Cœur le + chargé");
        _cpuRow.Fact("threads", "Threads chargés (> 50 %)", $"{s.Cores.Count(c => c.Load > 50)} / {s.Cores.Count}");
        _cpuRow.Fact("base", "Fréquence de base", baseMhz > 0 ? string.Format(fr, "{0:0.0} GHz", baseMhz / 1000.0) : "--");
        _cpuRow.Fact("boost", "Fréquence actuelle", ghz is { } gz ? string.Format(fr, "{0:0.00} GHz", gz) : "--");
        int zone = 0;
        foreach (var (name, temp) in s.ThermalZones.OrderBy(z => z.Key))
            _cpuRow.Fact($"tz{zone++}", $"Capteur {name.Replace("\\_TZ.", "")}", string.Format(fr, "{0:0.0} °C", temp));
        UpdateCoreBars(s.Cores, baseMhz);

        // ---------- Mémoire vive ----------
        double ramRatio = s.RamTotalGb > 0 ? s.RamUsedGb / s.RamTotalGb : 0;
        _ramRow.SetRing("pct", ramRatio, $"{ramRatio * 100:0}", "%");
        _ramRow.SetRing("used", ramRatio, s.RamUsedGb.ToString("0.0", fr), $"/ {s.RamTotalGb:0} Go");
        double? commitRatio = s.CommittedGb / s.CommitLimitGb;
        _ramRow.SetRing("commit", commitRatio ?? 0, N(s.CommittedGb, "0"), "Go");
        _ramRow.Fact("free", "Libre", string.Format(fr, "{0:0.0} Go", s.RamTotalGb - s.RamUsedGb));
        _ramRow.Fact("total", "Total", string.Format(fr, "{0:0.0} Go", s.RamTotalGb));
        _ramRow.Fact("commitlimit", "Limite d'engagement", s.CommitLimitGb is { } cl ? string.Format(fr, "{0:0} Go", cl) : "--");
        _ramRow.Fact("cache", "Cache système", s.CacheGb is { } cg ? string.Format(fr, "{0:0.0} Go", cg) : "--");
        if (_hardware != null) _ramRow.Fact("sticks", "Barrettes", _hardware.RamDetail);

        // ---------- SSD ----------
        try
        {
            var system = new System.IO.DriveInfo(System.IO.Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
            double total = system.TotalSize / 1e9, used = (system.TotalSize - system.TotalFreeSpace) / 1e9;
            string Size(double gb) => gb >= 1000 ? string.Format(fr, "{0:0.00} To", gb / 1000) : string.Format(fr, "{0:0} Go", gb);
            _ssdRow.SetRing("space", used / total, $"{used / total * 100:0}", "%");
            int d = 0;
            foreach (var drive in System.IO.DriveInfo.GetDrives().Where(x => x.IsReady && x.DriveType == System.IO.DriveType.Fixed))
            {
                double t = drive.TotalSize / 1e9, f = drive.TotalFreeSpace / 1e9;
                _ssdRow.Fact($"drive{d++}", $"Lecteur {drive.Name.TrimEnd('\\')} {drive.VolumeLabel}".Trim(), $"{Size(f)} libres sur {Size(t)}");
            }
        }
        catch
        {
            _ssdRow.SetRing("space", 0, "--", "%");
        }
        _ssdRow.SetRing("activity", (s.DiskActivityPercent ?? 0) / 100, N(s.DiskActivityPercent, "0"), "%");
        _ssdRow.SetRing("read", (s.DiskReadMBs ?? 0) / 7100, N(s.DiskReadMBs, "0"), "Mo/s");
        _ssdRow.SetRing("write", (s.DiskWriteMBs ?? 0) / 6000, N(s.DiskWriteMBs, "0"), "Mo/s");

        // ---------- Alimentation ----------
        _psuRow.SetRing("gpuW", (amd.Power ?? 0) / 263, N(amd.Power, "0"), "W");
    }

    private void UpdateMusic()
    {
        if (_nowPlaying is not { } np)
        {
            MusicTitle.Text = "Rien ne joue";
            MusicArtist.Text = "Lance une musique sur Deezer pour la voir ici.";
            MusicApp.Text = "—";
            CoverArt.Background = new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0));
            CoverPlaceholder.Visibility = Visibility.Visible;
            _shownCover = null;
            MusicProgressFill.Width = 0;
            MusicPosition.Text = "";
            MusicDuration.Text = "";
            MusicPlayButton.Content = "";
            return;
        }

        MusicTitle.Text = string.IsNullOrWhiteSpace(np.Title) ? "Titre inconnu" : np.Title;
        MusicArtist.Text = string.IsNullOrWhiteSpace(np.Album) ? np.Artist : $"{np.Artist} · {np.Album}";
        MusicApp.Text = np.App;
        MusicPlayButton.Content = np.IsPlaying ? "" : ""; // pause / lecture

        if (np.Cover != _shownCover)
        {
            _shownCover = np.Cover;
            if (np.Cover != null)
            {
                CoverArt.Background = new ImageBrush(np.Cover) { Stretch = Stretch.UniformToFill };
                CoverPlaceholder.Visibility = Visibility.Collapsed;
            }
            else
            {
                CoverArt.Background = new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0));
                CoverPlaceholder.Visibility = Visibility.Visible;
            }
        }

        if (np.Duration > TimeSpan.Zero)
        {
            double ratio = Math.Clamp(np.Position.TotalSeconds / np.Duration.TotalSeconds, 0, 1);
            MusicProgressFill.Width = MusicProgress.ActualWidth * ratio;
            MusicPosition.Text = FormatTime(np.Position);
            MusicDuration.Text = FormatTime(np.Duration);
        }
        else
        {
            MusicProgressFill.Width = 0;
            MusicPosition.Text = "";
            MusicDuration.Text = "";
        }
    }

    private static string FormatTime(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");

    private async void MusicPlayPause_Click(object sender, RoutedEventArgs e) { await _media.PlayPauseAsync(); await Task.Delay(250); await RefreshHome(); }
    private async void MusicNext_Click(object sender, RoutedEventArgs e) { await _media.NextAsync(); await Task.Delay(400); await RefreshHome(); }
    private async void MusicPrevious_Click(object sender, RoutedEventArgs e) { await _media.PreviousAsync(); await Task.Delay(400); await RefreshHome(); }

    // =====================================================================
    //  WIDGETS PRÉDÉFINIS + PLACEMENT
    // =====================================================================

    private sealed record PlacementItem(WidgetMode Mode, string Label)
    {
        public override string ToString() => Label;
    }

    private bool _syncingPlacement;

    private void InitWidgetsExtras()
    {
        PlacementChips.ItemsSource = new List<PlacementItem>
        {
            new(WidgetMode.Desktop, "Sur le bureau"),
            new(WidgetMode.Normal, "Normal"),
            new(WidgetMode.TopMost, "Premier plan (par-dessus tout)")
        };
        SyncPlacementChips();
    }

    /// <summary>Coche le placement commun à tous les widgets (rien si ils sont différents).</summary>
    private void SyncPlacementChips()
    {
        if (PlacementChips.ItemsSource is not List<PlacementItem> items) return;
        _syncingPlacement = true;
        var modes = _app.Widgets.Select(w => w.Config.Mode).Distinct().ToList();
        PlacementChips.SelectedIndex = modes.Count == 1 ? items.FindIndex(i => i.Mode == modes[0]) : -1;
        _syncingPlacement = false;
    }

    private void PlacementChips_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingPlacement || PlacementChips.SelectedItem is not PlacementItem item) return;
        _app.SetAllWidgetsMode(item.Mode);
        ToastWindow.Notify("Widgets : " + item.Label.ToLower());
    }

    private void AddClock_Click(object sender, RoutedEventArgs e) =>
        _app.AddWidget(new WidgetConfig { Kind = WidgetKind.Clock });

    private void AddMusicWidget_Click(object sender, RoutedEventArgs e) => _app.AddWidget(new WidgetConfig { Kind = WidgetKind.Music, Mode = WidgetMode.TopMost });
    private void AddCubeWidget_Click(object sender, RoutedEventArgs e) => _app.AddWidget(new WidgetConfig { Kind = WidgetKind.Cube });
    private void AddSpinnerWidget_Click(object sender, RoutedEventArgs e) => _app.AddWidget(new WidgetConfig { Kind = WidgetKind.Spinner });
    private void AddDrawingWidget_Click(object sender, RoutedEventArgs e) => _app.AddWidget(new WidgetConfig { Kind = WidgetKind.Drawing, Mode = WidgetMode.Normal });

    private void AddNote_Click(object sender, RoutedEventArgs e) =>
        _app.AddWidget(new WidgetConfig { Kind = WidgetKind.Note, Text = "Clique ici pour écrire…" });

    private void ShowWeatherForm_Click(object sender, RoutedEventArgs e)
    {
        CountdownForm.Visibility = Visibility.Collapsed;
        WeatherForm.Visibility = WeatherForm.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        WidgetFormStatus.Text = "";
        if (WeatherForm.Visibility == Visibility.Visible) WeatherCityBox.Focus();
    }

    private async void AddWeather_Click(object sender, RoutedEventArgs e)
    {
        string city = WeatherCityBox.Text.Trim();
        if (city.Length == 0)
        {
            WidgetFormStatus.Text = "Écris le nom d'une ville.";
            return;
        }
        WidgetFormStatus.Text = "Recherche de la ville…";
        var place = await WidgetContent.GeocodeAsync(city);
        if (place is not { } p)
        {
            WidgetFormStatus.Text = "Ville introuvable (ou pas d'Internet). Vérifie l'orthographe.";
            return;
        }
        _app.AddWidget(new WidgetConfig { Kind = WidgetKind.Weather, City = p.Name, Latitude = p.Lat, Longitude = p.Lon });
        WidgetFormStatus.Text = $"✔ Météo de {p.Name} ajoutée.";
        WeatherForm.Visibility = Visibility.Collapsed;
        WeatherCityBox.Text = "";
    }

    private void ShowCountdownForm_Click(object sender, RoutedEventArgs e)
    {
        WeatherForm.Visibility = Visibility.Collapsed;
        CountdownForm.Visibility = CountdownForm.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        WidgetFormStatus.Text = "";
        if (CountdownDateBox.Text.Length == 0) CountdownDateBox.Text = DateTime.Today.AddDays(7).ToString("dd/MM/yyyy");
        if (CountdownTimeBox.Text.Length == 0) CountdownTimeBox.Text = "09:00";
    }

    private void AddCountdown_Click(object sender, RoutedEventArgs e)
    {
        string text = $"{CountdownDateBox.Text.Trim()} {CountdownTimeBox.Text.Trim()}";
        var formats = new[] { "dd/MM/yyyy HH:mm", "d/M/yyyy H:mm", "dd/MM/yyyy H:mm", "d/M/yyyy HH:mm", "dd/MM/yyyy HH'h'mm", "dd/MM/yyyy" };
        if (!DateTime.TryParseExact(text.Trim(), formats, System.Globalization.CultureInfo.GetCultureInfo("fr-FR"),
                                    System.Globalization.DateTimeStyles.None, out var target))
        {
            WidgetFormStatus.Text = "Date ou heure invalide. Exemple : 19/01/2027 et 09:00.";
            return;
        }
        if (target <= DateTime.Now)
        {
            WidgetFormStatus.Text = "Cette date est déjà passée.";
            return;
        }
        _app.AddWidget(new WidgetConfig { Kind = WidgetKind.Countdown, Text = CountdownTitleBox.Text.Trim(), Target = target });
        WidgetFormStatus.Text = "✔ Compte à rebours ajouté.";
        CountdownForm.Visibility = Visibility.Collapsed;
        CountdownTitleBox.Text = "";
    }

    // =====================================================================
    //  PAGE AIM TRAINER
    // =====================================================================

    private sealed record DifficultyItem(AimDifficulty Value, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed class AimHistoryItem
    {
        public required string When { get; init; }
        public required string What { get; init; }
        public required string Score { get; init; }
        public required string Accuracy { get; init; }
        public required string Reaction { get; init; }
    }

    private bool _aimRunning;
    private DispatcherTimer? _aimCountdown;

    private static string AimModeLabel(AimMode m) => m switch
    {
        AimMode.Reflex => "Réflexe",
        AimMode.Tracking => "Tracking",
        _ => "Gridshot"
    };

    private static string DifficultyLabel(AimDifficulty d) => d switch
    {
        AimDifficulty.Easy => "Facile",
        AimDifficulty.Hard => "Difficile",
        _ => "Normal"
    };

    private static string FormatScore(AimResult r) => r.Mode == AimMode.Tracking ? $"{r.Score:0} %" : $"{r.Score:0}";

    private void InitAimPage()
    {
        var difficulties = new List<DifficultyItem>
        {
            new(AimDifficulty.Easy, "Facile"), new(AimDifficulty.Normal, "Normal"), new(AimDifficulty.Hard, "Difficile")
        };
        AimDifficultyChips.ItemsSource = difficulties;
        AimDifficultyChips.SelectedIndex = difficulties.FindIndex(d => d.Value == _app.Config.AimDifficulty);
        AimDurationSlider.Value = Math.Clamp(_app.Config.AimSeconds, 10, 120);
        AimDurationValue.Text = $"{(int)AimDurationSlider.Value} s";
        AimModeGridshot.IsChecked = _app.Config.AimMode == AimMode.Gridshot;
        AimModeReflex.IsChecked = _app.Config.AimMode == AimMode.Reflex;
        AimModeTracking.IsChecked = _app.Config.AimMode == AimMode.Tracking;

        AimFullscreenSwitch.IsChecked = _app.Config.AimFullscreen;
        Arena.StatsChanged += UpdateAimHud;
        Arena.Finished += OnAimFinished;
        RefreshAimHistory();
    }

    private void AimMode_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string tag } && Enum.TryParse<AimMode>(tag, out var mode))
        {
            _app.Config.AimMode = mode;
            _app.SaveSoon();
        }
    }

    private void AimDurationSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready) return;
        AimDurationValue.Text = $"{(int)AimDurationSlider.Value} s";
        _app.Config.AimSeconds = (int)AimDurationSlider.Value;
        _app.SaveSoon();
    }

    private void AimDifficultyChips_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || AimDifficultyChips.SelectedItem is not DifficultyItem item) return;
        _app.Config.AimDifficulty = item.Value;
        _app.SaveSoon();
    }

    private void AimFullscreenSwitch_Click(object sender, RoutedEventArgs e)
    {
        _app.Config.AimFullscreen = AimFullscreenSwitch.IsChecked == true;
        _app.SaveSoon();
    }

    private AimFullscreenWindow? _aimFullscreen;

    /// <summary>Déplace la zone de jeu dans une fenêtre plein écran (même écran que l'appli).</summary>
    private void EnterAimFullscreen()
    {
        if (_aimFullscreen != null) return;
        AimHost.Children.Remove(AimPlayArea);
        _aimFullscreen = new AimFullscreenWindow(this, AimPlayArea);
        _aimFullscreen.EscapePressed += AbortAim;
        var window = _aimFullscreen;
        window.Closed += (_, _) =>
        {
            if (_aimFullscreen != window) return; // déjà fermée par nous
            _aimFullscreen = null;                 // fermée par Alt+F4 : on récupère la zone de jeu
            window.Release();
            if (AimPlayArea.Parent == null) AimHost.Children.Add(AimPlayArea);
            AbortAim();
        };
        _aimFullscreen.Show();
        _aimFullscreen.Activate();
    }

    private void ExitAimFullscreen()
    {
        if (_aimFullscreen == null) return;
        var window = _aimFullscreen;
        _aimFullscreen = null;
        window.Release();
        window.Close();
        if (AimPlayArea.Parent == null) AimHost.Children.Add(AimPlayArea);
        if (IsVisible) Activate();
    }

    private void AimLaunch_Click(object sender, RoutedEventArgs e)
    {
        if (_app.Config.AimFullscreen) EnterAimFullscreen();
        var c = _app.Config;
        AimConfirmText.Text = $"{AimModeLabel(c.AimMode)} · {c.AimSeconds} s · {DifficultyLabel(c.AimDifficulty)}. Lancer le compte à rebours ?";
        AimConfirm.Visibility = Visibility.Visible;
    }

    private void AimConfirmNo_Click(object sender, RoutedEventArgs e)
    {
        AimConfirm.Visibility = Visibility.Collapsed;
        ExitAimFullscreen();
    }

    private void AimConfirmYes_Click(object sender, RoutedEventArgs e)
    {
        AimConfirm.Visibility = Visibility.Collapsed;
        StartAimCountdown();
    }

    /// <summary>3… 2… 1… GO ! puis la partie démarre.</summary>
    private void StartAimCountdown()
    {
        Arena.Stop();
        AimSetup.Visibility = Visibility.Collapsed;
        AimResultPanel.Visibility = Visibility.Collapsed;
        AimGame.Visibility = Visibility.Visible;
        AimTimeText.Text = $"{_app.Config.AimSeconds:0.0} s";
        AimScoreText.Text = "";
        AimAccuracyText.Text = AimModeLabel(_app.Config.AimMode) + " · " + DifficultyLabel(_app.Config.AimDifficulty);

        int count = 3;
        void ShowCount(string text)
        {
            AimCountdownText.Text = text;
            AimCountdownText.BeginAnimation(OpacityProperty, null); // annule le fondu précédent
            AimCountdownText.Opacity = 1;
            var pop = new DoubleAnimation(1.7, 1, TimeSpan.FromMilliseconds(350)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            AimCountdownScale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
            AimCountdownScale.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
        }
        ShowCount("3");
        FidgetSounds.Play(FidgetSound.Tick);

        _aimCountdown = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _aimCountdown.Tick += (_, _) =>
        {
            count--;
            if (count > 0)
            {
                ShowCount(count.ToString());
                FidgetSounds.Play(FidgetSound.Tick);
            }
            else if (count == 0)
            {
                ShowCount("GO !");
                FidgetSounds.Play(FidgetSound.Switch);
                _aimRunning = true;
                Arena.Start(_app.Config.AimMode, _app.Config.AimDifficulty, _app.Config.AimSeconds);
            }
            else
            {
                AimCountdownText.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(250)));
                _aimCountdown?.Stop();
                _aimCountdown = null;
            }
        };
        _aimCountdown.Start();
    }

    private void UpdateAimHud()
    {
        AimTimeText.Text = $"{Arena.TimeLeft:0.0} s";
        if (_app.Config.AimMode == AimMode.Tracking)
        {
            AimScoreText.Text = $"{Arena.Score:0} % sur la cible";
        }
        else
        {
            AimScoreText.Text = $"{Arena.Hits} touchée{(Arena.Hits > 1 ? "s" : "")}";
            AimAccuracyText.Text = Arena.Hits + Arena.Misses == 0 ? "" : $"précision {Arena.Accuracy:P0}";
        }
    }

    private void OnAimFinished()
    {
        _aimRunning = false;
        var result = Arena.Result();
        double best = _app.Config.AimHistory.Where(h => h.Mode == result.Mode && h.Difficulty == result.Difficulty)
                                            .Select(h => h.Score).DefaultIfEmpty(0).Max();
        _app.AddAimResult(result);

        AimResultScore.Text = FormatScore(result);
        AimResultLabel.Text = result.Mode == AimMode.Tracking ? "du temps sur la cible" : "cibles touchées";
        string details = $"{AimModeLabel(result.Mode)} · {DifficultyLabel(result.Difficulty)} · {result.Seconds} s\n" +
                         $"Précision : {result.Accuracy:P0}";
        if (result.ReactionMs is { } ms) details += $"  ·  Réaction moyenne : {ms:0} ms";
        details += result.Score > best ? "\n🏆 Nouveau record (sur tes 10 derniers scores) !" : $"\nMeilleur score récent : {(result.Mode == AimMode.Tracking ? $"{best:0} %" : $"{best:0}")}";
        AimResultDetails.Text = details;
        AimResultPanel.Visibility = Visibility.Visible;
        RefreshAimHistory();
        SubmitAimOnline(result);   // record ? → classement en ligne
    }

    private void AimRetry_Click(object sender, RoutedEventArgs e) => StartAimCountdown();

    private void AimQuit_Click(object sender, RoutedEventArgs e) => AbortAim();

    /// <summary>Arrête tout et revient aux réglages.</summary>
    private void AbortAim()
    {
        _aimCountdown?.Stop();
        _aimCountdown = null;
        _aimRunning = false;
        Arena.Stop();
        AimCountdownText.BeginAnimation(OpacityProperty, null);
        AimCountdownText.Text = "";
        AimConfirm.Visibility = Visibility.Collapsed;
        AimResultPanel.Visibility = Visibility.Collapsed;
        AimGame.Visibility = Visibility.Collapsed;
        AimSetup.Visibility = Visibility.Visible;
        ExitAimFullscreen();
    }

    private void RefreshAimHistory()
    {
        var fr = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
        var items = _app.Config.AimHistory.Select(r => new AimHistoryItem
        {
            When = r.Date.ToString("dd/MM HH:mm", fr),
            What = $"{AimModeLabel(r.Mode)} · {DifficultyLabel(r.Difficulty)} · {r.Seconds} s",
            Score = FormatScore(r),
            Accuracy = r.Accuracy.ToString("P0", fr),
            Reaction = r.ReactionMs is { } ms ? $"{ms:0} ms" : "—"
        }).ToList();
        AimHistoryList.ItemsSource = items;
        AimNoHistory.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    // =====================================================================
    //  PAGE VEILLE
    // =====================================================================

    private sealed record PowerItem(AppController.PowerAction Action, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record ScreenItem(System.Windows.Forms.Screen Screen, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly DispatcherTimer _sleepTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private TimeSpan _sleepTotal;
    private bool _sleepSliding;

    private void InitSleepPage()
    {
        PowerChips.ItemsSource = new List<PowerItem>
        {
            new(AppController.PowerAction.Shutdown, "Éteindre"),
            new(AppController.PowerAction.Restart, "Redémarrer"),
            new(AppController.PowerAction.Sleep, "Mettre en veille")
        };
        PowerChips.SelectedIndex = 0;

        var screens = System.Windows.Forms.Screen.AllScreens
            .Select((s, i) => new ScreenItem(s, $"Écran {i + 1}{(s.Primary ? " (principal)" : "")} · {s.Bounds.Width}×{s.Bounds.Height}"))
            .ToList();
        BigScreenBox.ItemsSource = screens;
        BigScreenBox.SelectedIndex = Math.Max(0, screens.FindIndex(s => !s.Screen.Primary)); // le 2e écran par défaut

        SleepHoursSlider.Value = 1;
        SleepMinutesSlider.Value = 0;
        UpdateSleepLabels();

        _sleepTimer.Tick += (_, _) => UpdateSleepRunning();
        _app.PowerTimerChanged += UpdateSleepState;
        UpdateSleepState();
    }

    private void SleepSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_sleepSliding) return;
        // 8 h maximum : à 8 h, les minutes repassent à 0.
        if (SleepHoursSlider.Value >= 8 && SleepMinutesSlider.Value > 0)
        {
            _sleepSliding = true;
            SleepMinutesSlider.Value = 0;
            _sleepSliding = false;
        }
        UpdateSleepLabels();
    }

    private void UpdateSleepLabels()
    {
        int h = (int)SleepHoursSlider.Value, m = (int)SleepMinutesSlider.Value;
        SleepHoursValue.Text = $"{h} h";
        SleepMinutesValue.Text = $"{m} min";
        SleepTotalText.Text = h == 0 && m == 0
            ? "Choisis une durée"
            : $"Dans {(h > 0 ? $"{h} h " : "")}{(m > 0 ? $"{m} min" : "")}  →  à {DateTime.Now.AddMinutes(h * 60 + m):HH:mm}";
    }

    private void SleepQuick_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string tag } || !int.TryParse(tag, out int minutes)) return;
        _sleepSliding = true;
        SleepHoursSlider.Value = minutes / 60;
        SleepMinutesSlider.Value = minutes % 60;
        _sleepSliding = false;
        UpdateSleepLabels();
    }

    private void SleepStart_Click(object sender, RoutedEventArgs e)
    {
        int total = (int)SleepHoursSlider.Value * 60 + (int)SleepMinutesSlider.Value;
        if (total == 0)
        {
            ToastWindow.Notify("Choisis d'abord une durée");
            return;
        }
        var action = (PowerChips.SelectedItem as PowerItem)?.Action ?? AppController.PowerAction.Shutdown;
        _sleepTotal = TimeSpan.FromMinutes(total);
        _app.StartPowerTimer(_sleepTotal, action);
    }

    private void SleepCancel_Click(object sender, RoutedEventArgs e) => _app.CancelPowerTimer();

    private void SleepBigScreen_Click(object sender, RoutedEventArgs e)
    {
        if (BigScreenBox.SelectedItem is not ScreenItem item || _app.PowerTarget == null) return;
        new SleepCountdownWindow(_app, item.Screen).Show();
    }

    private void UpdateSleepState()
    {
        bool running = _app.PowerTarget != null;
        SleepRunningCard.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        SleepSetupCard.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
        if (running)
        {
            if (_sleepTotal <= TimeSpan.Zero) _sleepTotal = _app.PowerTarget!.Value - DateTime.Now;
            _sleepTimer.Start();
            UpdateSleepRunning();
        }
        else
        {
            _sleepTimer.Stop();
            _sleepTotal = TimeSpan.Zero;
            UpdateSleepLabels();
        }
    }

    private void UpdateSleepRunning()
    {
        if (_app.PowerTarget is not { } target) return;
        var left = target - DateTime.Now;
        if (left < TimeSpan.Zero) left = TimeSpan.Zero;
        SleepRunningTime.Text = left.ToString(@"hh\:mm\:ss");
        SleepRunningLabel.Text = $"{AppController.PowerLabel(_app.PowerActionKind)} à {target:HH:mm}";
        double ratio = _sleepTotal.TotalSeconds <= 0 ? 0 : left.TotalSeconds / _sleepTotal.TotalSeconds;
        if (SleepProgressFill.Parent is FrameworkElement bar)
            SleepProgressFill.Width = bar.ActualWidth * Math.Clamp(ratio, 0, 1);
    }
}
