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
    public string Hair { get; set; } = "short";        // voir HairStyles
    public string HairColor { get; set; } = "#3B2A20";
    public string Eyes { get; set; } = "round";        // round | happy | sleepy | sharp | wink
    public string EyeColor { get; set; } = "#5B3A1E";
    public string Mouth { get; set; } = "smile";       // smile | grin | neutral | open | tongue
    public string Top { get; set; } = "";              // "" = t-shirt ; sinon un objet de la boutique (top_hoodie…)
    public string TopColor { get; set; } = "#E5484D";
    public string PantsColor { get; set; } = "#2B2F3A";
    public string ShoesColor { get; set; } = "#EDEDF0";
    public string Hat { get; set; } = "";
    public string Face { get; set; } = "";
    public string Effect { get; set; } = "";
    public string Pet { get; set; } = "";
    public string Brows { get; set; } = "normal";      // normal | thick | thin | arched | none
    public string Nose { get; set; } = "small";        // small | round | pointy | none
    public string Beard { get; set; } = "";            // "" | stubble | short | goatee | full
    public string Body { get; set; } = "normal";       // slim | normal | broad
    public bool Blush { get; set; } = true;
    public bool Lashes { get; set; }

    public AvatarData Clone() => (AvatarData)MemberwiseClone();

    /// <summary>Retire ce qui n'est pas possédé (ex. objet revendu) : seuls les objets achetés s'affichent.</summary>
    public AvatarData OnlyOwned(ICollection<string> owned)
    {
        var a = Clone();
        string Keep(string item) => item.Length == 0 || owned.Contains(item) ? item : "";
        a.Top = Keep(a.Top); a.Hat = Keep(a.Hat); a.Face = Keep(a.Face); a.Effect = Keep(a.Effect); a.Pet = Keep(a.Pet);
        return a;
    }

    public static readonly string[] Skins = { "#FCE0C8", "#F2C29B", "#E3AD80", "#D9A06E", "#B57A4A", "#8A5530", "#5C3A21", "#3E2716" };
    public static readonly string[] HairColors = { "#1C1410", "#3B2A20", "#7A4A24", "#C68E3F", "#E8C468", "#C93A2F", "#E7E5E4", "#3B82F6", "#EC4899", "#22C55E", "#8B5CF6", "#F97316" };
    public static readonly string[] EyeColors = { "#5B3A1E", "#2B1A10", "#3B82F6", "#22A06B", "#8B5A2B", "#6B7280", "#8B5CF6", "#DC2626" };
    public static readonly string[] Clothes = { "#E5484D", "#F97316", "#FACC15", "#22C55E", "#14B8A6", "#06B6D4", "#3B82F6", "#6366F1", "#8B5CF6", "#EC4899", "#F5F5F4", "#A8A29E", "#6B7280", "#2B2F3A", "#111111", "#7C2D12" };
    public static readonly (string Key, string Name)[] HairStyles =
    {
        ("short", "Courts"), ("side", "Raie sur le côté"), ("long", "Longs"), ("ponytail", "Queue de cheval"), ("bun", "Chignon"),
        ("wavy", "Ondulés"), ("braids", "Tresses"), ("pigtails", "Couettes"), ("spiky", "En pics"), ("curly", "Bouclés"),
        ("afro", "Afro"), ("mohawk", "Crête"), ("buzz", "Très courts"), ("bald", "Rasé"),
    };
    public static readonly (string Key, string Name)[] EyeStyles = { ("round", "Ronds"), ("big", "Grands"), ("dots", "Points"), ("happy", "Joyeux"), ("sleepy", "Endormis"), ("sharp", "Déterminés"), ("wink", "Clin d'œil") };
    public static readonly (string Key, string Name)[] Mouths = { ("smile", "Sourire"), ("teeth", "Sourire dents"), ("grin", "Grand sourire"), ("smirk", "En coin"), ("neutral", "Neutre"), ("open", "Étonné"), ("tongue", "Langue tirée") };
    public static readonly (string Key, string Name)[] BrowStyles = { ("normal", "Normaux"), ("thick", "Épais"), ("thin", "Fins"), ("arched", "Arqués"), ("none", "Aucun") };
    public static readonly (string Key, string Name)[] NoseStyles = { ("small", "Petit"), ("round", "Rond"), ("pointy", "Pointu"), ("none", "Aucun") };
    public static readonly (string Key, string Name)[] Beards = { ("", "Aucune"), ("stubble", "Mal rasé"), ("short", "Courte"), ("goatee", "Bouc"), ("full", "Fournie") };
    public static readonly (string Key, string Name)[] Bodies = { ("slim", "Fin"), ("normal", "Normal"), ("broad", "Costaud") };

    public static AvatarData Random(Random r) => new()
    {
        Skin = Skins[r.Next(Skins.Length)], Hair = HairStyles[r.Next(HairStyles.Length)].Key, HairColor = HairColors[r.Next(HairColors.Length)],
        Eyes = EyeStyles[r.Next(EyeStyles.Length)].Key, EyeColor = EyeColors[r.Next(EyeColors.Length)], Mouth = Mouths[r.Next(Mouths.Length)].Key,
        Brows = BrowStyles[r.Next(BrowStyles.Length - 1)].Key, Nose = NoseStyles[r.Next(NoseStyles.Length)].Key, Body = Bodies[r.Next(Bodies.Length)].Key,
        Beard = r.Next(4) == 0 ? Beards[1 + r.Next(Beards.Length - 1)].Key : "", Blush = r.Next(3) > 0, Lashes = r.Next(2) == 0,
        TopColor = Clothes[r.Next(Clothes.Length)], PantsColor = Clothes[r.Next(Clothes.Length)], ShoesColor = Clothes[r.Next(Clothes.Length)],
    };
}

/// <summary>Les objets de la boutique que le launcher sait dessiner (le prix officiel est sur le serveur).</summary>
public static class AvatarShop
{
    /// <summary>Emplacements du perso (ce qu'il porte).</summary>
    public static readonly (string Slot, string Label)[] Slots =
        { ("hat", "Chapeau"), ("face", "Visage"), ("top", "Haut"), ("effect", "Effet"), ("pet", "Compagnon") };

    /// <summary>Rayons de la boutique (perso + maison).</summary>
    public static readonly (string Slot, string Label, string Icon)[] Categories =
    {
        ("hat", "Chapeaux", ""), ("face", "Visage", ""), ("top", "Hauts", ""), ("effect", "Effets", ""),
        ("pet", "Compagnons", ""), ("furniture", "Meubles", ""), ("decor", "Décos", ""),
    };

    public static string SlotOf(string item) => item.Split('_')[0] switch
    {
        "hat" => "hat", "face" => "face", "top" => "top", "fx" => "effect", "pet" => "pet", "fur" => "furniture", "dec" => "decor", _ => "",
    };

    /// <summary>Vrai pour un meuble ou une déco (se pose dans Ma maison, ne se porte pas).</summary>
    public static bool IsHouseItem(string item) => SlotOf(item) is "furniture" or "decor";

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
/// Tout est vectoriel (net à toutes les tailles) ; formes, pinceaux et textes sont créés une seule fois puis réutilisés.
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

    // =====================================================================
    //  Pinceaux, stylos, formes (en cache)
    // =====================================================================

    private static readonly Dictionary<string, Brush> s_brushes = new();
    private static readonly Dictionary<string, Pen> s_pens = new();
    private static readonly Dictionary<string, Geometry> s_geometries = new();

    internal static Color C(string hex)
    {
        try { return (Color)ColorConverter.ConvertFromString(hex); } catch { return Colors.Gray; }
    }

    /// <summary>k &gt; 0 : plus sombre ; k &lt; 0 : plus clair.</summary>
    internal static Color Shade(Color c, double k) => k >= 0
        ? Color.FromArgb(c.A, (byte)(c.R * (1 - k)), (byte)(c.G * (1 - k)), (byte)(c.B * (1 - k)))
        : Color.FromArgb(c.A, (byte)(c.R + (255 - c.R) * -k), (byte)(c.G + (255 - c.G) * -k), (byte)(c.B + (255 - c.B) * -k));

