using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Threading;
using Microsoft.Win32;
using Drawing = System.Drawing;
using WinForms = System.Windows.Forms;

namespace BureautiqueApp;

/// <summary>
/// Le « cerveau » de l'appli : garde la config, les widgets, l'icône près de l'horloge,
/// et fait le lien entre l'interface (MainWindow) et Windows.
/// </summary>
public sealed class AppController
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "BureautiqueApp";

    public static readonly double[] Scales = { 0.25, 0.5, 0.75, 1.0, 1.5, 2.0, 3.0 };

    public AppConfig Config { get; }
    public bool IsQuitting { get; private set; }
    public bool WidgetsHidden { get; private set; }
    public IReadOnlyList<GifWidget> Widgets => _widgets;

    /// <summary>Prévient l'interface quand la liste des widgets change.</summary>
    public event Action? WidgetsChanged;

    /// <summary>Préviennent l'interface quand un raccourci a changé l'affichage ou les couleurs.</summary>
    public event Action? DisplayChanged;
    public event Action? ColorsChanged;

    /// <summary>Prévient l'interface quand le crosshair s'affiche / se cache.</summary>
    public event Action? CrosshairStatusChanged;
    public string CrosshairStatus { get; private set; } = "";

    private readonly List<GifWidget> _widgets = new();
    private readonly WinForms.NotifyIcon _tray;
    private readonly DispatcherTimer _saveTimer;
    private MainWindow? _window;
    private bool _hideTipShown;
    private readonly CrosshairOverlay _overlay = new();
    private readonly HotkeyManager _hotkeys = new();
    private ConfirmWindow? _pendingConfirm;
    private readonly DispatcherTimer _crosshairTimer = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private readonly FpsMonitor _fps = new();
    private FpsOverlay? _fpsOverlay;
    private BigPictureWindow? _bigPicture;
    private AutoClickPanel? _panelMouse, _panelKeys;

    public AppController(bool startHidden)
    {
        Config = AppConfig.Load();
        if (!Config.UiRedesignDone)
        {
            // Nouvelle interface : l'ancien violet par défaut devient le rouge. Une couleur choisie à la main est gardée.
            if (Config.Appearance.Accent.Equals("#8B5CF6", StringComparison.OrdinalIgnoreCase)) Config.Appearance.Accent = "#E5484D";
            Config.UiRedesignDone = true;
        }
        ThemeManager.Lightweight = AppModes.IsPerformance(Config.PerfMode);
        PcTools.ClassNet.Settings = Config.Class;
        ClassStats.Config = Config;
        AutoClicker.Settings = Config.AutoClick;
        AutoClicker.Refresh();   // pose les crochets seulement si l'autoclicker est activé
        if (Config.ClipboardHistoryOn) PcTools.ClipboardWatcher.Start();
        GameWatch.Changed += UpdateBackgroundMode;
        GameWatch.Changed += ApplyGameProfile;        // avant le plan automatique : un profil avec son propre plan passe devant
        GameWatch.Changed += SwitchPowerPlanForGame;
        GameWatch.PlayingSecond += CountPlayTime;
        GameWatch.Start();
        ThemeManager.Apply(Config.Appearance);

        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); Config.Save(); };
        PcTools.ClassNet.SaveNeeded += ScheduleSave;   // jeton de session « Ma classe » renouvelé

        _tray = BuildTray();
        InteractiveWidgets.App = this;
        RestoreWidgets();
        InitCrosshair();
        if (Config.PendingProfileRestore != null) RestoreGameProfile();   // l'appli s'était arrêtée en pleine partie

        _hotkeys.Pressed += OnHotkey;
        RegisterHotkeys();
        if (Config.Overlay.Enabled) SetFpsOverlayEnabled(true);

        if (Config.ReapplyColorsAtStartup)
        {
            foreach (var (device, settings) in Config.Colors.ToList())
                if (!settings.IsDefault) ApplyColors(device, settings);
        }

        // HWiNFO (température du Ryzen) lancé avec l'appli si demandé.
        HwInfoReader.CustomPath = Config.HwInfoPath;
        if (Config.HwInfoAutoStart) HwInfoReader.Launch();

        // Premier lancement sur ce PC : petit assistant en 3 écrans (thème, écran, widgets).
        // Ceux qui avaient déjà des réglages (mise à jour) ne le voient pas.
        if (!Config.FirstRunDone)
        {
            if (AppConfig.IsBrandNew) new FirstRunWindow(this).ShowDialog();
            Config.FirstRunDone = true;
            Config.Save();
        }

        // « Ma classe » : au premier lancement, on crée son perso (ou « Plus tard »).
        if (PcTools.Leaderboard.IsConfigured && !Config.Class.SetupDone && !Config.Class.SetupDismissed)
        {
            var editor = new CharacterEditorWindow(this, identity: true);
            editor.ShowDialog();
            if (editor.Saved) WorkTracker.ProfileChanged();
        }

        if (AppConfig.RestoredFromBackup)
            ToastWindow.Notify("Les réglages étaient abîmés : ils ont été restaurés depuis la dernière sauvegarde.");

        // Relance juste après une mise à jour installée depuis le launcher (UpdateInstaller).
        var args = Environment.GetCommandLineArgs();
        if (args.Contains("--updated", StringComparer.OrdinalIgnoreCase))
            ToastWindow.Notify($"BlopbLauncher a été mis à jour (version {UpdateChecker.ShortSha}).");
        else if (args.Contains("--update-failed", StringComparer.OrdinalIgnoreCase))
            ToastWindow.Notify("La mise à jour n'a pas pu être installée : l'ancienne version a été relancée.");

        PreferDedicatedGpu();
        DisplayPower.Changed += OnDisplayPower;
        DisplayPower.Start();
        SmoothScroll.Install();  // défilement fluide à la molette dans toutes les pages
        WorkTracker.Start();   // temps de travail « Ma classe » (même fenêtre fermée)
        // Fenêtres externes de l'autoclicker laissées ouvertes : elles reviennent au même endroit.
        if (Config.AutoClick.PanelMouseOpen) ShowAutoClickPanel(mouse: true);
        if (Config.AutoClick.PanelKeysOpen) ShowAutoClickPanel(mouse: false);

        // Mode Big Picture : demandé explicitement (--bigpicture), ou au démarrage du PC si l'option est cochée.
        bool bigPicture = args.Contains("--bigpicture", StringComparer.OrdinalIgnoreCase) || (startHidden && Config.BigPicture.OpenAtStartup);
        if (bigPicture) ShowBigPicture();
        else if (!startHidden) ShowMainWindow();
        else UpdateBackgroundMode();

        CheckUpdatesSoon();
    }

    /// <summary>
    /// Une vérification des mises à jour 5 s après le lancement (le temps que Windows ait le réseau).
    /// Si une version est prête : pop-up « Oui / Non » (en plus du statut en haut à gauche du launcher).
    /// Pendant un jeu, la pop-up attend la fin de la partie.
    /// </summary>
    private void CheckUpdatesSoon()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        timer.Tick += async (_, _) =>
        {
            timer.Stop();
            await UpdateChecker.CheckAsync();
            if (UpdateChecker.State != UpdateState.Available) return;
            if (!UpdateInstaller.CanInstall)
            {
                ToastWindow.Notify($"Mise à jour disponible : {UpdateChecker.Detail}.");
                return;
            }
            AskUpdateWhenFree();
        };
        timer.Start();
    }

    private bool _updateAsked;

    private void AskUpdateWhenFree()
    {
        if (_updateAsked) return;
        if (GameWatch.InGame || !DisplayPower.ScreenOn)
        {
            var wait = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            wait.Tick += (_, _) => { wait.Stop(); AskUpdateWhenFree(); };
            wait.Start();
            return;
        }
        _updateAsked = true;
        var prompt = new UpdatePromptWindow();
        prompt.Closed += async (_, _) =>
        {
            if (prompt.Accepted && UpdateInstaller.CanInstall) await UpdateInstaller.InstallAsync(Quit);
            else ToastWindow.Notify("D'accord : tu pourras l'installer plus tard avec « Installer la mise à jour » en haut à gauche du launcher.");
        };
        prompt.Show();
    }

    // =====================================================================
    //  Fenêtre principale
    // =====================================================================

    /// <summary>Ouvre le launcher au centre de l'écran choisi dans l'assistant (s'il est encore branché).</summary>
    private void PlaceOnStartMonitor(System.Windows.Window window)
    {
        if (string.IsNullOrEmpty(Config.StartMonitor)) return;
        var screen = WinForms.Screen.AllScreens.FirstOrDefault(s => s.DeviceName == Config.StartMonitor);
        if (screen == null || screen.Primary) return;
        var primary = WinForms.Screen.PrimaryScreen;
        double scale = primary != null && System.Windows.SystemParameters.PrimaryScreenWidth > 0
            ? primary.Bounds.Width / System.Windows.SystemParameters.PrimaryScreenWidth : 1;
        var a = screen.WorkingArea;
        double w = double.IsNaN(window.Width) ? 1100 : window.Width, h = double.IsNaN(window.Height) ? 720 : window.Height;
        window.WindowStartupLocation = System.Windows.WindowStartupLocation.Manual;
        window.Left = a.Left / scale + (a.Width / scale - w) / 2;
        window.Top = a.Top / scale + (a.Height / scale - h) / 2;
    }

    public void ShowMainWindow()
    {
        _bigPicture?.ReleaseHostedPage();   // une page prêtée au mode Big Picture revient à sa place
        if (_window == null)
        {
            _window = new MainWindow(this);
            _window.Closed += OnMainWindowClosed;
            PlaceOnStartMonitor(_window);
        }
        UpdateBackgroundMode();
        _window.Show();
        if (_window.WindowState == System.Windows.WindowState.Minimized)
            _window.WindowState = System.Windows.WindowState.Normal;
        _window.Activate();
    }

    /// <summary>
    /// Ouvre la fenêtre normale sur une page précise (depuis le mode Big Picture : en grand, par-dessus).
    /// Quand on la ferme, le mode Big Picture repasse devant.
    /// </summary>
    public void ShowMainWindow(string page, bool fromBigPicture)
    {
        ShowMainWindow();
        if (_window == null) return;
        if (fromBigPicture) _window.WindowState = System.Windows.WindowState.Maximized;
        var window = _window;
        window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() => window.GoToPage(page)));
    }

    /// <summary>
    /// Ouvre (ou remet devant) la petite fenêtre externe de l'autoclicker souris ou clavier.
    /// Elle ne dépend pas de la fenêtre du launcher : on peut fermer celui-ci et la garder sur un 2e écran.
    /// </summary>
    public void ShowAutoClickPanel(bool mouse)
    {
        var existing = mouse ? _panelMouse : _panelKeys;
        if (existing != null) { existing.Activate(); return; }
        var panel = new AutoClickPanel(this, mouse);
        panel.Closed += (_, _) => { if (mouse) _panelMouse = null; else _panelKeys = null; };
        if (mouse) { _panelMouse = panel; Config.AutoClick.PanelMouseOpen = true; }
        else { _panelKeys = panel; Config.AutoClick.PanelKeysOpen = true; }
        ScheduleSave();
        panel.Show();
    }

    /// <summary>
    /// PC portable à deux cartes graphiques (NVIDIA + AMD intégrée) : l'écran est branché sur la carte intégrée.
    /// Forcer le launcher sur la NVIDIA l'obligeait à recopier chaque image d'une carte à l'autre, et au réveil
    /// (veille, écran éteint) le pilote NVIDIA pouvait planter et figer Chrome et les autres applis.
    /// On laisse donc le launcher sur la carte intégrée (largement assez pour une interface), et on annule
    /// l'ancien réglage « carte puissante » que le launcher avait posé lui-même (jamais un choix fait par Léo).
    /// </summary>
    private void PreferDedicatedGpu()
    {
        if (Config.GpuPreferenceFixed || !GpuVendor.IsHybrid) return;
        Config.GpuPreferenceFixed = true;
        Config.GpuPreferenceSet = true;
        ScheduleSave();
        try
        {
            string? exe = Environment.ProcessPath;
            if (exe == null) return;
            using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences");
            var current = key.GetValue(exe) as string;
            if (current != null && current != "GpuPreference=2;") return;   // réglage choisi à la main : on n'y touche pas
            key.SetValue(exe, "GpuPreference=1;");
        }
        catch { }
    }

    // ----- Écran éteint / veille : plus rien ne se dessine -----

    private readonly List<System.Windows.Window> _sleepHidden = new();
    private DispatcherTimer? _wakeTimer;

    /// <summary>Écran éteint ou mise en veille : on cache nos fenêtres (rien à dessiner) ; au réveil, on attend
    /// quelques secondes que le pilote graphique soit prêt avant de les réafficher, sans voler le clavier.</summary>
    private void OnDisplayPower(bool on)
    {
        var app = System.Windows.Application.Current;
        if (app == null) return;
        app.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!on)
            {
                _wakeTimer?.Stop();
                // La mesure des FPS (suivi de toutes les images affichées sur le PC) est coupée pendant la veille.
                if (_fps.Running) { _fpsPaused = true; _fps.Stop(); }
                foreach (System.Windows.Window w in app.Windows)
                    if (w.IsVisible && !_sleepHidden.Contains(w)) { _sleepHidden.Add(w); w.Hide(); }
                return;
            }
            _wakeTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _wakeTimer.Tick -= OnWakeTick;
            _wakeTimer.Tick += OnWakeTick;
            _wakeTimer.Stop();
            _wakeTimer.Start();
        }));
    }

    private void OnWakeTick(object? sender, EventArgs e)
    {
        _wakeTimer?.Stop();
        if (!DisplayPower.ScreenOn) return;
        foreach (var w in _sleepHidden.ToList())
        {
            bool activated = w.ShowActivated;
            try { w.ShowActivated = false; } catch (InvalidOperationException) { }
            try { w.Show(); } catch (InvalidOperationException) { }   // fenêtre fermée entre-temps
            try { w.ShowActivated = activated; } catch (InvalidOperationException) { }
        }
        _sleepHidden.Clear();
        if (_fpsPaused) { _fpsPaused = false; if (Config.Overlay.Enabled) _fps.Start(); }
    }

    private bool _fpsPaused;

    /// <summary>
    /// Fenêtre du launcher utilisée par le mode Big Picture pour lui prêter ses pages. Elle reste invisible :
    /// tout s'affiche dans le mode Big Picture. C'est la même fenêtre qui réapparaît si on revient au launcher.
    /// </summary>
    public MainWindow GetHostWindow()
    {
        if (_window == null)
        {
            _window = new MainWindow(this);
            _window.Closed += OnMainWindowClosed;
            PlaceOnStartMonitor(_window);
            new System.Windows.Interop.WindowInteropHelper(_window).EnsureHandle();   // ses fenêtres de dialogue ont besoin d'un propriétaire
        }
        return _window;
    }

    /// <summary>Ouvre le mode Big Picture (ou le remet devant s'il est déjà ouvert). La fenêtre normale se ferme pour libérer la mémoire.</summary>
    public void ShowBigPicture()
    {
        if (_bigPicture != null) { _bigPicture.BringToFront(); return; }
        _bigPicture = new BigPictureWindow(this);
        _bigPicture.Closed += (_, _) =>
        {
            _bigPicture = null;
            // La fenêtre du launcher qui servait en coulisses (invisible) est libérée.
            if (_window != null && !_window.IsVisible && !IsQuitting) _window.Close();
            if (!IsQuitting) UpdateBackgroundMode();
        };
        if (_window != null && _window.IsVisible) _window.Close();
        _bigPicture.Show();
        _bigPicture.Activate();
        UpdateBackgroundMode();
    }

    public bool BigPictureOpen => _bigPicture != null;

    /// <summary>
    /// La fenêtre est vraiment fermée (pas juste cachée) : toute sa mémoire est libérée.
    /// Elle est recréée au prochain clic sur l'icône. L'appli passe en mode économie.
    /// </summary>
    private void OnMainWindowClosed(object? sender, EventArgs e)
    {
        _window = null;
        if (IsQuitting) return;
        UpdateBackgroundMode();
        _bigPicture?.BringToFront();   // on revient au mode Big Picture s'il est ouvert
        var trim = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        trim.Tick += (_, _) =>
        {
            trim.Stop();
            if (_window == null) PowerSaver.TrimMemory();
        };
        trim.Start();
    }

    // =====================================================================
    //  Profils par jeu + temps de jeu
    // =====================================================================

    private PcTools.GameProfile? _activeProfile;
    private int _playSecondsUnsaved;

    /// <summary>Un jeu avec un profil passe en plein écran : on applique ses réglages (et on retient ceux d'avant).</summary>
    private void ApplyGameProfile()
    {
        string? process = GameWatch.GameProcess;
        var profile = process == null ? null
            : Config.GameProfiles.FirstOrDefault(p => p.Enabled && p.Process.Equals(process, StringComparison.OrdinalIgnoreCase));
        if (profile == _activeProfile) return;
        RestoreGameProfile();
        if (profile == null) return;
        _activeProfile = profile;
        var restore = new ProfileRestore();

        try
        {
            string device = DisplayManager.GetMonitors().FirstOrDefault(m => m.IsPrimary)?.DeviceName ?? "";

            if (profile.CrosshairId.Length > 0)
            {
                var style = CrosshairPresets.BuiltIn.Concat(Config.Crosshair.Custom).FirstOrDefault(c => c.Id == profile.CrosshairId);
                if (style != null)
                {
                    restore.Crosshair = Config.Crosshair.Current.Clone();
                    SetCrosshair(style);
                }
            }

            // Fréquence : pas sur les PC à deux cartes graphiques (risque de figer l'affichage).
            if (profile.Hz > 0 && device.Length > 0 && !GpuVendor.IsHybrid && DisplayManager.GetCurrentMode(device) is DisplayMode current
                && current.Frequency != profile.Hz)
            {
                var target = current with { Frequency = profile.Hz };
                if (DisplayManager.GetModes(device).Contains(target) && DisplayManager.Commit(device, target))
                {
                    restore.ModeDevice = device;
                    (restore.ModeWidth, restore.ModeHeight, restore.ModeHz) = (current.Width, current.Height, current.Frequency);
                }
            }

            if (profile.ColorPreset.Length > 0 && device.Length > 0 && ColorPresets.All.TryGetValue(profile.ColorPreset, out var colors))
            {
                restore.ColorsDevice = device;
                restore.Colors = Config.GetColors(device).Clone();
                ApplyColors(device, colors);
            }

            if (Guid.TryParse(profile.PowerPlan, out var plan))
            {
                restore.PowerPlan = PcTools.PowerPlans.Active().ToString();
                PcTools.PowerPlans.SetActive(plan);
            }
            ToastWindow.Notify($"Profil « {profile.Name} » appliqué");
        }
        catch { /* un réglage refusé ne doit pas empêcher le reste */ }

        // Enregistré tout de suite (pas dans 0,5 s) : si l'appli plante en jeu, on saura quoi remettre.
        Config.PendingProfileRestore = restore;
        Config.Save();
    }

    /// <summary>On quitte le jeu (ou on relance l'appli après un plantage en jeu) : tout revient comme avant.</summary>
    private void RestoreGameProfile()
    {
        var r = Config.PendingProfileRestore;
        _activeProfile = null;
        if (r == null) return;
        try
        {
            if (r.Crosshair != null) SetCrosshair(r.Crosshair);
            if (r.ModeDevice != null) DisplayManager.Commit(r.ModeDevice, new DisplayMode(r.ModeWidth, r.ModeHeight, r.ModeHz));
            if (r.ColorsDevice != null && r.Colors != null) ApplyColors(r.ColorsDevice, r.Colors);
            if (Guid.TryParse(r.PowerPlan, out var plan)) PcTools.PowerPlans.SetActive(plan);
        }
        catch { }
        Config.PendingProfileRestore = null;
        Config.Save();
    }

    /// <summary>Temps de jeu : +1 s par seconde en plein écran (enregistré toutes les 30 s pour ménager le disque).</summary>
    private void CountPlayTime(string process)
    {
        string key = process.ToLowerInvariant();
        Config.PlayTime[key] = Config.PlayTime.GetValueOrDefault(key) + 1;
        if (++_playSecondsUnsaved >= 30) { _playSecondsUnsaved = 0; ScheduleSave(); }
    }

    private Guid? _planBeforeGame;

    /// <summary>Optimisation PC → « Changer de plan pendant les jeux » : plan choisi en jeu, plan d'avant au retour.</summary>
    private void SwitchPowerPlanForGame()
    {
        try
        {
            if (GameWatch.InGame && _activeProfile?.PowerPlan.Length > 0) return;   // le profil du jeu gère le plan
            if (GameWatch.InGame && Config.PowerGameAuto && Guid.TryParse(Config.PowerGamePlan, out var plan))
            {
                var current = PcTools.PowerPlans.Active();
                if (current == plan) return;
                _planBeforeGame = current;
                PcTools.PowerPlans.SetActive(plan);
            }
            else if (!GameWatch.InGame && _planBeforeGame is Guid before)
            {
                PcTools.PowerPlans.SetActive(before);
                _planBeforeGame = null;
            }
        }
        catch { /* plans indisponibles : sans importance */ }
    }

    /// <summary>
    /// Mode économie (priorité basse + mode efficacité de Windows) quand la fenêtre est fermée OU qu'un jeu
    /// est au premier plan. Sauf si l'overlay FPS ou l'autoclicker sont actifs : ils doivent rester précis.
    /// </summary>
    public void UpdateBackgroundMode()
    {
        bool precise = Config.Overlay.Enabled || Config.AutoClick.MouseOn || Config.AutoClick.KeyOn;
        PowerSaver.SetBackground(((_window == null && _bigPicture == null) || GameWatch.InGame) && !precise);
    }

    public void OnMainWindowHidden()
    {
        if (_hideTipShown) return;
        _hideTipShown = true;
        _tray.ShowBalloonTip(2500, "BlopbLauncher",
            "L'appli continue de tourner ici pour garder tes widgets. Clic droit → Quitter pour la fermer.",
            WinForms.ToolTipIcon.Info);
    }

    public void Quit()
    {
        IsQuitting = true;
        AutoClicker.StopAll();
        if (_planBeforeGame is Guid plan) PcTools.PowerPlans.SetActive(plan);   // on remet le plan d'avant le jeu
        RestoreGameProfile();
        _saveTimer.Stop();
        Config.Save();
        _tray.Visible = false;
        _tray.Dispose();
        foreach (var w in _widgets.ToList()) w.Close();
        _crosshairTimer.Stop();
        _hotkeys.Dispose();
        _overlay.Close();
        _fpsOverlay?.Close();
        _fps.Dispose();
        _window?.Close();
        _bigPicture?.Close();
        _panelMouse?.CloseKeepingState();   // elles se rouvriront au prochain démarrage
        _panelKeys?.CloseKeepingState();
        System.Windows.Application.Current.Shutdown();
    }

    // =====================================================================
    //  Widgets
    // =====================================================================

    public bool AddWidget(string path) => AddWidget(new WidgetConfig { ImagePath = path });

    /// <summary>Ajoute un widget (GIF ou prédéfini) au centre de l'écran principal, ou à sa position si demandé.</summary>
    public bool AddWidget(WidgetConfig config, bool keepPosition = false)
    {
        if (!keepPosition)
        {
            var area = System.Windows.SystemParameters.WorkArea;
            config.X = (int)(area.Left + area.Width / 2 - 170);
            config.Y = (int)(area.Top + area.Height / 2 - 120);
        }

        var widget = CreateWidget(config);
        if (widget == null) return false;

        Config.Widgets.Add(config);
        if (!WidgetsSuppressed) widget.Show();
        OnWidgetChanged();
        return true;
    }

    /// <summary>Met tous les widgets sur le bureau, en normal ou au premier plan.</summary>
    public void SetAllWidgetsMode(WidgetMode mode)
    {
        foreach (var w in _widgets) w.SetMode(mode);
    }

    public void RemoveWidget(GifWidget widget)
    {
        _widgets.Remove(widget);
        Config.Widgets.Remove(widget.Config);
        widget.Close();
        OnWidgetChanged();
    }

    public void ResizeWidget(GifWidget widget, int direction)
    {
        // Cherche la taille la plus proche dans la liste, puis passe à la suivante / précédente.
        int index = Array.FindIndex(Scales, s => s >= widget.Config.Scale - 0.001);
        if (index < 0) index = Scales.Length - 1;
        index = Math.Clamp(index + direction, 0, Scales.Length - 1);
        widget.SetScale(Scales[index]);
    }

    public void CycleWidgetMode(GifWidget widget)
    {
        var next = widget.Config.Mode switch
        {
            WidgetMode.Desktop => WidgetMode.Normal,
            WidgetMode.Normal => WidgetMode.TopMost,
            _ => WidgetMode.Desktop
        };
        widget.SetMode(next);
    }

    public void ToggleWidgets()
    {
        if (AppModes.IsPerformance(Config.PerfMode))
        {
            ToastWindow.Notify("Les widgets sont coupés en mode Performance (passe en Équilibré ou Ultra).");
            return;
        }
        WidgetsHidden = !WidgetsHidden;
        foreach (var w in _widgets)
        {
            if (WidgetsHidden) w.Hide();
            else { w.Show(); w.ApplyMode(); }
        }
        WidgetsChanged?.Invoke();
    }

    private GifWidget? CreateWidget(WidgetConfig config)
    {
        if (config.Kind == WidgetKind.Gif && !File.Exists(config.ImagePath)) return null;
        var widget = new GifWidget(config, OnWidgetChanged, RemoveWidget);
        if (!widget.HasImage)
        {
            widget.Close();
            return null;
        }
        _widgets.Add(widget);
        return widget;
    }

    private void RestoreWidgets()
    {
        foreach (var config in Config.Widgets.ToList())
        {
            var widget = CreateWidget(config);
            if (widget == null)
            {
                Config.Widgets.Remove(config); // image supprimée ou déplacée
                continue;
            }

            // Si le widget est hors de tous les écrans (écran débranché…), on le ramène.
            var screens = new System.Windows.Rect(System.Windows.SystemParameters.VirtualScreenLeft,
                System.Windows.SystemParameters.VirtualScreenTop, System.Windows.SystemParameters.VirtualScreenWidth,
                System.Windows.SystemParameters.VirtualScreenHeight);
            if (!screens.IntersectsWith(new System.Windows.Rect(config.X, config.Y, widget.Width, widget.Height)))
            {
                var area = System.Windows.SystemParameters.WorkArea;
                config.X = (int)area.Left + 50;
                config.Y = (int)area.Top + 50;
                widget.Left = config.X;
                widget.Top = config.Y;
            }
            if (!WidgetsSuppressed) widget.Show();
        }
        ScheduleSave();
    }

    // =====================================================================
    //  Modes (Performance / Équilibré / Ultra)
    // =====================================================================

    /// <summary>Levé quand on change de mode (la fenêtre met à jour son menu et son thème).</summary>
    public event Action? PerfModeChanged;

    /// <summary>Widgets cachés : à la main (« Masquer tout ») ou par le mode Performance.</summary>
    private bool WidgetsSuppressed => WidgetsHidden || AppModes.IsPerformance(Config.PerfMode);

    public void SetPerfMode(string mode)
    {
        if (Config.PerfMode == mode) return;
        Config.PerfMode = mode;
        ThemeManager.Lightweight = AppModes.IsPerformance(mode);
        ThemeManager.Apply(Config.Appearance);
        foreach (var w in _widgets)
        {
            if (WidgetsSuppressed) w.Hide();
            else { w.Show(); w.ApplyMode(); }
        }
        ScheduleSave();
        PerfModeChanged?.Invoke();
        WidgetsChanged?.Invoke();
        ToastWindow.Notify("Mode " + AppModes.Name(mode));
    }

    private void OnWidgetChanged()
    {
        ScheduleSave();
        WidgetsChanged?.Invoke();
    }

    // =====================================================================
    //  Couleurs
    // =====================================================================

    /// <summary>Applique les couleurs. Renvoie si le gamma et la saturation ont marché.</summary>
    public (bool GammaOk, bool SaturationOk) ApplyColors(string device, ColorSettings settings)
    {
        Config.Colors[device] = settings.Clone();

        bool gammaOk = ColorManager.Apply(device, settings);
        bool saturationOk = GpuVendor.SaturationSupported(device)
            ? GpuVendor.SetSaturation(device, settings.Saturation)
            : settings.Saturation == 100;

        ScheduleSave();
        return (gammaOk, saturationOk);
    }

    public bool SaturationSupported(string device) => GpuVendor.SaturationSupported(device);

    public void ResetAllColors()
    {
        foreach (var monitor in DisplayManager.GetMonitors())
            ApplyColors(monitor.DeviceName, new ColorSettings());
    }

    // =====================================================================
    //  Overlay FPS
    // =====================================================================

    /// <summary>Prévient l'interface quand l'overlay s'affiche / se cache (ou que l'état des FPS change).</summary>
    public event Action? FpsOverlayChanged;

    public string? FpsError => _fps.Error;
    public bool FpsRunning => _fps.Running;

    public void SetFpsOverlayEnabled(bool enabled)
    {
        Config.Overlay.Enabled = enabled;
        ScheduleSave();
        if (enabled)
        {
            _fps.Start();
            if (_fpsOverlay == null)
            {
                _fpsOverlay = new FpsOverlay(Config.Overlay, _fps, ScheduleSave);
                _fpsOverlay.Closed += (_, _) => _fpsOverlay = null;
                _fpsOverlay.Show();
            }
        }
        else
        {
            _fpsOverlay?.Close();
            _fpsOverlay = null;
            _fps.Stop();
        }
        UpdateBackgroundMode();
        FpsOverlayChanged?.Invoke();
    }

    /// <summary>Après un changement de réglage de l'overlay (infos, taille, verrou…).</summary>
    public void UpdateFpsOverlay()
    {
        ScheduleSave();
        _fpsOverlay?.ApplySettings();
    }

    /// <summary>Remet l'overlay en haut à gauche de l'écran principal (s'il est perdu).</summary>
    public void ResetFpsOverlayPosition()
    {
        Config.Overlay.X = 24;
        Config.Overlay.Y = 24;
        if (_fpsOverlay != null)
        {
            _fpsOverlay.Left = 24;
            _fpsOverlay.Top = 24;
        }
        ScheduleSave();
    }

    /// <summary>Réessaie de démarrer la lecture des FPS (après avoir réglé les droits).</summary>
    public void RetryFps()
    {
        _fps.Stop();
        if (Config.Overlay.Enabled) _fps.Start();
        FpsOverlayChanged?.Invoke();
    }

    /// <summary>
    /// Ajoute ton compte Windows au groupe « Utilisateurs du journal de performances » (une seule fois).
    /// Windows demande l'accord administrateur ; il faut ensuite se déconnecter / reconnecter.
    /// </summary>
    public bool GrantFpsPermission()
    {
        string user = System.Security.Principal.WindowsIdentity.GetCurrent().Name.Replace("'", "''");
        string command = $"Add-LocalGroupMember -SID 'S-1-5-32-559' -Member '{user}' -ErrorAction SilentlyContinue";
        try
        {
            var process = Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -WindowStyle Hidden -Command \"{command}\"",
                Verb = "runas",
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });
            process?.WaitForExit(15000);
            return process?.ExitCode == 0;
        }
        catch
        {
            return false; // l'utilisateur a refusé la fenêtre administrateur
        }
    }

    /// <summary>Relance l'appli en administrateur (les FPS marchent alors tout de suite).</summary>
    public void RestartAsAdmin()
    {
        string? exe = Environment.ProcessPath;
        if (exe == null) return;
        try
        {
            Process.Start(new ProcessStartInfo { FileName = exe, Arguments = "--restart", Verb = "runas", UseShellExecute = true });
        }
        catch
        {
            return; // refusé
        }
        Quit();
    }

    // =====================================================================
    //  Crosshair
    // =====================================================================

    private void InitCrosshair()
    {
        _overlay.SetCrosshair(Config.Crosshair.Current);
        _overlay.MonitorDevice = Config.Crosshair.Monitor;
        _overlay.Prepare();
        _overlay.Recenter();

        // Toutes les 1,5 s : vérifie si Valorant tourne et garde le crosshair devant le jeu.
        _crosshairTimer.Tick += (_, _) => UpdateCrosshairVisibility();
        _crosshairTimer.Start();
        UpdateCrosshairVisibility();
    }

    public void SetCrosshairEnabled(bool enabled)
    {
        Config.Crosshair.Enabled = enabled;
        ScheduleSave();
        UpdateCrosshairVisibility();
    }

    /// <summary>Choisit l'écran du crosshair (vide = écran principal).</summary>
    public void SetCrosshairMonitor(string device)
    {
        Config.Crosshair.Monitor = device;
        _overlay.MonitorDevice = device;
        _overlay.Recenter();
        ScheduleSave();
    }

    public void SetCrosshairAutoHide(bool autoHide)
    {
        Config.Crosshair.AutoHideInValorant = autoHide;
        ScheduleSave();
        UpdateCrosshairVisibility();
    }

    public void SetCrosshair(CrosshairStyle style)
    {
        Config.Crosshair.Current = style.Clone();
        _overlay.SetCrosshair(style);
        ScheduleSave();
    }

    public void SaveCustomCrosshair(CrosshairStyle style)
    {
        Config.Crosshair.Custom.Add(style.Clone());
        ScheduleSave();
    }

    public void DeleteCustomCrosshair(string id)
    {
        Config.Crosshair.Custom.RemoveAll(c => c.Id == id);
        ScheduleSave();
    }

    private void UpdateCrosshairVisibility()
    {
        var settings = Config.Crosshair;
        // Crosshair coupé : plus besoin de surveiller quoi que ce soit (le minuteur s'arrête).
        _crosshairTimer.IsEnabled = settings.Enabled;
        bool valorant = settings.Enabled && settings.AutoHideInValorant && IsRunning("VALORANT-Win64-Shipping");
        bool show = settings.Enabled && !valorant;

        if (show)
        {
            if (!_overlay.IsVisible) _overlay.Show();
            _overlay.KeepOnTop();
        }
        else if (_overlay.IsVisible)
        {
            _overlay.Hide();
        }

        string status = !settings.Enabled ? "Crosshair désactivé."
            : valorant ? "Masqué : Valorant est lancé (sécurité anti-ban)."
            : "Crosshair affiché au centre de l'écran principal.";
        if (status != CrosshairStatus)
        {
            CrosshairStatus = status;
            CrosshairStatusChanged?.Invoke();
        }
    }

    private static bool IsRunning(string processName)
    {
        var processes = Process.GetProcessesByName(processName);
        foreach (var p in processes) p.Dispose();
        return processes.Length > 0;
    }

    // =====================================================================
    //  Affichage (résolution / Hz) avec confirmation
    // =====================================================================

    /// <summary>
    /// Applique un mode d'affichage, puis demande « Garder ? » (15 s, sinon retour en arrière).
    /// Utilisé par la page Affichage ET par les raccourcis.
    /// </summary>
    public bool RequestDisplayChange(string device, DisplayMode mode, System.Windows.Window? owner = null)
    {
        if (_pendingConfirm != null) return false; // une confirmation est déjà ouverte

        if (DisplayManager.GetCurrentMode(device) == mode)
        {
            ToastWindow.Notify($"Déjà en {mode.Width} × {mode.Height} @ {mode.Frequency} Hz");
            return false;
        }

        var (ok, message) = DisplayManager.ApplyTemporary(device, mode);
        if (!ok)
        {
            ToastWindow.Notify("Windows a refusé ce mode : " + message);
            return false;
        }

        var confirm = new ConfirmWindow(15, ConfirmHotkeyText());
        if (owner is { IsVisible: true }) confirm.Owner = owner;
        _pendingConfirm = confirm;
        bool keep;
        try
        {
            keep = confirm.ShowDialog() == true;
        }
        finally
        {
            _pendingConfirm = null;
        }

        if (keep) DisplayManager.Commit(device, mode);
        else DisplayManager.Revert(device);

        ToastWindow.Notify(keep ? $"Affichage : {mode.Width} × {mode.Height} @ {mode.Frequency} Hz" : "Affichage restauré");
        DisplayChanged?.Invoke();
        return keep;
    }

    private string? ConfirmHotkeyText()
    {
        var binding = Config.Hotkeys.FirstOrDefault(h => h.Action == HotkeyAction.ConfirmDisplay && h.Key != 0);
        return binding == null ? null : HotkeyText.Combo(binding);
    }

    // =====================================================================
    //  Raccourcis clavier
    // =====================================================================

    /// <summary>(Ré)enregistre tous les raccourcis. Renvoie ceux qui sont déjà pris par un autre logiciel.</summary>
    public List<HotkeyBinding> RegisterHotkeys() => _hotkeys.RegisterAll(Config.Hotkeys);

    /// <summary>Coupe les raccourcis pendant qu'on en enregistre un nouveau.</summary>
    public void SuspendHotkeys() => _hotkeys.UnregisterAll();

    public List<HotkeyBinding> AddHotkey(HotkeyBinding binding)
    {
        Config.Hotkeys.Add(binding);
        ScheduleSave();
        return RegisterHotkeys();
    }

    public void RemoveHotkey(string id)
    {
        Config.Hotkeys.RemoveAll(h => h.Id == id);
        ScheduleSave();
        RegisterHotkeys();
    }

    private void OnHotkey(HotkeyBinding b)
    {
        string? device = b.Device ?? DisplayManager.GetMonitors().FirstOrDefault(m => m.IsPrimary)?.DeviceName;

        switch (b.Action)
        {
            case HotkeyAction.OpenApp:
                ShowMainWindow();
                break;

            case HotkeyAction.ToggleCrosshair:
                SetCrosshairEnabled(!Config.Crosshair.Enabled);
                ToastWindow.Notify(Config.Crosshair.Enabled ? "Crosshair activé" : "Crosshair désactivé");
                break;

            case HotkeyAction.ToggleWidgets:
                ToggleWidgets();
                if (!AppModes.IsPerformance(Config.PerfMode))   // en Performance, ToggleWidgets prévient déjà
                    ToastWindow.Notify(WidgetsHidden ? "Widgets masqués" : "Widgets affichés");
                break;

            case HotkeyAction.Screenshot:
                var shot = PcTools.ScreenCapture.CapturePrimary();
                ToastWindow.Notify(shot != null ? "Capture enregistrée et copiée" : "Capture impossible");
                break;

            case HotkeyAction.SaveReplay:
                PcTools.ScreenCapture.SaveReplay();
                break;

            case HotkeyAction.BigPicture:
                ShowBigPicture();
                break;

            case HotkeyAction.ToggleFpsOverlay:
                SetFpsOverlayEnabled(!Config.Overlay.Enabled);
                ToastWindow.Notify(Config.Overlay.Enabled ? "Overlay FPS affiché" : "Overlay FPS masqué");
                break;

            case HotkeyAction.ConfirmDisplay:
                if (_pendingConfirm != null) _pendingConfirm.Confirm();
                else ToastWindow.Notify("Aucun changement d'affichage à valider");
                break;

            case HotkeyAction.Resolution when device != null:
                ChangeResolution(device, b.Argument);
                break;

            case HotkeyAction.Frequency when device != null:
                ChangeFrequency(device, b.Argument);
                break;

            case HotkeyAction.ColorPreset when device != null:
                if (ColorPresets.All.TryGetValue(b.Argument, out var preset))
                {
                    ApplyColors(device, preset.Clone());
                    ColorsChanged?.Invoke();
                    ToastWindow.Notify("Couleurs : " + ColorPresets.Label(b.Argument));
                }
                break;
        }
    }

    private void ChangeResolution(string device, string argument)
    {
        var parts = argument.Split('x');
        if (parts.Length != 2 || !int.TryParse(parts[0], out int w) || !int.TryParse(parts[1], out int h)) return;

        var current = DisplayManager.GetCurrentMode(device);
        var candidates = DisplayManager.GetModes(device).Where(m => m.Width == w && m.Height == h).ToList();
        if (candidates.Count == 0)
        {
            ToastWindow.Notify($"{w} × {h} n'est pas disponible sur cet écran");
            return;
        }
        // On garde les Hz actuels si possible, sinon les plus élevés.
        var mode = candidates.Any(m => m.Frequency == current?.Frequency)
            ? candidates.First(m => m.Frequency == current?.Frequency)
            : candidates.OrderByDescending(m => m.Frequency).First();
        RequestDisplayChange(device, mode, _window);
    }

    private void ChangeFrequency(string device, string argument)
    {
        if (!int.TryParse(argument, out int hz)) return;
        if (DisplayManager.GetCurrentMode(device) is not { } current) return;

        var mode = new DisplayMode(current.Width, current.Height, hz);
        if (!DisplayManager.GetModes(device).Contains(mode))
        {
            ToastWindow.Notify($"{hz} Hz n'est pas disponible en {current.Width} × {current.Height}");
            return;
        }
        RequestDisplayChange(device, mode, _window);
    }

    // =====================================================================
    //  Veille : extinction / redémarrage / mise en veille programmés
    // =====================================================================

    public enum PowerAction { Shutdown, Restart, Sleep }

    public DateTime? PowerTarget { get; private set; }
    public PowerAction PowerActionKind { get; private set; }
    public event Action? PowerTimerChanged;
    private DispatcherTimer? _powerTimer;
    private bool _oneMinuteWarned;

    public static string PowerLabel(PowerAction action) => action switch
    {
        PowerAction.Restart => "Redémarrage",
        PowerAction.Sleep => "Mise en veille",
        _ => "Extinction"
    };

    [System.Runtime.InteropServices.DllImport("powrprof.dll")]
    private static extern bool SetSuspendState(bool hibernate, bool forceCritical, bool disableWakeEvent);

    public void StartPowerTimer(TimeSpan delay, PowerAction action)
    {
        if (PowerTarget != null) CancelPowerTimer(silent: true);
        if (delay < TimeSpan.FromMinutes(1)) delay = TimeSpan.FromMinutes(1);
        if (delay > TimeSpan.FromHours(8)) delay = TimeSpan.FromHours(8);

        PowerTarget = DateTime.Now + delay;
        PowerActionKind = action;
        _oneMinuteWarned = false;

        // Éteindre / redémarrer : c'est Windows qui s'en charge (ça marche même si l'appli est fermée).
        if (action != PowerAction.Sleep)
            RunShutdown($"{(action == PowerAction.Shutdown ? "/s" : "/r")} /t {(int)delay.TotalSeconds} /c \"BlopbLauncher : {PowerLabel(action).ToLower()} programmé(e)\"");

        _powerTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _powerTimer.Tick -= OnPowerTick;
        _powerTimer.Tick += OnPowerTick;
        _powerTimer.Start();

        ToastWindow.Notify($"{PowerLabel(action)} à {PowerTarget:HH:mm}");
        PowerTimerChanged?.Invoke();
    }

    public void CancelPowerTimer(bool silent = false)
    {
        if (PowerTarget == null) return;
        if (PowerActionKind != PowerAction.Sleep) RunShutdown("/a"); // annule l'extinction Windows
        PowerTarget = null;
        _powerTimer?.Stop();
        if (!silent) ToastWindow.Notify("Extinction programmée annulée");
        PowerTimerChanged?.Invoke();
    }

    private void OnPowerTick(object? sender, EventArgs e)
    {
        if (PowerTarget is not { } target) return;
        var left = target - DateTime.Now;

        if (!_oneMinuteWarned && left <= TimeSpan.FromSeconds(60))
        {
            _oneMinuteWarned = true;
            ToastWindow.Notify($"{PowerLabel(PowerActionKind)} dans 1 minute");
        }

        if (left <= TimeSpan.Zero)
        {
            var action = PowerActionKind;
            PowerTarget = null;
            _powerTimer?.Stop();
            PowerTimerChanged?.Invoke();
            if (action == PowerAction.Sleep) SetSuspendState(false, false, false);
            // (Éteindre / redémarrer : Windows le fait de lui-même.)
        }
    }

    private static void RunShutdown(string arguments)
    {
        try
        {
            Process.Start(new ProcessStartInfo("shutdown", arguments) { CreateNoWindow = true, UseShellExecute = false });
        }
        catch
        {
            ToastWindow.Notify("Impossible de programmer l'extinction");
        }
    }

    // =====================================================================
    //  Aim trainer : historique
    // =====================================================================

    public void AddAimResult(AimResult result)
    {
        Config.AimHistory.Insert(0, result);
        if (Config.AimHistory.Count > 10) Config.AimHistory.RemoveRange(10, Config.AimHistory.Count - 10);
        ScheduleSave();
    }

    public void SaveSoon() => ScheduleSave();

    // =====================================================================
    //  Apparence
    // =====================================================================

    public void ApplyAppearance()
    {
        ThemeManager.Apply(Config.Appearance);
        ScheduleSave();
    }

    // =====================================================================
    //  Démarrage avec Windows
    // =====================================================================

    public bool StartWithWindows
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            return key?.GetValue(RunValueName) != null;
        }
        set
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            if (key == null) return;
            if (value) key.SetValue(RunValueName, $"\"{Environment.ProcessPath}\" --tray");
            else key.DeleteValue(RunValueName, throwOnMissingValue: false);
        }
    }

    // =====================================================================
    //  Icône près de l'horloge
    // =====================================================================

    private WinForms.NotifyIcon BuildTray()
    {
        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("Ouvrir", null, (_, _) => ShowMainWindow());
        menu.Items.Add("Mode Big Picture", null, (_, _) => ShowBigPicture());
        menu.Items.Add("Autoclicker souris (fenêtre)", null, (_, _) => ShowAutoClickPanel(mouse: true));
        menu.Items.Add("Autoclicker clavier (fenêtre)", null, (_, _) => ShowAutoClickPanel(mouse: false));
        menu.Items.Add("Masquer / afficher les widgets", null, (_, _) => ToggleWidgets());
        menu.Items.Add("Couleurs normales", null, (_, _) => ResetAllColors());
        menu.Items.Add("Crosshair on / off", null, (_, _) => SetCrosshairEnabled(!Config.Crosshair.Enabled));
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Quitter", null, (_, _) => Quit());
        DarkMenu.Apply(menu);

        var tray = new WinForms.NotifyIcon
        {
            Icon = LoadIcon(),
            Text = "BlopbLauncher",
            ContextMenuStrip = menu,
            Visible = true
        };
        tray.MouseClick += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left) ShowMainWindow();
        };
        return tray;
    }

    private static Drawing.Icon LoadIcon()
    {
        try
        {
            return Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? "") ?? Drawing.SystemIcons.Application;
        }
        catch
        {
            return Drawing.SystemIcons.Application;
        }
    }

    public void ScheduleSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }
}
