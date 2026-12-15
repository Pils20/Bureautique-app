using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace BureautiqueApp;

/// <summary>
/// Aperçu de l'ESP du « Private Client » : un mannequin d'entraînement inventé (sans visage),
/// avec boîte, squelette, vie, nom, chams… qui suivent les réglages en direct.
/// Tout est dessiné ici : ça ne lit aucun jeu.
/// Glisser = tourner le mannequin, molette = zoom.
/// </summary>
public sealed class PrivatePreview : FrameworkElement
{
    public bool Teammate { get; set; }
    public bool BehindWall { get; set; }

    private double _angle = 0.35, _zoom = 1, _time;
    private Point? _drag;
    private TimeSpan _last;
    private bool _hooked;

    // Squelette (repère 200 × 400, pieds en bas). Z = -1 côté gauche, +1 côté droit (faux relief à la rotation).
    private static readonly (string Name, double X, double Y, double Z)[] Joints =
    {
        ("head", 100, 42, 0), ("neck", 100, 68, 0), ("chest", 100, 96, 0), ("pelvis", 100, 182, 0),
        ("lsh", 70, 84, -1), ("rsh", 130, 84, 1), ("lel", 60, 132, -1), ("rel", 140, 132, 1),
        ("lha", 56, 176, -1), ("rha", 144, 176, 1), ("lhip", 86, 188, -1), ("rhip", 114, 188, 1),
        ("lkn", 84, 266, -1), ("rkn", 116, 266, 1), ("lft", 82, 344, -1), ("rft", 118, 344, 1),
    };

    private static readonly (int A, int B, double Width)[] Bones =
    {
        (1, 2, 22), (2, 3, 30), (4, 6, 15), (6, 8, 13), (5, 7, 15), (7, 9, 13),
        (10, 12, 19), (12, 14, 16), (11, 13, 19), (13, 15, 16), (4, 5, 16), (10, 11, 20),
    };

    public PrivatePreview()
    {
        ClipToBounds = true;
        Cursor = Cursors.SizeWE;
        IsVisibleChanged += (_, _) => Hook(IsVisible);
        Unloaded += (_, _) => Hook(false);
    }

