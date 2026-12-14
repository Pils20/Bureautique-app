using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace BureautiqueApp;

/// <summary>
/// Graphique « en direct » de l'onglet Wi-Fi : réception et envoi (Mb/s, zones colorées)
/// et ping (ms, ligne orange avec son échelle à droite). 90 dernières secondes.
/// </summary>
public sealed class LiveChart : FrameworkElement
{
    private const int Capacity = 90;
    private readonly List<double> _down = new(), _up = new();
    private readonly List<double?> _ping = new();

    private static readonly Brush Grid = ThemeArt.Solid("#FFFFFF", 0.07);
    private static readonly Brush Label = ThemeArt.Solid("#FFFFFF", 0.45);
    private static readonly Color UpColor = ThemeArt.C("#22D3EE");
    private static readonly Color PingColor = ThemeArt.C("#FB923C");
    private static readonly Typeface Font = new("Segoe UI");

    public LiveChart()
    {
        IsHitTestVisible = false;
        MinHeight = 160;
    }

    public void Add(double downMbps, double upMbps, double? pingMs)
    {
        _down.Add(downMbps);
        _up.Add(upMbps);
        _ping.Add(pingMs);
        if (_down.Count > Capacity) { _down.RemoveAt(0); _up.RemoveAt(0); _ping.RemoveAt(0); }
        InvalidateVisual();
    }

    public void Clear()
    {
        _down.Clear(); _up.Clear(); _ping.Clear();
        InvalidateVisual();
    }

    /// <summary>Arrondit l'échelle à une valeur « jolie » (1, 2, 5, 10, 20, 50…).</summary>
    private static double Nice(double max)
    {
        if (max <= 0) return 1;
        double p = Math.Pow(10, Math.Floor(Math.Log10(max)));
        foreach (var m in new[] { 1, 2, 5, 10 }) if (m * p >= max) return m * p;
        return 10 * p;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 50 || h < 50) return;
        double left = 46, right = 46, top = 10, bottom = 22;
        var plot = new Rect(left, top, w - left - right, h - top - bottom);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        double maxRate = Nice(Math.Max(1, Math.Max(_down.DefaultIfEmpty(0).Max(), _up.DefaultIfEmpty(0).Max()) * 1.15));
        double maxPing = Nice(Math.Max(20, _ping.Where(p => p.HasValue).Select(p => p!.Value).DefaultIfEmpty(0).Max() * 1.2));

        // Grille + échelles.
        var pen = new Pen(Grid, 1);
        for (int i = 0; i <= 4; i++)
        {
            double y = plot.Bottom - plot.Height * i / 4;
            dc.DrawLine(pen, new Point(plot.Left, y), new Point(plot.Right, y));
            Text(dc, FormatRate(maxRate * i / 4), new Point(plot.Left - 6, y), Label, 10, dpi, alignRight: true);
            Text(dc, $"{maxPing * i / 4:0} ms", new Point(plot.Right + 6, y), new SolidColorBrush(Color.FromArgb(160, PingColor.R, PingColor.G, PingColor.B)), 10, dpi);
        }
        Text(dc, "il y a 90 s", new Point(plot.Left, plot.Bottom + 12), Label, 10, dpi);
        Text(dc, "maintenant", new Point(plot.Right, plot.Bottom + 12), Label, 10, dpi, alignRight: true);
        if (_down.Count < 2) return;

        var accent = (Application.Current.TryFindResource("AccentBrush") as SolidColorBrush)?.Color ?? Colors.MediumPurple;
        Point At(int i, double value, double max) =>
            new(plot.Right - (_down.Count - 1 - i) * plot.Width / (Capacity - 1), plot.Bottom - Math.Min(1, value / max) * plot.Height);

        dc.PushClip(new RectangleGeometry(plot));
        Area(dc, _down.Select((v, i) => At(i, v, maxRate)).ToList(), plot.Bottom, accent);
        Area(dc, _up.Select((v, i) => At(i, v, maxRate)).ToList(), plot.Bottom, UpColor);

