using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace BureautiqueApp;

/// <summary>
/// Widgets « vivants » posés sur le bureau : lecteur de musique, fidget cube, hand spinner 3D, tableau de dessin.
/// Ils marchent même quand la fenêtre de l'appli est fermée (l'appli tourne près de l'horloge).
/// </summary>
internal static class InteractiveWidgets
{
    /// <summary>Accès aux réglages (réglages du spinner, etc.), donné par AppController au démarrage.</summary>
    public static AppController? App { get; set; }

    private static readonly MediaService Media = new();

    public static (Border Content, Size BaseSize)? Create(WidgetConfig config)
    {
        var made = Make(config);
        if (made is not { } m) return null;
        // Taille fixe : le widget l'agrandit / la réduit ensuite en entier (réglage « taille »).
        m.Content.Width = m.BaseSize.Width;
        m.Content.Height = m.BaseSize.Height;
        return m;
    }

    private static (Border Content, Size BaseSize)? Make(WidgetConfig config) => config.Kind switch
    {
        WidgetKind.Music => (Music(), new Size(380, 150)),
        WidgetKind.Cube => (WithHandle("Fidget cube", "", new FidgetCube()), new Size(320, 350)),
        WidgetKind.Spinner => (WithHandle("Hand spinner", "", Spinner()), new Size(320, 350)),
        WidgetKind.Drawing => (WithHandle("Dessin", "", new DrawingBoard("dessin-widget") { Margin = new Thickness(10, 4, 10, 10) }), new Size(620, 460)),
        WidgetKind.Deadlines => (Deadlines(), new Size(330, 210)),
        _ => null
    };

    private static HandSpinnerView Spinner()
    {
        var spinner = new HandSpinnerView();
        if (App != null) spinner.Apply(App.Config.SpinnerValues);
        return spinner;
    }