    /// <summary>Couleur unie (éventuellement assombrie / éclaircie).</summary>
    internal static Brush B(string hex, double shade = 0)
    {
        string key = hex + "|" + shade.ToString(CultureInfo.InvariantCulture);
        if (s_brushes.TryGetValue(key, out var b)) return b;
        var brush = new SolidColorBrush(Shade(C(hex), shade));
        brush.Freeze();
        return s_brushes[key] = brush;
    }

    /// <summary>Dégradé vertical doux (plus clair en haut) : donne du volume.</summary>
    internal static Brush V(string hex, double shade = 0)
    {
        string key = "v" + hex + "|" + shade.ToString(CultureInfo.InvariantCulture);
        if (s_brushes.TryGetValue(key, out var b)) return b;
        var c = Shade(C(hex), shade);
        var brush = new LinearGradientBrush(Shade(c, -0.22), Shade(c, 0.12), 90);
        brush.Freeze();
        return s_brushes[key] = brush;
    }

    /// <summary>Dégradé rond (reflet en haut à gauche) : pour la tête et les objets ronds.</summary>
    internal static Brush R(string hex)
    {
        string key = "r" + hex;
        if (s_brushes.TryGetValue(key, out var b)) return b;
        var c = C(hex);
        var brush = new RadialGradientBrush(Shade(c, -0.2), Shade(c, 0.1)) { GradientOrigin = new Point(0.35, 0.3), Center = new Point(0.45, 0.4), RadiusX = 0.7, RadiusY = 0.7 };
        brush.Freeze();
        return s_brushes[key] = brush;
    }

    /// <summary>Contour : la couleur du remplissage, en bien plus sombre (plus doux qu'un trait noir).</summary>
    internal static Pen L(string hex, double width = 1.7) => P(hex, width, 0.55);

