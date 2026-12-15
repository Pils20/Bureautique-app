using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace BureautiqueApp;

/// <summary>Page « Thèmes » + application des décorations (neige, guirlande, accessoire, décor…).</summary>
public partial class MainWindow
{
    private readonly List<(AdornerLayer Layer, Adorner Adorner)> _snowCaps = new();   // neige ou coutures
    private readonly HashSet<UIElement> _snowCapped = new();
    private readonly Dictionary<string, Border> _themeTiles = new();
    private bool _loadingThemes;

    private void InitThemesPage()
    {
        var a = _app.Config.Appearance;
        _loadingThemes = true;
        ThemeAutoSwitch.IsChecked = a.ThemeAuto;
        ThemeAnimSwitch.IsChecked = a.ThemeAnimations;
        ThemeDensitySlider.Value = a.ThemeDensity;
        ThemeDimSlider.Value = a.BackgroundDim;
        ThemeDensityText.Text = $"{a.ThemeDensity} %";
        ThemeDimText.Text = $"{a.BackgroundDim} %";
        AlwaysSmoothBox.IsChecked = a.AlwaysSmooth;
        _loadingThemes = false;

        // Tuiles (avec les grands décors dessinés) : construites à la 1re ouverture de la page Thèmes.
        _deferred[ThemesPage] = () =>
        {
            foreach (var theme in ThemeCatalog.All) ThemeTiles.Children.Add(BuildThemeTile(theme));
            HighlightThemeTile(ThemeManager.CurrentTheme(_app.Config.Appearance).Key);
        };

        AppNameText.SizeChanged += (_, _) => PlaceTitleBadge();
        ApplyTheme();
    }

    // ---------------------------------------------------------------------
    //  Tuiles
    // ---------------------------------------------------------------------

    private UIElement BuildThemeTile(ThemeInfo theme)
    {
        // Aperçu : dégradé aux couleurs du thème (ou le vrai décor pour les montagnes) + l'accessoire.
        var preview = new Grid { Height = 104, ClipToBounds = true };
        if (theme.Scene != "none")
        {
            preview.Children.Add(new Image
            {
                Source = ThemeArt.Scene(theme.Scene), Stretch = Stretch.UniformToFill,
                VerticalAlignment = VerticalAlignment.Bottom
            });
        }
        else if (theme.Key == "none")
        {
            preview.Background = new LinearGradientBrush(Color.FromRgb(0x2A, 0x2A, 0x38), Color.FromRgb(0x14, 0x14, 0x1C), 60);
        }
        else
        {
            var brush = new LinearGradientBrush(ThemeArt.C(theme.GlowA), ThemeArt.C(theme.GlowB), 35);
            brush.GradientStops.Insert(1, new GradientStop(Color.FromRgb(0x14, 0x12, 0x1C), 0.55));
            preview.Background = brush;
        }
        if (ThemeArt.Badge(theme.Badge) is { } badge)
        {
            preview.Children.Add(new Image
            {
                Source = badge, Width = 54, Height = 54, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 12, ShadowDepth = 2, Opacity = 0.5 }
            });
        }
        else
        {
            preview.Children.Add(new TextBlock
            {
                Text = "BlopbLauncher", FontFamily = (FontFamily)FindResource("TitleFont"), FontSize = 16, FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            });
        }

        var text = new StackPanel { Margin = new Thickness(12, 9, 12, 11) };
        var title = new StackPanel { Orientation = Orientation.Horizontal };
        if (theme.Accent.Length > 0)
            title.Children.Add(new Border
            {
                Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center, Background = ThemeArt.Solid(theme.Accent)
            });
        title.Children.Add(new TextBlock { Text = theme.Name, FontWeight = FontWeights.SemiBold, FontSize = 14 });
        text.Children.Add(title);
        text.Children.Add(new TextBlock
        {
            Text = theme.Description, FontSize = 11, TextWrapping = TextWrapping.Wrap, Height = 44, Margin = new Thickness(0, 3, 0, 0),
            Foreground = (Brush)FindResource("SubtleTextBrush"), TextTrimming = TextTrimming.CharacterEllipsis
        });

        var content = new StackPanel();
        content.Children.Add(new Border { CornerRadius = new CornerRadius(11, 11, 0, 0), ClipToBounds = true, Child = preview });
        content.Children.Add(text);

