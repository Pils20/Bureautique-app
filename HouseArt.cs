using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using static BureautiqueApp.AvatarView;

namespace BureautiqueApp;

/// <summary>
/// Dessins de « Ma maison » : la pièce, les coins sales à nettoyer (toiles d'araignée, meubles cassés…)
/// et les meubles / décos de la boutique. Pièce de 1000 × 600 : le mur va jusqu'à y = 380, le sol en dessous.
/// Chaque objet se dessine dans sa propre boîte (W × H) ; formes et pinceaux sont en cache (voir AvatarView).
/// </summary>
public static class HouseArt
{
    public const double RoomW = 1000, RoomH = 600, FloorY = 380;

    /// <summary>Layer : wall (accroché au mur), floor (posé au sol), rug (au sol, sous tout le reste), any (petit objet, partout).</summary>
    public sealed record ItemInfo(string Key, string Layer, double W, double H);

    public static readonly Dictionary<string, ItemInfo> Items = new()
    {
        ["fur_table"] = new("fur_table", "floor", 140, 62),
        ["fur_armchair"] = new("fur_armchair", "floor", 110, 120),
        ["fur_bookshelf"] = new("fur_bookshelf", "floor", 110, 210),
        ["fur_desk"] = new("fur_desk", "floor", 180, 110),
        ["fur_wardrobe"] = new("fur_wardrobe", "floor", 130, 230),
        ["fur_chair"] = new("fur_chair", "floor", 80, 130),
        ["fur_bed"] = new("fur_bed", "floor", 230, 120),
        ["fur_tv"] = new("fur_tv", "floor", 190, 145),
        ["fur_sofa"] = new("fur_sofa", "floor", 240, 120),
        ["fur_setup"] = new("fur_setup", "floor", 200, 175),
        ["dec_plant"] = new("dec_plant", "any", 60, 110),
        ["dec_poster"] = new("dec_poster", "wall", 90, 120),
        ["dec_clock"] = new("dec_clock", "wall", 70, 70),
        ["dec_lights"] = new("dec_lights", "wall", 260, 44),
        ["dec_lavalamp"] = new("dec_lavalamp", "any", 36, 90),
        ["dec_rug"] = new("dec_rug", "rug", 240, 64),
        ["dec_plush"] = new("dec_plush", "any", 60, 58),
        ["dec_painting"] = new("dec_painting", "wall", 130, 96),
        ["dec_guitar"] = new("dec_guitar", "floor", 60, 150),
        ["dec_aquarium"] = new("dec_aquarium", "floor", 140, 112),
    };

    /// <summary>Les coins sales (même liste que le serveur) et la zone qu'ils occupent dans la pièce.</summary>
    public static readonly (string Spot, Rect Area)[] Spots =
    {
        ("web_tl", new Rect(0, 0, 170, 150)),
        ("web_tr", new Rect(830, 0, 170, 150)),
        ("web_mid", new Rect(250, 0, 90, 175)),
        ("board_window", new Rect(400, 72, 200, 186)),
        ("crack", new Rect(640, 120, 150, 190)),
        ("broken_shelf", new Rect(835, 240, 150, 190)),
        ("broken_sofa", new Rect(520, 378, 260, 152)),
        ("broken_table", new Rect(150, 420, 180, 110)),
        ("hole_floor", new Rect(360, 430, 150, 62)),
        ("trash", new Rect(300, 500, 170, 96)),
        ("broken_lamp", new Rect(30, 505, 160, 80)),
        ("dust_1", new Rect(640, 548, 120, 46)),
        ("dust_2", new Rect(860, 470, 110, 46)),
    };

    /// <summary>Objets qui bougent (horloge, aquarium, lampe à lave, guirlande) : redessinés quelques fois par seconde.</summary>
    public static bool Animated(string item) => item is "dec_clock" or "dec_aquarium" or "dec_lavalamp" or "dec_lights" or "fur_setup";

    private static readonly Brush Glass = Frozen(new LinearGradientBrush(Color.FromArgb(150, 0x7D, 0xD3, 0xFC), Color.FromArgb(200, 0x03, 0x69, 0xA1), 90));
    private static readonly Brush Sky = Frozen(new LinearGradientBrush(Color.FromRgb(0x7D, 0xC4, 0xF5), Color.FromRgb(0xD6, 0xEE, 0xFF), 90));
    private static readonly Brush Screen = Frozen(new LinearGradientBrush(Color.FromRgb(0x1E, 0x3A, 0x8A), Color.FromRgb(0x6D, 0x28, 0xD9), 35));
    private static readonly Brush Web = Frozen(new SolidColorBrush(Color.FromArgb(170, 0xE5, 0xE7, 0xEB)));
    private static readonly Pen WebPen = new(Frozen(new SolidColorBrush(Color.FromArgb(170, 0xE5, 0xE7, 0xEB))), 1.1);
    private static readonly Brush Dust = Frozen(new RadialGradientBrush(Color.FromArgb(230, 0x9C, 0x92, 0x86), Color.FromArgb(0, 0x9C, 0x92, 0x86)));
    private static readonly Brush HoleBrush = Frozen(new RadialGradientBrush(Color.FromRgb(0x05, 0x04, 0x03), Color.FromRgb(0x2A, 0x1C, 0x10)));
    private static readonly Brush WallBrush = Frozen(new LinearGradientBrush(Color.FromRgb(0xE4, 0xD3, 0xB4), Color.FromRgb(0xC9, 0xB3, 0x8E), 90));
    private static readonly Brush FloorBrush = Frozen(new LinearGradientBrush(Color.FromRgb(0x8E, 0x5E, 0x37), Color.FromRgb(0xB0, 0x7A, 0x4C), 90));
    private static readonly Brush LampGlow = Frozen(new RadialGradientBrush(Color.FromArgb(120, 0xFD, 0xE6, 0x8A), Color.FromArgb(0, 0xFD, 0xE6, 0x8A)));

