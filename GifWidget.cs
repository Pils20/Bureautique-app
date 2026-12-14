using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace BureautiqueApp;

/// <summary>
/// Un widget « façon Apple » : le GIF dans une carte aux coins arrondis et lisses,
/// avec une ombre douce et un fin liseré lumineux. Ou « sans cadre » pour les GIF détourés.
/// Clic gauche maintenu : déplacer. Clic droit : menu.
/// </summary>
public class GifWidget : Window
{
    private const double ShadowPad = 28; // place autour de la carte pour l'ombre

    public WidgetConfig Config { get; }

    private readonly Action _onChanged;
    private readonly Action<GifWidget> _onRemove;

    private readonly Grid _root;
    private readonly ScaleTransform _zoom = new(1, 1);
    private readonly Border _shadow;
    private readonly Border _card;
    private readonly Border _picture;
    private readonly Border _rim;
    private readonly Image _sticker;
    private readonly Viewbox _custom = new() { Stretch = Stretch.Uniform };
    private Size _baseSize;
    private readonly ImageBrush _brush = new() { Stretch = Stretch.UniformToFill };
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render);
    private readonly WinForms.ContextMenuStrip _menu;

    private GifFrames? _frames;
    private int _frame;
    private IntPtr _hwnd;

    public GifWidget(WidgetConfig config, Action onChanged, Action<GifWidget> onRemove)
    {
        Config = config;
        _onChanged = onChanged;
        _onRemove = onRemove;

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;          // transparence pixel par pixel → bords lisses
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);

        // --- Les couches de la carte (de l'arrière vers l'avant) ---
        _shadow = new Border
        {
            Background = Brushes.Black,
            Effect = new DropShadowEffect
            {
                BlurRadius = 32, ShadowDepth = 10, Direction = 270, Opacity = 0.5,
                Color = Colors.Black, RenderingBias = RenderingBias.Quality
            }
        };
        _card = new Border { Background = new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1E)) };
        _picture = new Border { Background = _brush };
        _rim = new Border
        {
            // Liseré « verre » + léger reflet en haut : donne l'effet solide.
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x48, 0xFF, 0xFF, 0xFF)),
            Background = new LinearGradientBrush(Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF),
                                                 Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF),
                                                 new Point(0, 0), new Point(0, 0.45)),
            IsHitTestVisible = false
        };
        _sticker = new Image
        {
            Stretch = Stretch.Uniform,
            Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 6, Direction = 270, Opacity = 0.45 }
        };

        _root = new Grid
        {
            Margin = new Thickness(ShadowPad),
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = _zoom
        };
        _root.Children.Add(_shadow);
        _root.Children.Add(_card);
        _root.Children.Add(_picture);
        _root.Children.Add(_custom);
        _root.Children.Add(_rim);
        _root.Children.Add(_sticker);
        Content = _root;

        // --- Souris ---
        _root.MouseLeftButtonDown += OnDragStart;
        _root.MouseRightButtonUp += (_, e) =>
        {
            _menu?.Show(WinForms.Cursor.Position);
            e.Handled = true;
        };
        _root.MouseEnter += (_, _) => AnimateZoom(1.03);
        _root.MouseLeave += (_, _) => AnimateZoom(1.0);

        // --- Animation du GIF ---
        _timer.Tick += (_, _) => NextFrame();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) StartAnimation();
            else _timer.Stop();
        };

        SourceInitialized += OnSourceInitialized;
        Loaded += (_, _) => PlayAppear();

        _menu = BuildMenu();
        if (config.Kind == WidgetKind.Gif)
        {
            LoadImage(config.ImagePath);
        }
        else
        {
            // Widget prédéfini (horloge, météo…) : un contenu WPF au lieu d'une image.
            var (content, baseSize) = WidgetContent.Create(config, onChanged);
            _custom.Child = content;
            _baseSize = baseSize;
        }
        ApplyStyle();
        ApplyScale();
        Left = config.X;
        Top = config.Y;
        Opacity = Math.Clamp(config.Opacity, 0.1, 1.0);
        UpdateCursor();
    }

    public bool HasImage => Config.Kind != WidgetKind.Gif || _frames != null;

    // =====================================================================
    //  Image / animation
    // =====================================================================

    public bool LoadImage(string path)
    {
        var frames = GifFrames.Load(path, 1024); // assez net même agrandi, sans gaspiller la RAM
        if (frames == null) return false;

        _timer.Stop();
        _frames?.Dispose();
        _frames = frames;
        _frame = 0;
        Config.ImagePath = path;
        ShowFrame();
        if (IsVisible) StartAnimation();
        return true;
    }

    private void ShowFrame()
    {
        if (_frames == null) return;
        var image = _frames.GetFrame(_frame);
        _brush.ImageSource = image;
        _sticker.Source = image;
    }

    private void StartAnimation()
    {
        if (_frames == null || _frames.Count <= 1) return;
        _timer.Interval = TimeSpan.FromMilliseconds(_frames.Delay(_frame));
        _timer.Start();
    }

    private void NextFrame()
    {
        if (_frames == null) return;
        _frame = (_frame + 1) % _frames.Count;
        ShowFrame();
        _timer.Interval = TimeSpan.FromMilliseconds(_frames.Delay(_frame));
    }

    // =====================================================================
    //  Apparence
    // =====================================================================

    public void SetScale(double scale)
    {
        Config.Scale = scale;
        ApplyScale();
        _onChanged();
    }

    public void SetMode(WidgetMode mode)
    {
        Config.Mode = mode;
        ApplyMode();
        _onChanged();
    }

    public void SetStyle(WidgetStyle style)
    {
        Config.Style = style;
        ApplyStyle();
        _onChanged();
    }

    private void ApplyStyle()
    {
        bool gif = Config.Kind == WidgetKind.Gif;
        _custom.Visibility = gif ? Visibility.Collapsed : Visibility.Visible;
        bool card = !gif || Config.Style == WidgetStyle.Card;
        var cardVisibility = card ? Visibility.Visible : Visibility.Collapsed;
        _shadow.Visibility = cardVisibility;
        _card.Visibility = cardVisibility;
        _picture.Visibility = gif && card ? Visibility.Visible : Visibility.Collapsed;
        _rim.Visibility = cardVisibility;
        _sticker.Visibility = gif && !card ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ApplyScale()
    {
        double baseW, baseH;
        if (Config.Kind == WidgetKind.Gif)
        {
            if (_frames == null) return;
            baseW = _frames.Width;
            baseH = _frames.Height;
        }
        else
        {
            baseW = _baseSize.Width;
            baseH = _baseSize.Height;
        }
        double w = Math.Max(24, baseW * Config.Scale);
        double h = Math.Max(24, baseH * Config.Scale);
        _root.Width = w;
        _root.Height = h;

        // Arrondi proportionnel à la taille, comme les widgets de macOS / iOS.
        var radius = new CornerRadius(Math.Clamp(Math.Min(w, h) * 0.14, 10, 32));
        _shadow.CornerRadius = radius;
        _card.CornerRadius = radius;
        _picture.CornerRadius = radius;
        _rim.CornerRadius = radius;
        // Le contenu prédéfini est agrandi par le Viewbox : son arrondi doit être « dé-zoomé ».
        if (_custom.Child is Border content)
            content.CornerRadius = new CornerRadius(radius.TopLeft / Math.Max(0.01, Config.Scale));

        Width = w + ShadowPad * 2;
        Height = h + ShadowPad * 2;
    }

    private void PlayAppear()
    {
        // Petite apparition « pop » : fondu + léger zoom avec rebond.
        var duration = TimeSpan.FromMilliseconds(420);
        var ease = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 };
        _root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250)));
        _zoom.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.85, 1, duration) { EasingFunction = ease });
        _zoom.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.85, 1, duration) { EasingFunction = ease });
    }

    private void AnimateZoom(double to)
    {
        var anim = new DoubleAnimation(to, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        _zoom.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
        _zoom.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
    }

    // =====================================================================
    //  Déplacement
    // =====================================================================

    private void OnDragStart(object sender, MouseButtonEventArgs e)
    {
        if (Config.Locked) return;

        AnimateZoom(0.97);
        try
        {
            DragMove(); // rend la main quand on relâche le bouton
        }
        catch (InvalidOperationException)
        {
            // clic trop rapide : rien à faire
        }
        AnimateZoom(_root.IsMouseOver ? 1.03 : 1.0);

        Config.X = (int)Math.Round(Left);
        Config.Y = (int)Math.Round(Top);
        _onChanged();
    }

    private void UpdateCursor() => _root.Cursor = Config.Locked ? Cursors.Arrow : Cursors.SizeAll;

    // =====================================================================
    //  Position dans la pile des fenêtres
    // =====================================================================

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        int ex = Native.GetWindowLong(_hwnd, Native.GWL_EXSTYLE);
        Native.SetWindowLong(_hwnd, Native.GWL_EXSTYLE, ex | Native.WS_EX_TOOLWINDOW); // pas dans Alt+Tab
        HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
        ApplyMode();
    }

    public void ApplyMode()
    {
        Topmost = Config.Mode == WidgetMode.TopMost;
        if (Config.Mode == WidgetMode.Desktop && _hwnd != IntPtr.Zero)
            Native.SetWindowPos(_hwnd, Native.HWND_BOTTOM, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // Mode « bureau » : on renvoie toujours la fenêtre tout en bas de la pile.
        if (msg == Native.WM_WINDOWPOSCHANGING && Config.Mode == WidgetMode.Desktop)
        {
            var pos = Marshal.PtrToStructure<Native.WINDOWPOS>(lParam);
            pos.hwndInsertAfter = Native.HWND_BOTTOM;
            pos.flags &= ~Native.SWP_NOZORDER;
            Marshal.StructureToPtr(pos, lParam, false);
        }
        return IntPtr.Zero;
    }

    // =====================================================================
    //  Menu clic droit
    // =====================================================================

    private WinForms.ContextMenuStrip BuildMenu()
    {
        var menu = new WinForms.ContextMenuStrip();

        var style = new WinForms.ToolStripMenuItem("Style");
        foreach (var (value, label) in new[] { (WidgetStyle.Card, "Carte arrondie (Apple)"), (WidgetStyle.Frameless, "Sans cadre (GIF détouré)") })
        {
            var item = new WinForms.ToolStripMenuItem(label) { Tag = value };
            item.Click += (_, _) => SetStyle((WidgetStyle)item.Tag!);
            style.DropDownItems.Add(item);
        }

        var size = new WinForms.ToolStripMenuItem("Taille");
        foreach (double scale in AppController.Scales)
        {
            var item = new WinForms.ToolStripMenuItem($"{scale * 100:0} %") { Tag = scale };
            item.Click += (_, _) => SetScale((double)item.Tag!);
            size.DropDownItems.Add(item);
        }

        var opacity = new WinForms.ToolStripMenuItem("Opacité");
        foreach (int pct in new[] { 100, 85, 70, 50, 30 })
        {
            var item = new WinForms.ToolStripMenuItem($"{pct} %") { Tag = pct / 100.0 };
            item.Click += (_, _) =>
            {
                Config.Opacity = (double)item.Tag!;
                Opacity = Config.Opacity;
                _onChanged();
            };
            opacity.DropDownItems.Add(item);
        }

        var position = new WinForms.ToolStripMenuItem("Position");
        foreach (var (value, label) in new[]
                 {
                     (WidgetMode.Desktop, "Sur le bureau (derrière les fenêtres)"),
                     (WidgetMode.Normal, "Normal"),
                     (WidgetMode.TopMost, "Toujours au premier plan")
                 })
        {
            var item = new WinForms.ToolStripMenuItem(label) { Tag = value };
            item.Click += (_, _) => SetMode((WidgetMode)item.Tag!);
            position.DropDownItems.Add(item);
        }

        var locked = new WinForms.ToolStripMenuItem("Verrouiller la position");
        locked.Click += (_, _) =>
        {
            Config.Locked = !Config.Locked;
            UpdateCursor();
            _onChanged();
        };

        var change = new WinForms.ToolStripMenuItem("Changer d'image…");
        change.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Choisir un GIF ou une image",
                Filter = "Images (*.gif;*.png;*.jpg;*.jpeg;*.bmp)|*.gif;*.png;*.jpg;*.jpeg;*.bmp|Tous les fichiers|*.*"
            };
            if (dialog.ShowDialog() == true && LoadImage(dialog.FileName))
            {
                ApplyScale();
                _onChanged();
            }
        };

        var remove = new WinForms.ToolStripMenuItem("Supprimer ce widget");
        // On attend que le menu soit fermé avant de détruire la fenêtre.
        remove.Click += (_, _) => Dispatcher.BeginInvoke(new Action(() => _onRemove(this)));

        menu.Items.AddRange(new WinForms.ToolStripItem[]
        {
            style, size, opacity, position, locked, new WinForms.ToolStripSeparator(), change, remove
        });

        // Coche les bonnes options à chaque ouverture.
        menu.Opening += (_, _) =>
        {
            bool gif = Config.Kind == WidgetKind.Gif;
            style.Visible = gif;
            change.Visible = gif;
            foreach (WinForms.ToolStripMenuItem i in style.DropDownItems) i.Checked = (WidgetStyle)i.Tag! == Config.Style;
            foreach (WinForms.ToolStripMenuItem i in size.DropDownItems) i.Checked = Math.Abs((double)i.Tag! - Config.Scale) < 0.001;
            foreach (WinForms.ToolStripMenuItem i in opacity.DropDownItems) i.Checked = Math.Abs((double)i.Tag! - Config.Opacity) < 0.001;
            foreach (WinForms.ToolStripMenuItem i in position.DropDownItems) i.Checked = (WidgetMode)i.Tag! == Config.Mode;
            locked.Checked = Config.Locked;
        };

        DarkMenu.Apply(menu);
        return menu;
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        _frames?.Dispose();
        _frames = null;
        _menu.Dispose();
        base.OnClosed(e);
    }
}