    private void Hook(bool on)
    {
        if (on == _hooked) return;
        _hooked = on;
        _last = TimeSpan.Zero;
        if (on) CompositionTarget.Rendering += OnFrame;
        else CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (_last != TimeSpan.Zero)
        {
            double dt = Math.Min(0.1, (now - _last).TotalSeconds);
            _time += dt;
            if (_drag == null) _angle += dt * 0.25;   // tourne tout seul doucement
        }
        _last = now;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        _drag = e.GetPosition(this);
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_drag is not Point start) return;
        var p = e.GetPosition(this);
        _angle += (p.X - start.X) * 0.012;
        _drag = p;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        _drag = null;
        ReleaseMouseCapture();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        _zoom = Math.Clamp(_zoom + e.Delta / 1200.0, 0.6, 1.6);
        e.Handled = true;
    }

    private static Color C(string hex, Color fallback) =>
        ColorPicker.TryParse(hex, out var c) ? c : fallback;

    private static Brush B(Color c, double opacity = 1)
    {
        var b = new SolidColorBrush(Color.FromArgb((byte)(c.A * opacity), c.R, c.G, c.B));
        b.Freeze();
        return b;
    }

    private static Pen P(Color c, double width, double opacity = 1)
    {
        var p = new Pen(B(c, opacity), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        p.Freeze();
        return p;
    }

    private FormattedText Text(string text, double size, Color color, bool bold = false) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
            size, B(color), VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 50 || h < 50) return;

        // Fond : sol sombre + halo.
        var bg = new RadialGradientBrush(Color.FromRgb(0x24, 0x22, 0x2C), Color.FromRgb(0x0E, 0x0E, 0x12))
        { Center = new Point(0.5, 0.55), GradientOrigin = new Point(0.5, 0.55), RadiusX = 0.8, RadiusY = 0.7 };
        bg.Freeze();
        dc.DrawRectangle(bg, null, new Rect(0, 0, w, h));
        var grid = P(Colors.White, 1, 0.04);
        for (double x = 0; x < w; x += 24) dc.DrawLine(grid, new Point(x, 0), new Point(x, h));
        for (double y = 0; y < h; y += 24) dc.DrawLine(grid, new Point(0, y), new Point(w, y));

        // Placement du mannequin (repère 200 × 400 → zone de l'aperçu).
        double scale = Math.Min(w / 260, h / 430) * _zoom;
        double ox = w / 2, oy = h / 2 + 10;
        double cos = Math.Cos(_angle), sin = Math.Sin(_angle);
        double bob = Math.Sin(_time * 1.6) * 1.5;   // respiration
        Point J(int i)
        {
            var (_, x, y, z) = Joints[i];
            double px = (x - 100) * cos + z * 14 * sin;
            return new Point(ox + px * scale, oy + (y - 200 + (i < 10 ? bob : 0)) * scale);
        }

        dc.DrawEllipse(B(Colors.Black, 0.45), null, new Point(ox, oy + 150 * scale), 70 * scale, 12 * scale);

        bool team = Teammate;
        var hiddenColor = team ? Color.FromRgb(0x60, 0xA5, 0xFA) : C(PrivateClient.Get("cham.hid.c"), Colors.CornflowerBlue);
        var visColor = team ? Color.FromRgb(0x93, 0xC5, 0xFD) : C(PrivateClient.Get("cham.vis.c"), Colors.Orchid);
        bool espOn = PrivateClient.On("esp.on");

        // ----- Corps (chams ou matière grise) -----
        bool chams = PrivateClient.On("cham.on") && (BehindWall ? PrivateClient.On("cham.hid") : PrivateClient.On("cham.vis"));
        var bodyColor = chams ? (BehindWall ? hiddenColor : visColor) : Color.FromRgb(0x8A, 0x8D, 0x96);
        double alpha = chams ? PrivateClient.Num("cham.alpha") / 100 : 1;
        string style = PrivateClient.Get("cham.style");

        // Lueur : plusieurs passes larges et transparentes autour du corps.
        if (PrivateClient.On("glow.on"))
        {
            var glow = C(PrivateClient.Get("glow.c"), Colors.Red);
            double size = PrivateClient.Num("glow.size");
            for (int k = 3; k >= 1; k--)
                DrawBody(dc, J, scale, P(glow, 1, 0.10), extra: size * k * 0.9, fill: null);
        }

        if (chams && style == "Fil de fer")
            DrawBody(dc, J, scale, P(bodyColor, 1.4, alpha), extra: 0, fill: null, wire: true);
        else
        {
            Brush fill;
            if (chams && style == "Brillante")
            {
                var g = new LinearGradientBrush(Color.FromArgb((byte)(255 * alpha), (byte)Math.Min(255, bodyColor.R + 70),
                        (byte)Math.Min(255, bodyColor.G + 70), (byte)Math.Min(255, bodyColor.B + 70)),
                    Color.FromArgb((byte)(255 * alpha), (byte)(bodyColor.R * 0.55), (byte)(bodyColor.G * 0.55), (byte)(bodyColor.B * 0.55)),
                    new Point(0, 0), new Point(1, 1));
                g.Freeze();
                fill = g;
            }
            else fill = B(bodyColor, alpha);
            DrawBody(dc, J, scale, null, extra: 0, fill: fill);
        }

        // Mur devant le mannequin (mode « derrière un mur »).
        if (BehindWall)
        {
            var wall = new Rect(0, oy - 10 * scale, w, h);
            dc.DrawRectangle(B(Color.FromRgb(0x3A, 0x36, 0x40), 0.78), P(Colors.White, 1, 0.08), wall);
            var brick = P(Colors.Black, 1, 0.25);
            for (double y = wall.Top; y < h; y += 22 * scale)
            {
                dc.DrawLine(brick, new Point(0, y), new Point(w, y));
                double shift = ((int)((y - wall.Top) / (22 * scale)) % 2) * 30 * scale;
                for (double x = shift; x < w; x += 60 * scale) dc.DrawLine(brick, new Point(x, y), new Point(x, y + 22 * scale));
            }
        }

        if (!espOn) { DrawFooter(dc, w, h); return; }

        // Boîte englobante.
        double minX = double.MaxValue, maxX = double.MinValue;
        for (int i = 0; i < Joints.Length; i++) { minX = Math.Min(minX, J(i).X); maxX = Math.Max(maxX, J(i).X); }
        var box = new Rect(minX - 18 * scale, J(0).Y - 30 * scale, maxX - minX + 36 * scale, J(14).Y - J(0).Y + 46 * scale);
        var boxColor = team ? Color.FromRgb(0x60, 0xA5, 0xFA)
            : C(PrivateClient.Get(BehindWall ? "esp.box.h" : "esp.box.c"), Colors.Red);

        if (PrivateClient.On("esp.snap"))
            dc.DrawLine(P(C(PrivateClient.Get("esp.snap.c"), Colors.Red), 1.3, 0.8), new Point(w / 2, h), new Point(box.X + box.Width / 2, box.Bottom));

        if (PrivateClient.On("esp.box"))
        {
            var pen = P(boxColor, 1.6);
            var shadow = P(Colors.Black, 3.4, 0.55);
            switch (PrivateClient.Get("esp.box.style"))
            {
                case "Coins":
                    foreach (var pn in new[] { shadow, pen }) DrawCorners(dc, pn, box);
                    break;
                case "3D":
                    var back = new Rect(box.X + 14 * scale * sin, box.Y - 10 * scale, box.Width, box.Height);
                    dc.DrawRectangle(null, P(boxColor, 1.2, 0.5), back);
                    foreach (var (a, b) in new[] { (box.TopLeft, back.TopLeft), (box.TopRight, back.TopRight), (box.BottomLeft, back.BottomLeft), (box.BottomRight, back.BottomRight) })
                        dc.DrawLine(P(boxColor, 1.2, 0.5), a, b);
                    dc.DrawRectangle(null, shadow, box);
                    dc.DrawRectangle(null, pen, box);
                    break;
                default:
                    dc.DrawRectangle(null, shadow, box);
                    dc.DrawRectangle(null, pen, box);
                    break;
            }
        }

        if (PrivateClient.On("esp.skel"))
        {
            var skel = P(C(PrivateClient.Get(BehindWall ? "esp.skel.h" : "esp.skel.c"), Colors.White), 1.6);
            foreach (var (a, b, _) in Bones) dc.DrawLine(skel, J(a), J(b));
            dc.DrawLine(skel, J(0), J(1));
            for (int i = 1; i < Joints.Length; i++) dc.DrawEllipse(B(Colors.White, 0.9), null, J(i), 2, 2);
        }

        if (PrivateClient.On("esp.head"))
            dc.DrawEllipse(null, P(C(PrivateClient.Get("esp.head.c"), Colors.Yellow), 1.8), J(0), 20 * scale, 20 * scale);

        // Cercle du FOV de l'aimbot (onglet Aim) autour de la tête.
        if (PrivateClient.On("aim.on") && PrivateClient.On("aim.circle"))
        {
            double r = PrivateClient.Num("aim.fov") * 4 * scale;
            dc.DrawEllipse(null, P(C(PrivateClient.Get("aim.circle.c"), Colors.Red), PrivateClient.Num("aim.circle.w"), 0.7), J(0), r, r);
        }

        // Barre de vie (76 PV).
        if (PrivateClient.On("esp.health"))
        {
            const double hp = 0.76;
            var hpColor = Color.FromRgb(120, 210, 90);
            string pos = PrivateClient.Get("esp.health.pos");
            Rect bar = pos switch
            {
                "Droite" => new Rect(box.Right + 5, box.Y, 4, box.Height),
                "Dessous" => new Rect(box.X, box.Bottom + 5, box.Width, 4),
                _ => new Rect(box.X - 9, box.Y, 4, box.Height),
            };
            dc.DrawRectangle(B(Colors.Black, 0.6), null, new Rect(bar.X - 1, bar.Y - 1, bar.Width + 2, bar.Height + 2));
            Rect fill = pos == "Dessous"
                ? new Rect(bar.X, bar.Y, bar.Width * hp, bar.Height)
                : new Rect(bar.X, bar.Bottom - bar.Height * hp, bar.Width, bar.Height * hp);
            dc.DrawRectangle(B(hpColor), null, fill);
        }

        // Textes au-dessus et en dessous de la boîte.
        double topY = box.Y - 4;
        if (PrivateClient.On("esp.name"))
        {
            var t = Text(team ? "Coéquipier" : "Mannequin", 12, Colors.White, true);
            topY -= t.Height;
            dc.DrawText(t, new Point(box.X + box.Width / 2 - t.Width / 2, topY));
        }
        if (PrivateClient.On("esp.flags"))
        {
            var t = Text("VISÉ · RECHARGE", 10, Color.FromRgb(0xFA, 0xCC, 0x15), true);
            dc.DrawText(t, new Point(box.Right + 12, box.Y));
        }
        double bottomY = box.Bottom + (PrivateClient.Get("esp.health.pos") == "Dessous" && PrivateClient.On("esp.health") ? 12 : 4);
        if (PrivateClient.On("esp.weapon"))
        {
            string ammo = PrivateClient.On("esp.ammo") ? "  12/20" : "";
            var t = Text("Pistolet" + ammo, 11, Color.FromRgb(0xE5, 0xE7, 0xEB));
            dc.DrawText(t, new Point(box.X + box.Width / 2 - t.Width / 2, bottomY));
            bottomY += t.Height;
        }
        if (PrivateClient.On("esp.distance"))
        {
            var t = Text("12 m", 11, Color.FromRgb(0x9C, 0xA3, 0xAF));
            dc.DrawText(t, new Point(box.X + box.Width / 2 - t.Width / 2, bottomY));
        }

        DrawFooter(dc, w, h);
    }

    private void DrawFooter(DrawingContext dc, double w, double h)
    {
        var t = Text("Glisser pour tourner  ·  Molette pour zoomer", 11, Color.FromRgb(0x8E, 0x8E, 0x99));
        dc.DrawText(t, new Point(w / 2 - t.Width / 2, h - t.Height - 8));
    }

    /// <summary>Le mannequin : capsules pour les membres, tête ronde, sans visage.</summary>
    private static void DrawBody(DrawingContext dc, Func<int, Point> J, double scale, Pen? outline, double extra, Brush? fill, bool wire = false)
    {
        foreach (var (a, b, width) in Bones)
        {
            double thick = (width + extra) * scale;
            if (wire)
            {
                // Contour du membre seulement (fil de fer).
                var pa = J(a); var pb = J(b);
                var dir = pb - pa;
                if (dir.Length < 0.1) continue;
                dir.Normalize();
                var n = new Vector(-dir.Y, dir.X) * thick / 2;
                dc.DrawLine(outline!, pa + n, pb + n);
                dc.DrawLine(outline!, pa - n, pb - n);
                dc.DrawEllipse(null, outline, pa, thick / 2, thick / 2);
                continue;
            }
            var pen = new Pen(fill ?? outline!.Brush, thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            pen.Freeze();
            dc.DrawLine(pen, J(a), J(b));
        }
        double r = (19 + extra / 2) * scale;
        if (wire) dc.DrawEllipse(null, outline, J(0), r, r * 1.12);
        else dc.DrawEllipse(fill ?? outline!.Brush, null, J(0), r, r * 1.12);
    }

    private static void DrawCorners(DrawingContext dc, Pen pen, Rect r)
    {
        double lx = r.Width * 0.28, ly = r.Height * 0.16;
        dc.DrawLine(pen, r.TopLeft, new Point(r.Left + lx, r.Top)); dc.DrawLine(pen, r.TopLeft, new Point(r.Left, r.Top + ly));
        dc.DrawLine(pen, r.TopRight, new Point(r.Right - lx, r.Top)); dc.DrawLine(pen, r.TopRight, new Point(r.Right, r.Top + ly));
        dc.DrawLine(pen, r.BottomLeft, new Point(r.Left + lx, r.Bottom)); dc.DrawLine(pen, r.BottomLeft, new Point(r.Left, r.Bottom - ly));
        dc.DrawLine(pen, r.BottomRight, new Point(r.Right - lx, r.Bottom)); dc.DrawLine(pen, r.BottomRight, new Point(r.Right, r.Bottom - ly));
    }
}