    static HouseArt() { WebPen.Freeze(); }

    // =====================================================================
    //  La pièce (fond)
    // =====================================================================

    public static void DrawRoom(DrawingContext dc)
    {
        dc.DrawRectangle(WallBrush, null, new Rect(0, 0, RoomW, FloorY));
        for (double x = 0; x < RoomW; x += 50) dc.DrawRectangle(B("#D3BF9C"), null, new Rect(x + 22, 0, 6, FloorY));   // rayures du papier peint
        dc.DrawRectangle(B("#8A6A45"), null, new Rect(0, 0, RoomW, 12));   // moulure du plafond
        dc.DrawRectangle(FloorBrush, null, new Rect(0, FloorY, RoomW, RoomH - FloorY));
        for (double y = FloorY + 28; y < RoomH; y += 30) dc.DrawLine(P("#6B4426", 1.6), new Point(0, y), new Point(RoomW, y));
        for (int row = 0; row < 8; row++)
            for (double x = (row % 2) * 90 + 40; x < RoomW; x += 180)
                dc.DrawLine(P("#6B4426", 1.4), new Point(x, FloorY + row * 30 - 2), new Point(x, FloorY + row * 30 + 26));
        dc.DrawRectangle(V("#F5F0E6"), null, new Rect(0, FloorY - 12, RoomW, 14));   // plinthe

        // Fenêtre.
        dc.DrawRoundedRectangle(B("#F5F0E6"), L("#C8BBA5", 2), new Rect(416, 86, 168, 158), 6, 6);
        dc.DrawRectangle(Sky, null, new Rect(428, 98, 144, 134));
        dc.DrawEllipse(B("#FFFFFF"), null, new Point(470, 140), 20, 9);
        dc.DrawEllipse(B("#FFFFFF"), null, new Point(488, 134), 15, 10);
        dc.DrawEllipse(B("#FFFFFF"), null, new Point(540, 190), 14, 6);
        dc.DrawLine(P("#F5F0E6", 6), new Point(500, 98), new Point(500, 232));
        dc.DrawLine(P("#F5F0E6", 6), new Point(428, 165), new Point(572, 165));
        dc.DrawRectangle(V("#E7DCC8"), null, new Rect(408, 242, 184, 10));

        // Porte.
        dc.DrawRoundedRectangle(V("#7C4A25"), L("#7C4A25", 2), new Rect(52, 190, 106, 190), 4, 4);
        dc.DrawRectangle(B("#7C4A25", 0.15), null, new Rect(66, 206, 78, 70));
        dc.DrawRectangle(B("#7C4A25", 0.15), null, new Rect(66, 290, 78, 76));
        dc.DrawEllipse(R("#FACC15"), null, new Point(144, 290), 5, 5);
    }

    // =====================================================================
    //  Les coins sales
    // =====================================================================

