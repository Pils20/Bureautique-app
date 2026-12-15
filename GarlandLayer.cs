using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace BureautiqueApp;

/// <summary>
/// Les décorations accrochées en haut de la fenêtre : guirlande de Noël lumineuse, lampions d'Halloween
/// avec toiles d'araignée, fleurs, fanions, feuilles, stalactites de glace.
/// La partie fixe est dessinée une seule fois ; seules les ampoules clignotent (2 à 3 fois par seconde).
/// </summary>
public sealed class GarlandLayer : FrameworkElement
{
    private string _kind = "none";
    private bool _animate = true;
    // 30 images/s : les ampoules s'allument et s'éteignent en fondu (avant : tout-ou-rien toutes les 0,42 s, ça saccadait).
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private double Seconds => _clock.Elapsed.TotalSeconds;
    private DrawingGroup? _static;
    private Size _staticSize;
    private readonly List<(Point Pos, Color Color, int Group)> _bulbs = new();
    private Point _spiderAnchor;
    private Point _cursor;

    /// <summary>Espace laissé libre à droite pour les boutons réduire / fermer.</summary>
    public double RightMargin { get; set; } = 120;

    public GarlandLayer()
    {
        IsHitTestVisible = false;
        _timer.Tick += (_, _) => InvalidateVisual();
        IsVisibleChanged += (_, _) => UpdateTimer();
        Unloaded += (_, _) => _timer.Stop();
        Loaded += (_, _) => UpdateTimer();
    }

    public void Configure(string kind, bool animate)
    {
        _kind = kind;
        _animate = animate;
        _static = null;
        UpdateTimer();
        InvalidateVisual();
    }

    private void UpdateTimer()
    {
        bool blinking = _animate && IsVisible && IsLoaded && _kind is "christmas" or "halloween" or "terminal";
        if (blinking && !_timer.IsEnabled) _timer.Start();
        else if (!blinking) _timer.Stop();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_kind == "none" || ActualWidth < 50) return;
        var size = new Size(ActualWidth, ActualHeight);
        if (_static == null || _staticSize != size)
        {
            _staticSize = size;
            _static = BuildStatic(Math.Max(100, size.Width - RightMargin), size.Width);
        }
        dc.DrawDrawing(_static);

        // Ampoules (allumées / tamisées en alternance).
        double t = Seconds;
        foreach (var (pos, color, group) in _bulbs)
        {
            // Chaque groupe d'ampoules a sa propre vague de lumière (décalée d'un tiers de tour).
            double light = _animate ? 0.5 + 0.5 * Math.Sin(t * 2.4 - group * 2.094) : 1;
            DrawBulb(dc, pos, color, 0.3 + 0.7 * light);
        }

        // Terminal : curseur qui clignote après l'invite de commande (un vrai curseur clignote en tout-ou-rien).
        if (_kind == "terminal" && (!_animate || (int)(t * 2.4) % 2 == 0))
            dc.DrawRectangle(ThemeArt.Solid("#4ADE80"), null, new Rect(_cursor.X, _cursor.Y, 8, 14));

