using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace BureautiqueApp;

/// <summary>Le perso « Ma classe » (enregistré en JSON sur le serveur).</summary>
public sealed class AvatarData
{
    public string Skin { get; set; } = "#F2C29B";
    public string Hair { get; set; } = "short";        // short | long | spiky | bun | curly | mohawk | bald
    public string HairColor { get; set; } = "#3B2A20";
    public string Eyes { get; set; } = "round";        // round | happy | sleepy | sharp
    public string Mouth { get; set; } = "smile";       // smile | grin | neutral | open
    public string Top { get; set; } = "";              // "" = t-shirt ; sinon un objet de la boutique (top_hoodie…)
    public string TopColor { get; set; } = "#E5484D";
    public string PantsColor { get; set; } = "#2B2F3A";
    public string ShoesColor { get; set; } = "#EDEDF0";
    public string Hat { get; set; } = "";
    public string Face { get; set; } = "";
    public string Effect { get; set; } = "";
    public string Pet { get; set; } = "";

    public AvatarData Clone() => (AvatarData)MemberwiseClone();

    /// <summary>Retire ce qui n'est pas possédé (ex. perso modifié à la main) : seuls les objets achetés s'affichent.</summary>
    public AvatarData OnlyOwned(ICollection<string> owned)
    {
        var a = Clone();
        string Keep(string item) => item.Length == 0 || owned.Contains(item) ? item : "";
        a.Top = Keep(a.Top); a.Hat = Keep(a.Hat); a.Face = Keep(a.Face); a.Effect = Keep(a.Effect); a.Pet = Keep(a.Pet);
        return a;
    }

    public static readonly string[] Skins = { "#FCE0C8", "#F2C29B", "#D9A06E", "#B57A4A", "#8A5530", "#5C3A21" };
    public static readonly string[] HairColors = { "#1C1410", "#3B2A20", "#7A4A24", "#C68E3F", "#E8C468", "#C93A2F", "#E7E5E4", "#3B82F6", "#EC4899", "#22C55E" };
    public static readonly string[] Clothes = { "#E5484D", "#F97316", "#FACC15", "#22C55E", "#06B6D4", "#3B82F6", "#8B5CF6", "#EC4899", "#F5F5F4", "#6B7280", "#2B2F3A", "#111111" };
    public static readonly (string Key, string Name)[] HairStyles = { ("short", "Courts"), ("long", "Longs"), ("spiky", "En pics"), ("bun", "Chignon"), ("curly", "Bouclés"), ("mohawk", "Crête"), ("bald", "Rasé") };
    public static readonly (string Key, string Name)[] EyeStyles = { ("round", "Ronds"), ("happy", "Joyeux"), ("sleepy", "Endormis"), ("sharp", "Déterminés") };
    public static readonly (string Key, string Name)[] Mouths = { ("smile", "Sourire"), ("grin", "Grand sourire"), ("neutral", "Neutre"), ("open", "Étonné") };

    public static AvatarData Random(Random r) => new()
    {
        Skin = Skins[r.Next(Skins.Length)], Hair = HairStyles[r.Next(HairStyles.Length)].Key, HairColor = HairColors[r.Next(HairColors.Length)],
        Eyes = EyeStyles[r.Next(EyeStyles.Length)].Key, Mouth = Mouths[r.Next(Mouths.Length)].Key,
        TopColor = Clothes[r.Next(Clothes.Length)], PantsColor = Clothes[r.Next(Clothes.Length)], ShoesColor = Clothes[r.Next(Clothes.Length)],
    };
}

/// <summary>Les objets de la boutique que le launcher sait dessiner (le prix officiel est sur le serveur).</summary>
public static class AvatarShop
{
    public static readonly (string Slot, string Label)[] Slots =
        { ("hat", "Chapeau"), ("face", "Visage"), ("top", "Haut"), ("effect", "Effet"), ("pet", "Compagnon") };

    public static string SlotOf(string item) => item.Split('_')[0] switch
    {
        "hat" => "hat", "face" => "face", "top" => "top", "fx" => "effect", "pet" => "pet", _ => "",
    };

    public static string Get(AvatarData a, string slot) => slot switch
    {
        "hat" => a.Hat, "face" => a.Face, "top" => a.Top, "effect" => a.Effect, "pet" => a.Pet, _ => "",
    };