    public static void DrawSpot(DrawingContext dc, string spot, double w, double h)
    {
        switch (spot)
        {
            case "web_tl":
            case "web_tr":
                if (spot == "web_tr") dc.PushTransform(new ScaleTransform(-1, 1, w / 2, 0));
                for (int i = 0; i <= 6; i++)
                {
                    double a = i / 6.0 * Math.PI / 2;
                    dc.DrawLine(WebPen, new Point(0, 0), new Point(Math.Cos(a) * 160, Math.Sin(a) * 145));
                }
                for (int ring = 1; ring <= 5; ring++)
                {
                    double r = ring * 28;
                    var fig = new StreamGeometry();
                    using (var g = fig.Open())
                    {
                        g.BeginFigure(new Point(r, 0), false, false);
                        for (int i = 1; i <= 6; i++)
                        {
                            double a = i / 6.0 * Math.PI / 2, mid = (i - 0.5) / 6.0 * Math.PI / 2;
                            g.QuadraticBezierTo(new Point(Math.Cos(mid) * r * 0.8, Math.Sin(mid) * r * 0.8), new Point(Math.Cos(a) * r, Math.Sin(a) * r), true, true);
                        }
                    }
                    fig.Freeze();
                    dc.DrawGeometry(null, WebPen, fig);
                }
                if (spot == "web_tr") dc.Pop();
                break;
            case "web_mid":
                dc.DrawLine(WebPen, new Point(45, 0), new Point(45, 110));
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4;
                    dc.DrawLine(WebPen, new Point(45, 120), new Point(45 + Math.Cos(a) * 40, 120 + Math.Sin(a) * 40));
                }
                foreach (double r in new[] { 12.0, 24.0, 36.0 }) dc.DrawEllipse(null, WebPen, new Point(45, 120), r, r);
                dc.DrawEllipse(B("#18181B"), null, new Point(45, 112), 6, 7);
                dc.DrawEllipse(B("#18181B"), null, new Point(45, 103), 4, 4);
                for (int i = 0; i < 4; i++)
                {
                    dc.DrawLine(P("#18181B", 1.4), new Point(41, 108 + i * 3), new Point(33, 102 + i * 6));
                    dc.DrawLine(P("#18181B", 1.4), new Point(49, 108 + i * 3), new Point(57, 102 + i * 6));
                }
                break;
            case "board_window":
                dc.DrawRectangle(B("#1F2937"), null, new Rect(28, 26, 144, 134));
                dc.DrawGeometry(B("#4B5563"), null, G("M 28,26 L 90,26 L 60,80 L 28,60 Z M 172,160 L 120,160 L 150,110 L 172,130 Z"));
                foreach (var (y, angle) in new[] { (40.0, -8.0), (88.0, 6.0), (136.0, -4.0) })
                {
                    dc.PushTransform(new RotateTransform(angle, 100, y + 10));
                    dc.DrawRectangle(V("#8B5A2B"), L("#8B5A2B", 1.6), new Rect(0, y, 200, 22));
                    dc.DrawLine(P("#6B4226", 1), new Point(10, y + 8), new Point(190, y + 8));
                    dc.DrawEllipse(B("#9CA3AF"), null, new Point(10, y + 11), 2.4, 2.4);
                    dc.DrawEllipse(B("#9CA3AF"), null, new Point(190, y + 11), 2.4, 2.4);
                    dc.Pop();
                }
                break;
            case "crack":
                dc.DrawGeometry(B("#9C8462"), null, G("M 20,20 L 120,10 L 140,70 L 110,120 L 130,180 L 40,170 L 10,110 Z"));
                dc.DrawGeometry(B("#7A6447"), null, G("M 40,40 L 100,35 L 110,90 L 60,110 Z"));
                dc.DrawGeometry(null, P("#3F3222", 2.4), G("M 75,0 L 70,40 L 85,70 L 65,110 L 80,150 L 70,190"));
                dc.DrawGeometry(null, P("#3F3222", 1.6), G("M 85,70 L 115,85 M 65,110 L 35,125"));
                dc.DrawGeometry(V("#E4D3B4"), L("#C9B38E", 1), G("M 120,10 Q 150,20 140,50 Q 132,30 118,28 Z"));
                break;
            case "broken_shelf":
                dc.PushTransform(new RotateTransform(-12, 75, 190));
                dc.DrawRectangle(V("#6B4226"), L("#6B4226"), new Rect(30, 20, 100, 170));
                dc.DrawRectangle(B("#3F2716"), null, new Rect(38, 28, 84, 154));
                dc.DrawRectangle(V("#8B5A2B"), null, new Rect(38, 80, 84, 7));
                dc.DrawGeometry(V("#8B5A2B"), null, G("M 38,130 L 80,130 L 70,140 L 38,137 Z"));
                dc.Pop();
                dc.PushTransform(new RotateTransform(70, 30, 180));
                dc.DrawRectangle(V("#7C3AED", 0.3), L("#7C3AED", 1), new Rect(10, 170, 26, 8));
                dc.Pop();
                dc.DrawRectangle(V("#B45309", 0.3), L("#B45309", 1), new Rect(100, 176, 30, 10));
                dc.DrawRectangle(V("#047857", 0.3), L("#047857", 1), new Rect(110, 166, 24, 10));
                break;
            case "broken_sofa":
                dc.DrawRoundedRectangle(V("#6B6157"), L("#6B6157"), new Rect(10, 30, 240, 80), 18, 18);
                dc.DrawRoundedRectangle(V("#7D7166"), L("#6B6157"), new Rect(0, 70, 260, 66), 16, 16);
                dc.DrawGeometry(B("#F5F5F4"), L("#D6D3D1", 1), G("M 60,80 Q 72,64 90,78 Q 100,92 84,98 Q 66,100 60,80 Z"));
                dc.DrawGeometry(B("#F5F5F4"), L("#D6D3D1", 1), G("M 170,50 Q 182,40 194,52 Q 190,62 176,62 Z"));
                dc.DrawGeometry(null, P("#9CA3AF", 2), G("M 120,96 Q 126,84 132,96 Q 138,108 144,96 Q 150,84 156,96"));
                dc.DrawRectangle(B("#3F3A35"), null, new Rect(20, 136, 10, 14));
                dc.DrawGeometry(B("#3F3A35"), null, G("M 230,136 L 240,136 L 246,150 L 236,150 Z"));
                break;
            case "broken_table":
                dc.PushTransform(new RotateTransform(9, 160, 100));
                dc.DrawRoundedRectangle(V("#7C4A25"), L("#7C4A25"), new Rect(10, 40, 160, 16), 4, 4);
                dc.DrawRectangle(V("#6B3F1F"), null, new Rect(22, 56, 10, 50));
                dc.DrawRectangle(V("#6B3F1F"), null, new Rect(148, 56, 10, 24));
                dc.Pop();
                dc.PushTransform(new RotateTransform(80, 150, 100));
                dc.DrawRectangle(V("#6B3F1F"), null, new Rect(130, 96, 10, 34));
                dc.Pop();
                break;
            case "hole_floor":
                dc.DrawGeometry(HoleBrush, null, G("M 10,30 L 30,8 L 70,14 L 120,4 L 142,28 L 128,54 L 80,58 L 30,52 Z"));
                dc.DrawGeometry(V("#A0703F"), L("#6B4426", 1.2), G("M 30,8 L 70,14 L 56,24 Z M 120,4 L 142,28 L 126,22 Z M 80,58 L 128,54 L 104,46 Z"));
                break;
            case "trash":
                dc.DrawRectangle(V("#B88A55"), L("#8A6436"), new Rect(10, 30, 70, 60));
                dc.DrawLine(P("#8A6436", 1.4), new Point(45, 30), new Point(45, 52));
                dc.PushTransform(new RotateTransform(-10, 100, 60));
                dc.DrawRectangle(V("#C49A63"), L("#8A6436"), new Rect(70, 10, 56, 48));
                dc.Pop();
                dc.DrawEllipse(V("#1F2937"), L("#111827"), new Point(130, 72), 30, 22);
                dc.DrawGeometry(V("#1F2937"), null, G("M 124,50 L 130,40 L 136,50 Z"));
                dc.DrawEllipse(B("#E5E7EB"), L("#9CA3AF", 1), new Point(95, 88), 8, 5);
                break;
            case "broken_lamp":
                dc.DrawGeometry(null, P("#52525B", 4), G("M 20,60 L 110,50"));
                dc.DrawEllipse(V("#3F3F46"), L("#3F3F46"), new Point(18, 62), 14, 6);
                dc.PushTransform(new RotateTransform(-70, 120, 46));
                dc.DrawGeometry(V("#D6C29A"), L("#A08A60"), G("M 100,30 L 140,30 L 150,62 L 90,62 Z"));
                dc.Pop();
                dc.DrawGeometry(B("#E7E5E4"), null, G("M 130,70 L 136,66 L 138,72 Z M 142,74 L 150,70 L 148,76 Z"));
                break;
            case "dust_1":
            case "dust_2":
                dc.DrawEllipse(Dust, null, new Point(w * 0.35, h * 0.65), w * 0.35, h * 0.4);
                dc.DrawEllipse(Dust, null, new Point(w * 0.65, h * 0.7), w * 0.3, h * 0.32);
                dc.DrawEllipse(B("#6B6158"), null, new Point(w * 0.5, h * 0.75), 3, 2);
                break;
        }
    }

    // =====================================================================
    //  Meubles et décos
    // =====================================================================

    public static void DrawItem(DrawingContext dc, string item, double t)
    {
        switch (item)
        {
            case "fur_table":
                dc.DrawRoundedRectangle(V("#A0673A"), L("#A0673A"), new Rect(0, 14, 140, 14), 6, 6);
                dc.DrawRectangle(V("#7C4A25"), null, new Rect(12, 28, 10, 34));
                dc.DrawRectangle(V("#7C4A25"), null, new Rect(118, 28, 10, 34));
                dc.DrawRoundedRectangle(V("#F5F5F4"), L("#D6D3D1", 1.2), new Rect(84, 0, 16, 15), 3, 3);   // tasse
                dc.DrawGeometry(null, L("#D6D3D1", 1.6), G("M 100,4 Q 106,7 100,11"));
                break;
            case "fur_armchair":
                dc.DrawRoundedRectangle(V("#0D9488"), L("#0D9488"), new Rect(14, 0, 82, 80), 20, 20);
                dc.DrawRoundedRectangle(V("#14B8A6"), L("#0D9488"), new Rect(10, 62, 90, 36), 12, 12);
                dc.DrawRoundedRectangle(V("#0F766E"), L("#0F766E"), new Rect(0, 44, 24, 60), 10, 10);
                dc.DrawRoundedRectangle(V("#0F766E"), L("#0F766E"), new Rect(86, 44, 24, 60), 10, 10);
                dc.DrawRectangle(B("#3F2716"), null, new Rect(12, 104, 8, 16));
                dc.DrawRectangle(B("#3F2716"), null, new Rect(90, 104, 8, 16));
                break;
            case "fur_bookshelf":
                dc.DrawRectangle(V("#8B5A2B"), L("#6B4226"), new Rect(0, 0, 110, 210));
                dc.DrawRectangle(B("#5C3A1C"), null, new Rect(8, 8, 94, 194));
                string[] books = { "#E5484D", "#3B82F6", "#FACC15", "#22C55E", "#8B5CF6", "#F97316", "#EC4899", "#14B8A6" };
                for (int shelf = 0; shelf < 4; shelf++)
                {
                    double y = 8 + shelf * 49;
                    dc.DrawRectangle(V("#8B5A2B"), null, new Rect(8, y + 43, 94, 6));
                    double x = 12;
                    for (int i = 0; i < 6 && x < 96; i++)
                    {
                        double bw = 9 + (i * 7 + shelf * 3) % 6, bh = 30 + (i * 5 + shelf) % 12;
                        dc.DrawRectangle(V(books[(i + shelf * 3) % books.Length]), null, new Rect(x, y + 43 - bh, bw, bh));
                        x += bw + 2;
                    }
                }
                break;
            case "fur_desk":
                dc.DrawRoundedRectangle(V("#D4A373"), L("#A0703F"), new Rect(0, 0, 180, 14), 4, 4);
                dc.DrawRectangle(V("#C08A5A"), L("#A0703F"), new Rect(118, 14, 56, 96));
                for (int i = 0; i < 3; i++)
                {
                    dc.DrawRectangle(null, L("#A0703F", 1.2), new Rect(122, 18 + i * 30, 48, 26));
                    dc.DrawRoundedRectangle(B("#5C3A1C"), null, new Rect(140, 29 + i * 30, 12, 4), 2, 2);
                }
                dc.DrawRectangle(V("#A0703F"), null, new Rect(8, 14, 8, 96));
                break;
            case "fur_wardrobe":
                dc.DrawRoundedRectangle(V("#9A6B43"), L("#6B4426"), new Rect(0, 8, 130, 222), 4, 4);
                dc.DrawRectangle(V("#6B4426"), null, new Rect(-4, 0, 138, 12));
                dc.DrawRectangle(null, L("#6B4426", 1.4), new Rect(10, 20, 52, 196));
                dc.DrawRectangle(null, L("#6B4426", 1.4), new Rect(68, 20, 52, 196));
                dc.DrawEllipse(R("#FACC15"), null, new Point(56, 120), 3.5, 3.5);
                dc.DrawEllipse(R("#FACC15"), null, new Point(74, 120), 3.5, 3.5);
                break;
            case "fur_chair":
                dc.DrawRoundedRectangle(V("#18181B"), L("#18181B"), new Rect(12, 0, 56, 72), 14, 14);
                dc.DrawRectangle(V("#E5484D"), null, new Rect(24, 6, 8, 60));
                dc.DrawRectangle(V("#E5484D"), null, new Rect(48, 6, 8, 60));
                dc.DrawRoundedRectangle(V("#27272A"), L("#18181B"), new Rect(6, 68, 68, 18), 8, 8);
                dc.DrawRectangle(B("#3F3F46"), null, new Rect(36, 86, 8, 26));
                dc.DrawLine(P("#3F3F46", 5), new Point(10, 118), new Point(70, 118));
                foreach (double x in new[] { 10.0, 40.0, 70.0 }) dc.DrawEllipse(B("#18181B"), null, new Point(x, 124), 5, 5);
                break;
            case "fur_bed":
                dc.DrawRoundedRectangle(V("#7C4A25"), L("#5C3A1C"), new Rect(0, 0, 26, 120), 8, 8);
                dc.DrawRoundedRectangle(V("#F5F5F4"), L("#D6D3D1"), new Rect(20, 50, 206, 40), 10, 10);
                dc.DrawRoundedRectangle(V("#3B82F6"), L("#2563EB"), new Rect(80, 46, 150, 48), 12, 12);
                dc.DrawLine(P("#93C5FD", 2), new Point(90, 58), new Point(222, 58));
                dc.DrawRoundedRectangle(V("#FFFFFF"), L("#D6D3D1", 1.4), new Rect(30, 34, 48, 24), 10, 10);
                dc.DrawRectangle(V("#7C4A25"), null, new Rect(20, 90, 210, 14));
                dc.DrawRectangle(B("#5C3A1C"), null, new Rect(216, 104, 10, 16));
                break;
            case "fur_tv":
                dc.DrawRoundedRectangle(V("#27272A"), L("#18181B"), new Rect(10, 0, 170, 96), 6, 6);
                dc.DrawRectangle(Screen, null, new Rect(17, 7, 156, 82));
                dc.DrawGeometry(B("#FFFFFF", 0), null, G("M 30,15 L 60,15 L 40,40 Z"));
                dc.DrawRectangle(B("#18181B"), null, new Rect(85, 96, 20, 6));
                dc.DrawRoundedRectangle(V("#E7E5E4"), L("#A8A29E"), new Rect(0, 102, 190, 40), 4, 4);
                dc.DrawLine(L("#A8A29E", 1.2), new Point(95, 106), new Point(95, 138));
                dc.DrawRoundedRectangle(B("#78716C"), null, new Rect(40, 118, 16, 4), 2, 2);
                dc.DrawRoundedRectangle(B("#78716C"), null, new Rect(134, 118, 16, 4), 2, 2);
                break;
            case "fur_sofa":
                dc.DrawRoundedRectangle(V("#7C3AED"), L("#6D28D9"), new Rect(14, 4, 212, 70), 20, 20);
                dc.DrawRoundedRectangle(V("#8B5CF6"), L("#6D28D9"), new Rect(20, 56, 98, 40), 12, 12);
                dc.DrawRoundedRectangle(V("#8B5CF6"), L("#6D28D9"), new Rect(122, 56, 98, 40), 12, 12);
                dc.DrawRoundedRectangle(V("#6D28D9"), L("#5B21B6"), new Rect(0, 36, 30, 70), 12, 12);
                dc.DrawRoundedRectangle(V("#6D28D9"), L("#5B21B6"), new Rect(210, 36, 30, 70), 12, 12);
                dc.DrawRoundedRectangle(V("#FACC15"), L("#CA8A04", 1.2), new Rect(36, 30, 34, 30), 8, 8);
                dc.DrawRectangle(B("#3F2716"), null, new Rect(14, 104, 8, 16));
                dc.DrawRectangle(B("#3F2716"), null, new Rect(218, 104, 8, 16));
                break;
            case "fur_setup":
                double hue = t * 60 % 360;
                dc.DrawRoundedRectangle(V("#27272A"), L("#18181B"), new Rect(0, 92, 200, 12), 4, 4);
                dc.DrawRectangle(B("#18181B"), null, new Rect(8, 104, 8, 70));
                dc.DrawRectangle(B("#18181B"), null, new Rect(184, 104, 8, 70));
                foreach (double x in new[] { 18.0, 98.0 })
                {
                    dc.DrawRoundedRectangle(V("#18181B"), null, new Rect(x, 14, 76, 50), 4, 4);
                    dc.DrawRectangle(Screen, null, new Rect(x + 4, 18, 68, 42));
                    dc.DrawRectangle(B("#3F3F46"), null, new Rect(x + 34, 64, 8, 22));
                    dc.DrawRoundedRectangle(B("#3F3F46"), null, new Rect(x + 22, 84, 32, 8), 3, 3);
                }
                for (int i = 0; i < 5; i++) dc.DrawLine(P("#A5F3FC", 1.6), new Point(26, 26 + i * 6), new Point(26 + 10 + (i * 13 % 30), 26 + i * 6));
                dc.DrawRoundedRectangle(V("#18181B"), L("#09090B"), new Rect(160, 116, 34, 58), 4, 4);   // tour
                dc.DrawRoundedRectangle(new SolidColorBrush(HueColor(hue)), null, new Rect(165, 122, 4, 46), 2, 2);
                dc.DrawRoundedRectangle(B("#3F3F46"), null, new Rect(50, 84, 60, 8), 2, 2);   // clavier
                dc.DrawLine(new Pen(new SolidColorBrush(HueColor(hue + 120)), 2), new Point(52, 92), new Point(108, 92));
                break;
            case "dec_plant":
                dc.DrawGeometry(V("#15803D"), L("#15803D", 1.2), G("M 30,62 Q 4,40 8,14 Q 24,30 30,62 Z"));
                dc.DrawGeometry(V("#16A34A"), L("#15803D", 1.2), G("M 30,62 Q 34,20 30,0 Q 44,26 30,62 Z"));
                dc.DrawGeometry(V("#22C55E"), L("#15803D", 1.2), G("M 30,62 Q 56,42 54,18 Q 38,32 30,62 Z"));
                dc.DrawGeometry(V("#C2410C"), L("#9A3412"), G("M 12,62 L 48,62 L 44,110 L 16,110 Z"));
                dc.DrawRectangle(V("#9A3412"), null, new Rect(10, 60, 40, 8));
                break;
            case "dec_poster":
                dc.DrawRectangle(V("#1E1B4B"), L("#312E81"), new Rect(0, 0, 90, 120));
                dc.DrawEllipse(B("#F97316"), null, new Point(45, 52), 20, 20);
                dc.DrawGeometry(V("#7C3AED"), null, G("M 0,96 L 26,62 L 44,84 L 62,58 L 90,96 L 90,120 L 0,120 Z"));
                dc.DrawRectangle(B("#FDE68A", 0), null, new Rect(36, -4, 18, 8));
                break;
            case "dec_clock":
                dc.DrawEllipse(R("#F5F5F4"), L("#78716C", 3), new Point(35, 35), 32, 32);
                for (int i = 0; i < 12; i++)
                {
                    double a = i * Math.PI / 6;
                    dc.DrawLine(P("#57534E", i % 3 == 0 ? 2.4 : 1.2), new Point(35 + Math.Sin(a) * 24, 35 - Math.Cos(a) * 24), new Point(35 + Math.Sin(a) * 28, 35 - Math.Cos(a) * 28));
                }
                var now = DateTime.Now;
                double hA = (now.Hour % 12 + now.Minute / 60.0) * Math.PI / 6, mA = (now.Minute + now.Second / 60.0) * Math.PI / 30, sA = now.Second * Math.PI / 30;
                dc.DrawLine(P("#1C1917", 3), new Point(35, 35), new Point(35 + Math.Sin(hA) * 14, 35 - Math.Cos(hA) * 14));
                dc.DrawLine(P("#1C1917", 2), new Point(35, 35), new Point(35 + Math.Sin(mA) * 21, 35 - Math.Cos(mA) * 21));
                dc.DrawLine(P("#E5484D", 1), new Point(35, 35), new Point(35 + Math.Sin(sA) * 24, 35 - Math.Cos(sA) * 24));
                dc.DrawEllipse(B("#1C1917"), null, new Point(35, 35), 2.5, 2.5);
                break;
            case "dec_lights":
                dc.DrawGeometry(null, P("#14532D", 1.6), G("M 0,6 Q 65,34 130,8 Q 195,34 260,6"));
                string[] bulbs = { "#F43F5E", "#FACC15", "#22C55E", "#3B82F6", "#A855F7" };
                for (int i = 0; i < 12; i++)
                {
                    double x = 10 + i * 21.5, seg = x < 130 ? x / 130 : (x - 130) / 130;
                    double y = 6 + Math.Sin(seg * Math.PI) * 14 + 6;
                    bool on = ((int)(t * 2) + i) % 3 != 0;
                    var c = bulbs[i % bulbs.Length];
                    if (on) dc.DrawEllipse(LightGlow(c), null, new Point(x, y + 4), 12, 12);
                    dc.DrawEllipse(B(c, on ? -0.2 : 0.35), null, new Point(x, y + 4), 4, 5.5);
                }
                break;
            case "dec_lavalamp":
                dc.DrawEllipse(LampGlow, null, new Point(18, 44), 34, 40);
                dc.DrawGeometry(V("#A855F7", -0.3), L("#7E22CE", 1.2), G("M 10,14 L 26,14 L 32,66 L 4,66 Z"));
                for (int i = 0; i < 3; i++)
                {
                    double y = 40 + Math.Sin(t * 0.8 + i * 2.1) * 20;
                    dc.DrawEllipse(B("#F97316"), null, new Point(18 + Math.Sin(t + i) * 3, y), 4.5 - i * 0.8, 5.5 - i * 0.8);
                }
                dc.DrawRectangle(V("#3F3F46"), null, new Rect(12, 6, 12, 8));
                dc.DrawGeometry(V("#3F3F46"), L("#27272A", 1), G("M 4,66 L 32,66 L 36,90 L 0,90 Z"));
                break;
            case "dec_rug":
                dc.DrawEllipse(V("#BE123C"), L("#9F1239"), new Point(120, 32), 120, 30);
                dc.DrawEllipse(null, P("#FDE68A", 3), new Point(120, 32), 100, 22);
                dc.DrawEllipse(V("#FB7185"), null, new Point(120, 32), 60, 12);
                break;
            case "dec_plush":
                dc.DrawGeometry(R("#E5484D"), L("#E5484D"), G("M 4,58 Q 0,20 30,18 Q 60,20 56,58 Z"));
                dc.DrawEllipse(B("#1F1B24"), null, new Point(22, 38), 2.4, 3.2);
                dc.DrawEllipse(B("#1F1B24"), null, new Point(38, 38), 2.4, 3.2);
                dc.DrawGeometry(null, P("#1F1B24", 1.6), G("M 26,46 Q 30,50 34,46"));
                dc.DrawEllipse(B("#FDA4AF"), null, new Point(16, 46), 3.5, 2);
                dc.DrawEllipse(B("#FDA4AF"), null, new Point(44, 46), 3.5, 2);
                break;
            case "dec_painting":
                dc.DrawRectangle(V("#CA8A04"), L("#A16207", 2), new Rect(0, 0, 130, 96));
                dc.DrawRectangle(Sky, null, new Rect(10, 10, 110, 76));
                dc.DrawGeometry(V("#22C55E"), null, G("M 10,70 Q 40,50 70,66 Q 95,52 120,64 L 120,86 L 10,86 Z"));
                dc.DrawEllipse(B("#FACC15"), null, new Point(96, 28), 9, 9);
                dc.DrawGeometry(V("#2563EB"), null, G("M 10,80 Q 60,72 120,82 L 120,86 L 10,86 Z"));
                break;
            case "dec_guitar":
                dc.PushTransform(new RotateTransform(-14, 30, 150));
                dc.DrawRectangle(V("#3F2716"), null, new Rect(26, 0, 8, 80));
                dc.DrawRoundedRectangle(V("#27272A"), null, new Rect(23, -6, 14, 14), 3, 3);
                dc.DrawGeometry(V("#EA580C"), L("#9A3412"), G("M 30,72 Q 10,72 12,96 Q 4,110 10,128 Q 20,148 30,148 Q 40,148 50,128 Q 56,110 48,96 Q 50,72 30,72 Z"));
                dc.DrawEllipse(B("#1C1917"), null, new Point(30, 108), 7, 7);
                dc.DrawRectangle(B("#1C1917"), null, new Rect(22, 128, 16, 4));
                for (int i = 0; i < 3; i++) dc.DrawLine(P("#E7E5E4", 0.6), new Point(28 + i * 2, 4), new Point(28 + i * 2, 130));
                dc.Pop();
                break;
            case "dec_aquarium":
                dc.DrawRoundedRectangle(V("#57534E"), L("#44403C"), new Rect(10, 82, 120, 30), 4, 4);
                dc.DrawRectangle(Glass, L("#0EA5E9", 1.4), new Rect(0, 0, 140, 84));
                dc.DrawRectangle(B("#FDE68A", 0.2), null, new Rect(1, 72, 138, 11));
                dc.DrawGeometry(V("#16A34A"), null, G("M 20,74 Q 14,50 22,30 Q 26,52 28,74 Z M 110,74 Q 118,46 112,24 Q 104,50 104,74 Z"));
                for (int i = 0; i < 3; i++)
                {
                    double fx = 70 + Math.Sin(t * 0.7 + i * 2.2) * 48, fy = 26 + i * 15 + Math.Sin(t * 1.3 + i) * 4;
                    bool right = Math.Cos(t * 0.7 + i * 2.2) > 0;
                    dc.PushTransform(new TranslateTransform(fx, fy));
                    if (!right) dc.PushTransform(new ScaleTransform(-1, 1));
                    dc.DrawGeometry(B(i == 1 ? "#FACC15" : "#F97316"), null, G("M -7,0 Q 0,-6 7,0 Q 0,6 -7,0 Z M -7,0 L -12,-4 L -12,4 Z"));
                    if (!right) dc.Pop();
                    dc.Pop();
                }
                dc.DrawLine(P("#FFFFFF", 2, 0), new Point(8, 6), new Point(8, 40));
                break;
        }
    }

    private static Color HueColor(double hue)
    {
        double h = (hue % 360 + 360) % 360 / 60, x = 1 - Math.Abs(h % 2 - 1);
        double r, g, b;
        switch ((int)h)
        {
            case 0: r = 1; g = x; b = 0; break;
            case 1: r = x; g = 1; b = 0; break;
            case 2: r = 0; g = 1; b = x; break;
            case 3: r = 0; g = x; b = 1; break;
            case 4: r = x; g = 0; b = 1; break;
            default: r = 1; g = 0; b = x; break;
        }
        return Color.FromRgb((byte)(r * 255), (byte)(g * 255), (byte)(b * 255));
    }

    private static readonly Dictionary<string, Brush> s_glows = new();

    private static Brush LightGlow(string hex)
    {
        if (s_glows.TryGetValue(hex, out var b)) return b;
        var c = C(hex);
        var brush = new RadialGradientBrush(Color.FromArgb(140, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B));
        brush.Freeze();
        return s_glows[hex] = brush;
    }
}

