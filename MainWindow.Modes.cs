using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BureautiqueApp;

/// <summary>Page « Modes » : Performance / Équilibré / Ultra (voir AppModes).</summary>
public partial class MainWindow
{
    private readonly Dictionary<string, Border> _modeTiles = new();

    private void InitModesPage()
    {
        ModeTiles.Children.Clear();
        _modeTiles.Clear();
        foreach (var mode in AppModes.All) ModeTiles.Children.Add(BuildModeTile(mode));
        _app.PerfModeChanged += OnPerfModeChanged;
        ShowModeState();
    }

    private void CloseModesPage() => _app.PerfModeChanged -= OnPerfModeChanged;

    private UIElement BuildModeTile(string mode)
    {
        var content = new StackPanel { Margin = new Thickness(18, 16, 18, 16) };
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        head.Children.Add(new TextBlock
        {
            Text = AppModes.Icon(mode), FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 22,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0),
        });
        head.Children.Add(new TextBlock
        {
            Text = AppModes.Name(mode), FontFamily = (FontFamily)FindResource("TitleFont"), FontSize = 19,
            FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
        });
        content.Children.Add(head);
        content.Children.Add(new TextBlock
        {
            Text = AppModes.Description(mode), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 10), FontSize = 13,
        });
        content.Children.Add(new TextBlock
        {
            Text = AppModes.Contents(mode), TextWrapping = TextWrapping.Wrap, FontSize = 11,
            Foreground = (Brush)FindResource("SubtleTextBrush"),
        });

        var border = new Border
        {
            Width = 250, MinHeight = 190, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(2),
            Background = (Brush)FindResource("CardBrush"), BorderBrush = (Brush)FindResource("CardBorderBrush"), Child = content,
        };
        _modeTiles[mode] = border;

        var button = new Button
        {
            Content = border, Padding = new Thickness(0), Margin = new Thickness(0, 0, 14, 14), Cursor = System.Windows.Input.Cursors.Hand,
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Template = BareButtonTemplate(),
        };
        button.Click += (_, _) => _app.SetPerfMode(mode);
        return button;
    }

    /// <summary>Le mode a changé (ici, par un raccourci ou une autre fenêtre) : menu, thème et fond suivent.</summary>
    private void OnPerfModeChanged()
    {
        InitCategories();     // interrupteurs grisés + menu filtré
        ApplyTheme();         // Performance = aucun décor
        ApplyBackground();    // Performance = pas d'image de fond
        ShowModeState();
    }

    private void ShowModeState()
    {
        string mode = _app.Config.PerfMode;
        foreach (var (key, border) in _modeTiles)
        {
            if (key == mode) border.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
            else border.BorderBrush = (Brush)FindResource("CardBorderBrush");
        }
        NavModesIcon.Text = AppModes.Icon(mode);
        NavModesText.Text = "Mode " + AppModes.Name(mode);
        UpdateHomeMode();
    }
}