        var border = new Border
        {
            Width = 214, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(2),
            Background = (Brush)FindResource("CardBrush"), BorderBrush = (Brush)FindResource("CardBorderBrush"),
            Child = new Border { CornerRadius = new CornerRadius(11), ClipToBounds = true, Child = content }
        };
        _themeTiles[theme.Key] = border;

        var button = new Button
        {
            Content = border, Padding = new Thickness(0), Margin = new Thickness(0, 0, 14, 14), Cursor = System.Windows.Input.Cursors.Hand,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Template = BareButtonTemplate()
        };
        button.Click += (_, _) =>
        {
            var a = _app.Config.Appearance;
            a.Theme = theme.Key;
            a.ThemeAuto = false; // choisir à la main coupe le mode automatique
            ThemeAutoSwitch.IsChecked = false;
            _app.ApplyAppearance();
            ApplyTheme();
            if (theme.Key != "none") ToastWindow.Notify("Thème : " + theme.Name);
        };
        return button;
    }

    private static ControlTemplate? _bareTemplate;

    /// <summary>Bouton sans fond ni bordure (la tuile fait tout le dessin).</summary>
    private static ControlTemplate BareButtonTemplate()
    {
        if (_bareTemplate != null) return _bareTemplate;
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        _bareTemplate = new ControlTemplate(typeof(Button)) { VisualTree = presenter };
        _bareTemplate.Seal();
        return _bareTemplate;
    }

    private void HighlightThemeTile(string key)
    {
        foreach (var (k, border) in _themeTiles)
        {
            if (k == key) border.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
            else border.BorderBrush = (Brush)FindResource("CardBorderBrush");
        }
    }

    // ---------------------------------------------------------------------
    //  Réglages de la page
    // ---------------------------------------------------------------------

    private void ThemeAutoSwitch_Click(object sender, RoutedEventArgs e)
    {
        _app.Config.Appearance.ThemeAuto = ThemeAutoSwitch.IsChecked == true;
        _app.ApplyAppearance();
        ApplyTheme();
    }

    private void ThemeAnimSwitch_Click(object sender, RoutedEventArgs e)
    {
        _app.Config.Appearance.ThemeAnimations = ThemeAnimSwitch.IsChecked == true;
        _app.SaveSoon();
        ApplyTheme();
    }

    private void ThemeDensitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (ThemeDensityText == null) return;
        ThemeDensityText.Text = $"{ThemeDensitySlider.Value:0} %";
        if (!_ready || _loadingThemes) return;
        _app.Config.Appearance.ThemeDensity = (int)ThemeDensitySlider.Value;
        _app.SaveSoon();
        var theme = ThemeManager.CurrentTheme(_app.Config.Appearance);
        ThemeParticles.Configure(theme.Particles, _app.Config.Appearance.ThemeDensity / 100.0, _app.Config.Appearance.ThemeAnimations);
    }

    private void ThemeDimSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (ThemeDimText == null) return;
        ThemeDimText.Text = $"{ThemeDimSlider.Value:0} %";
        if (!_ready || _loadingThemes) return;
        _app.Config.Appearance.BackgroundDim = (int)ThemeDimSlider.Value;
        BackgroundDimLayer.Opacity = _app.Config.Appearance.BackgroundDim / 100.0;
        _app.SaveSoon();
    }

    // ---------------------------------------------------------------------
    //  Application du thème
    // ---------------------------------------------------------------------

    private void ApplyTheme()
    {
        var a = _app.Config.Appearance;
        var theme = ThemeManager.CurrentTheme(a);

        ThemeAutoText.Text = a.ThemeAuto
            ? $"En ce moment : {theme.Name}. Noël en décembre, Halloween fin octobre, puis Printemps, Été, Automne, et Montagne enneigée en plein hiver."
            : "Noël en décembre, Halloween fin octobre, puis Printemps, Été, Automne, et Montagne enneigée en plein hiver.";
        HighlightThemeTile(theme.Key);

        // Accessoire sur le nom.
        var badge = ThemeArt.Badge(theme.Badge);
        TitleBadge.Source = badge;
        TitleBadge.Visibility = badge != null ? Visibility.Visible : Visibility.Collapsed;
        PlaceTitleBadge();

        // Décor de montagne.
        ThemeSceneImage.Source = theme.Scene == "none" ? null : ThemeArt.Scene(theme.Scene);
        UpdateBackgroundLayers();

        // Lueurs de couleur dans les coins.
        if (theme.Key != "none" && theme.Scene == "none")
        {
            ThemeGlowA.Background = CornerGlow(theme.GlowA, new Point(0, 0));
            ThemeGlowB.Background = CornerGlow(theme.GlowB, new Point(1, 1));
            ThemeGlowLayer.Visibility = Visibility.Visible;
        }
        else ThemeGlowLayer.Visibility = Visibility.Collapsed;

        ThemeParticles.Configure(theme.Particles, a.ThemeDensity / 100.0, a.ThemeAnimations);
        ThemeGarland.Configure(theme.Garland, a.ThemeAnimations);

        ClearSnowCaps();
        if (HasCardDecor(theme)) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(AddSnowCaps));
    }

    private static RadialGradientBrush CornerGlow(string hex, Point center)
    {
        var c = ThemeArt.C(hex);
        var brush = new RadialGradientBrush
        {
            Center = center, GradientOrigin = center, RadiusX = 0.75, RadiusY = 0.85
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(105, c.R, c.G, c.B), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
        brush.Freeze();
        return brush;
    }

    /// <summary>Place l'accessoire sur le coin droit du nom « BlopbLauncher ».</summary>
    private void PlaceTitleBadge()
    {
        Canvas.SetLeft(TitleBadge, AppNameText.ActualWidth - 14);
        Canvas.SetTop(TitleBadge, -15);
    }

    /// <summary>Image de fond perso, décor du thème et voile sombre : qui s'affiche ?</summary>
    private void UpdateBackgroundLayers()
    {
        bool scene = ThemeSceneImage.Source != null;
        bool image = _bgFrames != null;
        ThemeSceneImage.Visibility = scene ? Visibility.Visible : Visibility.Collapsed;
        BackgroundImage.Visibility = image && !scene ? Visibility.Visible : Visibility.Collapsed; // le décor passe devant ton image
        BackgroundDimLayer.Visibility = scene || image ? Visibility.Visible : Visibility.Collapsed;
        BackgroundDimLayer.Opacity = Math.Clamp(_app.Config.Appearance.BackgroundDim, 0, 90) / 100.0;
    }

    // ---------------------------------------------------------------------
    //  Neige posée sur les titres et les cartes
    // ---------------------------------------------------------------------

    private void ClearSnowCaps()
    {
        foreach (var (layer, adorner) in _snowCaps) layer.Remove(adorner);
        _snowCaps.Clear();
        _snowCapped.Clear();
    }

    /// <summary>Le thème décore-t-il les cartes (neige posée, coutures…) ?</summary>
    private static bool HasCardDecor(ThemeInfo theme) => theme.SnowCaps || theme.CardDecor != "none";

    /// <summary>
    /// Décor des cartes et titres visibles (rappelé à chaque changement de page) :
    /// neige posée dessus (thèmes d'hiver) ou coutures autour (Atelier).
    /// </summary>
    private void AddSnowCaps()
    {
        var theme = ThemeManager.CurrentTheme(_app.Config.Appearance);
        if (!HasCardDecor(theme)) return;
        var card = (Style)FindResource("Card");
        var pageTitle = (Style)FindResource("PageTitle");

        var targets = new List<UIElement>();
        if (theme.SnowCaps) targets.Add(AppNameText);
        Collect(RootBorder, targets, card, theme.SnowCaps ? pageTitle : null);
        foreach (var element in targets)
        {
            if (_snowCapped.Contains(element) || !element.IsVisible) continue;
            var layer = AdornerLayer.GetAdornerLayer(element);
            if (layer == null) continue;
            Adorner adorner = theme.SnowCaps ? new SnowCapAdorner(element) : new StitchAdorner(element);
            layer.Add(adorner);
            _snowCaps.Add((layer, adorner));
            _snowCapped.Add(element);
        }
    }

    private static void Collect(DependencyObject parent, List<UIElement> found, Style card, Style? pageTitle)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(parent))
        {
            if (child is not DependencyObject d) continue;
            if (d is Border b && b.Style == card) found.Add(b);
            else if (pageTitle != null && d is TextBlock t && t.Style == pageTitle) found.Add(t);
            Collect(d, found, card, pageTitle);
        }
    }
}