/// <summary>Un meuble / une déco, dessiné à la taille de l'élément (en gardant ses proportions).</summary>
public sealed class HouseItemView : FrameworkElement
{
    public string Item { get; }
    public bool Mirror { get; set; }
    public double Time { get; set; }
    /// <summary>Teinte rouge pendant un déplacement vers un endroit interdit.</summary>
    public bool Invalid { get; set; }

    private static readonly Brush InvalidTint = AvatarView.Frozen(new SolidColorBrush(Color.FromArgb(90, 0xEF, 0x44, 0x44)));

    public HouseItemView(string item) { Item = item; }

    protected override void OnRender(DrawingContext dc)
    {
        if (!HouseArt.Items.TryGetValue(Item, out var info) || ActualWidth < 2 || ActualHeight < 2) return;
        double k = Math.Min(ActualWidth / info.W, ActualHeight / info.H);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));   // zone cliquable
        dc.PushTransform(new TranslateTransform((ActualWidth - info.W * k) / 2, ActualHeight - info.H * k));
        dc.PushTransform(new ScaleTransform(k, k));
        if (Mirror) dc.PushTransform(new ScaleTransform(-1, 1, info.W / 2, 0));
        HouseArt.DrawItem(dc, Item, Time);
        if (Mirror) dc.Pop();
        dc.Pop();
        dc.Pop();
        if (Invalid) dc.DrawRoundedRectangle(InvalidTint, null, new Rect(0, 0, ActualWidth, ActualHeight), 8, 8);
    }
}

