using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace BureautiqueApp;

/// <summary>
/// La journée choisie heure par heure : symbole du temps, courbe des températures,
/// barres de risque de pluie et vent. L'heure actuelle est surlignée.
/// </summary>
public sealed class WeatherChart : FrameworkElement
{
    private IReadOnlyList<WeatherHour> _hours = Array.Empty<WeatherHour>();
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    public WeatherChart()
    {
        Height = 250;
        IsHitTestVisible = false;
    }

    public void Set(IReadOnlyList<WeatherHour> hours)
    {
        _hours = hours;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_hours.Count == 0 || ActualWidth < 100) return;
        double w = ActualWidth, h = ActualHeight;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        int n = _hours.Count;
        double col = w / n;
        double X(int i) => col * (i + 0.5);

        // Zones verticales.
        double iconY = 34, curveTop = 74, curveBottom = 150, rainTop = 170, rainBottom = 214, windY = 232;

        // Heure actuelle.
        var now = DateTime.Now;
        int current = _hours.ToList().FindIndex(x => x.Time.Date == now.Date && x.Time.Hour == now.Hour);
        var accent = (Application.Current.TryFindResource("AccentBrush") as SolidColorBrush)?.Color ?? Colors.MediumPurple;
        if (current >= 0)
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(40, accent.R, accent.G, accent.B)), null, new Rect(current * col + 1, 0, col - 2, h), 6, 6);

        // Nuit : fond un peu plus sombre.
        for (int i = 0; i < n; i++)
            if (!_hours[i].IsDay) dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(22, 0, 0, 30)), null, new Rect(i * col, 0, col, h));

        var subtle = new SolidColorBrush(Color.FromArgb(150, 255, 255, 255));
        int every = col < 26 ? 2 : 1; // si c'est serré, une étiquette sur deux

        for (int i = 0; i < n; i++)
        {
            var hour = _hours[i];
            if (i % every == 0)
            {
                Text(dc, i == current ? "Maint." : $"{hour.Time.Hour}h", new Point(X(i), 10), i == current ? new SolidColorBrush(accent) : subtle, 10.5, dpi, i == current);
                var (glyph, color, _) = WeatherService.Describe(hour.Code, hour.IsDay);
                Text(dc, glyph, new Point(X(i), iconY), new SolidColorBrush(ThemeArt.C(color)), Math.Min(20, col * 0.75), dpi, false, "Segoe UI Symbol");
            }
        }

        // ----- Courbe des températures -----
        double max = _hours.Max(x => x.Temp), min = _hours.Min(x => x.Temp);
        if (max - min < 4) { max += 2; min -= 2; }
        double Y(double t) => curveBottom - (t - min) / (max - min) * (curveBottom - curveTop);
        var points = _hours.Select((x, i) => new Point(X(i), Y(x.Temp))).ToList();

        var curve = new StreamGeometry();
        var area = new StreamGeometry();
        using (var c = curve.Open())
        using (var a = area.Open())
        {
            c.BeginFigure(points[0], false, false);
            a.BeginFigure(new Point(points[0].X, curveBottom + 8), true, true);
            a.LineTo(points[0], false, false);
            for (int i = 0; i < points.Count - 1; i++)
            {
                var p0 = points[Math.Max(0, i - 1)];
                var p1 = points[i];
                var p2 = points[i + 1];
                var p3 = points[Math.Min(points.Count - 1, i + 2)];
                var c1 = new Point(p1.X + (p2.X - p0.X) / 6, p1.Y + (p2.Y - p0.Y) / 6);
                var c2 = new Point(p2.X - (p3.X - p1.X) / 6, p2.Y - (p3.Y - p1.Y) / 6);
                c.BezierTo(c1, c2, p2, true, true);
                a.BezierTo(c1, c2, p2, false, true);
            }
            a.LineTo(new Point(points[^1].X, curveBottom + 8), false, false);
        }
        curve.Freeze();
        area.Freeze();
        var warm = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        warm.GradientStops.Add(new GradientStop(Color.FromArgb(90, 0xFB, 0x92, 0x3C), 0));
        warm.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0xFB, 0x92, 0x3C), 1));
        dc.DrawGeometry(warm, null, area);
        var line = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1), MappingMode = BrushMappingMode.Absolute };
        line.StartPoint = new Point(0, curveTop);
        line.EndPoint = new Point(0, curveBottom);
        line.GradientStops.Add(new GradientStop(Color.FromRgb(0xF9, 0x73, 0x16), 0));
        line.GradientStops.Add(new GradientStop(Color.FromRgb(0xFA, 0xCC, 0x15), 0.5));
        line.GradientStops.Add(new GradientStop(Color.FromRgb(0x38, 0xBD, 0xF8), 1));
        dc.DrawGeometry(null, new Pen(line, 2.4) { LineJoin = PenLineJoin.Round }, curve);
        for (int i = 0; i < n; i++)
        {
            if (i % every != 0) continue;
            dc.DrawEllipse(Brushes.White, null, points[i], 2.6, 2.6);
            Text(dc, $"{Math.Round(_hours[i].Temp)}°", new Point(points[i].X, points[i].Y - 12), Brushes.White, 11.5, dpi, true);
        }

        // ----- Pluie -----
        var rainBrush = new LinearGradientBrush(Color.FromRgb(0x38, 0xBD, 0xF8), Color.FromRgb(0x1D, 0x4E, 0xD8), 90);
        dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)), 1), new Point(0, rainBottom), new Point(w, rainBottom));
        for (int i = 0; i < n; i++)
        {
            int chance = _hours[i].RainChance;
            if (chance <= 0) continue;
            double bar = (rainBottom - rainTop) * chance / 100.0;
            dc.DrawRoundedRectangle(rainBrush, null, new Rect(X(i) - col * 0.28, rainBottom - bar, col * 0.56, bar), 2, 2);
            if (i % every == 0 && chance >= 10)
                Text(dc, $"{chance}%", new Point(X(i), rainBottom - bar - 7), new SolidColorBrush(Color.FromRgb(0x7D, 0xD3, 0xFC)), 9.5, dpi);
        }

        // ----- Vent -----
        for (int i = 0; i < n; i++)
        {
            if (i % every != 0) continue;
            double wind = _hours[i].Wind;
            var color = wind >= 50 ? Color.FromRgb(0xF8, 0x71, 0x71) : wind >= 30 ? Color.FromRgb(0xFB, 0xBF, 0x24) : Color.FromArgb(150, 255, 255, 255);
            Text(dc, $"{Math.Round(wind)}", new Point(X(i), windY), new SolidColorBrush(color), 10, dpi);
        }
    }

    private static void Text(DrawingContext dc, string text, Point center, Brush brush, double size, double dpi, bool bold = false, string font = "Segoe UI")
    {
        var ft = new FormattedText(text, Fr, FlowDirection.LeftToRight,
            new Typeface(new FontFamily(font), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, brush, dpi);
        dc.DrawText(ft, new Point(center.X - ft.Width / 2, center.Y - ft.Height / 2));
    }
}
