using System;
using System.Windows;
using System.Windows.Media;

namespace BureautiqueApp;

/// <summary>
/// Dessins des thèmes « univers » (Atelier, ISART, Terminal, Néon Arena, Horizon Rétro).
/// Tous originaux, en vectoriel, calculés une seule fois puis gelés.
/// </summary>
public static partial class ThemeArt
{
    private static string F(FormattableString s) => FormattableString.Invariant(s);

    private static Pen MakePen(string hex, double width, double opacity = 1, DashStyle? dash = null)
    {
        var p = new Pen(Solid(hex, opacity), width)
        {
            StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round,
            DashStyle = dash ?? DashStyles.Solid, DashCap = PenLineCap.Round,
        };
        p.Freeze();
        return p;
    }

    // =====================================================================
    //  Accessoires sur le nom (boîte 48 × 48)
    // =====================================================================

    private static void DrawUniverseBadge(DrawingContext dc, string kind)
    {
        switch (kind)
        {
            case "button": DrawSewingButton(dc); break;
            case "gamepad": DrawGamepad(dc); break;
            case "terminal": DrawTerminalBadge(dc); break;
            case "bolt": DrawBolt(dc); break;
            case "sunset": DrawSunsetBadge(dc); break;
        }
    }

    /// <summary>Atelier : gros bouton de couture moutarde, cousu en croix.</summary>
    private static void DrawSewingButton(DrawingContext dc)
    {
        var c = new Point(24, 24);
        dc.DrawEllipse(Solid("#000000", 0.25), null, new Point(25.5, 26.5), 17, 17);
        dc.DrawEllipse(Diagonal("#F6C45C", "#C27C1A"), MakePen("#8A5410", 1.2), c, 17, 17);
        dc.DrawEllipse(null, MakePen("#8A5410", 1, 0.6), c, 12.5, 12.5);
        dc.DrawEllipse(Solid("#FFFFFF", 0.25), null, new Point(18, 17), 6, 3.5);
        var holes = new[] { new Point(19.5, 19.5), new Point(28.5, 19.5), new Point(19.5, 28.5), new Point(28.5, 28.5) };
        var thread = MakePen("#1E3A8A", 2.2);
        dc.DrawLine(thread, holes[0], holes[3]);
        dc.DrawLine(thread, holes[1], holes[2]);
        foreach (var h in holes) dc.DrawEllipse(Solid("#5B3508"), null, h, 2.1, 2.1);
        dc.DrawLine(thread, holes[0], holes[3]);
        dc.DrawLine(thread, holes[1], holes[2]);
    }

    /// <summary>ISART : petite manette (croix directionnelle + 4 boutons).</summary>
    private static void DrawGamepad(DrawingContext dc)
    {
        var body = Path("M10,17 C14,13 34,13 38,17 C43,22 46,35 42,38 C39,40 35,36 32,32 L16,32 C13,36 9,40 6,38 C2,35 5,22 10,17 Z");
        dc.DrawGeometry(Solid("#000000", 0.3), null, Path("M11,19 C15,15 35,15 39,19 C44,24 47,37 43,40 C40,42 36,38 33,34 L17,34 C14,38 10,42 7,40 C3,37 6,24 11,19 Z"));
        dc.DrawGeometry(Diagonal("#334155", "#0F172A"), MakePen("#22D3EE", 1.2, 0.9), body);
        var dpad = Solid("#E2E8F0");
        dc.DrawRectangle(dpad, null, new Rect(11, 21.5, 9, 3));
        dc.DrawRectangle(dpad, null, new Rect(14, 18.5, 3, 9));
        dc.DrawEllipse(Solid("#22D3EE"), null, new Point(33, 19.5), 1.9, 1.9);
        dc.DrawEllipse(Solid("#A78BFA"), null, new Point(36.5, 23), 1.9, 1.9);
        dc.DrawEllipse(Solid("#F472B6"), null, new Point(29.5, 23), 1.9, 1.9);
        dc.DrawEllipse(Solid("#FACC15"), null, new Point(33, 26.5), 1.9, 1.9);
    }

    /// <summary>Terminal : fenêtre noire avec invite « >_ » verte.</summary>
    private static void DrawTerminalBadge(DrawingContext dc)
    {
        dc.DrawRoundedRectangle(Glow("#22C55E", 0.35), null, new Rect(2, 6, 44, 38), 10, 10);
        dc.DrawRoundedRectangle(Solid("#050A07"), MakePen("#22C55E", 1.4), new Rect(6, 10, 36, 28), 4, 4);
        dc.DrawRectangle(Solid("#22C55E", 0.25), null, new Rect(6.7, 10.7, 34.6, 4.5));
        foreach (var x in new[] { 10.0, 14, 18 }) dc.DrawEllipse(Solid("#22C55E", 0.8), null, new Point(x, 13), 1, 1);
        var green = MakePen("#4ADE80", 2.2);
        dc.DrawGeometry(null, green, Path("M12,21 L17,25 L12,29"));
        dc.DrawLine(green, new Point(20, 30), new Point(28, 30));
    }

