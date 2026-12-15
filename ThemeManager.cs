using System;
using System.Windows;
using System.Windows.Media;

namespace BureautiqueApp;

public class AppearanceSettings
{
    public string Accent { get; set; } = "#E5484D";

    /// <summary>Alléger tout seul les effets (particules, flou) si l'interface rame (portables, petites cartes graphiques).</summary>
    public bool AutoQuality { get; set; } = true;
    public int Transparency { get; set; } = 30;          // 0 = presque opaque, 100 = très transparent
    public string Backdrop { get; set; } = "acrylic";    // acrylic | mica | none
    public string BackgroundPath { get; set; } = "";     // image ou GIF de fond de l'appli ("" = aucun)
    public int BackgroundDim { get; set; } = 45;         // assombrissement du fond (0 .. 90 %)
    public string Theme { get; set; } = "none";          // thème de saison (voir ThemeCatalog)
    public bool ThemeAuto { get; set; }                  // choisit le thème selon la date
    public bool ThemeAnimations { get; set; } = true;
    public int ThemeDensity { get; set; } = 60;          // quantité de particules (0 .. 100)
    public bool AlwaysSmooth { get; set; } = true;       // animations à pleine vitesse même fenêtre inactive
}

/// <summary>
/// Change les couleurs de l'interface en direct. Le thème utilise des « DynamicResource » :
/// quand on remplace une couleur ici, toutes les fenêtres se mettent à jour toutes seules.
/// </summary>
public static class ThemeManager
{
    /// <summary>
    /// Mode Performance : aucun thème, aucun fond, pas de flou derrière la fenêtre (le plus léger possible).
    /// Les réglages ne sont pas effacés : ils reviennent en repassant en Équilibré ou Ultra.
    /// </summary>
    public static bool Lightweight { get; set; }

    /// <summary>Allègement automatique (PC qui rame) : pas de flou derrière la fenêtre, quel que soit le réglage.</summary>
    public static bool ForceNoBlur { get; set; }

    /// <summary>Levé après chaque changement d'apparence (thème, couleur, mode) : le mode Big Picture se met à jour.</summary>
    public static event Action? Applied;

    /// <summary>Le thème réellement affiché (en mode automatique : celui de la période).</summary>
    public static ThemeInfo CurrentTheme(AppearanceSettings a) =>
        Lightweight ? ThemeCatalog.Classic : ThemeCatalog.Get(a.ThemeAuto ? ThemeCatalog.ForDate(DateTime.Today) : a.Theme);

    public static void Apply(AppearanceSettings a)
    {
        var res = Application.Current.Resources;
        var theme = CurrentTheme(a);
        // Un thème impose sa couleur ; en « Classique », c'est la couleur choisie dans Paramètres.
        var accent = CrosshairView.ParseColor(theme.Accent.Length > 0 ? theme.Accent : a.Accent);

        UiFrameRate.AlwaysSmooth = a.AlwaysSmooth;
        res["AccentBrush"] = Frozen(accent);
        res["AccentLightBrush"] = Frozen(Mix(accent, Colors.White, 0.35));
        res["AccentSoftBrush"] = Frozen(Color.FromArgb(0x33, accent.R, accent.G, accent.B));
        var glow = new LinearGradientBrush(Color.FromArgb(0x59, accent.R, accent.G, accent.B),
                                           Color.FromArgb(0x14, accent.R, accent.G, accent.B), 0);
        glow.Freeze();
        res["AccentGlowBrush"] = glow;
        var hover = new LinearGradientBrush(Color.FromArgb(0x2E, accent.R, accent.G, accent.B),
                                            Color.FromArgb(0x0A, accent.R, accent.G, accent.B), 90);
        hover.Freeze();
        res["AccentHoverBrush"] = hover;

        // Transparence → opacité du voile anthracite posé sur le flou.
        double t = Math.Clamp(a.Transparency, 0, 100) / 100.0;
        byte alpha = (byte)Math.Round(0xF5 - t * (0xF5 - 0x40));
        res["WindowTintBrush"] = Frozen(Color.FromArgb(alpha, 0x0B, 0x0B, 0x0D));
        // Menu de gauche : panneau anthracite un peu plus clair que le fond.
        res["SidebarBrush"] = Frozen(Color.FromArgb((byte)Math.Clamp(alpha / 2 + 70, 0, 255), 0x14, 0x14, 0x17));

        WindowEffects.Backdrop = Lightweight || ForceNoBlur ? 1 : a.Backdrop switch { "mica" => 2, "none" => 1, _ => 3 };
        foreach (Window w in Application.Current.Windows)
            if (w is MainWindow || w is ConfirmWindow) WindowEffects.Refresh(w);
        Applied?.Invoke();
    }

    private static SolidColorBrush Frozen(Color c)
    {
        var brush = new SolidColorBrush(c);
        brush.Freeze();
        return brush;
    }

    private static Color Mix(Color a, Color b, double amount) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * amount),
        (byte)(a.G + (b.G - a.G) * amount),
        (byte)(a.B + (b.B - a.B) * amount));
}
