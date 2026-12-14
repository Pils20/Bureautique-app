using System;
using System.Linq;

namespace BureautiqueApp;

/// <summary>Une peinture : couleur unie, dégradé vertical (haut → bas) ou radial (centre → bord).</summary>
public sealed record Paint(string C1, string? C2 = null, bool Radial = false);

/// <summary>De quoi dessiner. WPF l'implémente pour l'appli ; un export SVG sert pour les tests.</summary>
public interface IPainter
{
    void Rect(double x, double y, double w, double h, double r, Paint? fill, string? stroke = null, double strokeWidth = 0);
    void Ellipse(double cx, double cy, double rx, double ry, Paint? fill, string? stroke = null, double strokeWidth = 0);
    void Polygon((double X, double Y)[] points, Paint fill);
    void Text(string text, double cx, double cy, double size, string color, bool bold = false);
    void PushRotate(double degrees, double cx, double cy);
    void Pop();
}

/// <summary>
/// Illustrations des composants (dessinées « à la main », dans une zone de 220 × 130).
/// accent = couleur d'accent de l'appli (pour les petites touches de couleur).
/// </summary>
public static class HardwareDrawings
{
    public const double Width = 220, Height = 130;

    // Ce qui est gravé sur les dessins : rempli avec les vrais composants du PC (HardwareInfo).
    public static string CpuLine1 { get; set; } = "CPU";
    public static string CpuLine2 { get; set; } = "";
    public static string RamLine1 { get; set; } = "RAM";
    public static string RamLine2 { get; set; } = "";

    /// <summary>Prépare les textes des dessins à partir du matériel détecté.</summary>
    public static void SetLabels(HardwareInfo info)
    {
        (CpuLine1, CpuLine2) = CpuLabel(info.Cpu);
        RamLine1 = info.RamType.Length > 0 ? info.RamType : "RAM";
        RamLine2 = (info.RamTotalGb > 0 ? $"{info.RamTotalGb:0} Go" : "") +
                   (info.RamSpeed > 0 ? $" · {info.RamSpeed}" : "");
    }

    /// <summary>« AMD Ryzen 9 7900 » → (RYZEN, 9 7900) ; « Intel Core i7-13700K » → (CORE, i7-13700K).</summary>
    public static (string, string) CpuLabel(string name)
    {
        if (name.Length == 0 || name == "Processeur") return ("CPU", "");
        string n = System.Text.RegularExpressions.Regex.Replace(name,
            @"\((R|TM|tm|r)\)|\bCPU\b|@.*$|\d+-Core Processor|Processor|\b\d+(st|nd|rd|th) Gen\b", " ");
        var words = n.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                     .Where(w => !w.Equals("AMD", StringComparison.OrdinalIgnoreCase) && !w.Equals("Intel", StringComparison.OrdinalIgnoreCase))
                     .ToList();
        if (words.Count == 0) return ("CPU", "");
        string brand = words[0].ToUpperInvariant();
        string model = string.Join("  ", words.Skip(1).Take(3));
        if (brand.Length > 8) brand = brand[..8];
        if (model.Length > 14) model = model[..14];
        return (brand, model);
    }

    private const string Gold = "#D9AE4A", GoldDark = "#9C7A2C";

    public static void Draw(string kind, IPainter p, string accent)
    {
        switch (kind)
        {
            case "gpu": Gpu(p, accent); break;
            case "cpu": Cpu(p, accent); break;
            case "ram": Ram(p, accent); break;
            case "ssd": Ssd(p, accent); break;
            case "psu": Psu(p, accent); break;
        }
    }

