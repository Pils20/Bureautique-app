using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace BureautiqueApp;

/// <summary>
/// Les dessins des thèmes, faits en vectoriel (nets à toutes les tailles) :
/// accessoires posés sur le nom du launcher et grands décors de montagne.
/// Chaque dessin est calculé une seule fois puis « gelé » (Freeze) : il ne coûte plus rien ensuite.
/// </summary>
public static partial class ThemeArt
{
    public static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static SolidColorBrush Solid(string hex, double opacity = 1)
    {
        var b = new SolidColorBrush(C(hex)) { Opacity = opacity };
        b.Freeze();
        return b;
    }

    private static LinearGradientBrush Vertical(params (string Color, double Offset)[] stops)
    {
        var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        foreach (var (color, offset) in stops) b.GradientStops.Add(new GradientStop(C(color), offset));
        b.Freeze();
        return b;
    }

    private static LinearGradientBrush Diagonal(string a, string b)
    {
        var brush = new LinearGradientBrush(C(a), C(b), new Point(0, 0), new Point(1, 1));
        brush.Freeze();
        return brush;
    }

    private static RadialGradientBrush Glow(string hex, double alpha)
    {
        var c = C(hex);
        var b = new RadialGradientBrush();
        b.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(alpha * 255), c.R, c.G, c.B), 0));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
        b.Freeze();
        return b;
    }

    public static Geometry Path(string data)
    {
        var g = Geometry.Parse(data);
        g.Freeze();
        return g;
    }

    // Formes partagées avec les particules et les guirlandes.
    public static readonly Geometry MapleLeaf = Path(
        "M0,-10 L2,-5 L6,-7 L5,-2 L10,-3 L7,1 L9,3 L3,3 L4,8 L0.6,5.5 L0.6,11 L-0.6,11 L-0.6,5.5 L-4,8 L-3,3 L-9,3 L-7,1 L-10,-3 L-5,-2 L-6,-7 L-2,-5 Z");
    public static readonly Geometry OvalLeaf = Path("M0,-9 C6,-5 6,5 0,9 C-6,5 -6,-5 0,-9 Z");
    public static readonly Geometry Petal = Path("M0,-6 C4,-4 3.5,3 0,6 C-3.5,3 -4,-4 0,-6 Z");
    public static readonly Geometry Bat = Path(
        "M0,-2 C1,-3.5 2,-3 2,-1 C4,-3 7,-4 10,-2 C8,-1 8,1 9,2 C7,1 5,1 4,3 C3,1 1,1 0,3 " +
        "C-1,1 -3,1 -4,3 C-5,1 -7,1 -9,2 C-8,1 -8,-1 -10,-2 C-7,-4 -4,-3 -2,-1 C-2,-3 -1,-3.5 0,-2 Z " +
        "M-1.3,-2.2 L-1.8,-4.4 L-0.5,-2.8 Z M1.3,-2.2 L1.8,-4.4 L0.5,-2.8 Z");

    // =====================================================================
    //  Accessoires sur le nom (dessinés dans une boîte de 48 × 48)
    // =====================================================================

    private static readonly Dictionary<string, DrawingImage> Badges = new();

    public static DrawingImage? Badge(string kind)
    {
        if (string.IsNullOrEmpty(kind)) return null;
        if (Badges.TryGetValue(kind, out var cached)) return cached;

        var g = new DrawingGroup();
        using (var dc = g.Open())
        {
            // Boîte invisible : garde la même taille pour tous les accessoires.
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 48, 48));
            switch (kind)
            {
                case "santa": DrawSanta(dc); break;
                case "witch": DrawWitch(dc); break;
                case "flower": DrawFlower(dc, new Point(24, 24), 1.0, "#F9A8D4", "#EC4899"); break;
                case "sunglasses": DrawSunglasses(dc); break;
                case "leaf": DrawLeafBadge(dc); break;
                case "peak": DrawPeak(dc); break;
                case "beanie": DrawBeanie(dc); break;
                default: DrawUniverseBadge(dc, kind); break;   // ThemeArt.Universe.cs
            }
        }
        g.Freeze();
        var image = new DrawingImage(g);
        image.Freeze();
        Badges[kind] = image;
        return image;
    }

    private static void DrawSanta(DrawingContext dc)
    {
        var shadow = Solid("#000000", 0.25);
        dc.DrawGeometry(shadow, null, Path("M9,36 C11,22 19,10 31,8 C39,7 45,14 43,22 L34,18 C31,22 31,30 33,36 Z"));
        // Bonnet rouge qui retombe sur le côté.
        dc.DrawGeometry(Diagonal("#F04444", "#9B1C1C"), null,
            Path("M8,34 C10,20 18,8 30,6 C38,5 44,12 42,20 C40,16 36,14 33,16 C30,20 30,28 32,34 Z"));
        dc.DrawGeometry(Solid("#FFFFFF", 0.22), null, Path("M12,30 C14,20 20,11 29,9 C22,13 17,21 15,30 Z"));
        // Bordure en fourrure + pompon.
        var fur = Vertical(("#FFFFFF", 0), ("#E2E8F0", 1));
        dc.DrawRoundedRectangle(fur, new Pen(Solid("#CBD5E1"), 0.8), new Rect(5, 31, 31, 9), 4.5, 4.5);
        foreach (var x in new[] { 9.0, 14, 19, 24, 29, 33 })
            dc.DrawEllipse(Solid("#FFFFFF"), null, new Point(x, 32), 2.4, 2);
        dc.DrawEllipse(fur, new Pen(Solid("#CBD5E1"), 0.8), new Point(42, 21), 5.2, 5.2);
        dc.DrawEllipse(Solid("#FFFFFF"), null, new Point(40.6, 19.6), 2, 2);
    }

    private static void DrawWitch(DrawingContext dc)
    {
        dc.DrawEllipse(Solid("#000000", 0.3), null, new Point(24, 40), 21, 5);
        dc.DrawEllipse(Diagonal("#4C1D95", "#1E0B3A"), null, new Point(24, 38), 21, 5.2);
        dc.DrawGeometry(Diagonal("#5B21B6", "#1E0B3A"), null,
            Path("M13,37 C16,28 18,18 22,10 C24,6 30,2 37,4 C31,6 28,12 28,20 C28,26 30,32 35,37 Z"));
        dc.DrawGeometry(Solid("#F97316"), null, Path("M14.5,31 L33.4,31 L34.4,35.8 L13.4,35.8 Z"));
        dc.DrawRectangle(null, new Pen(Solid("#FDE047"), 1.4), new Rect(21.5, 31.2, 4.4, 4.4));
        dc.DrawGeometry(Solid("#FFFFFF", 0.15), null, Path("M17,30 C19,22 21,15 24,10 C22,17 21,24 20,30 Z"));
    }

    public static void DrawFlower(DrawingContext dc, Point center, double scale, string petal, string petalDark)
    {
        var brush = new RadialGradientBrush(C("#FFFFFF"), C(petal)) { GradientOrigin = new Point(0.5, 0.9) };
        brush.Freeze();
        var pen = new Pen(Solid(petalDark, 0.6), 0.8 * scale);
        pen.Freeze();
        for (int i = 0; i < 5; i++)
        {
            dc.PushTransform(new RotateTransform(i * 72, center.X, center.Y));
            dc.DrawEllipse(brush, pen, new Point(center.X, center.Y - 9 * scale), 6.5 * scale, 9 * scale);
            dc.Pop();
        }
        dc.DrawEllipse(Solid("#FDE047"), new Pen(Solid("#CA8A04"), 0.8 * scale), center, 4.5 * scale, 4.5 * scale);
        dc.DrawEllipse(Solid("#FFFFFF", 0.7), null, new Point(center.X - 1.3 * scale, center.Y - 1.3 * scale), 1.3 * scale, 1.3 * scale);
    }

    private static void DrawSunglasses(DrawingContext dc)
    {
        var frame = new Pen(Solid("#111827"), 2.2);
        var lens = Vertical(("#1E293B", 0), ("#0EA5E9", 0.55), ("#F59E0B", 1));
        var left = Path("M4,19 L21,19 C21,29 18,33 12.5,33 C7,33 4,28 4,19 Z");
        var right = Path("M27,19 L44,19 C44,28 41,33 35.5,33 C30,33 27,29 27,19 Z");
        dc.DrawGeometry(lens, frame, left);
        dc.DrawGeometry(lens, frame, right);
        dc.DrawGeometry(null, frame, Path("M21,21 C23,18.5 25,18.5 27,21"));
        dc.DrawLine(frame, new Point(4, 19.5), new Point(1, 16));
        dc.DrawLine(frame, new Point(44, 19.5), new Point(47, 16));
        var shine = new Pen(Solid("#FFFFFF", 0.75), 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.DrawLine(shine, new Point(8, 22), new Point(12, 22));
        dc.DrawLine(shine, new Point(31, 22), new Point(35, 22));
    }

    private static void DrawLeafBadge(DrawingContext dc)
    {
        dc.PushTransform(new TranslateTransform(24, 23));
        dc.PushTransform(new RotateTransform(-18));
        dc.PushTransform(new ScaleTransform(2.1, 2.1));
        dc.DrawGeometry(Diagonal("#FBBF24", "#B91C1C"), new Pen(Solid("#7C2D12", 0.6), 0.4), MapleLeaf);
        var vein = new Pen(Solid("#7C2D12", 0.55), 0.35);
        dc.DrawLine(vein, new Point(0, 5.5), new Point(0, -8));
        dc.DrawLine(vein, new Point(0, 1), new Point(6.5, -2));
        dc.DrawLine(vein, new Point(0, 1), new Point(-6.5, -2));
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }

    private static void DrawPeak(DrawingContext dc)
    {
        dc.DrawGeometry(Vertical(("#94A3B8", 0), ("#334155", 1)), null, Path("M2,42 L19,14 L25,22 L31,12 L46,42 Z"));
        dc.DrawGeometry(Solid("#F8FAFC"), null, Path("M19,14 L23.5,20.5 L21,19.5 L18.5,22 L16.2,18 Z"));
        dc.DrawGeometry(Solid("#F8FAFC"), null, Path("M31,12 L35.2,19 L32.6,17.8 L30.4,20.2 L28.2,16.8 Z"));
        dc.DrawLine(new Pen(Solid("#1F2937"), 1.2), new Point(31, 12), new Point(31, 1));
        dc.DrawGeometry(Diagonal("#F87171", "#B91C1C"), null, Path("M31,1.5 L40,4.5 L31,7.5 Z"));
        dc.DrawGeometry(Solid("#065F46"), null, Path("M6,42 L9,35 L12,42 Z M11,42 L14.5,33 L18,42 Z"));
    }

    private static void DrawBeanie(DrawingContext dc)
    {
        var body = Path("M8,32 C8,17 15,11 24,11 C33,11 40,17 40,32 Z");
        dc.DrawGeometry(Diagonal("#3B82F6", "#1E3A8A"), null, body);
        dc.PushClip(body);
        foreach (var y in new[] { 17.0, 24 })
            dc.DrawRectangle(Solid("#F8FAFC", 0.9), null, new Rect(6, y, 36, 3));
        dc.Pop();
        dc.DrawRoundedRectangle(Vertical(("#1E40AF", 0), ("#172554", 1)), null, new Rect(6, 30, 36, 9), 4, 4);
        var rib = new Pen(Solid("#60A5FA", 0.5), 1);
        for (double x = 10; x < 40; x += 4) dc.DrawLine(rib, new Point(x, 31.5), new Point(x, 37.5));
        dc.DrawEllipse(Vertical(("#FFFFFF", 0), ("#CBD5E1", 1)), null, new Point(24, 9), 6, 6);
        dc.DrawEllipse(Solid("#FFFFFF"), null, new Point(22.4, 7.4), 2, 2);
        // un peu de neige posée dessus
        dc.DrawGeometry(Solid("#FFFFFF", 0.95), null, Path("M12,22 C14,17 18,14 22,13.5 C20,16 19,16 17,19 C15,19 14,21 12,22 Z"));
    }

    // =====================================================================
    //  Grands décors de montagne (dessinés une fois, 1600 × 1000)
    // =====================================================================

    private static readonly Dictionary<string, DrawingImage> Scenes = new();

    /// <summary>Grand décor du thème (calculé une fois) : montagnes, carton, arène, horizon rétro…</summary>
    public static DrawingImage Scene(string kind)
    {
        if (Scenes.TryGetValue(kind, out var cached)) return cached;
        var image = kind switch
        {
            "snowmountain" => BuildScene(true),
            "mountain" => BuildScene(false),
            _ => BuildUniverseScene(kind),          // ThemeArt.Universe.cs
        };
        Scenes[kind] = image;
        return image;
    }

    private const double W = 1600, H = 1000;

    private static DrawingImage BuildScene(bool snowy)
    {
        var random = new Random(snowy ? 7 : 3);
        var group = new DrawingGroup();
        using (var dc = group.Open())
        {
            // ----- Ciel -----
            var sky = snowy
                ? Vertical(("#07152B", 0), ("#1E3A66", 0.35), ("#6C93C4", 0.62), ("#D6E6F5", 0.85))
                : Vertical(("#0B1026", 0), ("#3B1F6B", 0.33), ("#B4436C", 0.56), ("#F7915A", 0.7), ("#FCD7A1", 0.8));
            dc.DrawRectangle(sky, null, new Rect(0, 0, W, H));

            // Étoiles.
            for (int i = 0; i < 140; i++)
            {
                double x = random.NextDouble() * W, y = random.NextDouble() * H * (snowy ? 0.45 : 0.32);
                double r = 0.6 + random.NextDouble() * 1.4;
                dc.DrawEllipse(Solid("#FFFFFF", 0.25 + random.NextDouble() * 0.6), null, new Point(x, y), r, r);
            }

            if (snowy)
            {
                // Lune et son halo.
                dc.DrawEllipse(Glow("#DBEAFE", 0.45), null, new Point(1240, 190), 190, 190);
                dc.DrawEllipse(Vertical(("#FFFFFF", 0), ("#DCE7F3", 1)), null, new Point(1240, 190), 46, 46);
                dc.DrawEllipse(Solid("#B8C7D9", 0.55), null, new Point(1226, 180), 9, 8);
                dc.DrawEllipse(Solid("#B8C7D9", 0.45), null, new Point(1255, 205), 6, 6);
                dc.DrawEllipse(Solid("#B8C7D9", 0.4), null, new Point(1250, 172), 4, 4);
            }
            else
            {
                // Soleil couchant (à moitié caché par les sommets).
                dc.DrawEllipse(Glow("#FDBA74", 0.55), null, new Point(1120, 560), 420, 300);
                dc.DrawEllipse(Vertical(("#FEF3C7", 0), ("#FB923C", 1)), null, new Point(1120, 560), 78, 78);
                // Oiseaux.
                var bird = new Pen(Solid("#2A1638", 0.8), 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                foreach (var (bx, by, s) in new[] { (430.0, 300.0, 1.0), (470, 285, 0.8), (505, 310, 0.7), (980, 250, 0.9), (1010, 270, 0.6) })
                {
                    var b = Path(FormattableString.Invariant($"M{bx},{by} q{6 * s},{-5 * s} {12 * s},0 q{6 * s},{-5 * s} {12 * s},0"));
                    dc.DrawGeometry(null, bird, b);
                }
            }

            // ----- Montagnes (du plus loin au plus proche) -----
            var far = Peaks(random, snowy ? 690 : 650, 7, snowy ? 230 : 200, snowy ? 400 : 360);
            DrawMountain(dc, far,
                Vertical((snowy ? "#9DB6D3" : "#6E5AA8", 0), (snowy ? "#C9D9EA" : "#8E70B3", 1)),
                Solid(snowy ? "#F7FAFF" : "#F3DCEC"), snowy ? 0.5 : 0.32, random);
            Mist(dc, snowy ? 660 : 620, 120, snowy ? "#FFFFFF" : "#FBCFE8", snowy ? 0.18 : 0.1);

            var mid = Peaks(random, 770, 9, 110, 230);
            DrawMountain(dc, mid,
                Vertical((snowy ? "#6F8DB5" : "#47386F", 0), (snowy ? "#A6BCD7" : "#2C2350", 1)),
                Solid(snowy ? "#EDF3FB" : "#D4B3D6", 0.95), snowy ? 0.42 : 0.18, random);
            Mist(dc, 760, 90, snowy ? "#FFFFFF" : "#F9A8D4", 0.08);

            // Collines couvertes de sapins.
            var hills = Peaks(random, 850, 12, 30, 80).Ys;
            DrawRidge(dc, hills, Solid(snowy ? "#DCE8F5" : "#1C2842"));
            Forest(dc, hills, random, 13, 34, 64, snowy ? "#2B4C6F" : "#15233A", snowy, 40);
            Mist(dc, 845, 80, snowy ? "#FFFFFF" : "#F0ABFC", 0.07);

            // Premier plan : grands sapins sombres.
            var front = Peaks(random, 940, 9, 15, 45).Ys;
            DrawRidge(dc, front, Solid(snowy ? "#F3F8FD" : "#0C1422"));
            Forest(dc, front, random, 26, 95, 175, snowy ? "#173554" : "#070D17", snowy, 25);
        }
        group.Freeze();
        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }

    private sealed record Peak(double X, double Y, double Left, double Right);
    private sealed record Range(double[] Ys, List<Peak> Peaks, double BaseY);

    private const int Points = 321; // un point tous les 5 px

    /// <summary>
    /// Une chaîne de montagnes : des pics en triangle (pentes différentes à gauche et à droite)
    /// et un peu de relief irrégulier par-dessus pour faire « rocher ».
    /// </summary>
    private static Range Peaks(Random random, double baseY, int count, double minHeight, double maxHeight)
    {
        var peaks = new List<Peak>();
        double spacing = W / count;
        for (int i = 0; i < count; i++)
        {
            double x = (i + 0.5) * spacing + (random.NextDouble() - 0.5) * spacing * 0.8;
            double h = minHeight + random.NextDouble() * (maxHeight - minHeight);
            double left = spacing * (0.55 + random.NextDouble() * 0.7) * (0.6 + h / maxHeight * 0.6);
            double right = spacing * (0.55 + random.NextDouble() * 0.7) * (0.6 + h / maxHeight * 0.6);
            peaks.Add(new Peak(x, baseY - h, left, right));
        }

        // Petit relief (déplacement du point milieu), surtout visible près des sommets.
        var noise = new double[Points];
        double range = (maxHeight - minHeight) * 0.09 + 6;
        for (int step = 256; step >= 1; step /= 2)
        {
            for (int i = step; i < Points; i += step * 2)
            {
                int a = i - step, b = Math.Min(Points - 1, i + step);
                noise[i] = (noise[a] + noise[b]) / 2 + (random.NextDouble() - 0.5) * range;
            }
            range *= 0.62;
        }

        var ys = new double[Points];
        for (int i = 0; i < Points; i++)
        {
            double x = X(i, Points), height = 0;
            foreach (var p in peaks)
            {
                double half = x < p.X ? p.Left : p.Right;
                double h = (baseY - p.Y) * (1 - Math.Abs(x - p.X) / half);
                if (h > height) height = h;
            }
            ys[i] = baseY - height + noise[i] * Math.Min(1, 0.35 + height / maxHeight);
        }
        // Les sommets suivent le relief.
        for (int k = 0; k < peaks.Count; k++)
        {
            int i = (int)Math.Clamp(Math.Round(peaks[k].X / W * (Points - 1)), 0, Points - 1);
            peaks[k] = peaks[k] with { Y = ys[i] };
        }
        return new Range(ys, peaks, baseY);
    }

    private static double X(int i, int count) => i * W / (count - 1);

    private static StreamGeometry RidgeGeometry(double[] ys)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(new Point(0, H), true, true);
            for (int i = 0; i < ys.Length; i++) ctx.LineTo(new Point(X(i, ys.Length), ys[i]), true, true);
            ctx.LineTo(new Point(W, H), true, true);
        }
        g.Freeze();
        return g;
    }

    private static void DrawRidge(DrawingContext dc, double[] ys, Brush fill) => dc.DrawGeometry(fill, null, RidgeGeometry(ys));

    private static void DrawMountain(DrawingContext dc, Range range, Brush fill, Brush cap, double capRatio, Random random)
    {
        var mountain = RidgeGeometry(range.Ys);
        dc.DrawGeometry(fill, null, mountain);
        dc.PushClip(mountain);

        // Face à l'ombre (côté droit de chaque pic) : donne le relief.
        var shade = new StreamGeometry();
        // Neige : le haut de chaque pic, avec un bord du bas en dents de scie.
        var snow = new StreamGeometry();
        using (var s = shade.Open())
        using (var n = snow.Open())
        {
            foreach (var p in range.Peaks)
            {
                double height = Math.Max(1, range.BaseY - p.Y);
                s.BeginFigure(new Point(p.X, p.Y - 2), true, true);
                s.LineTo(new Point(p.X + p.Right * 1.05, H), false, false);
                s.LineTo(new Point(p.X + p.Right * 0.18, H), false, false);
                s.LineTo(new Point(p.X + 4, p.Y + 40), false, false);

                if (capRatio <= 0 || height < 60) continue;
                double depth = height * capRatio * (0.75 + random.NextDouble() * 0.5);
                double slopeL = depth * p.Left / height;
                double slopeR = depth * p.Right / height;
                n.BeginFigure(new Point(p.X, p.Y - 6), true, true);
                n.LineTo(new Point(p.X + slopeR * 1.1, p.Y + depth * 1.1), false, false);
                // bord du bas irrégulier, de droite à gauche
                int teeth = 7;
                for (int t = 1; t < teeth; t++)
                {
                    double x = p.X + slopeR - (slopeR + slopeL) * t / teeth;
                    double y = p.Y + depth * (t % 2 == 0 ? 0.95 : 0.55 + random.NextDouble() * 0.25);
                    n.LineTo(new Point(x, y), false, false);
                }
                n.LineTo(new Point(p.X - slopeL * 1.1, p.Y + depth * 1.1), false, false);
            }
        }
        shade.Freeze();
        snow.Freeze();
        dc.DrawGeometry(Solid("#000000", 0.16), null, shade);
        dc.DrawGeometry(cap, null, snow);
        dc.PushClip(snow);
        dc.DrawGeometry(Solid("#5B7BA6", 0.18), null, shade); // neige à l'ombre, un peu bleutée
        dc.Pop();
        dc.Pop();
    }

    private static void Mist(DrawingContext dc, double centerY, double height, string color, double alpha)
    {
        var c = C(color);
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(alpha * 255), c.R, c.G, c.B), 0.5));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
        brush.Freeze();
        dc.DrawRectangle(brush, null, new Rect(0, centerY - height / 2, W, height));
    }

    /// <summary>Une rangée de sapins le long d'une crête (toutes les formes dans une seule géométrie).</summary>
    private static void Forest(DrawingContext dc, double[] ys, Random random, double spacing, double minH, double maxH,
                               string color, bool snowy, double depth)
    {
        var trees = new StreamGeometry { FillRule = FillRule.Nonzero };
        var snow = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var t = trees.Open())
        using (var s = snow.Open())
        {
            for (double x = -10; x < W + 10; x += spacing * (0.6 + random.NextDouble() * 0.8))
            {
                int i = (int)Math.Clamp(Math.Round(x / W * (ys.Length - 1)), 0, ys.Length - 1);
                double baseY = ys[i] + random.NextDouble() * depth + 6;
                double h = minH + random.NextDouble() * (maxH - minH);
                Tree(t, s, x, baseY, h, snowy);
            }
        }
        trees.Freeze();
        snow.Freeze();
        dc.DrawGeometry(Solid(color), null, trees);
        if (snowy) dc.DrawGeometry(Solid("#F8FBFF", 0.95), null, snow);
    }

    private static void Tree(StreamGeometryContext t, StreamGeometryContext s, double x, double baseY, double h, bool snowy)
    {
        // Tronc.
        double tw = h * 0.07;
        t.BeginFigure(new Point(x - tw / 2, baseY), true, true);
        t.LineTo(new Point(x + tw / 2, baseY), false, false);
        t.LineTo(new Point(x + tw / 2, baseY - h * 0.18), false, false);
        t.LineTo(new Point(x - tw / 2, baseY - h * 0.18), false, false);

        // 4 étages de branches.
        for (int k = 0; k < 4; k++)
        {
            double top = baseY - h + k * h * 0.2;
            double bottom = top + h * (0.3 + k * 0.04);
            double half = h * (0.13 + k * 0.055);
            t.BeginFigure(new Point(x, top), true, true);
            t.LineTo(new Point(x + half, bottom), false, false);
            t.LineTo(new Point(x + half * 0.35, bottom - h * 0.025), false, false);
            t.LineTo(new Point(x - half * 0.35, bottom - h * 0.025), false, false);
            t.LineTo(new Point(x - half, bottom), false, false);

            if (snowy)
            {
                // Neige sur la pointe de l'étage et sur le bord des branches.
                double sh = (bottom - top) * 0.38;
                s.BeginFigure(new Point(x, top - 0.5), true, true);
                s.LineTo(new Point(x + half * 0.42, top + sh), false, false);
                s.LineTo(new Point(x + half * 0.12, top + sh * 0.78), false, false);
                s.LineTo(new Point(x - half * 0.15, top + sh * 0.95), false, false);
                s.LineTo(new Point(x - half * 0.42, top + sh), false, false);

                s.BeginFigure(new Point(x - half, bottom), true, true);
                s.LineTo(new Point(x - half * 0.55, bottom - h * 0.035), false, false);
                s.LineTo(new Point(x - half * 0.3, bottom - h * 0.02), false, false);
                s.LineTo(new Point(x - half * 0.5, bottom + 0.5), false, false);
            }
        }
    }
}
