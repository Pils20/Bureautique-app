using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace BureautiqueApp;

/// <summary>
/// Sélecteur de couleur complet (toutes les couleurs) : carré teinte/saturation/luminosité,
/// barre des teintes, code hexadécimal, palette et couleurs récentes. S'ouvre en bulle sous un bouton.
/// </summary>
public sealed class ColorPicker : Popup
{
    private static readonly List<Color> Recent = new();
    private static readonly string[] Palette =
    {
        "#000000", "#3F3F46", "#71717A", "#A1A1AA", "#E4E4E7", "#FFFFFF",
        "#7F1D1D", "#DC2626", "#F87171", "#EA580C", "#FB923C", "#FDBA74",
        "#A16207", "#EAB308", "#FDE047", "#15803D", "#22C55E", "#86EFAC",
        "#0F766E", "#14B8A6", "#5EEAD4", "#1D4ED8", "#3B82F6", "#93C5FD",
        "#4C1D95", "#8B5CF6", "#C4B5FD", "#9D174D", "#EC4899", "#F9A8D4",
    };

    public event Action<Color>? ColorChanged;

    private double _h, _s, _v;
    private readonly Canvas _square;
    private readonly Rectangle _hueLayer;
    private readonly Ellipse _thumb;
    private readonly Canvas _hueBar;
    private readonly Border _hueThumb;
    private readonly Border _preview;
    private readonly TextBox _hex;
    private readonly WrapPanel _recent;
    private bool _updating;

    private const double SquareSize = 180, BarWidth = 18;