    public static void Set(AvatarData a, string slot, string item)
    {
        switch (slot)
        {
            case "hat": a.Hat = item; break;
            case "face": a.Face = item; break;
            case "top": a.Top = item; break;
            case "effect": a.Effect = item; break;
            case "pet": a.Pet = item; break;
        }
    }
}

/// <summary>
/// Dessin du perso, en pied (style Mii, dessin original). Peut marcher (jambes et bras qui se balancent),
/// regarder à gauche ou à droite, et dormir (hors ligne : grisé avec des « Z »).
/// Tout est dessiné en vectoriel : net à toutes les tailles.
/// </summary>
public sealed class AvatarView : FrameworkElement
{
    private AvatarData _data = new();
    public AvatarData Data { get => _data; set { _data = value ?? new(); InvalidateVisual(); } }

    /// <summary>Phase de marche (radians) : 0 = immobile.</summary>
    public double Walk { get; set; }
    public bool Walking { get; set; }
    public int Facing { get; set; } = 1;
    public bool Asleep { get; set; }
    public double Time { get; set; }

    public AvatarView()
    {
        IsHitTestVisible = true;
        SnapsToDevicePixels = false;
    }

    /// <summary>Redessine (après avoir changé Walk / Time / Facing).</summary>
    public void Refresh() => InvalidateVisual();

    private static readonly Dictionary<string, Brush> s_brushes = new();

    private static Brush B(string hex, double darken = 0)
    {
        string key = hex + "|" + darken.ToString(CultureInfo.InvariantCulture);
        if (s_brushes.TryGetValue(key, out var b)) return b;
        Color c;
        try { c = (Color)ColorConverter.ConvertFromString(hex); } catch { c = Colors.Gray; }
        if (darken != 0)
            c = darken > 0 ? Color.FromRgb((byte)(c.R * (1 - darken)), (byte)(c.G * (1 - darken)), (byte)(c.B * (1 - darken)))
                           : Color.FromRgb((byte)(c.R + (255 - c.R) * -darken), (byte)(c.G + (255 - c.G) * -darken), (byte)(c.B + (255 - c.B) * -darken));
        var brush = new SolidColorBrush(c);
        brush.Freeze();
        s_brushes[key] = brush;
        return brush;
    }