    // ---------- Carte graphique : 3 ventilateurs ----------
    private static void Gpu(IPainter p, string accent)
    {
        // Connecteur PCIe doré sous la carte.
        p.Rect(58, 104, 112, 10, 2, new Paint("#1E3B2C"));
        for (double x = 61; x < 167; x += 4.2) p.Rect(x, 106, 2.6, 7, 0.6, new Paint(Gold, GoldDark));
        // Équerre métallique à gauche, avec les sorties vidéo.
        p.Rect(4, 14, 10, 98, 2, new Paint("#C9CDD3", "#8A9099"));
        for (int i = 0; i < 4; i++) p.Rect(6, 26 + i * 19, 6, 11, 1, new Paint("#1A1A1E"));
        // Coque.
        p.Rect(12, 16, 204, 90, 12, new Paint("#3C3C45", "#1C1C22"), "#5A5A66", 1.2);
        p.Rect(20, 22, 188, 2, 1, new Paint("#FFFFFF22"));
        // Liseré d'accent.
        p.Rect(24, 98, 180, 3, 1.5, new Paint(accent));
        // Ventilateurs.
        foreach (double cx in new[] { 52.0, 112, 172 })
        {
            const double cy = 59;
            p.Ellipse(cx, cy, 30, 30, new Paint("#2A2A31", "#101013", true), "#62626E", 2);
            for (int b = 0; b < 9; b++)
            {
                p.PushRotate(b * 40, cx, cy);
                p.Ellipse(cx + 14, cy - 3, 13, 5.2, new Paint("#4A4A55", "#2B2B33"));
                p.Pop();
            }
            p.Ellipse(cx, cy, 9, 9, new Paint("#5C5C68", "#34343C", true), "#70707C", 1);
            p.Ellipse(cx, cy, 2.6, 2.6, new Paint(accent));
        }
    }

    // ---------- Processeur (format AM5, vu de dessus) ----------
    private static void Cpu(IPainter p, string accent)
    {
        // Substrat vert.
        p.Rect(52, 7, 116, 116, 6, new Paint("#2F6E45", "#1C4A2D"), "#3F8A58", 1);
        // Petits composants autour.
        for (int i = 0; i < 6; i++)
        {
            p.Rect(70 + i * 14, 10, 6, 3, 0.5, new Paint("#C7B48A"));
            p.Rect(70 + i * 14, 117, 6, 3, 0.5, new Paint("#C7B48A"));
        }
        // Capot métallique (IHS) avec les encoches de l'AM5.
        p.Rect(62, 17, 96, 96, 5, new Paint("#F1F2F4", "#A9AEB6"), "#D7DAE0", 1);
        foreach (var (x, y, w, h) in new[]
                 {
                     (62.0, 30.0, 7.0, 14.0), (62, 86, 7, 14), (151, 30, 7, 14), (151, 86, 7, 14),
                     (75, 17, 14, 7), (131, 17, 14, 7), (75, 106, 14, 7), (131, 106, 14, 7)
                 })
            p.Rect(x, y, w, h, 1.5, new Paint("#245937"));
        // Reflet.
        p.Polygon(new[] { (70.0, 24.0), (110.0, 24.0), (74.0, 70.0), (70.0, 70.0) }, new Paint("#FFFFFF40"));
        // Gravure.
        p.Text(CpuLine1, 110, 58, 13, "#6B7280", bold: true);
        p.Text(CpuLine2, 110, 75, 10, "#8B919B");
        // Triangle doré (repère du coin 1).
        p.Polygon(new[] { (55.0, 120.0), (55.0, 110.0), (65.0, 120.0) }, new Paint(Gold));
        p.Ellipse(150, 100, 2.5, 2.5, new Paint(accent));
    }