    /// <summary>Néon Arena : éclair néon.</summary>
    private static void DrawBolt(DrawingContext dc)
    {
        var bolt = Path("M27,4 L11,27 L22,27 L18,44 L37,18 L25,18 Z");
        dc.DrawEllipse(Glow("#22D3EE", 0.55), null, new Point(24, 24), 24, 24);
        dc.DrawGeometry(Diagonal("#A5F3FC", "#0891B2"), MakePen("#F0ABFC", 1.4), bolt);
        dc.DrawGeometry(Solid("#FFFFFF", 0.45), null, Path("M25,8 L14,25 L19,25 Z"));
    }

    /// <summary>Horizon Rétro : soleil rayé à moitié couché.</summary>
    private static void DrawSunsetBadge(DrawingContext dc)
    {
        dc.DrawEllipse(Glow("#F472B6", 0.5), null, new Point(24, 28), 24, 20);
        var sun = Vertical(("#FDE047", 0), ("#FB923C", 0.5), ("#EC4899", 1));
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, 48, 36)));
        dc.DrawEllipse(sun, null, new Point(24, 26), 15, 15);
        // Bandes vides de plus en plus larges vers le bas.
        double y = 24;
        for (int i = 0; i < 4; i++)
        {
            dc.DrawRectangle(Solid("#1E0B3A"), null, new Rect(6, y, 36, 1 + i * 0.8));
            y += 3.2;
        }
        dc.Pop();
        dc.DrawLine(MakePen("#F472B6", 1.6), new Point(4, 37), new Point(44, 37));
        dc.DrawLine(MakePen("#A78BFA", 1.2, 0.8), new Point(10, 41), new Point(38, 41));
    }

    // =====================================================================
    //  Grands décors (1600 × 1000)
    // =====================================================================

    private static DrawingImage BuildUniverseScene(string kind)
    {
        var group = new DrawingGroup();
        using (var dc = group.Open())
        {
            switch (kind)
            {
                case "cardboard": Cardboard(dc); break;
                case "arena": Arena(dc); break;
                case "retrowave": Retrowave(dc); break;
                default: dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, W, H)); break;
            }
        }
        group.Freeze();
        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }

    /// <summary>Atelier : grande feuille de carton, scotch, gribouillis à la craie, ronds de feutre.</summary>
    private static void Cardboard(DrawingContext dc)
    {
        var random = new Random(11);
        dc.DrawRectangle(Diagonal("#C59762", "#8E6339"), null, new Rect(0, 0, W, H));

        // Cannelures du carton (fines bandes verticales).
        for (double x = 0; x < W; x += 14)
            dc.DrawRectangle(Solid(x % 28 == 0 ? "#FFFFFF" : "#000000", 0.035), null, new Rect(x, 0, 7, H));

        // Taches et usure.
        for (int i = 0; i < 26; i++)
        {
            var p = new Point(random.NextDouble() * W, random.NextDouble() * H);
            double r = 30 + random.NextDouble() * 110;
            dc.DrawEllipse(Glow(random.Next(2) == 0 ? "#6B4423" : "#E8C08A", 0.22), null, p, r, r * (0.6 + random.NextDouble() * 0.5));
        }

        // Morceaux de scotch.
        void Tape(double x, double y, double angle, double length)
        {
            dc.PushTransform(new RotateTransform(angle, x, y));
            dc.DrawRectangle(Solid("#F5EBC8", 0.55), MakePen("#FFFFFF", 1, 0.25), new Rect(x - length / 2, y - 18, length, 36));
            dc.Pop();
        }
        Tape(110, 70, -32, 210);
        Tape(W - 120, 80, 28, 200);
        Tape(150, H - 90, 24, 190);
        Tape(W - 160, H - 70, -20, 220);

        // Gribouillis à la craie : étoiles, spirales, flèches.
        var chalk = MakePen("#FFF7E6", 3, 0.35);
        void Star(double cx, double cy, double r)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                for (int k = 0; k <= 5; k++)
                {
                    double a = -Math.PI / 2 + k * 4 * Math.PI / 5;
                    var pt = new Point(cx + Math.Cos(a) * r, cy + Math.Sin(a) * r);
                    if (k == 0) ctx.BeginFigure(pt, false, false); else ctx.LineTo(pt, true, true);
                }
            }
            g.Freeze();
            dc.DrawGeometry(null, chalk, g);
        }
        void Spiral(double cx, double cy, double r)
        {
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                ctx.BeginFigure(new Point(cx, cy), false, false);
                for (double t = 0; t < Math.PI * 6; t += 0.2)
                    ctx.LineTo(new Point(cx + Math.Cos(t) * r * t / (Math.PI * 6), cy + Math.Sin(t) * r * t / (Math.PI * 6)), true, true);
            }
            g.Freeze();
            dc.DrawGeometry(null, chalk, g);
        }
        Star(1380, 260, 34); Star(300, 380, 22); Star(1180, 820, 26); Star(640, 140, 18);
        Spiral(1460, 600, 48); Spiral(220, 700, 36);
        dc.DrawGeometry(null, chalk, Path("M820,880 C900,830 990,860 1040,820 M1015,808 L1042,820 L1022,842"));
        dc.DrawGeometry(null, chalk, Path("M480,560 q20,-30 40,0 t40,0 t40,0"));

        // Ronds de feutre de couleur.
        string[] felts = { "#E8A33D", "#1E3A8A", "#B91C1C", "#15803D", "#7C3AED" };
        for (int i = 0; i < 14; i++)
        {
            var p = new Point(random.NextDouble() * W, random.NextDouble() * H);
            double r = 12 + random.NextDouble() * 22;
            string color = felts[i % felts.Length];
            dc.DrawEllipse(Solid("#000000", 0.18), null, new Point(p.X + 3, p.Y + 4), r, r);
            dc.DrawEllipse(Solid(color, 0.85), null, p, r, r);
            dc.DrawEllipse(null, MakePen("#FFF7E6", 1.6, 0.7, new DashStyle(new[] { 2.0, 2.5 }, 0)), p, r - 4, r - 4);
        }
    }

    /// <summary>Néon Arena : stade de nuit, projecteurs, sol en grille qui file vers l'horizon.</summary>
    private static void Arena(DrawingContext dc)
    {
        dc.DrawRectangle(Vertical(("#03040C", 0), ("#0B1030", 0.45), ("#170A2E", 0.62), ("#05060F", 1)), null, new Rect(0, 0, W, H));

        // Tribunes en hexagones très discrets.
        var hexPen = MakePen("#22D3EE", 1, 0.08);
        for (int row = 0; row < 9; row++)
            for (int col = 0; col < 34; col++)
            {
                double r = 26, cx = col * r * 1.75 + (row % 2) * r * 0.87, cy = 60 + row * r * 1.5;
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    for (int k = 0; k <= 6; k++)
                    {
                        double a = Math.PI / 6 + k * Math.PI / 3;
                        var pt = new Point(cx + Math.Cos(a) * r, cy + Math.Sin(a) * r);
                        if (k == 0) ctx.BeginFigure(pt, false, true); else ctx.LineTo(pt, true, false);
                    }
                }
                g.Freeze();
                dc.DrawGeometry(null, hexPen, g);
            }

        // Projecteurs (cônes de lumière).
        void Beam(double x, double tilt, string color)
        {
            var b = new LinearGradientBrush { StartPoint = new Point(0.5, 0), EndPoint = new Point(0.5, 1) };
            var c = C(color);
            b.GradientStops.Add(new GradientStop(Color.FromArgb(90, c.R, c.G, c.B), 0));
            b.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
            b.Freeze();
            dc.DrawGeometry(b, null, Path(F($"M{x - 14},0 L{x + 14},0 L{x + tilt + 170},{H * 0.62} L{x + tilt - 170},{H * 0.62} Z")));
            dc.DrawEllipse(Glow("#FFFFFF", 0.8), null, new Point(x, 8), 40, 22);
        }
        Beam(180, 260, "#22D3EE");
        Beam(560, 90, "#F0ABFC");
        Beam(W - 560, -90, "#22D3EE");
        Beam(W - 180, -260, "#F0ABFC");

        // Horizon lumineux.
        double horizon = H * 0.6;
        dc.DrawRectangle(Glow("#DB2777", 0.5), null, new Rect(-200, horizon - 120, W + 400, 240));
        dc.DrawLine(MakePen("#F0ABFC", 3), new Point(0, horizon), new Point(W, horizon));

        // Sol en grille (perspective).
        dc.DrawRectangle(Vertical(("#0A0F2C", 0), ("#02030A", 1)), null, new Rect(0, horizon + 1.5, W, H - horizon));
        var gridPen = MakePen("#22D3EE", 1.6, 0.55);
        double vx = W / 2;
        for (int i = -24; i <= 24; i++)
            dc.DrawLine(gridPen, new Point(vx + i * 14, horizon), new Point(vx + i * 160, H));
        for (int k = 1; k <= 14; k++)
        {
            double t = Math.Pow(k / 14.0, 2.1);
            double y = horizon + t * (H - horizon);
            dc.DrawLine(MakePen("#22D3EE", 1 + t * 1.8, 0.25 + t * 0.45), new Point(0, y), new Point(W, y));
        }
        // Cercle central sur le terrain.
        dc.DrawEllipse(null, MakePen("#F0ABFC", 3, 0.7), new Point(vx, horizon + (H - horizon) * 0.55), 260, 70);
    }

    /// <summary>Horizon Rétro : ciel violet-orange, soleil rayé, montagnes en fil de fer, grille au sol.</summary>
    private static void Retrowave(DrawingContext dc)
    {
        var random = new Random(80);
        double horizon = H * 0.62;
        dc.DrawRectangle(Vertical(("#0B0320", 0), ("#2A0B4A", 0.32), ("#7A1E6C", 0.5), ("#E2577A", 0.58), ("#F59E5B", 0.62)), null,
            new Rect(0, 0, W, horizon));

        for (int i = 0; i < 120; i++)
        {
            double x = random.NextDouble() * W, y = random.NextDouble() * horizon * 0.5, r = 0.6 + random.NextDouble() * 1.6;
            dc.DrawEllipse(Solid("#FFFFFF", 0.3 + random.NextDouble() * 0.6), null, new Point(x, y), r, r);
        }

        // Soleil rayé.
        var center = new Point(W / 2, horizon - 40);
        dc.DrawEllipse(Glow("#F472B6", 0.55), null, center, 420, 300);
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, W, horizon)));
        dc.DrawEllipse(Vertical(("#FDE047", 0), ("#FB923C", 0.45), ("#EC4899", 1)), null, center, 230, 230);
        double band = horizon - 150;
        for (int i = 0; i < 9; i++)
        {
            double h = 4 + i * 3;
            dc.DrawRectangle(Vertical(("#7A1E6C", 0), ("#E2577A", 1)), null, new Rect(center.X - 240, band, 480, h));
            band += h + 14;
        }
        dc.Pop();

        // Montagnes en fil de fer de chaque côté.
        void Wire(double x0, double x1, double peakH, string color)
        {
            var pts = new System.Collections.Generic.List<Point> { new(x0, horizon) };
            int n = 7;
            for (int k = 1; k < n; k++)
            {
                double x = x0 + (x1 - x0) * k / n;
                pts.Add(new Point(x, horizon - (k % 2 == 1 ? peakH * (0.6 + random.NextDouble() * 0.4) : peakH * 0.25 * random.NextDouble())));
            }
            pts.Add(new Point(x1, horizon));
            var fill = new StreamGeometry();
            using (var ctx = fill.Open())
            {
                ctx.BeginFigure(pts[0], true, true);
                for (int k = 1; k < pts.Count; k++) ctx.LineTo(pts[k], true, true);
            }
            fill.Freeze();
            dc.DrawGeometry(Solid("#12052A", 0.92), MakePen(color, 2.4), fill);
            var lines = MakePen(color, 1, 0.45);
            for (int k = 1; k < pts.Count - 1; k++) dc.DrawLine(lines, pts[k], new Point(pts[k].X + (k % 2 == 0 ? 40 : -40), horizon));
        }
        Wire(-40, 560, 260, "#F472B6");
        Wire(W - 560, W + 40, 240, "#A78BFA");

        // Sol en grille.
        dc.DrawRectangle(Vertical(("#1A0533", 0), ("#05010D", 1)), null, new Rect(0, horizon, W, H - horizon));
        dc.DrawLine(MakePen("#F9A8D4", 3), new Point(0, horizon), new Point(W, horizon));
        var gridPen = MakePen("#EC4899", 1.6, 0.6);
        for (int i = -26; i <= 26; i++)
            dc.DrawLine(gridPen, new Point(W / 2 + i * 12, horizon), new Point(W / 2 + i * 150, H));
        for (int k = 1; k <= 12; k++)
        {
            double t = Math.Pow(k / 12.0, 2.2);
            double y = horizon + t * (H - horizon);
            dc.DrawLine(MakePen("#EC4899", 1 + t * 2, 0.3 + t * 0.5), new Point(0, y), new Point(W, y));
        }
    }
}