        // Petite araignée qui se balance (Halloween).
        if (_kind == "halloween")
        {
            double len = 46 + Math.Sin(t * 1.2) * 6;   // se balance en douceur
            var body = new Point(_spiderAnchor.X, _spiderAnchor.Y + len);
            dc.DrawLine(Pen("#FFFFFF", 0.6, 0.5), _spiderAnchor, body);
            var legs = Pen("#0A0A0A", 1.2);
            for (int i = -1; i <= 1; i += 2)
                for (int k = 0; k < 4; k++)
                {
                    double y = body.Y - 2 + k * 2;
                    dc.DrawLine(legs, new Point(body.X, y), new Point(body.X + i * 7, y - 3 + k * 2.2));
                    dc.DrawLine(legs, new Point(body.X + i * 7, y - 3 + k * 2.2), new Point(body.X + i * 9, y + 1 + k * 2));
                }
            dc.DrawEllipse(ThemeArt.Solid("#111111"), null, body, 4.2, 5);
            dc.DrawEllipse(ThemeArt.Solid("#111111"), null, new Point(body.X, body.Y - 5.5), 2.8, 2.6);
            dc.DrawEllipse(ThemeArt.Solid("#F97316"), null, new Point(body.X - 1, body.Y - 6), 0.7, 0.7);
            dc.DrawEllipse(ThemeArt.Solid("#F97316"), null, new Point(body.X + 1, body.Y - 6), 0.7, 0.7);
        }
    }

    private static Pen Pen(string hex, double width, double opacity = 1)
    {
        var p = new Pen(ThemeArt.Solid(hex, opacity), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        p.Freeze();
        return p;
    }

    private static readonly Dictionary<Color, Brush> GlowCache = new();
    private static readonly Dictionary<(Color, int), Brush> BulbCache = new();

    /// <summary>Couleur de l'ampoule selon sa luminosité (20 niveaux gardés en mémoire : rien de neuf à créer à chaque image).</summary>
    private static Brush BulbBrush(Color color, double light)
    {
        int level = (int)Math.Round(Math.Clamp(light, 0, 1) * 20);
        if (BulbCache.TryGetValue((color, level), out var brush)) return brush;
        double k = 0.45 + 0.55 * (level / 20.0);
        var b = new SolidColorBrush(Color.FromRgb((byte)(color.R * k), (byte)(color.G * k), (byte)(color.B * k)));
        b.Freeze();
        BulbCache[(color, level)] = b;
        return b;
    }

    private static void DrawBulb(DrawingContext dc, Point p, Color color, double light)
    {
        bool on = light > 0.55;
        if (light > 0.35)
        {
            if (!GlowCache.TryGetValue(color, out var glow))
            {
                var g = new RadialGradientBrush();
                g.GradientStops.Add(new GradientStop(Color.FromArgb(150, color.R, color.G, color.B), 0));
                g.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1));
                g.Freeze();
                GlowCache[color] = glow = g;
            }
            dc.PushOpacity(Math.Clamp((light - 0.35) / 0.65, 0, 1));
            dc.DrawEllipse(glow, null, new Point(p.X, p.Y + 4), 14, 14);
            dc.Pop();
        }
        // culot + ampoule en goutte
        dc.DrawRectangle(ThemeArt.Solid("#3F3F46"), null, new Rect(p.X - 2.2, p.Y - 3, 4.4, 4));
        var bulb = BulbBrush(color, light);
        dc.DrawEllipse(bulb, null, new Point(p.X, p.Y + 5), 3.6, 5.2);
        if (on) dc.DrawEllipse(ThemeArt.Solid("#FFFFFF", 0.7), null, new Point(p.X - 1.1, p.Y + 3.4), 1, 1.6);
    }

    // =====================================================================
    //  Partie fixe
    // =====================================================================

    /// <summary>Une guirlande qui pend entre des points d'accroche (courbes de Bézier).</summary>
    private static List<Point> Swag(double width, double top, double sag, double spacing, out List<Point> anchors)
    {
        anchors = new List<Point>();
        var points = new List<Point>();
        int segments = Math.Max(1, (int)Math.Round(width / spacing));
        double seg = width / segments;
        for (int s = 0; s < segments; s++)
        {
            double x0 = s * seg;
            anchors.Add(new Point(x0, top));
            for (int k = 0; k < 24; k++)
            {
                double t = k / 24.0;
                // Bézier quadratique : départ (x0, top), contrôle au milieu plus bas, arrivée (x0 + seg, top)
                double x = x0 + seg * t;
                double y = top + 2 * t * (1 - t) * sag * 2;
                points.Add(new Point(x, y));
            }
        }
        points.Add(new Point(width, top));
        anchors.Add(new Point(width, top));
        return points;
    }

    private static StreamGeometry Polyline(List<Point> points)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(points[0], false, false);
            for (int i = 1; i < points.Count; i++) ctx.LineTo(points[i], true, true);
        }
        g.Freeze();
        return g;
    }

    /// <summary>Points espacés régulièrement le long de la guirlande.</summary>
    private static IEnumerable<(Point P, double Angle)> Along(List<Point> points, double every, double offset = 0)
    {
        double next = offset, walked = 0;
        for (int i = 1; i < points.Count; i++)
        {
            var a = points[i - 1];
            var b = points[i];
            double len = (b - a).Length;
            while (walked + len >= next)
            {
                double t = (next - walked) / Math.Max(0.001, len);
                yield return (a + (b - a) * t, Math.Atan2(b.Y - a.Y, b.X - a.X) * 180 / Math.PI);
                next += every;
            }
            walked += len;
        }
    }

    // ----- Thèmes « univers » -----

    /// <summary>Atelier : ruban de feutre cousu qui pend, avec des boutons de couture.</summary>
    private static void Stitch(DrawingContext dc, double width, Random random)
    {
        var swag = Swag(width, 0, 12, 240, out var anchors);
        var line = Polyline(swag);
        dc.DrawGeometry(null, Pen("#000000", 16, 0.25), line);
        dc.DrawGeometry(null, Pen("#B45309", 14), line);
        dc.DrawGeometry(null, Pen("#D97706", 9), line);
        var stitches = new Pen(ThemeArt.Solid("#FEF3C7"), 1.6) { DashStyle = new DashStyle(new[] { 2.5, 2.0 }, 0), DashCap = PenLineCap.Flat };
        stitches.Freeze();
        dc.DrawGeometry(null, stitches, line);
        string[] colors = { "#1E3A8A", "#B91C1C", "#15803D", "#7C3AED", "#F5EBC8" };
        int i = 0;
        foreach (var (p, _) in Along(swag, 58, 29))
        {
            var c = new Point(p.X, p.Y + 1);
            string color = colors[i++ % colors.Length];
            dc.DrawEllipse(ThemeArt.Solid("#000000", 0.3), null, new Point(c.X + 1, c.Y + 2), 7, 7);
            dc.DrawEllipse(ThemeArt.Solid(color), Pen("#000000", 0.8, 0.4), c, 7, 7);
            foreach (var (dx, dy) in new[] { (-2.0, -2.0), (2.0, -2.0), (-2.0, 2.0), (2.0, 2.0) })
                dc.DrawEllipse(ThemeArt.Solid("#000000", 0.55), null, new Point(c.X + dx, c.Y + dy), 1, 1);
            dc.DrawLine(Pen("#FEF3C7", 1), new Point(c.X - 2, c.Y - 2), new Point(c.X + 2, c.Y + 2));
            dc.DrawLine(Pen("#FEF3C7", 1), new Point(c.X + 2, c.Y - 2), new Point(c.X - 2, c.Y + 2));
        }
        // Épingles aux points d'accroche.
        foreach (var a in anchors)
        {
            dc.DrawLine(Pen("#CBD5E1", 1.2), new Point(a.X, a.Y), new Point(a.X + 5, a.Y + 12));
            dc.DrawEllipse(ThemeArt.Solid("#EF4444"), null, new Point(a.X, a.Y + 2), 3.4, 3.4);
        }
    }

    /// <summary>ISART : barre de vie en pixels (cœurs + jauge) le long du haut.</summary>
    private static void PixelBar(DrawingContext dc, double width)
    {
        const double s = 3; // taille d'un pixel
        string[] heart =
        {
            ".XX.XX.",
            "XXXXXXX",
            "XXXXXXX",
            ".XXXXX.",
            "..XXX..",
            "...X...",
        };
        double x = 14;
        for (int h = 0; h < 3; h++)
        {
            for (int row = 0; row < heart.Length; row++)
                for (int col = 0; col < heart[row].Length; col++)
                    if (heart[row][col] == 'X')
                        dc.DrawRectangle(ThemeArt.Solid(h < 2 ? "#F472B6" : "#475569"), null, new Rect(x + col * s, 10 + row * s, s, s));
            x += 26;
        }
        // Jauge segmentée.
        double gx = x + 10, gw = Math.Min(260, width - gx - 20);
        if (gw > 60)
        {
            dc.DrawRectangle(ThemeArt.Solid("#0F172A", 0.8), Pen("#22D3EE", 1.5), new Rect(gx, 12, gw, 14));
            int segments = (int)(gw / 12);
            for (int k = 0; k < segments * 0.7; k++)
                dc.DrawRectangle(ThemeArt.Solid(k % 2 == 0 ? "#22D3EE" : "#67E8F9"), null, new Rect(gx + 3 + k * 12, 15, 9, 8));
        }
        // Ligne de pixels sur toute la largeur.
        string[] colors = { "#22D3EE", "#A78BFA", "#F472B6", "#FACC15" };
        for (double px = 0, k = 0; px < width; px += 8, k++)
            dc.DrawRectangle(ThemeArt.Solid(colors[(int)k % colors.Length], 0.55), null, new Rect(px, 0, 6, 4));
    }

    /// <summary>Terminal : invite de commande en haut de la fenêtre (le curseur clignote).</summary>
    private void TerminalBar(DrawingContext dc, double width)
    {
        dc.DrawRectangle(ThemeArt.Solid("#020803", 0.75), null, new Rect(0, 0, width, 30));
        dc.DrawLine(Pen("#22C55E", 1, 0.6), new Point(0, 30), new Point(width, 30));
        var text = new FormattedText("root@blopb:~$ ./launcher --mode=focus", System.Globalization.CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, new Typeface("Cascadia Mono, Consolas"), 13, ThemeArt.Solid("#4ADE80"), VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(text, new Point(14, 7));
        _cursor = new Point(14 + text.WidthIncludingTrailingWhitespace + 6, 8);
        var status = new FormattedText("[ OK ] connexion chiffrée", System.Globalization.CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, new Typeface("Cascadia Mono, Consolas"), 11, ThemeArt.Solid("#86EFAC", 0.7), VisualTreeHelper.GetDpi(this).PixelsPerDip);
        if (width - status.Width - 16 > _cursor.X + 40) dc.DrawText(status, new Point(width - status.Width - 16, 9));
    }

    private DrawingGroup BuildStatic(double width, double fullWidth)
    {
        _bulbs.Clear();
        var random = new Random(42);
        var group = new DrawingGroup();
        using (var dc = group.Open())
        {
            switch (_kind)
            {
                case "christmas": Christmas(dc, width, random); break;
                case "halloween": Halloween(dc, width, fullWidth, random); break;
                case "flowers": Flowers(dc, width, random); break;
                case "bunting": Bunting(dc, width); break;
                case "leaves": Leaves(dc, width, random); break;
                case "icicles": Icicles(dc, width, random); break;
                case "stitch": Stitch(dc, width, random); break;
                case "pixels": PixelBar(dc, width); break;
                case "terminal": TerminalBar(dc, width); break;
            }
        }
        group.Freeze();
        return group;
    }

    private void Christmas(DrawingContext dc, double width, Random random)
    {
        var swag = Swag(width, 2, 15, 190, out var anchors);
        var line = Polyline(swag);
        // Branche de sapin : un gros trait vert + des aiguilles.
        dc.DrawGeometry(null, Pen("#0F3D22", 13), line);
        var needles = new[] { Pen("#166534", 1.6), Pen("#15803D", 1.6), Pen("#14532D", 1.6), Pen("#1F7A45", 1.4) };
        foreach (var (p, _) in Along(swag, 2.6))
        {
            for (int k = 0; k < 2; k++)
            {
                double angle = random.NextDouble() * Math.PI * 2;
                double len = 5 + random.NextDouble() * 5;
                dc.DrawLine(needles[random.Next(needles.Length)], p, new Point(p.X + Math.Cos(angle) * len, p.Y + Math.Sin(angle) * len));
            }
        }
        // Petites boules dorées / rouges posées dans la branche.
        foreach (var (p, _) in Along(swag, 23, 11))
        {
            var color = random.Next(3) == 0 ? "#FACC15" : "#DC2626";
            dc.DrawEllipse(ThemeArt.Solid(color), null, new Point(p.X + random.Next(-4, 5), p.Y + random.Next(-3, 4)), 2.6, 2.6);
        }
        // Ampoules accrochées en dessous.
        var colors = new[] { "#EF4444", "#22C55E", "#FACC15", "#3B82F6", "#F8FAFC" };
        int i = 0;
        foreach (var (p, _) in Along(swag, 36, 18))
        {
            _bulbs.Add((new Point(p.X, p.Y + 6), ThemeArt.C(colors[i % colors.Length]), i % 3));
            i++;
        }
        // Nœuds rouges aux points d'accroche.
        foreach (var a in anchors) Bow(dc, new Point(a.X, a.Y + 4));
    }

    private static void Bow(DrawingContext dc, Point c)
    {
        var red = new LinearGradientBrush(ThemeArt.C("#EF4444"), ThemeArt.C("#991B1B"), 90);
        red.Freeze();
        dc.DrawGeometry(red, null, ThemeArt.Path(FormattableString.Invariant(
            $"M{c.X},{c.Y} C{c.X - 6},{c.Y - 9} {c.X - 14},{c.Y - 6} {c.X - 12},{c.Y} C{c.X - 14},{c.Y + 6} {c.X - 6},{c.Y + 7} {c.X},{c.Y} Z")));
        dc.DrawGeometry(red, null, ThemeArt.Path(FormattableString.Invariant(
            $"M{c.X},{c.Y} C{c.X + 6},{c.Y - 9} {c.X + 14},{c.Y - 6} {c.X + 12},{c.Y} C{c.X + 14},{c.Y + 6} {c.X + 6},{c.Y + 7} {c.X},{c.Y} Z")));
        dc.DrawGeometry(red, null, ThemeArt.Path(FormattableString.Invariant(
            $"M{c.X - 1.5},{c.Y + 1} L{c.X - 6},{c.Y + 14} L{c.X - 2},{c.Y + 12} L{c.X},{c.Y + 15} Z M{c.X + 1.5},{c.Y + 1} L{c.X + 6},{c.Y + 14} L{c.X + 2},{c.Y + 12} L{c.X},{c.Y + 15} Z")));
        dc.DrawEllipse(ThemeArt.Solid("#B91C1C"), null, c, 3, 3);
    }

    private void Halloween(DrawingContext dc, double width, double fullWidth, Random random)
    {
        // Toiles d'araignée dans les deux coins du haut.
        Web(dc, new Point(0, 0), 0, 90, 120);
        Web(dc, new Point(width, 0), 90, 180, 95);
        _spiderAnchor = new Point(width - 46, 30);

        var swag = Swag(width - 20, 4, 14, 170, out _);
        dc.DrawGeometry(null, Pen("#0A0A0A", 1.6), Polyline(swag));
        var colors = new[] { "#F97316", "#A855F7", "#84CC16", "#F97316", "#7C3AED" };
        int i = 0;
        foreach (var (p, _) in Along(swag, 34, 30))
        {
            _bulbs.Add((new Point(p.X, p.Y + 2), ThemeArt.C(colors[i % colors.Length]), i % 3));
            i++;
        }
    }

    private static void Web(DrawingContext dc, Point corner, double fromDeg, double toDeg, double radius)
    {
        var pen = Pen("#FFFFFF", 0.8, 0.35);
        int spokes = 6;
        var ends = new List<double>();
        for (int s = 0; s <= spokes; s++)
        {
            double a = (fromDeg + (toDeg - fromDeg) * s / spokes) * Math.PI / 180;
            ends.Add(a);
            dc.DrawLine(pen, corner, new Point(corner.X + Math.Cos(a) * radius, corner.Y + Math.Sin(a) * radius));
        }
        for (int ring = 1; ring <= 5; ring++)
        {
            double r = radius * ring / 5.5;
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(corner.X + Math.Cos(ends[0]) * r, corner.Y + Math.Sin(ends[0]) * r), false, false);
                for (int s = 1; s < ends.Count; s++)
                {
                    var p = new Point(corner.X + Math.Cos(ends[s]) * r, corner.Y + Math.Sin(ends[s]) * r);
                    double mid = (ends[s] + ends[s - 1]) / 2;
                    var control = new Point(corner.X + Math.Cos(mid) * r * 0.82, corner.Y + Math.Sin(mid) * r * 0.82); // fils qui pendent
                    ctx.QuadraticBezierTo(control, p, true, true);
                }
            }
            g.Freeze();
            dc.DrawGeometry(null, pen, g);
        }
    }

    private static void Flowers(DrawingContext dc, double width, Random random)
    {
        var swag = Swag(width, 0, 12, 210, out _);
        dc.DrawGeometry(null, Pen("#4D7C0F", 2.4), Polyline(swag));
        var leaf = ThemeArt.Solid("#65A30D");
        int n = 0;
        foreach (var (p, angle) in Along(swag, 17, 8))
        {
            dc.PushTransform(new TranslateTransform(p.X, p.Y));
            dc.PushTransform(new RotateTransform(angle + (n % 2 == 0 ? -55 : 55) + 90));
            dc.PushTransform(new ScaleTransform(0.55, 0.75));
            dc.PushTransform(new TranslateTransform(0, -8));
            dc.DrawGeometry(leaf, null, ThemeArt.OvalLeaf);
            dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop();
            n++;
        }
        var palette = new[] { ("#F9A8D4", "#DB2777"), ("#C4B5FD", "#7C3AED"), ("#FDE68A", "#D97706"), ("#FFFFFF", "#A1A1AA"), ("#FDBA74", "#EA580C") };
        int i = 0;
        foreach (var (p, _) in Along(swag, 46, 22))
        {
            var (petal, dark) = palette[i++ % palette.Length];
            ThemeArt.DrawFlower(dc, new Point(p.X, p.Y + 2), 0.5 + random.NextDouble() * 0.18, petal, dark);
        }
    }

    private static void Bunting(DrawingContext dc, double width)
    {
        var swag = Swag(width, 2, 13, 230, out _);
        dc.DrawGeometry(null, Pen("#F1F5F9", 1.4, 0.9), Polyline(swag));
        var colors = new[] { "#FB7185", "#FACC15", "#22D3EE", "#F8FAFC", "#FB923C", "#4ADE80" };
        int i = 0;
        foreach (var (p, angle) in Along(swag, 32, 16))
        {
            dc.PushTransform(new TranslateTransform(p.X, p.Y));
            dc.PushTransform(new RotateTransform(angle));
            var flag = ThemeArt.Path("M-12,0 L12,0 L0,28 Z");
            dc.DrawGeometry(ThemeArt.Solid(colors[i++ % colors.Length]), null, flag);
            dc.DrawGeometry(ThemeArt.Solid("#000000", 0.12), null, ThemeArt.Path("M0,0 L12,0 L0,28 Z"));
            dc.DrawLine(Pen("#FFFFFF", 1, 0.35), new Point(-9, 3), new Point(9, 3));
            dc.Pop(); dc.Pop();
        }
    }

    private static void Leaves(DrawingContext dc, double width, Random random)
    {
        var swag = Swag(width, 0, 13, 200, out _);
        dc.DrawGeometry(null, Pen("#78350F", 2.6), Polyline(swag));
        var colors = new[] { "#F97316", "#DC2626", "#F59E0B", "#B45309", "#EA580C" };
        int i = 0;
        foreach (var (p, _) in Along(swag, 21, 6))
        {
            dc.PushTransform(new TranslateTransform(p.X, p.Y + 6));
            dc.PushTransform(new RotateTransform(random.Next(-50, 50) + (i % 2 == 0 ? 180 : 0)));
            dc.PushTransform(new ScaleTransform(0.95, 0.95));
            dc.DrawGeometry(ThemeArt.Solid(colors[random.Next(colors.Length)]), null, i % 4 == 0 ? ThemeArt.OvalLeaf : ThemeArt.MapleLeaf);
            dc.Pop(); dc.Pop(); dc.Pop();
            if (i % 5 == 2)
            {
                // gland
                dc.DrawEllipse(ThemeArt.Solid("#A16207"), null, new Point(p.X + 4, p.Y + 10), 3, 4);
                dc.DrawRoundedRectangle(ThemeArt.Solid("#57340D"), null, new Rect(p.X + 0.6, p.Y + 5, 6.8, 3.4), 1.6, 1.6);
            }
            i++;
        }
    }

    private static void Icicles(DrawingContext dc, double width, Random random)
    {
        // Bourrelet de neige en haut.
        var snow = new StreamGeometry();
        using (var ctx = snow.Open())
        {
            ctx.BeginFigure(new Point(0, 0), true, true);
            ctx.LineTo(new Point(width, 0), false, false);
            for (double x = width; x >= 0; x -= 14)
                ctx.QuadraticBezierTo(new Point(x - 7, 13 + random.NextDouble() * 5), new Point(x - 14, 7 + random.NextDouble() * 3), false, true);
        }
        snow.Freeze();

        // Stalactites de longueurs différentes.
        var ice = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        ice.GradientStops.Add(new GradientStop(Color.FromArgb(240, 240, 249, 255), 0));
        ice.GradientStops.Add(new GradientStop(Color.FromArgb(200, 186, 230, 253), 0.6));
        ice.GradientStops.Add(new GradientStop(Color.FromArgb(60, 186, 230, 253), 1));
        ice.Freeze();
        var shine = Pen("#FFFFFF", 1, 0.8);
        for (double x = 8; x < width - 6; x += 9 + random.NextDouble() * 14)
        {
            double len = 8 + Math.Pow(random.NextDouble(), 1.6) * 42;
            double w = 4 + random.NextDouble() * 6;
            var g = ThemeArt.Path(FormattableString.Invariant(
                $"M{x - w / 2},8 C{x - w / 3},{8 + len * 0.5} {x - 1},{8 + len * 0.8} {x},{8 + len} C{x + 1},{8 + len * 0.8} {x + w / 3},{8 + len * 0.5} {x + w / 2},8 Z"));
            dc.DrawGeometry(ice, null, g);
            dc.DrawLine(shine, new Point(x - w / 5, 10), new Point(x - 0.5, 8 + len * 0.6));
        }
        dc.DrawGeometry(new LinearGradientBrush(ThemeArt.C("#FFFFFF"), ThemeArt.C("#DCEBF7"), 90), null, snow);
    }
}