    /// <summary>
    /// Barre du haut pour déplacer le widget ; le reste réagit à la souris (le jouet)
    /// au lieu de déplacer la fenêtre.
    /// </summary>
    private static Border WithHandle(string title, string glyph, UIElement toy)
    {
        var handle = new Border
        {
            Height = 28, Background = new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0)), Cursor = Cursors.SizeAll,
            ToolTip = "Glisse ici pour déplacer · clic droit pour les options",
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 11, Foreground = Subtle(), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center },
                    new TextBlock { Text = title, FontSize = 11.5, Foreground = Subtle(), VerticalAlignment = VerticalAlignment.Center }
                }
            }
        };
        var area = new Border { Background = Brushes.Transparent, Child = toy, ClipToBounds = true };
        area.MouseLeftButtonDown += (_, e) => e.Handled = true; // le jouet garde la souris : pas de déplacement

        var dock = new DockPanel();
        DockPanel.SetDock(handle, Dock.Top);
        dock.Children.Add(handle);
        dock.Children.Add(area);
        return new Border
        {
            Background = new LinearGradientBrush(Color.FromRgb(0x26, 0x26, 0x30), Color.FromRgb(0x12, 0x12, 0x18), 90),
            Child = dock
        };
    }

    private static Brush Subtle() => new SolidColorBrush(Color.FromArgb(0xC0, 0xFF, 0xFF, 0xFF));

    // =====================================================================
    //  Lecteur de musique
    // =====================================================================

    private static Border Music()
    {
        var cover = new Border
        {
            Width = 118, Height = 118, CornerRadius = new CornerRadius(12), Margin = new Thickness(16, 0, 14, 0),
            Background = new SolidColorBrush(Color.FromArgb(0x40, 0, 0, 0)), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = "", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 38, Foreground = Subtle(),
                                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        var title = new TextBlock { FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, Text = "Rien ne joue" };
        var artist = new TextBlock { FontSize = 12, Foreground = Subtle(), TextTrimming = TextTrimming.CharacterEllipsis, Text = "Lance Deezer" };
        var fill = new Border { Height = 3, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Width = 0, Background = new SolidColorBrush(Color.FromRgb(0xA7, 0x8B, 0xFA)) };
        var bar = new Grid { Height = 3, Margin = new Thickness(0, 8, 0, 6) };
        bar.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromArgb(0x30, 255, 255, 255)) });
        bar.Children.Add(fill);

        Button Control(string glyph, string tip, Func<Task> action, double size = 32)
        {
            var b = new Button
            {
                Content = glyph, Width = size, Height = size, ToolTip = tip, Margin = new Thickness(0, 0, 4, 0),
                FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 14, Cursor = Cursors.Hand,
                Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromArgb(0x26, 255, 255, 255)), BorderThickness = new Thickness(0),
                Template = RoundButton()
            };
            b.Click += async (_, _) => { await action(); };
            return b;
        }

        var play = Control("", "Lecture / pause", () => Media.PlayPauseAsync(), 38);
        var controls = new StackPanel { Orientation = Orientation.Horizontal };
        controls.Children.Add(Control("", "Précédent", () => Media.PreviousAsync()));
        controls.Children.Add(play);
        controls.Children.Add(Control("", "Suivant", () => Media.NextAsync()));

        // Volume général de Windows.
        var mute = Control("", "Couper / remettre le son", () => Task.CompletedTask, 30);
        var volume = new Slider { Minimum = 0, Maximum = 100, Width = 92, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0), IsMoveToPointEnabled = true };
        var volumeText = new TextBlock { Width = 34, Foreground = Subtle(), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };
        bool updating = false, muted = false;
        volume.ValueChanged += (_, e) =>
        {
            volumeText.Text = $"{e.NewValue:0} %";
            if (!updating) AudioManager.SetMaster((float)(e.NewValue / 100));
        };
        mute.Click += (_, _) =>
        {
            muted = !muted;
            AudioManager.SetMasterMute(muted);
            mute.Content = muted ? "" : "";
        };
        controls.Children.Add(new Border { Width = 10 });
        controls.Children.Add(mute);
        controls.Children.Add(volume);
        controls.Children.Add(volumeText);

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) };
        info.Children.Add(title);
        info.Children.Add(artist);
        info.Children.Add(bar);
        info.Children.Add(controls);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(cover);
        Grid.SetColumn(info, 1);
        grid.Children.Add(info);

        var root = new Border
        {
            Background = new LinearGradientBrush(Color.FromRgb(0x2B, 0x22, 0x40), Color.FromRgb(0x12, 0x10, 0x1C), 90),
            Child = grid
        };

        BitmapImage? shownCover = null;
        bool busy = false;
        async void Refresh()
        {
            if (busy) return;
            busy = true;
            try
            {
                var now = await Media.GetAsync();
                if (now == null)
                {
                    title.Text = "Rien ne joue";
                    artist.Text = "Lance Deezer (ou une vidéo)";
                    fill.Width = 0;
                }
                else
                {
                    title.Text = now.Title.Length > 0 ? now.Title : "Sans titre";
                    artist.Text = $"{now.Artist} · {now.App}";
                    play.Content = now.IsPlaying ? "" : "";
                    fill.Width = now.Duration.TotalSeconds > 0 ? Math.Max(0, bar.ActualWidth * Math.Clamp(now.Position / now.Duration, 0, 1)) : 0;
                    if (now.Cover != shownCover)
                    {
                        shownCover = now.Cover;
                        cover.Child = now.Cover == null ? null : new Image { Source = now.Cover, Stretch = Stretch.UniformToFill };
                        cover.ClipToBounds = true;
                    }
                }
                if (!volume.IsMouseCaptureWithin && AudioManager.GetMaster() is { } master)
                {
                    updating = true;
                    volume.Value = Math.Round(master.Volume * 100);
                    updating = false;
                    muted = master.Muted;
                    mute.Content = muted ? "" : "";
                }
            }
            catch { }
            finally
            {
                busy = false;
            }
        }
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => Refresh();
        root.Loaded += (_, _) => { Refresh(); timer.Start(); };
        root.Unloaded += (_, _) => timer.Stop();
        return root;
    }

    private static ControlTemplate? _round;

    /// <summary>Bouton rond, qui s'éclaircit au survol.</summary>
    private static ControlTemplate RoundButton()
    {
        if (_round != null) return _round;
        var border = new FrameworkElementFactory(typeof(Border));
        border.Name = "Bg";
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(100));
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(presenter);
        _round = new ControlTemplate(typeof(Button)) { VisualTree = border };
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.8));
        _round.Triggers.Add(hover);
        _round.Seal();
        return _round;
    }

    // =====================================================================
    //  Prochains rendus ISART
    // =====================================================================

    /// <summary>Prévenu quand la liste des rendus change dans l'appli (le widget se redessine tout de suite).</summary>
    public static event Action? DeadlinesChanged;
    public static void RaiseDeadlinesChanged() => DeadlinesChanged?.Invoke();

    private static Border Deadlines()
    {
        var list = new StackPanel { Margin = new Thickness(16, 0, 16, 0) };
        var header = new TextBlock
        {
            Text = "Prochains rendus", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = Subtle(),
            Margin = new Thickness(16, 14, 16, 8),
        };
        var dock = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        dock.Children.Add(header);
        dock.Children.Add(list);

        var green = Color.FromRgb(0x4A, 0xDE, 0x80);
        var orange = Color.FromRgb(0xF5, 0x9E, 0x0B);
        var red = Color.FromRgb(0xF0, 0x50, 0x5A);

        void Update()
        {
            list.Children.Clear();
            var now = DateTime.Now;
            var next = (App?.Config.Deadlines ?? new())
                .Where(d => !d.Done && d.Due > now.AddHours(-12))
                .OrderBy(d => d.Due)
                .Take(4)
                .ToList();
            if (next.Count == 0)
            {
                list.Children.Add(new TextBlock { Text = "Rien à rendre 🎉", FontSize = 14, Foreground = Brushes.White, Margin = new Thickness(0, 6, 0, 0) });
                return;
            }
            foreach (var d in next)
            {
                var c = d.Urgency(now) switch { 2 => red, 1 => orange, _ => green };
                var row = new Grid { Margin = new Thickness(0, 0, 0, 9) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = new SolidColorBrush(c), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
                var title = new TextBlock { Text = d.Title, FontSize = 13.5, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(title, 1);
                row.Children.Add(title);
                var left = new TextBlock { Text = Deadline.Remaining(d.Due, now), FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(c), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(left, 2);
                row.Children.Add(left);
                list.Children.Add(row);
            }
        }

        Update();
        var root = new Border
        {
            Background = new LinearGradientBrush(Color.FromRgb(0x1F, 0x2A, 0x44), Color.FromRgb(0x10, 0x14, 0x22), 90),
            Child = dock,
        };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        timer.Tick += (_, _) => Update();
        Action onChange = () => root.Dispatcher.BeginInvoke(new Action(Update));
        root.Loaded += (_, _) => { DeadlinesChanged += onChange; timer.Start(); };
        root.Unloaded += (_, _) => { DeadlinesChanged -= onChange; timer.Stop(); };
        return root;
    }

}
