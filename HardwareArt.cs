using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace BureautiqueApp;

/// <summary>
/// Affiche une illustration de composant (HardwareDrawings) à la bonne taille.
/// La couleur d'accent suit les Paramètres en direct.
/// </summary>
public sealed class HardwareArt : FrameworkElement, IPainter
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(string), typeof(HardwareArt), new FrameworkPropertyMetadata("gpu", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(
        nameof(Accent), typeof(Brush), typeof(HardwareArt), new FrameworkPropertyMetadata(Brushes.MediumPurple, FrameworkPropertyMetadataOptions.AffectsRender));

    public string Kind
    {
        get => (string)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public Brush Accent
    {
        get => (Brush)GetValue(AccentProperty);
        set => SetValue(AccentProperty, value);
    }

    private DrawingContext? _dc;

    public HardwareArt()
    {
        SetResourceReference(AccentProperty, "AccentBrush"); // suit la couleur d'accent
        IsHitTestVisible = false;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double scale = Math.Min(ActualWidth / HardwareDrawings.Width, ActualHeight / HardwareDrawings.Height);
        if (scale <= 0) return;
        double ox = (ActualWidth - HardwareDrawings.Width * scale) / 2;
        double oy = (ActualHeight - HardwareDrawings.Height * scale) / 2;

        string accent = Accent is SolidColorBrush b ? $"#{b.Color.R:X2}{b.Color.G:X2}{b.Color.B:X2}" : "#8B5CF6";
        _dc = dc;
        dc.PushTransform(new TranslateTransform(ox, oy));
        dc.PushTransform(new ScaleTransform(scale, scale));
        HardwareDrawings.Draw(Kind, this, accent);
        dc.Pop();
        dc.Pop();
        _dc = null;
    }

    // =====================================================================
    //  IPainter (dessin WPF)
    // =====================================================================

    public void Rect(double x, double y, double w, double h, double r, Paint? fill, string? stroke = null, double strokeWidth = 0) =>
        _dc?.DrawRoundedRectangle(BrushOf(fill), PenOf(stroke, strokeWidth), new Rect(x, y, w, h), r, r);

    public void Ellipse(double cx, double cy, double rx, double ry, Paint? fill, string? stroke = null, double strokeWidth = 0) =>
        _dc?.DrawEllipse(BrushOf(fill), PenOf(stroke, strokeWidth), new Point(cx, cy), rx, ry);

    public void Polygon((double X, double Y)[] points, Paint fill)
    {
        if (_dc == null || points.Length < 3) return;
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(points[0].X, points[0].Y), true, true);
            for (int i = 1; i < points.Length; i++) ctx.LineTo(new Point(points[i].X, points[i].Y), false, false);
        }
        geometry.Freeze();
        _dc.DrawGeometry(BrushOf(fill), null, geometry);
    }

    public void Text(string text, double cx, double cy, double size, string color, bool bold = false)
    {
        if (_dc == null) return;
        var formatted = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal),
            size, new SolidColorBrush(ParseColor(color)), VisualTreeHelper.GetDpi(this).PixelsPerDip);
        _dc.DrawText(formatted, new Point(cx - formatted.Width / 2, cy - formatted.Height / 2));
    }

    public void PushRotate(double degrees, double cx, double cy) => _dc?.PushTransform(new RotateTransform(degrees, cx, cy));

    public void Pop() => _dc?.Pop();

    private static Brush? BrushOf(Paint? paint)
    {
        if (paint == null) return null;
        var c1 = ParseColor(paint.C1);
        if (paint.C2 == null) return new SolidColorBrush(c1);
        var c2 = ParseColor(paint.C2);
        return paint.Radial ? new RadialGradientBrush(c1, c2) : new LinearGradientBrush(c1, c2, 90);
    }

    private static Pen? PenOf(string? color, double width) =>
        color == null || width <= 0 ? null : new Pen(new SolidColorBrush(ParseColor(color)), width);

    /// <summary>« #RRGGBB » ou « #RRGGBBAA » (transparence à la fin, comme en SVG).</summary>
    private static Color ParseColor(string hex)
    {
        string h = hex.TrimStart('#');
        byte Part(int i) => byte.Parse(h.Substring(i, 2), NumberStyles.HexNumber);
        return h.Length == 8 ? Color.FromArgb(Part(6), Part(0), Part(2), Part(4)) : Color.FromRgb(Part(0), Part(2), Part(4));
    }
}