    public ColorPicker(UIElement anchor, Color initial)
    {
        PlacementTarget = anchor;
        Placement = PlacementMode.Bottom;
        StaysOpen = false;
        AllowsTransparency = true;
        PopupAnimation = PopupAnimation.Fade;

        // ----- Carré saturation (horizontal) / luminosité (vertical) -----
        _hueLayer = new Rectangle { Width = SquareSize, Height = SquareSize };
        var white = new Rectangle { Width = SquareSize, Height = SquareSize, Fill = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0) };
        var black = new Rectangle { Width = SquareSize, Height = SquareSize, Fill = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90) };
        _thumb = new Ellipse { Width = 14, Height = 14, Stroke = Brushes.White, StrokeThickness = 2, IsHitTestVisible = false,
                               Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 4, ShadowDepth = 0, Opacity = 0.8 } };
        _square = new Canvas { Width = SquareSize, Height = SquareSize, ClipToBounds = true, Cursor = Cursors.Cross, Background = Brushes.Transparent };
        _square.Children.Add(_hueLayer);
        _square.Children.Add(white);
        _square.Children.Add(black);
        _square.Children.Add(_thumb);
        _square.MouseLeftButtonDown += (_, e) => { _square.CaptureMouse(); PickSquare(e.GetPosition(_square)); };
        _square.MouseMove += (_, e) => { if (_square.IsMouseCaptured) PickSquare(e.GetPosition(_square)); };
        _square.MouseLeftButtonUp += (_, _) => { _square.ReleaseMouseCapture(); Remember(); };

        // ----- Barre des teintes -----
        var rainbow = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        for (int i = 0; i <= 6; i++) rainbow.GradientStops.Add(new GradientStop(FromHsv(i * 60 % 360, 1, 1), i / 6.0));
        _hueThumb = new Border { Width = BarWidth + 6, Height = 6, CornerRadius = new CornerRadius(3), BorderBrush = Brushes.White, BorderThickness = new Thickness(2), IsHitTestVisible = false };
        _hueBar = new Canvas { Width = BarWidth, Height = SquareSize, Margin = new Thickness(10, 0, 0, 0), Cursor = Cursors.Hand };
        _hueBar.Children.Add(new Rectangle { Width = BarWidth, Height = SquareSize, Fill = rainbow, RadiusX = 4, RadiusY = 4 });
        _hueBar.Children.Add(_hueThumb);
        _hueBar.MouseLeftButtonDown += (_, e) => { _hueBar.CaptureMouse(); PickHue(e.GetPosition(_hueBar).Y); };
        _hueBar.MouseMove += (_, e) => { if (_hueBar.IsMouseCaptured) PickHue(e.GetPosition(_hueBar).Y); };
        _hueBar.MouseLeftButtonUp += (_, _) => { _hueBar.ReleaseMouseCapture(); Remember(); };

        var top = new StackPanel { Orientation = Orientation.Horizontal };
        top.Children.Add(new Border { CornerRadius = new CornerRadius(6), ClipToBounds = true, Child = _square });
        top.Children.Add(_hueBar);

        // ----- Aperçu + code -----
        _preview = new Border { Width = 36, Height = 28, CornerRadius = new CornerRadius(6), BorderBrush = new SolidColorBrush(Color.FromArgb(80, 255, 255, 255)), BorderThickness = new Thickness(1) };
        _hex = new TextBox { Width = 90, Height = 28, Margin = new Thickness(8, 0, 0, 0), VerticalContentAlignment = VerticalAlignment.Center, FontFamily = new FontFamily("Consolas") };
        _hex.TextChanged += (_, _) =>
        {
            if (_updating) return;
            if (TryParse(_hex.Text, out var c)) SetColor(c, fromText: true);
        };
        _hex.LostFocus += (_, _) => Remember();
        var middle = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 8) };
        middle.Children.Add(_preview);
        middle.Children.Add(_hex);

        // ----- Palette + récentes -----
        var palette = new WrapPanel { Width = SquareSize + BarWidth + 10 };
        foreach (var hex in Palette) palette.Children.Add(Swatch((Color)ColorConverter.ConvertFromString(hex)));
        _recent = new WrapPanel { Width = SquareSize + BarWidth + 10, Margin = new Thickness(0, 6, 0, 0) };

        var panel = new StackPanel();
        panel.Children.Add(top);
        panel.Children.Add(middle);
        panel.Children.Add(palette);
        panel.Children.Add(new TextBlock { Text = "Récentes", FontSize = 11, Opacity = 0.6, Margin = new Thickness(0, 8, 0, 0) });
        panel.Children.Add(_recent);

        Child = new Border
        {
            Background = (Brush)Application.Current.FindResource("PopupBrush"),
            BorderBrush = (Brush)Application.Current.FindResource("ControlBorderBrush"),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(12), Margin = new Thickness(6),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 18, ShadowDepth = 4, Opacity = 0.5 },
            Child = panel
        };

        RefreshRecent();
        SetColor(initial, fromText: false, notify: false);
    }

    /// <summary>Ouvre le sélecteur sous un bouton.</summary>
    public static ColorPicker Open(UIElement anchor, Color initial, Action<Color> onChange)
    {
        var picker = new ColorPicker(anchor, initial);
        picker.ColorChanged += onChange;
        picker.IsOpen = true;
        return picker;
    }

    private Border Swatch(Color color)
    {
        var b = new Border
        {
            Width = 22, Height = 22, Margin = new Thickness(0, 0, 4, 4), CornerRadius = new CornerRadius(5), Cursor = Cursors.Hand,
            Background = new SolidColorBrush(color), BorderBrush = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), BorderThickness = new Thickness(1)
        };
        b.MouseLeftButtonUp += (_, _) => { SetColor(color, fromText: false); Remember(); };
        return b;
    }

    private void RefreshRecent()
    {
        _recent.Children.Clear();
        foreach (var c in Recent) _recent.Children.Add(Swatch(c));
    }

    private void Remember()
    {
        var c = FromHsv(_h, _s, _v);
        Recent.Remove(c);
        Recent.Insert(0, c);
        if (Recent.Count > 8) Recent.RemoveAt(Recent.Count - 1);
        RefreshRecent();
    }

    private void PickSquare(Point p)
    {
        _s = Math.Clamp(p.X / SquareSize, 0, 1);
        _v = 1 - Math.Clamp(p.Y / SquareSize, 0, 1);
        Update(notify: true);
    }

    private void PickHue(double y)
    {
        _h = Math.Clamp(y / SquareSize, 0, 0.9999) * 360;
        Update(notify: true);
    }

    private void SetColor(Color c, bool fromText, bool notify = true)
    {
        (_h, _s, _v) = ToHsv(c);
        Update(notify, fromText);
    }

    private void Update(bool notify, bool fromText = false)
    {
        _updating = true;
        var color = FromHsv(_h, _s, _v);
        _hueLayer.Fill = new SolidColorBrush(FromHsv(_h, 1, 1));
        Canvas.SetLeft(_thumb, _s * SquareSize - 7);
        Canvas.SetTop(_thumb, (1 - _v) * SquareSize - 7);
        Canvas.SetLeft(_hueThumb, -3);
        Canvas.SetTop(_hueThumb, _h / 360 * SquareSize - 3);
        _preview.Background = new SolidColorBrush(color);
        if (!fromText) _hex.Text = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        _updating = false;
        if (notify) ColorChanged?.Invoke(color);
    }

    // ---------- Conversions ----------

    public static bool TryParse(string text, out Color color)
    {
        color = Colors.Black;
        text = text.Trim().TrimStart('#');
        if (text.Length != 6 || !int.TryParse(text, NumberStyles.HexNumber, null, out int v)) return false;
        color = Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
        return true;
    }

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public static Color FromHsv(double h, double s, double v)
    {
        double c = v * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - c;
        (double r, double g, double b) = (h % 360) switch
        {
            < 60 => (c, x, 0.0), < 120 => (x, c, 0.0), < 180 => (0.0, c, x),
            < 240 => (0.0, x, c), < 300 => (x, 0.0, c), _ => (c, 0.0, x)
        };
        return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    public static (double H, double S, double V) ToHsv(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        double h = d == 0 ? 0 : max == r ? 60 * ((g - b) / d % 6) : max == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
        if (h < 0) h += 360;
        return (h, max == 0 ? 0 : d / max, max);
    }
}