    private static Pen P(string hex, double width)
    {
        var pen = new Pen(B(hex), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pen;
    }

    private static readonly Dictionary<string, Geometry> s_geometries = new();

    /// <summary>Forme décrite en texte, lue une seule fois puis réutilisée (30 persos qui marchent = beaucoup d'images).</summary>
    private static Geometry G(string path)
    {
        if (s_geometries.TryGetValue(path, out var g)) return g;
        g = Geometry.Parse(path);
        g.Freeze();
        s_geometries[path] = g;
        return g;
    }

    private static readonly Pen Outline = P("#1F1B24", 2.2);
    private static readonly Pen Thin = P("#1F1B24", 1.6);
    private static readonly Pen TailPen = P("#F59E0B", 3);
    private static readonly Brush VisorBrush = Frozen(new LinearGradientBrush(Color.FromRgb(0x22, 0xD3, 0xEE), Color.FromRgb(0xA7, 0x8B, 0xFA), 0));
    private static readonly Brush AuraBrush = Frozen(new RadialGradientBrush(Color.FromArgb(150, 0xA7, 0x8B, 0xFA), Color.FromArgb(0, 0xA7, 0x8B, 0xFA)));
    private static readonly FormattedText JerseyNumber = Text("7", "Segoe UI Black", 16, "#F5F5F4");
    private static readonly FormattedText[] SleepZ = { Text("z", "Segoe UI Semibold", 10, "#E7E5E4"), Text("z", "Segoe UI Semibold", 13, "#E7E5E4"), Text("z", "Segoe UI Semibold", 16, "#E7E5E4") };

    private static Brush Frozen(Brush b) { b.Freeze(); return b; }

    private static FormattedText Text(string text, string font, double size, string color) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(font), size, B(color), 1.25);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 4 || h < 4) return;
        // Le perso est dessiné dans une boîte de 100 × 200, mise à l'échelle et centrée.
        double k = Math.Min(w / 100.0, h / 200.0);
        dc.PushTransform(new TranslateTransform((w - 100 * k) / 2, h - 200 * k));
        dc.PushTransform(new ScaleTransform(k, k));
        if (Asleep) dc.PushOpacity(0.55);
        DrawFigure(dc);
        if (Asleep) dc.Pop();
        if (Asleep) DrawZ(dc);
        dc.Pop();
        dc.Pop();
    }

    private void DrawFigure(DrawingContext dc)
    {
        var a = _data;
        double swing = Walking ? Math.Sin(Walk) : 0;
        double bob = Walking ? Math.Abs(Math.Sin(Walk)) * 2.5 : Math.Sin(Time * 2) * 0.8;

        // Effets derrière le perso.
        DrawEffectBehind(dc, a.Effect);

        // Ombre au sol.
        dc.DrawEllipse(B("#40000000"), null, new Point(50, 195), 24, 5);

        if (Facing < 0) dc.PushTransform(new ScaleTransform(-1, 1, 50, 0));
        dc.PushTransform(new TranslateTransform(0, -bob));

        // Jambes + chaussures.
        DrawLeg(dc, 41, swing * 22, a);
        DrawLeg(dc, 59, -swing * 22, a);

        // Bras arrière, corps, bras avant.
        DrawArm(dc, 31, -swing * 26, a, back: true);
        DrawBody(dc, a);
        DrawArm(dc, 69, swing * 26, a, back: false);

        // Cou + tête.
        dc.DrawRectangle(B(a.Skin, 0.08), null, new Rect(45, 84, 10, 10));
        DrawHead(dc, a);

        dc.Pop();
        if (Facing < 0) dc.Pop();

        // Compagnon à côté (ne se retourne pas avec le perso pour rester lisible).
        DrawPet(dc, a.Pet, swing);
        DrawEffectFront(dc, a.Effect);
    }

    // ----- Corps -----

    private static void DrawLeg(DrawingContext dc, double x, double angle, AvatarData a)
    {
        dc.PushTransform(new RotateTransform(angle, x, 132));
        dc.DrawRoundedRectangle(B(a.PantsColor), Outline, new Rect(x - 6.5, 128, 13, 52), 6, 6);
        dc.DrawRoundedRectangle(B(a.ShoesColor), Outline, new Rect(x - 8, 176, 19, 10), 5, 5);
        dc.Pop();
    }

    private static void DrawArm(DrawingContext dc, double x, double angle, AvatarData a, bool back)
    {
        string sleeve = a.Top == "top_suit" ? "#22252E" : a.TopColor;
        dc.PushTransform(new RotateTransform(angle, x, 98));
        dc.DrawRoundedRectangle(B(sleeve, back ? 0.15 : 0), Outline, new Rect(x - 6, 94, 12, 36), 6, 6);
        dc.DrawEllipse(B(a.Skin, back ? 0.1 : 0), Outline, new Point(x, 132), 6, 6);
        dc.Pop();
    }

    private static void DrawBody(DrawingContext dc, AvatarData a)
    {
        var rect = new Rect(30, 90, 40, 46);
        switch (a.Top)
        {
            case "top_hoodie":
                dc.DrawRoundedRectangle(B(a.TopColor), Outline, rect, 12, 12);
                dc.DrawRoundedRectangle(B(a.TopColor, 0.18), Thin, new Rect(38, 116, 24, 12), 4, 4);   // poche
                dc.DrawLine(P("#F5F5F4", 1.6), new Point(46, 94), new Point(45, 106));
                dc.DrawLine(P("#F5F5F4", 1.6), new Point(54, 94), new Point(55, 106));
                break;
            case "top_jacket":
                dc.DrawRoundedRectangle(B("#F5F5F4"), Outline, rect, 12, 12);
                dc.DrawRoundedRectangle(B(a.TopColor), null, new Rect(30, 90, 15, 46), 10, 10);
                dc.DrawRoundedRectangle(B(a.TopColor), null, new Rect(55, 90, 15, 46), 10, 10);
                dc.DrawRoundedRectangle(null, Outline, rect, 12, 12);
                dc.DrawLine(Thin, new Point(45, 92), new Point(45, 135));
                dc.DrawLine(Thin, new Point(55, 92), new Point(55, 135));
                break;
            case "top_jersey":
                dc.DrawRoundedRectangle(B(a.TopColor), Outline, rect, 12, 12);
                dc.DrawRectangle(B("#F5F5F4", 0), null, new Rect(31, 100, 38, 4));
                var number = JerseyNumber;
                dc.DrawText(number, new Point(50 - number.Width / 2, 106));
                break;
            case "top_suit":
                dc.DrawRoundedRectangle(B("#22252E"), Outline, rect, 12, 12);
                dc.DrawGeometry(B("#F5F5F4"), null, G("M 42,90 L 50,104 L 58,90 Z"));
                dc.DrawGeometry(B(a.TopColor), Thin, G("M 50,98 L 47,103 L 50,122 L 53,103 Z"));   // cravate
                break;
            default:
                dc.DrawRoundedRectangle(B(a.TopColor), Outline, rect, 12, 12);
                dc.DrawGeometry(null, Thin, G("M 43,90 Q 50,97 57,90"));   // col
                break;
        }
    }

    // ----- Tête -----

    private static void DrawHead(DrawingContext dc, AvatarData a)
    {
        var center = new Point(50, 58);
        if (a.Top == "top_hoodie") dc.DrawEllipse(B(a.TopColor, 0.12), Outline, new Point(50, 64), 33, 30);   // capuche
        DrawHairBack(dc, a);
        dc.DrawEllipse(B(a.Skin), Outline, new Point(20, 60), 5, 7);   // oreilles
        dc.DrawEllipse(B(a.Skin), Outline, new Point(80, 60), 5, 7);
        dc.DrawEllipse(B(a.Skin), Outline, center, 30, 30);
        dc.DrawEllipse(B("#F43F5E", -0.55), null, new Point(34, 68), 5, 3);   // joues
        dc.DrawEllipse(B("#F43F5E", -0.55), null, new Point(66, 68), 5, 3);
        DrawEyes(dc, a.Eyes);
        DrawMouth(dc, a.Mouth);
        DrawHairFront(dc, a);
        DrawFace(dc, a.Face);
        DrawHat(dc, a.Hat, a);
    }

    private static void DrawEyes(DrawingContext dc, string style)
    {
        var ink = B("#1F1B24");
        foreach (double x in new[] { 40.0, 60.0 })
        {
            switch (style)
            {
                case "happy":
                    dc.DrawGeometry(null, P("#1F1B24", 2.6), G(FormattableString.Invariant($"M {x - 5},60 Q {x},53 {x + 5},60")));
                    break;
                case "sleepy":
                    dc.DrawLine(P("#1F1B24", 2.6), new Point(x - 5, 59), new Point(x + 5, 59));
                    break;
                case "sharp":
                    dc.DrawEllipse(ink, null, new Point(x, 58), 3.2, 4);
                    dc.DrawLine(P("#1F1B24", 2.4), new Point(x - 6, x < 50 ? 50 : 52), new Point(x + 6, x < 50 ? 52 : 50));
                    break;
                default:
                    dc.DrawEllipse(ink, null, new Point(x, 58), 3.6, 4.6);
                    dc.DrawEllipse(B("#FFFFFF"), null, new Point(x + 1.2, 56.5), 1.2, 1.2);
                    break;
            }
        }
    }

    private static void DrawMouth(DrawingContext dc, string style)
    {
        switch (style)
        {
            case "grin":
                dc.DrawGeometry(B("#7F1D1D"), Thin, G("M 41,70 Q 50,82 59,70 Z"));
                break;
            case "neutral":
                dc.DrawLine(P("#1F1B24", 2.2), new Point(45, 73), new Point(55, 73));
                break;
            case "open":
                dc.DrawEllipse(B("#7F1D1D"), Thin, new Point(50, 73), 4, 5);
                break;
            default:
                dc.DrawGeometry(null, P("#1F1B24", 2.2), G("M 44,70 Q 50,76 56,70"));
                break;
        }
    }

    private static void DrawHairBack(DrawingContext dc, AvatarData a)
    {
        var hair = B(a.HairColor);
        switch (a.Hair)
        {
            case "long": dc.DrawRoundedRectangle(hair, Outline, new Rect(18, 40, 64, 58), 22, 22); break;
            case "bun": dc.DrawEllipse(hair, Outline, new Point(50, 24), 12, 11); break;
            case "curly":
                foreach (var (x, y) in new[] { (22.0, 52.0), (78.0, 52.0), (24.0, 70.0), (76.0, 70.0) })
                    dc.DrawEllipse(hair, Outline, new Point(x, y), 9, 9);
                break;
        }
    }

    private static void DrawHairFront(DrawingContext dc, AvatarData a)
    {
        var hair = B(a.HairColor);
        switch (a.Hair)
        {
            case "bald": break;
            case "spiky":
                dc.DrawGeometry(hair, Outline, G("M 20,52 L 22,34 L 30,40 L 34,24 L 42,36 L 50,20 L 57,35 L 66,24 L 69,39 L 78,33 L 80,52 Q 66,40 50,42 Q 34,40 20,52 Z"));
                break;
            case "mohawk":
                dc.DrawGeometry(hair, Outline, G("M 44,30 Q 50,6 56,30 L 55,44 L 45,44 Z"));
                break;
            case "curly":
                foreach (var (x, y) in new[] { (30.0, 36.0), (42.0, 30.0), (54.0, 29.0), (66.0, 34.0), (74.0, 44.0), (25.0, 45.0) })
                    dc.DrawEllipse(hair, Outline, new Point(x, y), 10, 10);
                break;
            default:   // short, long, bun : frange
                dc.DrawGeometry(hair, Outline, G("M 20,56 Q 18,28 50,27 Q 82,28 80,56 Q 72,42 58,44 Q 54,38 50,44 Q 34,40 20,56 Z"));
                break;
        }
    }

    private static void DrawFace(DrawingContext dc, string item)
    {
        switch (item)
        {
            case "face_glasses":
                var frame = P("#1F1B24", 2.2);
                dc.DrawEllipse(null, frame, new Point(40, 58), 7, 6);
                dc.DrawEllipse(null, frame, new Point(60, 58), 7, 6);
                dc.DrawLine(frame, new Point(47, 58), new Point(53, 58));
                break;
            case "face_sunglasses":
                dc.DrawRoundedRectangle(B("#111111"), Thin, new Rect(31, 53, 17, 10), 4, 4);
                dc.DrawRoundedRectangle(B("#111111"), Thin, new Rect(52, 53, 17, 10), 4, 4);
                dc.DrawLine(P("#111111", 2.2), new Point(48, 56), new Point(52, 56));
                dc.DrawLine(P("#FFFFFF", 1.2), new Point(35, 55), new Point(39, 55));
                break;
            case "face_visor":
                dc.DrawRoundedRectangle(VisorBrush, Thin, new Rect(26, 51, 48, 13), 6, 6);
                break;
        }
    }

    private static void DrawHat(DrawingContext dc, string item, AvatarData a)
    {
        switch (item)
        {
            case "hat_cap":
                dc.DrawGeometry(B(a.TopColor), Outline, G("M 22,44 Q 22,20 50,20 Q 78,20 78,44 Z"));
                dc.DrawRoundedRectangle(B(a.TopColor, 0.2), Outline, new Rect(48, 40, 38, 7), 3, 3);
                break;
            case "hat_beanie":
                dc.DrawGeometry(B(a.TopColor), Outline, G("M 21,46 Q 20,16 50,16 Q 80,16 79,46 Z"));
                dc.DrawRoundedRectangle(B(a.TopColor, 0.2), Outline, new Rect(19, 40, 62, 9), 4, 4);
                dc.DrawEllipse(B("#F5F5F4"), Outline, new Point(50, 14), 6, 6);
                break;
            case "hat_headphones":
                dc.DrawGeometry(null, P("#1F1B24", 5), G("M 20,58 Q 18,22 50,22 Q 82,22 80,58"));
                dc.DrawRoundedRectangle(B("#E5484D"), Outline, new Rect(13, 50, 11, 20), 4, 4);
                dc.DrawRoundedRectangle(B("#E5484D"), Outline, new Rect(76, 50, 11, 20), 4, 4);
                break;
            case "hat_wizard":
                dc.DrawGeometry(B("#4C1D95"), Outline, G("M 26,40 L 54,-6 L 74,40 Z"));
                dc.DrawRoundedRectangle(B("#4C1D95", 0.2), Outline, new Rect(16, 36, 68, 9), 4, 4);
                dc.DrawEllipse(B("#FACC15"), null, new Point(55, 18), 3, 3);
                dc.DrawEllipse(B("#FACC15"), null, new Point(46, 28), 2, 2);
                break;
            case "hat_crown":
                dc.DrawGeometry(B("#FACC15"), Outline, G("M 28,36 L 30,14 L 40,26 L 50,10 L 60,26 L 70,14 L 72,36 Z"));
                dc.DrawEllipse(B("#E5484D"), null, new Point(50, 28), 3, 3);
                break;
            case "hat_halo":
                dc.DrawEllipse(null, P("#FDE68A", 4), new Point(50, 12), 20, 5);
                break;
        }
    }

    // ----- Effets et compagnons -----

    private void DrawEffectBehind(DrawingContext dc, string item)
    {
        switch (item)
        {
            case "fx_aura":
                double pulse = 0.75 + 0.25 * Math.Sin(Time * 2.5);
                dc.DrawEllipse(AuraBrush, null, new Point(50, 105), 52 * pulse, 95 * pulse);
                break;
            case "fx_rainbow":
                string[] colors = { "#EF4444", "#F97316", "#FACC15", "#22C55E", "#3B82F6", "#8B5CF6" };
                for (int i = 0; i < colors.Length; i++)
                {
                    double r = 58 - i * 5;
                    var pen = P(colors[i], 5);
                    dc.DrawGeometry(null, pen, G(FormattableString.Invariant($"M {50 - r},90 A {r},{r} 0 0 1 {50 + r},90")));
                }
                break;
        }
    }

    private void DrawEffectFront(DrawingContext dc, string item)
    {
        if (item != "fx_sparkles") return;
        for (int i = 0; i < 6; i++)
        {
            double angle = Time * 1.2 + i * Math.PI / 3;
            double x = 50 + Math.Cos(angle) * 42, y = 100 + Math.Sin(angle * 1.3) * 70;
            double s = 2.5 + 1.5 * Math.Sin(Time * 4 + i);
            // Étoile à 4 branches (forme unique, déplacée et agrandie) : rien à recalculer à chaque image.
            dc.PushTransform(new MatrixTransform(s, 0, 0, s, x, y));
            dc.DrawGeometry(B("#FDE68A"), null, G("M 0,-2 L 0.6,-0.6 L 2,0 L 0.6,0.6 L 0,2 L -0.6,0.6 L -2,0 L -0.6,-0.6 Z"));
            dc.Pop();
        }
    }

    private void DrawPet(DrawingContext dc, string item, double swing)
    {
        double hop = Walking ? Math.Abs(Math.Sin(Walk * 1.3)) * 6 : 0;
        double x = Facing < 0 ? 90 : 10;
        switch (item)
        {
            case "pet_blob":
                dc.DrawEllipse(B("#40000000"), null, new Point(x, 196), 9, 2.5);
                dc.PushTransform(new TranslateTransform(x, -hop));
                dc.DrawGeometry(B("#E5484D"), Outline, G("M -11,194 Q -12,176 0,175 Q 12,176 11,194 Z"));
                dc.Pop();
                dc.DrawEllipse(B("#1F1B24"), null, new Point(x - 4, 184 - hop), 1.6, 2.2);
                dc.DrawEllipse(B("#1F1B24"), null, new Point(x + 4, 184 - hop), 1.6, 2.2);
                break;
            case "pet_cat":
                dc.DrawEllipse(B("#40000000"), null, new Point(x, 196), 10, 2.5);
                dc.DrawEllipse(B("#F59E0B"), Outline, new Point(x, 188 - hop), 10, 7);
                dc.DrawEllipse(B("#F59E0B"), Outline, new Point(x + (Facing < 0 ? -9 : 9), 179 - hop), 7, 6.5);
                double hx = x + (Facing < 0 ? -9 : 9);
                dc.PushTransform(new TranslateTransform(hx, -hop));
                dc.DrawGeometry(B("#F59E0B"), Thin, G("M -6,176 L -4,170 L -1,174 Z"));
                dc.DrawGeometry(B("#F59E0B"), Thin, G("M 6,176 L 4,170 L 1,174 Z"));
                dc.Pop();
                double tail = x + (Facing < 0 ? 10 : -10);
                dc.PushTransform(new TranslateTransform(tail, -hop));
                dc.DrawGeometry(null, TailPen, G(Facing < 0 ? "M 0,186 Q 8,178 4,170" : "M 0,186 Q -8,178 -4,170"));
                dc.Pop();
                break;
        }
    }

    private void DrawZ(DrawingContext dc)
    {
        for (int i = 0; i < 3; i++)
        {
            double t = (Time * 0.6 + i / 3.0) % 1.0;
            var z = SleepZ[i];
            dc.PushOpacity(1 - t);
            dc.DrawText(z, new Point(68 + t * 14 + i * 3, 30 - t * 26 - i * 4));
            dc.Pop();
        }
    }
}
