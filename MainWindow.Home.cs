using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace BureautiqueApp;

/// <summary>
/// Accueil : bandeau (salut, date, horloge, mode), tuiles de raccourcis, Musique + Son côte à côte, Météo.
/// Les cartes s'allument et grossissent au survol (styles HoverCard / HoverTile dans Theme.xaml).
/// </summary>
public partial class MainWindow
{
    private record Shortcut(RadioButton Nav, string Icon, string Title, string Hint);
    private readonly System.Collections.Generic.List<(Shortcut Info, FrameworkElement Tile)> _shortcuts = new();
    private bool? _homeWide;

    private void InitHome()
    {
        var list = new[]
        {
            new Shortcut(NavCrosshair, "\uE81D", "Crosshair", "Viseur par jeu"),
            new Shortcut(NavOverlay, "\uE9D9", "Overlay FPS", "Images/s en jeu"),
            new Shortcut(NavMonitoring, "\uE7F4", "Monitoring", "Températures, charge"),
            new Shortcut(NavThemes, "\uE790", "Thèmes", "Décors animés"),
            new Shortcut(NavModes, "\uE945", "Modes", "Performance → Ultra"),
        };
        HomeShortcuts.Children.Clear();
        _shortcuts.Clear();
        foreach (var s in list)
        {
            var tile = BuildShortcutTile(s);
            HomeShortcuts.Children.Add(tile);
            _shortcuts.Add((s, tile));
        }
        HomeSections.SizeChanged += (_, _) => LayoutHome();
        UpdateHomeShortcuts();
        UpdateHomeMode();
        ShowChangelog();
        InitBigPictureCards();
    }

    /// <summary>Après une mise à jour : carte « Nouveautés » en haut de l'accueil (fermée pour de bon avec « OK »).</summary>
    private void ShowChangelog()
    {
        string file = System.IO.Path.Combine(AppConfig.Folder, "nouveautes.txt");
        string[] lines;
        try { lines = System.IO.File.Exists(file) ? System.IO.File.ReadAllLines(file) : Array.Empty<string>(); }
        catch { return; }
        if (lines.Length == 0) return;

        var list = new StackPanel();
        foreach (var line in lines.Where(l => l.Trim().Length > 0))
        {
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            var dot = new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), Margin = new Thickness(2, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            dot.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            row.Children.Add(dot);
            row.Children.Add(new TextBlock { Text = line, TextWrapping = TextWrapping.Wrap, FontSize = 13 });
            list.Children.Add(row);
        }

        Border? card = null;
        var ok = new Button { Content = "OK", Style = (Style)FindResource("AccentButton"), Padding = new Thickness(18, 6, 18, 6), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0) };
        ok.Click += (_, _) =>
        {
            try { System.IO.File.Delete(file); } catch { }
            HomeSections.Children.Remove(card);
        };

        var stack = new StackPanel();
        var title = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        var star = new TextBlock { Text = "\uE734", FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 15, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        star.SetResourceReference(TextBlock.ForegroundProperty, "AccentLightBrush");
        title.Children.Add(star);
        title.Children.Add(new TextBlock { Text = $"Nouveautés de la {UpdateChecker.Version}", FontWeight = FontWeights.SemiBold, FontSize = 15, VerticalAlignment = VerticalAlignment.Center });
        stack.Children.Add(title);
        stack.Children.Add(list);
        stack.Children.Add(ok);

        card = new Border { Style = (Style)FindResource("Card"), Child = stack, Margin = new Thickness(0, 0, 0, 18), BorderThickness = new Thickness(1) };
        card.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
        HomeSections.Children.Insert(0, card);
    }

    private FrameworkElement BuildShortcutTile(Shortcut s)
    {
        var icon = new Border
        {
            Width = 38, Height = 38, CornerRadius = new CornerRadius(10), HorizontalAlignment = HorizontalAlignment.Left,
            Child = new TextBlock
            {
                Text = s.Icon, FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 18,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
        icon.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
        ((TextBlock)icon.Child).SetResourceReference(TextBlock.ForegroundProperty, "AccentLightBrush");

        var content = new StackPanel();
        content.Children.Add(icon);
        content.Children.Add(new TextBlock { Text = s.Title, FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 12, 0, 2) });
        content.Children.Add(new TextBlock
        {
            Text = s.Hint, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = (Brush)FindResource("SubtleTextBrush"),
        });

        var tile = new ContentControl
        {
            Style = (Style)FindResource("HoverTile"), Content = content, Padding = new Thickness(16, 14, 16, 14),
            Margin = new Thickness(0, 0, 12, 0), Cursor = Cursors.Hand, ToolTip = "Ouvrir " + s.Title,
        };
        tile.MouseLeftButtonUp += (_, _) => s.Nav.IsChecked = true;
        return tile;
    }

    /// <summary>Une tuile disparaît si sa page est retirée du menu (interrupteurs ou mode).</summary>
    private void UpdateHomeShortcuts()
    {
        foreach (var (info, tile) in _shortcuts)
            tile.Visibility = _navHidden.Contains(info.Nav) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void UpdateHomeMode()
    {
        if (HomeModeText == null) return;
        string mode = _app.Config.PerfMode;
        HomeModeIcon.Text = AppModes.Icon(mode);
        HomeModeText.Text = "Mode " + AppModes.Name(mode);
    }

    private void HomeModeChip_Click(object sender, MouseButtonEventArgs e) => NavModes.IsChecked = true;

    /// <summary>Musique et Son côte à côte si c'est assez large, sinon l'un sous l'autre.</summary>
    private void LayoutHome()
    {
        bool wide = HomeSections.ActualWidth >= 720;
        if (_homeWide == wide) return;
        _homeWide = wide;
        HomeColGap.Width = new GridLength(wide ? 16 : 0);
        HomeColRight.Width = wide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        HomeRowGap.Height = new GridLength(wide ? 0 : 16);
        Grid.SetColumn(HomeSoundCard, wide ? 2 : 0);
        Grid.SetRow(HomeSoundCard, wide ? 0 : 2);
        Grid.SetColumnSpan(HomeMusicCard, wide ? 1 : 3);
        Grid.SetColumnSpan(HomeSoundCard, wide ? 1 : 3);
    }

    /// <summary>Entrée de l'accueil : les sections glissent et apparaissent l'une après l'autre.</summary>
    private void PlayHomeIntro()
    {
        int index = 0;
        void Animate(UIElement element)
        {
            var move = new TranslateTransform(0, 18);
            element.RenderTransform = move;
            element.Opacity = 0;
            var begin = TimeSpan.FromMilliseconds(40 * index++);
            var ease = (IEasingFunction)FindResource("EaseOut");
            element.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.4)) { BeginTime = begin });
            move.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(18, 0, TimeSpan.FromSeconds(0.5)) { BeginTime = begin, EasingFunction = ease });
        }

        foreach (UIElement child in HomeSections.Children)
        {
            if (child.Visibility != Visibility.Visible) continue;
            if (child == HomeShortcuts)
            {
                foreach (UIElement tile in HomeShortcuts.Children)
                    if (tile.Visibility == Visibility.Visible) Animate(tile);
            }
            else Animate(child);
        }
    }
}
