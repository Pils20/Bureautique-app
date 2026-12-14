using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace BureautiqueApp;

/// <summary>
/// Les réseaux Wi-Fi autour de toi, par canal (comme les applis « Wi-Fi Analyzer ») :
/// chaque réseau est une « cloche » dont la hauteur = la force du signal. Le tien est en couleur.
/// Plus il y a de cloches qui se chevauchent sur ton canal, plus ton Wi-Fi est gêné.
/// </summary>
public sealed class ChannelChart : FrameworkElement
{
    private IReadOnlyList<WifiNeighbor> _networks = Array.Empty<WifiNeighbor>();
    private string? _ownBssid;
    private string _band = "2,4 GHz";
    private int? _recommended;

    public ChannelChart()
    {
        IsHitTestVisible = false;
        MinHeight = 170;
    }

    public void Set(IReadOnlyList<WifiNeighbor> networks, string band, string? ownBssid, int? recommended)
    {
        _networks = networks;
        _band = band;
        _ownBssid = ownBssid;
        _recommended = recommended;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 80) return;
        var plot = new Rect(34, 8, w - 44, h - 30);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var label = ThemeArt.Solid("#FFFFFF", 0.5);
        var grid = new Pen(ThemeArt.Solid("#FFFFFF", 0.07), 1);

        var networks = _networks.Where(n => n.Band == _band).ToList();
        int[] channels = _band == "2,4 GHz"
            ? Enumerable.Range(1, 13).ToArray()
            : networks.Select(n => n.Channel).Append(_recommended ?? 0).Where(c => c > 0).Distinct().OrderBy(c => c).ToArray();
        if (channels.Length == 0)
        {
            Text(dc, $"Aucun réseau {_band} capté", new Point(plot.Left + plot.Width / 2, plot.Top + plot.Height / 2), label, 12, dpi, center: true);
            return;
        }

        // Axe vertical : -95 dBm (rien) → -30 dBm (très fort).
        double Y(double dbm) => plot.Bottom - Math.Clamp((dbm + 95) / 65.0, 0, 1) * plot.Height;
        foreach (var dbm in new[] { -90, -70, -50, -30 })
        {
            dc.DrawLine(grid, new Point(plot.Left, Y(dbm)), new Point(plot.Right, Y(dbm)));
            Text(dc, $"{dbm}", new Point(plot.Left - 6, Y(dbm)), label, 9.5, dpi, right: true);
        }

        double X(double channel)
        {
            if (_band == "2,4 GHz") return plot.Left + (channel - 1 + 0.5) * plot.Width / 13;
            int index = Array.IndexOf(channels, (int)channel);
            return plot.Left + (index + 0.5) * plot.Width / channels.Length;
        }

        foreach (int c in channels)
            Text(dc, c.ToString(), new Point(X(c), plot.Bottom + 11), c == _recommended ? ThemeArt.Solid("#4ADE80") : label, 10.5, dpi, center: true);

        // Canal conseillé : bande verte.
        if (_recommended is { } rec && channels.Contains(rec))
        {
            double half = _band == "2,4 GHz" ? plot.Width / 13 * 0.5 : plot.Width / channels.Length * 0.45;
            dc.DrawRectangle(ThemeArt.Solid("#22C55E", 0.08), null, new Rect(X(rec) - half, plot.Top, half * 2, plot.Height));
        }

        var accent = (Application.Current.TryFindResource("AccentBrush") as SolidColorBrush)?.Color ?? Colors.MediumPurple;
        int colorIndex = 0;
        var palette = new[] { "#94A3B8", "#64748B", "#A1A1AA", "#78716C", "#9CA3AF" };
        foreach (var n in networks.OrderBy(n => n.Bssid == _ownBssid)) // le tien dessiné en dernier (devant)
        {
            bool own = n.Bssid == _ownBssid;
            var color = own ? accent : ThemeArt.C(palette[colorIndex++ % palette.Length]);
            double cx = X(n.Channel);
            double halfWidth = _band == "2,4 GHz" ? plot.Width / 13 * 2 : plot.Width / channels.Length * 0.42;
            double top = Y(n.RssiDbm);

            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(cx - halfWidth, plot.Bottom), true, false);
                ctx.BezierTo(new Point(cx - halfWidth * 0.55, plot.Bottom), new Point(cx - halfWidth * 0.6, top), new Point(cx, top), true, true);
                ctx.BezierTo(new Point(cx + halfWidth * 0.6, top), new Point(cx + halfWidth * 0.55, plot.Bottom), new Point(cx + halfWidth, plot.Bottom), true, true);
            }
            g.Freeze();
            var fill = new SolidColorBrush(Color.FromArgb(own ? (byte)70 : (byte)22, color.R, color.G, color.B));
            dc.DrawGeometry(fill, new Pen(new SolidColorBrush(Color.FromArgb(own ? (byte)255 : (byte)140, color.R, color.G, color.B)), own ? 2.2 : 1.2), g);
            if (own || n.RssiDbm > -70)
                Text(dc, n.Ssid.Length > 18 ? n.Ssid[..17] + "…" : n.Ssid, new Point(cx, top - 8),
                     own ? new SolidColorBrush(accent) : label, own ? 11.5 : 9.5, dpi, center: true, bold: own);
        }
    }

    private static void Text(DrawingContext dc, string text, Point at, Brush brush, double size, double dpi,
                             bool center = false, bool right = false, bool bold = false)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
            size, brush, dpi);
        double x = center ? at.X - ft.Width / 2 : right ? at.X - ft.Width : at.X;
        dc.DrawText(ft, new Point(x, at.Y - ft.Height / 2));
    }
}