    internal static Pen P(string hex, double width, double shade = 0)
    {
        string key = hex + "|" + width.ToString(CultureInfo.InvariantCulture) + "|" + shade.ToString(CultureInfo.InvariantCulture);
        if (s_pens.TryGetValue(key, out var p)) return p;
        var pen = new Pen(B(hex, shade), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return s_pens[key] = pen;
    }

    /// <summary>Forme décrite en texte, lue une seule fois puis réutilisée (30 persos qui marchent = beaucoup d'images).</summary>
    internal static Geometry G(string path)
    {
        if (s_geometries.TryGetValue(path, out var g)) return g;
        g = Geometry.Parse(path);
        g.Freeze();
        return s_geometries[path] = g;
    }

    internal static Brush Frozen(Brush b) { b.Freeze(); return b; }

    internal static FormattedText Text(string text, string font, double size, string color, FontWeight? weight = null) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily(font), FontStyles.Normal, weight ?? FontWeights.Normal, FontStretches.Normal), size, B(color), 1.25);

    private const string Ink = "#1F1B24";
    private static readonly Brush Shadow = Frozen(new RadialGradientBrush(Color.FromArgb(90, 0, 0, 0), Color.FromArgb(0, 0, 0, 0)));
    private static readonly Brush VisorBrush = Frozen(new LinearGradientBrush(Color.FromRgb(0x22, 0xD3, 0xEE), Color.FromRgb(0xA7, 0x8B, 0xFA), 0));
    private static readonly Brush AuraBrush = Frozen(new RadialGradientBrush(Color.FromArgb(150, 0xA7, 0x8B, 0xFA), Color.FromArgb(0, 0xA7, 0x8B, 0xFA)));
    private static readonly Brush FireBrush = Frozen(new LinearGradientBrush(Color.FromArgb(230, 0xFD, 0xE0, 0x47), Color.FromArgb(200, 0xEF, 0x44, 0x44), 90));
    private static readonly Brush GhostBrush = Frozen(new SolidColorBrush(Color.FromArgb(215, 0xF8, 0xFA, 0xFC)));
    private static readonly Brush SlimeBrush = Frozen(new RadialGradientBrush(Color.FromArgb(235, 0x86, 0xEF, 0xAC), Color.FromArgb(235, 0x16, 0xA3, 0x4A)) { GradientOrigin = new Point(0.35, 0.3) });
    private static readonly Brush BubbleBrush = Frozen(new RadialGradientBrush(Color.FromArgb(40, 0xBA, 0xE6, 0xFD), Color.FromArgb(120, 0x7D, 0xD3, 0xFC)) { GradientOrigin = new Point(0.3, 0.3) });
    private static readonly Brush HeartLens = Frozen(new SolidColorBrush(Color.FromArgb(220, 0xF4, 0x72, 0xB6)));
    private static readonly Brush LensBrush = Frozen(new SolidColorBrush(Color.FromArgb(70, 0xBF, 0xDB, 0xFE)));
    private static readonly FormattedText JerseyNumber = Text("7", "Segoe UI Black", 15, "#F5F5F4");
    private static readonly FormattedText DevText = Text("</>", "Consolas", 11, "#F5F5F4", FontWeights.Bold);
    private static readonly FormattedText[] SleepZ = { Text("z", "Segoe UI Semibold", 10, "#E7E5E4"), Text("z", "Segoe UI Semibold", 13, "#E7E5E4"), Text("z", "Segoe UI Semibold", 16, "#E7E5E4") };
    private static readonly FormattedText[] Notes = { Text("♪", "Segoe UI Symbol", 15, "#F0ABFC"), Text("♫", "Segoe UI Symbol", 16, "#93C5FD"), Text("♪", "Segoe UI Symbol", 13, "#FDE68A") };
    private static readonly FormattedText[] Bits = { Text("0", "Consolas", 11, "#4ADE80", FontWeights.Bold), Text("1", "Consolas", 11, "#4ADE80", FontWeights.Bold), Text("{", "Consolas", 11, "#86EFAC", FontWeights.Bold), Text(";", "Consolas", 11, "#86EFAC", FontWeights.Bold) };
    private const string Heart = "M 0,3 C -6,-2 -3,-7 0,-3 C 3,-7 6,-2 0,3 Z";
    private const string Star4 = "M 0,-2 L 0.6,-0.6 L 2,0 L 0.6,0.6 L 0,2 L -0.6,0.6 L -2,0 L -0.6,-0.6 Z";
    private const string Star5 = "M 0,-5 L 1.2,-1.6 L 4.8,-1.5 L 1.9,0.6 L 2.9,4 L 0,2 L -2.9,4 L -1.9,0.6 L -4.8,-1.5 L -1.2,-1.6 Z";

    // =====================================================================
    //  Dessin
    // =====================================================================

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

        DrawEffectBehind(dc, a.Effect);
        dc.DrawEllipse(Shadow, null, new Point(50, 194), 28, 6);

        if (Facing < 0) dc.PushTransform(new ScaleTransform(-1, 1, 50, 0));
        dc.PushTransform(new TranslateTransform(0, -bob));

        double width = a.Body switch { "slim" => 0.88, "broad" => 1.14, _ => 1.0 };
        if (width != 1.0) dc.PushTransform(new ScaleTransform(width, 1, 50, 0));
        DrawLeg(dc, 42, swing * 22, a, back: true);
        DrawLeg(dc, 58, -swing * 22, a, back: false);
        DrawArm(dc, 31, -swing * 26, a, back: true);
        DrawBody(dc, a);
        DrawArm(dc, 69, swing * 26, a, back: false);
        if (width != 1.0) dc.Pop();

        // Cou + tête.
        dc.DrawRoundedRectangle(B(a.Skin, 0.12), null, new Rect(44.5, 82, 11, 12), 4, 4);
        DrawHead(dc, a);

        dc.Pop();
        if (Facing < 0) dc.Pop();

        DrawPet(dc, a.Pet);
        DrawEffectFront(dc, a.Effect);
    }

    // ----- Corps -----

    private static string SleeveColor(AvatarData a) => a.Top switch
    {
        "top_suit" => "#22252E", "top_lab" or "top_stripes" => "#F5F5F4", _ => a.TopColor,
    };

    private static void DrawLeg(DrawingContext dc, double x, double angle, AvatarData a, bool back)
    {
        double shade = back ? 0.12 : 0;
        dc.PushTransform(new RotateTransform(angle, x, 132));
        dc.DrawGeometry(V(a.PantsColor, shade), L(a.PantsColor), G(FormattableString.Invariant($"M {x - 7.5},128 L {x + 7.5},128 L {x + 6.5},178 Q {x},181 {x - 6.5},178 Z")));
        // Chaussure : dessus + semelle claire.
        dc.DrawGeometry(V(a.ShoesColor, shade), L(a.ShoesColor), G(FormattableString.Invariant($"M {x - 7},174 Q {x - 7},170 {x - 2},170 L {x + 3},170 Q {x + 12},172 {x + 12},180 L {x + 12},183 L {x - 7},183 Z")));
        dc.DrawRoundedRectangle(B("#F5F5F4", back ? 0.15 : 0.02), null, new Rect(x - 7.5, 181, 20, 3.4), 1.7, 1.7);
        dc.Pop();
    }

    private static void DrawArm(DrawingContext dc, double x, double angle, AvatarData a, bool back)
    {
        string sleeve = SleeveColor(a);
        double shade = back ? 0.15 : 0;
        bool puffy = a.Top == "top_puffer";
        dc.PushTransform(new RotateTransform(angle, x, 97));
        dc.DrawRoundedRectangle(V(sleeve, shade), L(sleeve), new Rect(x - (puffy ? 7.5 : 6), 92, puffy ? 15 : 12, 36), 6, 6);
        if (puffy) dc.DrawLine(P(sleeve, 1.2, 0.35), new Point(x - 6, 110), new Point(x + 6, 110));
        if (a.Top == "top_stripes") for (int i = 0; i < 4; i++) dc.DrawLine(P("#1E3A8A", 2.2), new Point(x - 5.5, 99 + i * 7), new Point(x + 5.5, 99 + i * 7));
        dc.DrawEllipse(R(a.Skin), L(a.Skin, 1.4), new Point(x, 130.5), 5.6, 5.6);   // main
        dc.Pop();
    }

    private const string Torso = "M 31,97 Q 31,89 40,88 L 60,88 Q 69,89 69,97 L 70.5,133 Q 70.5,138 65.5,138 L 34.5,138 Q 29.5,138 29.5,133 Z";

    private static void DrawBody(DrawingContext dc, AvatarData a)
    {
        var torso = G(Torso);
        switch (a.Top)
        {
            case "top_hoodie":
                dc.DrawGeometry(V(a.TopColor), L(a.TopColor), torso);
                dc.DrawRoundedRectangle(B(a.TopColor, 0.12), L(a.TopColor, 1.2), new Rect(38, 115, 24, 13), 5, 5);   // poche
                dc.DrawLine(P("#F5F5F4", 1.5), new Point(46, 92), new Point(45, 106));
                dc.DrawLine(P("#F5F5F4", 1.5), new Point(54, 92), new Point(55, 106));
                break;
            case "top_jacket":
                dc.DrawGeometry(V("#F5F5F4"), L("#A8A29E"), torso);
                dc.DrawGeometry(V(a.TopColor), L(a.TopColor), G("M 31,97 Q 31,89 40,88 L 45,88 L 46,138 L 34.5,138 Q 29.5,138 29.5,133 Z"));
                dc.DrawGeometry(V(a.TopColor), L(a.TopColor), G("M 69,97 Q 69,89 60,88 L 55,88 L 54,138 L 65.5,138 Q 70.5,138 70.5,133 Z"));
                dc.DrawGeometry(B(a.TopColor, 0.15), null, G("M 45,88 L 41,100 L 46,104 Z"));
                dc.DrawGeometry(B(a.TopColor, 0.15), null, G("M 55,88 L 59,100 L 54,104 Z"));
                break;
            case "top_jersey":
                dc.DrawGeometry(V(a.TopColor), L(a.TopColor), torso);
                dc.DrawGeometry(B("#F5F5F4"), null, G("M 41,88 Q 50,96 59,88 L 57,88 Q 50,93 43,88 Z"));
                dc.DrawText(JerseyNumber, new Point(50 - JerseyNumber.Width / 2, 104));
                break;
            case "top_suit":
                dc.DrawGeometry(V("#22252E"), L("#22252E"), torso);
                dc.DrawGeometry(B("#F5F5F4"), null, G("M 42,88 L 50,104 L 58,88 Z"));
                dc.DrawGeometry(V(a.TopColor), L(a.TopColor, 1.1), G("M 50,97 L 47,102 L 50,121 L 53,102 Z"));   // cravate
                dc.DrawGeometry(B("#2F3440"), null, G("M 42,88 L 50,104 L 46,110 L 38,92 Z"));
                dc.DrawGeometry(B("#2F3440"), null, G("M 58,88 L 50,104 L 54,110 L 62,92 Z"));
                break;
            case "top_stripes":
                dc.DrawGeometry(V("#F8FAFC"), L("#94A3B8"), torso);
                dc.PushClip(torso);
                for (int i = 0; i < 6; i++) dc.DrawRectangle(B("#1E3A8A"), null, new Rect(28, 96 + i * 7.5, 44, 3.4));
                dc.Pop();
                dc.DrawGeometry(null, L("#94A3B8"), torso);
                break;
            case "top_dev":
                dc.DrawGeometry(V(a.TopColor), L(a.TopColor), torso);
                dc.DrawGeometry(null, L(a.TopColor, 1.2), G("M 43,88 Q 50,95 57,88"));
                dc.DrawText(DevText, new Point(50 - DevText.Width / 2, 104));
                break;
            case "top_overalls":
                dc.DrawGeometry(V(a.TopColor), L(a.TopColor), torso);
                dc.DrawGeometry(V("#3B5B8C"), L("#3B5B8C"), G("M 36,104 L 64,104 L 66,133 Q 66,138 62,138 L 38,138 Q 34,138 34,133 Z"));
                dc.DrawLine(P("#3B5B8C", 4), new Point(38, 89), new Point(38, 105));
                dc.DrawLine(P("#3B5B8C", 4), new Point(62, 89), new Point(62, 105));
                dc.DrawEllipse(B("#FACC15"), null, new Point(38, 106), 2, 2);
                dc.DrawEllipse(B("#FACC15"), null, new Point(62, 106), 2, 2);
                dc.DrawRoundedRectangle(B("#3B5B8C", 0.15), null, new Rect(43, 111, 14, 10), 2, 2);
                break;
            case "top_lab":
                dc.DrawGeometry(V("#F8FAFC"), L("#94A3B8"), G("M 31,97 Q 31,89 40,88 L 60,88 Q 69,89 69,97 L 71,146 L 29,146 Z"));
                dc.DrawGeometry(V(a.TopColor), null, G("M 43,88 L 50,100 L 57,88 Z"));
                dc.DrawLine(L("#94A3B8", 1.2), new Point(50, 100), new Point(50, 146));
                dc.DrawRoundedRectangle(B("#E2E8F0"), L("#94A3B8", 1), new Rect(55, 106, 10, 9), 2, 2);
                dc.DrawLine(P("#3B82F6", 1.6), new Point(58, 103), new Point(58, 108));
                dc.DrawLine(P("#E5484D", 1.6), new Point(61, 104), new Point(61, 108));
                break;
            case "top_puffer":
                dc.DrawGeometry(V(a.TopColor), L(a.TopColor), G("M 29,98 Q 29,87 40,86 L 60,86 Q 71,87 71,98 L 72,134 Q 72,140 66,140 L 34,140 Q 28,140 28,134 Z"));
                for (int i = 0; i < 4; i++) dc.DrawLine(P(a.TopColor, 1.3, 0.3), new Point(30, 99 + i * 10), new Point(70, 99 + i * 10));
                dc.DrawLine(P("#E7E5E4", 1.4), new Point(50, 88), new Point(50, 139));
                dc.DrawRoundedRectangle(V(a.TopColor, 0.08), L(a.TopColor, 1.3), new Rect(37, 83, 26, 8), 4, 4);   // col montant
                break;
            case "top_kimono":
                dc.DrawGeometry(V(a.TopColor), L(a.TopColor), torso);
                dc.DrawGeometry(null, P("#F5F5F4", 3.2), G("M 42,88 L 54,116"));
                dc.DrawGeometry(null, P("#F5F5F4", 3.2), G("M 58,88 L 50,104"));
                dc.DrawRectangle(B("#1F1B24"), null, new Rect(30, 116, 41, 7));
                dc.DrawRectangle(B("#FACC15"), null, new Rect(47, 115, 6, 9));
                break;
            default:
                dc.DrawGeometry(V(a.TopColor), L(a.TopColor), torso);
                dc.DrawGeometry(null, L(a.TopColor, 1.3), G("M 43,88 Q 50,96 57,88"));   // col
                break;
        }
    }

    // ----- Tête -----

    private static void DrawHead(DrawingContext dc, AvatarData a)
    {
        var center = new Point(50, 58);
        if (a.Top == "top_hoodie") dc.DrawEllipse(V(a.TopColor, 0.12), L(a.TopColor), new Point(50, 64), 33, 30);   // capuche
        DrawHairBack(dc, a);
        dc.DrawEllipse(R(a.Skin), L(a.Skin, 1.5), new Point(21, 61), 5, 7);   // oreilles
        dc.DrawEllipse(R(a.Skin), L(a.Skin, 1.5), new Point(79, 61), 5, 7);
        dc.DrawEllipse(R(a.Skin), L(a.Skin), center, 29.5, 29.5);
        if (a.Hair is not ("bald" or "buzz")) dc.DrawGeometry(B(a.Skin, 0.1), null, G("M 24,50 Q 50,40 76,50 Q 50,46 24,52 Z"));   // ombre de la frange
        if (a.Blush)
        {
            dc.DrawEllipse(B("#F43F5E", -0.6), null, new Point(34, 69), 5.5, 3.2);   // joues
            dc.DrawEllipse(B("#F43F5E", -0.6), null, new Point(66, 69), 5.5, 3.2);
        }
        DrawEyes(dc, a);
        switch (a.Nose)
        {
            case "round": dc.DrawEllipse(B(a.Skin, 0.14), null, new Point(50, 65.5), 3, 2.4); break;
            case "pointy": dc.DrawGeometry(null, L(a.Skin, 1.5), G("M 50,59 L 53,66 L 49,67")); break;
            case "none": break;
            default: dc.DrawGeometry(null, L(a.Skin, 1.5), G("M 49,63 Q 51,66 49.5,67.5")); break;
        }
        DrawBeard(dc, a);
        DrawMouth(dc, a.Mouth);
        DrawHairFront(dc, a);
        DrawFace(dc, a);
        DrawHat(dc, a.Hat, a);
    }

    private static void DrawEyes(DrawingContext dc, AvatarData a)
    {
        var brow = P(a.Hair == "bald" ? a.Skin : a.HairColor, 2.2, a.Hair == "bald" ? 0.35 : 0.1);
        foreach (double x in new[] { 40.0, 60.0 })
        {
            bool left = x < 50;
            string style = a.Eyes == "wink" && !left ? "closed" : a.Eyes;
            switch (style)
            {
                case "happy":
                    dc.DrawGeometry(null, P(Ink, 2.5), G(FormattableString.Invariant($"M {x - 5},60 Q {x},53 {x + 5},60")));
                    break;
                case "dots":
                    dc.DrawEllipse(B("#0B0A0F"), null, new Point(x, 58.5), 2.6, 3.2);
                    dc.DrawEllipse(B("#FFFFFF"), null, new Point(x + 0.9, 57.4), 0.8, 0.8);
                    break;
                case "big":
                    dc.DrawEllipse(B("#FFFFFF"), P(Ink, 1.2), new Point(x, 58), 6, 7);
                    dc.DrawEllipse(V(a.EyeColor, -0.1), null, new Point(x + 0.4, 59), 4.4, 5.2);
                    dc.DrawEllipse(B("#0B0A0F"), null, new Point(x + 0.4, 59.4), 2.3, 2.8);
                    dc.DrawEllipse(B("#FFFFFF"), null, new Point(x + 2, 56.6), 1.6, 1.6);
                    dc.DrawEllipse(B("#FFFFFF"), null, new Point(x - 1.4, 61.6), 0.8, 0.8);
                    break;
                case "sleepy":
                case "closed":
                    dc.DrawGeometry(null, P(Ink, 2.4), G(FormattableString.Invariant($"M {x - 5},58 Q {x},62 {x + 5},58")));
                    break;
                default:
                    dc.DrawEllipse(B("#FFFFFF"), P(Ink, 1.1), new Point(x, 58), 4.8, 5.6);
                    dc.DrawEllipse(B(a.EyeColor), null, new Point(x + 0.4, 58.8), 3.4, 4);
                    dc.DrawEllipse(B("#0B0A0F"), null, new Point(x + 0.4, 59), 1.8, 2.2);
                    dc.DrawEllipse(B("#FFFFFF"), null, new Point(x + 1.7, 57), 1.2, 1.2);
                    if (style == "sleepy") dc.DrawRectangle(B(a.Skin), null, new Rect(x - 6, 51.5, 12, 5));
                    break;
            }
            // Cils (coin extérieur).
            if (a.Lashes && style is "round" or "big" or "sharp" or "dots")
            {
                double ox = left ? x - 4.6 : x + 4.6, dir = left ? -1 : 1;
                dc.DrawLine(P(Ink, 1.3), new Point(ox, 55), new Point(ox + dir * 2.6, 53));
                dc.DrawLine(P(Ink, 1.3), new Point(ox - dir * 1.4, 53.6), new Point(ox, 51.4));
            }
            // Sourcils.
            if (a.Brows == "none") continue;
            var pen = a.Brows switch
            {
                "thick" => P(a.Hair == "bald" ? a.Skin : a.HairColor, 3.4, a.Hair == "bald" ? 0.35 : 0.1),
                "thin" => P(a.Hair == "bald" ? a.Skin : a.HairColor, 1.3, a.Hair == "bald" ? 0.35 : 0.1),
                _ => brow,
            };
            if (style == "sharp")
                dc.DrawLine(pen, new Point(x - 5.5, left ? 49 : 51.5), new Point(x + 5.5, left ? 51.5 : 49));
            else if (a.Brows == "arched")
                dc.DrawGeometry(null, pen, G(FormattableString.Invariant($"M {x - 5},51 Q {x - 1},45.5 {x + 5},50")));
            else
                dc.DrawGeometry(null, pen, G(FormattableString.Invariant($"M {x - 5},50.5 Q {x},48 {x + 5},50.5")));
        }
    }

    private static void DrawMouth(DrawingContext dc, string style)
    {
        switch (style)
        {
            case "grin":
                dc.DrawGeometry(B("#7F1D1D"), P(Ink, 1.4), G("M 41,71 Q 50,83 59,71 Z"));
                dc.DrawGeometry(B("#FFFFFF"), null, G("M 42.5,71.6 L 57.5,71.6 Q 57,74 55,74 L 45,74 Q 43,74 42.5,71.6 Z"));
                break;
            case "neutral":
                dc.DrawLine(P(Ink, 2), new Point(45, 74), new Point(55, 74));
                break;
            case "smirk":
                dc.DrawGeometry(null, P(Ink, 2), G("M 44,73.5 Q 50,75 57,70"));
                break;
            case "teeth":
                dc.DrawGeometry(B("#FFFFFF"), P(Ink, 1.6), G("M 43,70.5 Q 50,79 57,70.5 Z"));
                dc.DrawLine(P("#D6D3D1", 0.8), new Point(50, 71), new Point(50, 74.5));
                break;
            case "open":
                dc.DrawEllipse(B("#7F1D1D"), P(Ink, 1.4), new Point(50, 74), 4, 5);
                break;
            case "tongue":
                dc.DrawGeometry(null, P(Ink, 2), G("M 44,71 Q 50,77 56,71"));
                dc.DrawGeometry(B("#F472B6"), P("#BE185D", 1), G("M 47,74 Q 47,80 50.5,80 Q 54,80 54,74 Z"));
                break;
            default:
                dc.DrawGeometry(null, P(Ink, 2), G("M 44,71 Q 50,77 56,71"));
                break;
        }
    }

    private static void DrawHairBack(DrawingContext dc, AvatarData a)
    {
        var hair = V(a.HairColor);
        var line = L(a.HairColor);
        switch (a.Hair)
        {
            case "long": dc.DrawGeometry(hair, line, G("M 19,52 Q 16,30 50,27 Q 84,30 81,52 L 84,96 Q 70,102 50,100 Q 30,102 16,96 Z")); break;
            case "ponytail":
                dc.DrawGeometry(hair, line, G("M 74,40 Q 96,46 92,78 Q 90,92 84,96 Q 88,74 76,56 Z"));
                dc.DrawEllipse(B("#E5484D"), null, new Point(77, 44), 4, 4);
                break;
            case "bun": dc.DrawEllipse(R(a.HairColor), line, new Point(50, 23), 12, 11); break;
            case "curly":
                foreach (var (x, y) in new[] { (22.0, 52.0), (78.0, 52.0), (22.0, 70.0), (78.0, 70.0), (26.0, 84.0), (74.0, 84.0) })
                    dc.DrawEllipse(R(a.HairColor), line, new Point(x, y), 9, 9);
                break;
            case "afro": dc.DrawEllipse(R(a.HairColor), line, new Point(50, 46), 42, 36); break;
            case "wavy": dc.DrawGeometry(hair, line, G("M 19,52 Q 16,30 50,27 Q 84,30 81,52 Q 86,64 80,74 Q 88,84 80,94 Q 66,100 50,98 Q 34,100 20,94 Q 12,84 20,74 Q 14,64 19,52 Z")); break;
            case "braids":
                foreach (double bx in new[] { 20.0, 80.0 })
                    for (int i = 0; i < 4; i++)
                        dc.DrawEllipse(R(a.HairColor), line, new Point(bx, 66 + i * 9), 5.5 - i * 0.4, 5.5 - i * 0.4);
                dc.DrawEllipse(B("#E5484D"), null, new Point(20, 101), 3, 2);
                dc.DrawEllipse(B("#E5484D"), null, new Point(80, 101), 3, 2);
                break;
            case "pigtails":
                dc.DrawEllipse(R(a.HairColor), line, new Point(14, 44), 11, 13);
                dc.DrawEllipse(R(a.HairColor), line, new Point(86, 44), 11, 13);
                dc.DrawEllipse(B("#EC4899"), null, new Point(22, 40), 3, 3);
                dc.DrawEllipse(B("#EC4899"), null, new Point(78, 40), 3, 3);
                break;
        }
    }

    private static void DrawBeard(DrawingContext dc, AvatarData a)
    {
        if (a.Beard.Length == 0) return;
        string hc = a.Hair == "bald" ? "#3B2A20" : a.HairColor;
        switch (a.Beard)
        {
            case "stubble":
                dc.PushOpacity(0.35);
                dc.DrawGeometry(B(hc), null, G("M 23,66 Q 26,86 50,88 Q 74,86 77,66 Q 70,80 50,81 Q 30,80 23,66 Z"));
                dc.DrawGeometry(B(hc), null, G("M 42,69 Q 50,67 58,69 L 57,71 Q 50,70 43,71 Z"));
                dc.Pop();
                break;
            case "short":
                dc.DrawGeometry(V(hc), L(hc, 1.3), G("M 22,62 Q 24,88 50,90 Q 76,88 78,62 Q 72,78 60,78 Q 56,72 50,72 Q 44,72 40,78 Q 28,78 22,62 Z"));
                break;
            case "goatee":
                dc.DrawGeometry(V(hc), L(hc, 1.2), G("M 44,79 Q 50,77 56,79 Q 56,88 50,90 Q 44,88 44,79 Z"));
                dc.DrawGeometry(V(hc), null, G("M 43,70 Q 50,67 57,70 L 56,72 Q 50,70 44,72 Z"));
                break;
            case "full":
                dc.DrawGeometry(V(hc), L(hc, 1.4), G("M 20,58 Q 18,94 50,98 Q 82,94 80,58 Q 74,76 62,77 Q 57,70 50,70 Q 43,70 38,77 Q 26,76 20,58 Z"));
                break;
        }
    }

    private static void DrawHairFront(DrawingContext dc, AvatarData a)
    {
        var hair = V(a.HairColor);
        var line = L(a.HairColor);
        var shine = P(a.HairColor, 1.6, -0.35);
        switch (a.Hair)
        {
            case "bald":
                dc.DrawGeometry(null, P(a.Skin, 1.4, -0.4), G("M 34,36 Q 42,31 50,31"));
                break;
            case "spiky":
                dc.DrawGeometry(hair, line, G("M 20,54 L 21,34 L 30,40 L 33,22 L 42,35 L 50,17 L 57,34 L 67,22 L 69,39 L 79,32 L 80,54 Q 67,42 50,43 Q 33,42 20,54 Z"));
                dc.DrawGeometry(null, shine, G("M 44,34 L 50,24"));
                break;
            case "mohawk":
                dc.DrawGeometry(hair, line, G("M 43,32 Q 46,4 50,3 Q 54,4 57,32 L 56,44 L 44,44 Z"));
                dc.DrawGeometry(null, shine, G("M 48,12 Q 47,22 48,32"));
                break;
            case "curly":
                foreach (var (x, y) in new[] { (25.0, 45.0), (31.0, 35.0), (42.0, 29.0), (54.0, 28.0), (66.0, 33.0), (75.0, 43.0) })
                    dc.DrawEllipse(R(a.HairColor), line, new Point(x, y), 10, 10);
                break;
            case "afro":
                dc.DrawGeometry(hair, line, G("M 21,52 Q 20,26 50,24 Q 80,26 79,52 Q 66,40 50,42 Q 34,40 21,52 Z"));
                break;
            case "buzz":
                dc.PushOpacity(0.75);
                dc.DrawGeometry(hair, null, G("M 21,52 Q 20,28 50,28 Q 80,28 79,52 Q 74,38 50,37 Q 26,38 21,52 Z"));
                dc.Pop();
                break;
            case "wavy":
                dc.DrawGeometry(hair, line, G("M 20,56 Q 18,28 50,27 Q 82,28 80,56 Q 74,44 66,46 Q 60,38 52,44 Q 44,38 36,45 Q 28,42 20,56 Z"));
                dc.DrawGeometry(null, shine, G("M 33,34 Q 42,30 52,30"));
                break;
            case "side":
                dc.DrawGeometry(hair, line, G("M 20,56 Q 17,27 50,26 Q 83,27 80,54 Q 76,40 64,36 Q 46,44 30,40 Q 24,46 20,56 Z"));
                dc.DrawGeometry(null, shine, G("M 30,34 Q 44,29 58,30"));
                break;
            default:   // short, long, ponytail, bun : frange
                dc.DrawGeometry(hair, line, G("M 20,56 Q 18,28 50,27 Q 82,28 80,56 Q 72,42 58,44 Q 54,38 50,44 Q 34,40 20,56 Z"));
                dc.DrawGeometry(null, shine, G("M 33,34 Q 42,30 52,30"));
                break;
        }
    }

    private static void DrawFace(DrawingContext dc, AvatarData a)
    {
        switch (a.Face)
        {
            case "face_glasses":
                var frame = P(Ink, 2);
                dc.DrawEllipse(LensBrush, frame, new Point(40, 58), 7, 6.2);
                dc.DrawEllipse(LensBrush, frame, new Point(60, 58), 7, 6.2);
                dc.DrawLine(frame, new Point(47, 57), new Point(53, 57));
                break;
            case "face_sunglasses":
                dc.DrawGeometry(B("#111111"), P(Ink, 1.2), G("M 30,53 L 48,53 L 47,61 Q 46,64 41,64 L 36,64 Q 31,64 30.5,60 Z"));
                dc.DrawGeometry(B("#111111"), P(Ink, 1.2), G("M 70,53 L 52,53 L 53,61 Q 54,64 59,64 L 64,64 Q 69,64 69.5,60 Z"));
                dc.DrawLine(P("#111111", 2.2), new Point(48, 55), new Point(52, 55));
                dc.DrawLine(P("#FFFFFF", 1.2), new Point(34, 56), new Point(38, 56));
                dc.DrawLine(P("#FFFFFF", 1.2), new Point(56, 56), new Point(60, 56));
                break;
            case "face_visor":
                dc.DrawRoundedRectangle(VisorBrush, P(Ink, 1.3), new Rect(25, 51, 50, 13), 6.5, 6.5);
                dc.DrawLine(P("#FFFFFF", 1.4), new Point(30, 54.5), new Point(44, 54.5));
                break;
            case "face_freckles":
                foreach (var (x, y) in new[] { (31.0, 66.0), (34.5, 68.5), (37.5, 65.5), (62.5, 65.5), (65.5, 68.5), (69.0, 66.0) })
                    dc.DrawEllipse(B(a.Skin, 0.4), null, new Point(x, y), 0.9, 0.9);
                break;
            case "face_bandage":
                dc.PushTransform(new RotateTransform(-25, 66, 67));
                dc.DrawRoundedRectangle(B("#F5D0A9"), L("#D4A373", 1), new Rect(58, 64, 16, 6), 3, 3);
                dc.DrawRectangle(B("#E7BC8F"), null, new Rect(63.5, 64.5, 5, 5));
                dc.Pop();
                break;
            case "face_mustache":
                dc.DrawGeometry(V(a.Hair == "bald" ? "#3B2A20" : a.HairColor), L(a.HairColor, 1.1), G("M 50,67 Q 44,64 39,67 Q 36,70 33,68 Q 37,73 44,71 Q 48,70 50,68.5 Q 52,70 56,71 Q 63,73 67,68 Q 64,70 61,67 Q 56,64 50,67 Z"));
                break;
            case "face_stars":
                foreach (var (x, y, s) in new[] { (30.0, 63.0, 0.9), (34.0, 68.0, 0.55), (69.0, 63.0, 0.9) })
                {
                    dc.PushTransform(new MatrixTransform(s, 0, 0, s, x, y));
                    dc.DrawGeometry(B("#FACC15"), P("#CA8A04", 0.8), G(Star5));
                    dc.Pop();
                }
                break;
            case "face_patch":
                dc.DrawLine(P(Ink, 1.8), new Point(22, 48), new Point(78, 64));
                dc.DrawGeometry(B("#111111"), P(Ink, 1), G("M 54,53 Q 60,51 66,54 L 65,62 Q 60,66 55,62 Z"));
                break;
            case "face_monocle":
                dc.DrawEllipse(LensBrush, P("#CA8A04", 2), new Point(60, 58), 7.5, 7.5);
                dc.DrawGeometry(null, P("#CA8A04", 1), G("M 66,63 Q 72,76 68,90"));
                break;
            case "face_hearts":
                foreach (double x in new[] { 40.0, 60.0 })
                {
                    dc.PushTransform(new MatrixTransform(1.7, 0, 0, 1.7, x, 58));
                    dc.DrawGeometry(HeartLens, P("#BE185D", 0.7), G(Heart));
                    dc.Pop();
                }
                dc.DrawLine(P("#BE185D", 1.6), new Point(47, 56), new Point(53, 56));
                break;
        }
    }

    private static void DrawHat(DrawingContext dc, string item, AvatarData a)
    {
        string c = a.TopColor;
        switch (item)
        {
            case "hat_cap":
                dc.DrawGeometry(V(c), L(c), G("M 22,45 Q 22,20 50,20 Q 78,20 78,45 Z"));
                dc.DrawGeometry(V(c, 0.2), L(c), G("M 48,41 L 84,41 Q 90,43 86,47 L 48,47 Z"));
                dc.DrawEllipse(B(c, 0.25), null, new Point(50, 21), 2.5, 1.6);
                break;
            case "hat_bucket":
                dc.DrawGeometry(V(c), L(c), G("M 27,40 Q 28,18 50,18 Q 72,18 73,40 Z"));
                dc.DrawGeometry(V(c, 0.15), L(c), G("M 14,46 Q 20,36 28,37 L 72,37 Q 80,36 86,46 Q 70,43 50,43 Q 30,43 14,46 Z"));
                break;
            case "hat_beanie":
                dc.DrawGeometry(V(c), L(c), G("M 21,46 Q 20,16 50,16 Q 80,16 79,46 Z"));
                dc.DrawRoundedRectangle(V(c, 0.2), L(c), new Rect(19, 40, 62, 9), 4, 4);
                for (int i = 0; i < 7; i++) dc.DrawLine(P(c, 1, 0.35), new Point(25 + i * 8.3, 41.5), new Point(25 + i * 8.3, 47.5));
                dc.DrawEllipse(R("#F5F5F4"), L("#D6D3D1", 1.2), new Point(50, 14), 6, 6);
                break;
            case "hat_beret":
                dc.DrawGeometry(V("#B91C1C"), L("#B91C1C"), G("M 20,40 Q 16,24 40,21 Q 66,18 80,30 Q 84,38 74,40 Z"));
                dc.DrawLine(P("#7F1D1D", 2), new Point(48, 21), new Point(50, 16));
                break;
            case "hat_headphones":
                dc.DrawGeometry(null, P("#27272A", 5), G("M 20,58 Q 18,22 50,22 Q 82,22 80,58"));
                dc.DrawRoundedRectangle(V("#E5484D"), L("#E5484D"), new Rect(12, 49, 12, 21), 5, 5);
                dc.DrawRoundedRectangle(V("#E5484D"), L("#E5484D"), new Rect(76, 49, 12, 21), 5, 5);
                break;
            case "hat_catears":
                dc.DrawLine(P("#27272A", 3.4), new Point(26, 40), new Point(74, 40));
                dc.DrawGeometry(V("#27272A"), null, G("M 22,46 Q 20,28 50,25 Q 80,28 78,46 Q 76,32 50,30 Q 24,32 22,46 Z"));
                dc.DrawGeometry(V("#27272A"), L("#27272A"), G("M 25,36 L 24,14 L 41,28 Z"));
                dc.DrawGeometry(V("#27272A"), L("#27272A"), G("M 75,36 L 76,14 L 59,28 Z"));
                dc.DrawGeometry(B("#F9A8D4"), null, G("M 28,32 L 27.5,20 L 37,28 Z"));
                dc.DrawGeometry(B("#F9A8D4"), null, G("M 72,32 L 72.5,20 L 63,28 Z"));
                break;
            case "hat_cowboy":
                dc.DrawGeometry(V("#92400E"), L("#92400E"), G("M 30,38 Q 28,14 40,16 Q 50,22 60,16 Q 72,14 70,38 Z"));
                dc.DrawRectangle(B("#451A03"), null, new Rect(30, 32, 40, 5));
                dc.DrawGeometry(V("#92400E", 0.1), L("#92400E"), G("M 8,36 Q 14,46 30,42 L 70,42 Q 86,46 92,36 Q 88,44 70,46 L 30,46 Q 12,44 8,36 Z"));
                break;
            case "hat_wizard":
                dc.DrawGeometry(V("#4C1D95"), L("#4C1D95"), G("M 26,40 Q 40,20 54,-6 Q 62,18 74,40 Z"));
                dc.DrawRoundedRectangle(V("#4C1D95", 0.2), L("#4C1D95"), new Rect(15, 36, 70, 9), 4.5, 4.5);
                foreach (var (x, y, s) in new[] { (55.0, 16.0, 0.8), (45.0, 28.0, 0.55), (62.0, 30.0, 0.45) })
                {
                    dc.PushTransform(new MatrixTransform(s, 0, 0, s, x, y));
                    dc.DrawGeometry(B("#FACC15"), null, G(Star5));
                    dc.Pop();
                }
                break;
            case "hat_crown":
                dc.DrawGeometry(V("#FACC15"), L("#CA8A04"), G("M 28,37 L 29,14 L 40,26 L 50,9 L 60,26 L 71,14 L 72,37 Z"));
                dc.DrawEllipse(R("#E5484D"), null, new Point(50, 29), 3.2, 3.2);
                dc.DrawEllipse(R("#3B82F6"), null, new Point(37, 31), 2.4, 2.4);
                dc.DrawEllipse(R("#22C55E"), null, new Point(63, 31), 2.4, 2.4);
                break;
            case "hat_halo":
                dc.DrawEllipse(null, P("#FEF3C7", 7, 0), new Point(50, 13), 20, 5);
                dc.DrawEllipse(null, P("#FACC15", 3.4), new Point(50, 13), 20, 5);
                break;
        }
    }

    // ----- Effets -----

    private void DrawEffectBehind(DrawingContext dc, string item)
    {
        switch (item)
        {
            case "fx_aura":
                double pulse = 0.78 + 0.22 * Math.Sin(Time * 2.5);
                dc.DrawEllipse(AuraBrush, null, new Point(50, 105), 54 * pulse, 96 * pulse);
                break;
            case "fx_rainbow":
                string[] colors = { "#EF4444", "#F97316", "#FACC15", "#22C55E", "#3B82F6", "#8B5CF6" };
                for (int i = 0; i < colors.Length; i++)
                {
                    double r = 58 - i * 5;
                    dc.DrawGeometry(null, P(colors[i], 5), G(FormattableString.Invariant($"M {50 - r},90 A {r},{r} 0 0 1 {50 + r},90")));
                }
                break;
            case "fx_fire":
                for (int i = 0; i < 5; i++)
                {
                    double x = 22 + i * 14, f = 0.75 + 0.3 * Math.Sin(Time * 9 + i * 1.7);
                    dc.PushTransform(new MatrixTransform(1, 0, 0, f, x, 192));
                    dc.DrawGeometry(FireBrush, null, G("M 0,0 Q -9,-10 -2,-24 Q 0,-14 4,-20 Q 10,-9 0,0 Z"));
                    dc.Pop();
                }
                break;
        }
    }

    private void DrawEffectFront(DrawingContext dc, string item)
    {
        switch (item)
        {
            case "fx_sparkles":
                for (int i = 0; i < 6; i++)
                {
                    double angle = Time * 1.2 + i * Math.PI / 3;
                    double x = 50 + Math.Cos(angle) * 42, y = 100 + Math.Sin(angle * 1.3) * 70;
                    double s = 2.5 + 1.5 * Math.Sin(Time * 4 + i);
                    dc.PushTransform(new MatrixTransform(s, 0, 0, s, x, y));
                    dc.DrawGeometry(B("#FDE68A"), null, G(Star4));
                    dc.Pop();
                }
                break;
            case "fx_hearts":
                for (int i = 0; i < 4; i++)
                {
                    double t = (Time * 0.35 + i / 4.0) % 1.0;
                    double x = 50 + Math.Sin(t * 6 + i * 2) * 30, y = 150 - t * 140;
                    dc.PushOpacity(Math.Sin(t * Math.PI));
                    dc.PushTransform(new MatrixTransform(1.4, 0, 0, 1.4, x, y));
                    dc.DrawGeometry(B("#F472B6"), null, G(Heart));
                    dc.Pop();
                    dc.Pop();
                }
                break;
            case "fx_bubbles":
                for (int i = 0; i < 6; i++)
                {
                    double t = (Time * 0.25 + i / 6.0) % 1.0;
                    double x = 12 + (i * 37 % 76) + Math.Sin(Time * 2 + i) * 4, y = 190 - t * 185, r = 3 + i % 3 * 1.6;
                    dc.PushOpacity(Math.Min(1, (1 - t) * 3));
                    dc.DrawEllipse(BubbleBrush, P("#E0F2FE", 0.8), new Point(x, y), r, r);
                    dc.Pop();
                }
                break;
            case "fx_snow":
            case "fx_leaves":
                bool snow = item == "fx_snow";
                for (int i = 0; i < 8; i++)
                {
                    double t = (Time * (snow ? 0.18 : 0.22) + i / 8.0) % 1.0;
                    double x = 6 + (i * 29 % 88) + Math.Sin(Time * 1.5 + i * 1.3) * 7, y = -4 + t * 196;
                    dc.PushOpacity(Math.Min(1, (1 - t) * 4));
                    if (snow) dc.DrawEllipse(B("#F8FAFC"), null, new Point(x, y), 1.8 + i % 2, 1.8 + i % 2);
                    else
                    {
                        dc.PushTransform(new RotateTransform(Time * 90 + i * 40, x, y));
                        dc.DrawEllipse(B(i % 2 == 0 ? "#F97316" : "#DC2626"), null, new Point(x, y), 4, 2);
                        dc.Pop();
                    }
                    dc.Pop();
                }
                break;
            case "fx_notes":
                for (int i = 0; i < 3; i++)
                {
                    double t = (Time * 0.3 + i / 3.0) % 1.0;
                    var note = Notes[i];
                    dc.PushOpacity(Math.Sin(t * Math.PI));
                    dc.DrawText(note, new Point(70 + Math.Sin(t * 5 + i) * 10 + i * 4, 70 - t * 60));
                    dc.Pop();
                }
                break;
            case "fx_code":
                for (int i = 0; i < 9; i++)
                {
                    double t = (Time * 0.3 + i / 9.0) % 1.0;
                    var bit = Bits[i % Bits.Length];
                    dc.PushOpacity(Math.Min(1, (1 - t) * 3) * 0.9);
                    dc.DrawText(bit, new Point(4 + (i * 31 % 86), t * 190 - 6));
                    dc.Pop();
                }
                break;
        }
    }

    // ----- Compagnons -----

    private void DrawPet(DrawingContext dc, string item)
    {
        if (item.Length == 0) return;
        double hop = Walking ? Math.Abs(Math.Sin(Walk * 1.3)) * 6 : 0;
        double x = Facing < 0 ? 92 : 8;
        // Le compagnon regarde dans le même sens que son maître.
        dc.PushTransform(new TranslateTransform(x, 0));
        if (Facing < 0) dc.PushTransform(new ScaleTransform(-1, 1));
        bool floats = item is "pet_ghost" or "pet_owl";
        if (!floats) dc.DrawEllipse(Shadow, null, new Point(0, 195), 12, 3.2);
        double fly = floats ? 30 + Math.Sin(Time * 2.2) * 4 : hop;
        dc.PushTransform(new TranslateTransform(0, -fly));
        switch (item)
        {
            case "pet_blob":
                dc.DrawGeometry(R("#E5484D"), L("#E5484D"), G("M -11,194 Q -12,175 0,174 Q 12,175 11,194 Z"));
                dc.DrawEllipse(B(Ink), null, new Point(-4, 184), 1.6, 2.2);
                dc.DrawEllipse(B(Ink), null, new Point(4, 184), 1.6, 2.2);
                dc.DrawEllipse(B("#FFFFFF", 0), null, new Point(-5, 179), 2, 1.3);
                break;
            case "pet_slime":
                double squash = 1 + Math.Sin(Time * 4) * 0.06;
                dc.PushTransform(new ScaleTransform(1 / squash, squash, 0, 194));
                dc.DrawGeometry(SlimeBrush, P("#15803D", 1.4), G("M -12,194 Q -13,180 -4,176 Q 0,168 4,176 Q 13,180 12,194 Z"));
                dc.DrawEllipse(B(Ink), null, new Point(-4, 186), 1.6, 2);
                dc.DrawEllipse(B(Ink), null, new Point(4, 186), 1.6, 2);
                dc.DrawEllipse(B("#FFFFFF"), null, new Point(-6, 180), 1.8, 1.2);
                dc.Pop();
                break;
            case "pet_cat":
                dc.DrawGeometry(null, P("#F59E0B", 3), G("M -9,188 Q -18,180 -13,170"));
                dc.DrawEllipse(V("#F59E0B"), L("#F59E0B"), new Point(0, 188), 10, 7);
                dc.DrawEllipse(R("#F59E0B"), L("#F59E0B"), new Point(9, 179), 7, 6.5);
                dc.DrawGeometry(V("#F59E0B"), L("#F59E0B", 1.2), G("M 3,175 L 4,168 L 8,173 Z M 15,175 L 14,168 L 10,173 Z"));
                dc.DrawEllipse(B(Ink), null, new Point(7, 179), 1, 1.4);
                dc.DrawEllipse(B(Ink), null, new Point(12, 179), 1, 1.4);
                break;
            case "pet_dog":
                double wag = Math.Sin(Time * 10) * 12;
                dc.PushTransform(new RotateTransform(wag, -9, 186));
                dc.DrawGeometry(null, P("#A16207", 3), G("M -9,186 Q -16,180 -14,173"));
                dc.Pop();
                dc.DrawEllipse(V("#CA8A04"), L("#CA8A04"), new Point(0, 188), 11, 7);
                dc.DrawEllipse(R("#CA8A04"), L("#CA8A04"), new Point(10, 179), 7.5, 7);
                dc.DrawEllipse(V("#854D0E"), null, new Point(5, 178), 2.8, 5.5);
                dc.DrawEllipse(B(Ink), null, new Point(12, 178), 1.1, 1.5);
                dc.DrawEllipse(B(Ink), null, new Point(17, 181), 1.8, 1.4);
                break;
            case "pet_bunny":
                dc.DrawEllipse(V("#F8FAFC"), L("#CBD5E1"), new Point(-1, 188), 10, 7);
                dc.DrawEllipse(R("#F8FAFC"), L("#CBD5E1"), new Point(8, 180), 7, 6.5);
                dc.DrawEllipse(V("#F8FAFC"), L("#CBD5E1", 1.2), new Point(5, 167), 2.6, 8);
                dc.DrawEllipse(V("#F8FAFC"), L("#CBD5E1", 1.2), new Point(10.5, 166), 2.6, 8);
                dc.DrawEllipse(B("#F9A8D4"), null, new Point(10.5, 166), 1.2, 5.5);
                dc.DrawEllipse(B("#FFFFFF"), L("#CBD5E1", 1), new Point(-10, 186), 3.2, 3.2);
                dc.DrawEllipse(B(Ink), null, new Point(10, 179), 1.1, 1.5);
                break;
            case "pet_duck":
                dc.DrawEllipse(V("#FACC15"), L("#FACC15"), new Point(0, 188), 10, 7);
                dc.DrawEllipse(R("#FACC15"), L("#FACC15"), new Point(7, 177), 6.5, 6.5);
                dc.DrawGeometry(B("#F97316"), L("#F97316", 1), G("M 12,177 L 19,178.5 L 12,181 Z"));
                dc.DrawEllipse(B(Ink), null, new Point(9, 175.5), 1.1, 1.4);
                dc.DrawGeometry(B("#EAB308"), null, G("M -6,186 Q 0,181 5,187 Q 0,191 -6,186 Z"));
                break;
            case "pet_fox":
                dc.DrawGeometry(V("#EA580C"), L("#EA580C"), G("M -8,190 Q -22,186 -18,172 Q -10,180 -6,186 Z"));
                dc.DrawEllipse(B("#FFFFFF"), null, new Point(-18.5, 173.5), 2.5, 2.5);
                dc.DrawEllipse(V("#EA580C"), L("#EA580C"), new Point(0, 188), 10, 7);
                dc.DrawGeometry(R("#EA580C"), L("#EA580C"), G("M 2,182 Q 2,172 9,172 Q 16,172 18,181 Q 12,186 2,182 Z"));
                dc.DrawGeometry(V("#EA580C"), L("#EA580C", 1.1), G("M 4,175 L 4,166 L 9,172 Z M 14,174 L 15,166 L 10,172 Z"));
                dc.DrawGeometry(B("#FFFFFF"), null, G("M 11,181 Q 15,180 18,181 Q 14,184 11,181 Z"));
                dc.DrawEllipse(B(Ink), null, new Point(11, 177), 1, 1.4);
                break;
            case "pet_owl":
                double flap = Math.Sin(Time * 8) * 20;
                dc.PushTransform(new RotateTransform(-flap, -8, 178));
                dc.DrawEllipse(V("#78350F"), null, new Point(-11, 180), 4, 7);
                dc.Pop();
                dc.PushTransform(new RotateTransform(flap, 8, 178));
                dc.DrawEllipse(V("#78350F"), null, new Point(11, 180), 4, 7);
                dc.Pop();
                dc.DrawEllipse(V("#A16207"), L("#A16207"), new Point(0, 180), 9, 11);
                dc.DrawEllipse(B("#FEF3C7"), null, new Point(0, 184), 5.5, 6);
                dc.DrawEllipse(B("#FFFFFF"), P(Ink, 0.8), new Point(-3.5, 175), 3.4, 3.4);
                dc.DrawEllipse(B("#FFFFFF"), P(Ink, 0.8), new Point(3.5, 175), 3.4, 3.4);
                dc.DrawEllipse(B(Ink), null, new Point(-3, 175), 1.5, 1.5);
                dc.DrawEllipse(B(Ink), null, new Point(4, 175), 1.5, 1.5);
                dc.DrawGeometry(B("#F59E0B"), null, G("M -1.5,178 L 1.5,178 L 0,181 Z"));
                break;
            case "pet_ghost":
                dc.PushOpacity(0.8 + Math.Sin(Time * 3) * 0.1);
                dc.DrawGeometry(GhostBrush, P("#CBD5E1", 1.2), G("M -10,190 L -10,176 Q -10,164 0,164 Q 10,164 10,176 L 10,190 L 6.5,187 L 3,190 L 0,187 L -3,190 L -6.5,187 Z"));
                dc.DrawEllipse(B(Ink), null, new Point(-3, 175), 1.6, 2.2);
                dc.DrawEllipse(B(Ink), null, new Point(4, 175), 1.6, 2.2);
                dc.DrawEllipse(B("#FDA4AF"), null, new Point(0.5, 181), 2, 1.4);
                dc.Pop();
                break;
            case "pet_robot":
                bool blink = (int)(Time * 2) % 2 == 0;
                dc.DrawLine(P("#64748B", 1.4), new Point(0, 168), new Point(0, 163));
                dc.DrawEllipse(B(blink ? "#F43F5E" : "#7F1D1D"), null, new Point(0, 162), 2, 2);
                dc.DrawRoundedRectangle(V("#94A3B8"), L("#94A3B8"), new Rect(-8, 168, 16, 12), 3, 3);
                dc.DrawRoundedRectangle(B("#0F172A"), null, new Rect(-6, 170.5, 12, 6), 2, 2);
                dc.DrawEllipse(B("#22D3EE"), null, new Point(-2.5, 173.5), 1.3, 1.3);
                dc.DrawEllipse(B("#22D3EE"), null, new Point(2.5, 173.5), 1.3, 1.3);
                dc.DrawRoundedRectangle(V("#CBD5E1"), L("#94A3B8"), new Rect(-9, 181, 18, 9), 3, 3);
                dc.DrawEllipse(V("#475569"), L("#475569", 1), new Point(0, 192), 4, 3);
                break;
        }
        dc.Pop();
        if (Facing < 0) dc.Pop();
        dc.Pop();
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