    // ---------- Mémoire vive : 2 barrettes DDR5 ----------
    private static void Ram(IPainter p, string accent)
    {
        for (int stick = 0; stick < 2; stick++)
        {
            double dx = stick == 0 ? 8 : 0, dy = stick == 0 ? -16 : 0; // celle du fond est décalée
            string dark = stick == 0 ? "#1A1A1F" : "#24242B";
            // Circuit + contacts dorés (avec l'encoche DDR5 près du centre).
            p.Rect(8 + dx, 88 + dy, 200, 16, 2, new Paint("#21633F", "#164A2E"));
            for (double x = 12 + dx; x < 204 + dx; x += 4)
                if (Math.Abs(x - (112 + dx)) > 4) p.Rect(x, 96 + dy, 2.4, 9, 0.5, new Paint(Gold, GoldDark));
            // Dissipateur.
            p.Rect(6 + dx, 34 + dy, 204, 58, 5, new Paint("#34343C", dark), "#4C4C57", 1);
            p.Polygon(new[] { (6 + dx, 34 + dy), (60 + dx, 34 + dy), (30 + dx, 92 + dy), (6 + dx, 92 + dy) }, new Paint("#FFFFFF10"));
            p.Rect(18 + dx, 70 + dy, 180, 3, 1.5, new Paint(accent));
            if (stick == 1)
            {
                p.Text(RamLine1, 60, 55, 14, "#C9CBD2", bold: true);
                p.Text(RamLine2, 148, 56, 10, "#8B8F99");
            }
        }
    }

    // ---------- SSD M.2 2280 ----------
    private static void Ssd(IPainter p, string accent)
    {
        // Circuit noir.
        p.Rect(14, 40, 196, 50, 4, new Paint("#1C1C21", "#0F0F12"), "#33333B", 1);
        // Connecteur doré à gauche (avec l'encoche « M »).
        p.Rect(4, 46, 12, 38, 1.5, new Paint("#1C1C21"));
        for (double y = 48; y < 82; y += 3.6)
            if (y < 70 || y > 74) p.Rect(5, y, 9, 2.2, 0.4, new Paint(Gold, GoldDark));
        // Encoche de vis à droite.
        p.Ellipse(210, 65, 6, 6, new Paint("#1E1E24"));
        p.Ellipse(210, 65, 3.4, 3.4, new Paint(Gold));
        // Étiquette.
        p.Rect(38, 46, 150, 38, 3, new Paint("#2E2E36", "#202027"));
        p.Rect(38, 46, 150, 4, 2, new Paint(accent));
        p.Text("NVMe  SSD", 113, 63, 12, "#D7D9DF", bold: true);
        p.Text("PCIe 4.0 · M.2 2280", 113, 77, 8.5, "#8B8F99");
        // Petits composants.
        p.Rect(26, 52, 6, 4, 0.5, new Paint("#4B4B55"));
        p.Rect(26, 74, 6, 4, 0.5, new Paint("#4B4B55"));
        p.Rect(194, 52, 6, 4, 0.5, new Paint("#4B4B55"));
    }

    // ---------- Alimentation ----------
    private static void Psu(IPainter p, string accent)
    {
        // Boîtier.
        p.Rect(34, 12, 152, 106, 9, new Paint("#3A3A43", "#1B1B20"), "#56565F", 1.2);
        p.Rect(42, 18, 136, 2, 1, new Paint("#FFFFFF20"));
        // Grille du ventilateur.
        const double cx = 110, cy = 66;
        p.Ellipse(cx, cy, 44, 44, new Paint("#18181C", "#0D0D10", true), "#5A5A64", 2);
        foreach (double r in new[] { 36.0, 27, 18 }) p.Ellipse(cx, cy, r, r, null, "#3C3C46", 1.4);
        for (int k = 0; k < 6; k++)
        {
            p.PushRotate(k * 30, cx, cy);
            p.Rect(cx - 44, cy - 0.7, 88, 1.4, 0.5, new Paint("#3C3C46"));
            p.Pop();
        }
        p.Ellipse(cx, cy, 9, 9, new Paint("#4A4A55", "#2A2A31", true), "#62626E", 1);
        p.Ellipse(cx, cy, 2.6, 2.6, new Paint(accent));
        // Étiquette « 80+ » dorée et interrupteur.
        p.Rect(42, 24, 26, 14, 2, new Paint("#E7C46A", "#B48A2E"));
        p.Text("80+", 55, 31, 8, "#3A2A05", bold: true);
        p.Rect(166, 98, 12, 12, 2, new Paint("#111114"), "#4A4A52", 1);
        p.Rect(169, 101, 6, 6, 1, new Paint(accent));
    }
}