/// <summary>Un coin sale de la maison (taille = sa zone dans la pièce).</summary>
public sealed class HouseSpotView : FrameworkElement
{
    public string Spot { get; }
    public HouseSpotView(string spot) { Spot = spot; }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        HouseArt.DrawSpot(dc, Spot, ActualWidth, ActualHeight);
    }
}

/// <summary>Le fond de la pièce (mur, sol, fenêtre, porte), dessiné une fois.</summary>
public sealed class HouseRoomView : FrameworkElement
{
    public HouseRoomView() { Width = HouseArt.RoomW; Height = HouseArt.RoomH; }
    protected override void OnRender(DrawingContext dc) => HouseArt.DrawRoom(dc);
}

/// <summary>Façade d'une maison du Village (220 × 200) : couleur propre à chacun, abîmée tant qu'elle n'est pas nettoyée.</summary>
public sealed class HouseFacadeView : FrameworkElement
{
    private readonly string _color;
    private readonly double _clean;
    private readonly bool _lit;

    public HouseFacadeView(string color, double clean, bool lit) { _color = color; _clean = clean; _lit = lit; }

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 2) return;
        double k = Math.Min(ActualWidth / 220, ActualHeight / 200);
        dc.PushTransform(new ScaleTransform(k, k));
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 220, 200));
        bool shabby = _clean < 0.5;
        string wall = shabby ? "#8D8478" : _color;
        dc.DrawEllipse(FacadeShadow, null, new Point(110, 198), 110, 8);
        dc.DrawRectangle(AvatarView.B("#7A5C3E"), null, new Rect(150, 10, 18, 50));   // cheminée
        dc.DrawRectangle(AvatarView.V(wall), AvatarView.L(wall, 2), new Rect(20, 80, 180, 118));
        dc.DrawGeometry(AvatarView.V(shabby ? "#5B4636" : "#B5523B"), AvatarView.L("#B5523B", 2), AvatarView.G("M 4,86 L 110,6 L 216,86 Z"));
        // Porte.
        dc.DrawRoundedRectangle(AvatarView.V("#7C4A25"), AvatarView.L("#7C4A25", 1.6), new Rect(92, 130, 36, 68), 3, 3);
        dc.DrawEllipse(AvatarView.B("#FACC15"), null, new Point(122, 166), 2.6, 2.6);
        // Fenêtres : allumées si le propriétaire est en ligne.
        foreach (double x in new[] { 36.0, 144.0 })
        {
            dc.DrawRectangle(AvatarView.B(_lit ? "#FDE68A" : "#1E293B"), AvatarView.L("#F5F0E6", 3), new Rect(x, 104, 40, 36));
            dc.DrawLine(AvatarView.P("#F5F0E6", 2.4), new Point(x + 20, 104), new Point(x + 20, 140));
            dc.DrawLine(AvatarView.P("#F5F0E6", 2.4), new Point(x, 122), new Point(x + 40, 122));
            if (shabby)
            {
                dc.DrawLine(AvatarView.P("#8B5A2B", 6), new Point(x - 4, 108), new Point(x + 44, 136));
                dc.DrawLine(AvatarView.P("#8B5A2B", 6), new Point(x - 4, 136), new Point(x + 44, 108));
            }
        }
        if (shabby)
        {
            dc.DrawGeometry(null, AvatarView.P("#3F3222", 1.6), AvatarView.G("M 60,82 L 56,100 L 64,112 L 58,128"));
            dc.DrawGeometry(null, AvatarView.P("#E5E7EB", 1, 0), AvatarView.G("M 20,80 Q 30,92 20,104 M 20,80 Q 34,86 44,80 M 20,92 Q 28,88 32,80"));
        }
        else if (_clean >= 1)
        {
            // Maison toute propre : des fleurs devant.
            string[] flowers = { "#F43F5E", "#FACC15", "#A855F7", "#F97316" };
            for (int i = 0; i < 8; i++)
            {
                double fx = 26 + i * 8 + (i >= 4 ? 108 : 0);
                dc.DrawLine(AvatarView.P("#15803D", 1.4), new Point(fx, 198), new Point(fx, 190));
                dc.DrawEllipse(AvatarView.B(flowers[i % flowers.Length]), null, new Point(fx, 189), 3, 3);
            }
        }
        dc.Pop();
    }

    private static readonly Brush FacadeShadow = AvatarView.Frozen(new RadialGradientBrush(Color.FromArgb(70, 0, 0, 0), Color.FromArgb(0, 0, 0, 0)));
}