        // Ping : ligne (coupée là où un ping a été perdu) + points rouges pour les pertes.
        var pingPen = new Pen(new SolidColorBrush(PingColor), 1.8) { LineJoin = PenLineJoin.Round };
        var segment = new List<Point>();
        for (int i = 0; i < _ping.Count; i++)
        {
            if (_ping[i] is { } ms) segment.Add(At(i, ms, maxPing));
            else
            {
                Line(dc, segment, pingPen);
                segment.Clear();
                var p = At(i, maxPing, maxPing);
                dc.DrawEllipse(Brushes.IndianRed, null, new Point(p.X, plot.Top + 4), 3, 3);
            }
        }
        Line(dc, segment, pingPen);
        dc.Pop();

        // Valeurs actuelles en haut à gauche.
        double y0 = plot.Top + 4;
        Text(dc, $"↓ {FormatRate(_down[^1])}", new Point(plot.Left + 8, y0 + 6), new SolidColorBrush(accent), 13, dpi, bold: true);
        Text(dc, $"↑ {FormatRate(_up[^1])}", new Point(plot.Left + 100, y0 + 6), new SolidColorBrush(UpColor), 13, dpi, bold: true);
        if (_ping[^1] is { } last)
            Text(dc, $"ping {last:0} ms", new Point(plot.Left + 192, y0 + 6), new SolidColorBrush(PingColor), 13, dpi, bold: true);
    }

    public static string FormatRate(double mbps) => mbps >= 100 ? $"{mbps:0} Mb/s"
        : mbps >= 10 ? mbps.ToString("0.0", CultureInfo.GetCultureInfo("fr-FR")) + " Mb/s"
        : mbps >= 1 ? mbps.ToString("0.0", CultureInfo.GetCultureInfo("fr-FR")) + " Mb/s"
        : $"{mbps * 1000:0} kb/s";

    /// <summary>Courbe lissée (Catmull-Rom) avec un dégradé en dessous.</summary>
    private static void Area(DrawingContext dc, List<Point> points, double bottom, Color color)
    {
        var line = Smooth(points, close: false);
        var area = Smooth(points, close: true, bottom);
        var fill = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        fill.GradientStops.Add(new GradientStop(Color.FromArgb(110, color.R, color.G, color.B), 0));
        fill.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1));
        dc.DrawGeometry(fill, null, area);
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(color), 2) { LineJoin = PenLineJoin.Round }, line);
    }

    private static void Line(DrawingContext dc, List<Point> points, Pen pen)
    {
        if (points.Count < 2) return;
        dc.DrawGeometry(null, pen, Smooth(points, close: false));
    }

    private static StreamGeometry Smooth(List<Point> p, bool close, double bottom = 0)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            if (close)
            {
                ctx.BeginFigure(new Point(p[0].X, bottom), true, true);
                ctx.LineTo(p[0], false, false);
            }
            else ctx.BeginFigure(p[0], false, false);
            for (int i = 0; i < p.Count - 1; i++)
            {
                var p0 = p[Math.Max(0, i - 1)];
                var p1 = p[i];
                var p2 = p[i + 1];
                var p3 = p[Math.Min(p.Count - 1, i + 2)];
                var c1 = new Point(p1.X + (p2.X - p0.X) / 6, p1.Y + (p2.Y - p0.Y) / 6);
                var c2 = new Point(p2.X - (p3.X - p1.X) / 6, p2.Y - (p3.Y - p1.Y) / 6);
                ctx.BezierTo(c1, c2, p2, true, true);
            }
            if (close) ctx.LineTo(new Point(p[^1].X, bottom), false, false);
        }
        g.Freeze();
        return g;
    }

    private static void Text(DrawingContext dc, string text, Point at, Brush brush, double size, double dpi, bool alignRight = false, bool bold = false)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(Font.FontFamily, FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, brush, dpi);
        dc.DrawText(ft, new Point(alignRight ? at.X - ft.Width : at.X, at.Y - ft.Height / 2));
    }
}
