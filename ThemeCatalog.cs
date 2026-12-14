using System;
using System.Linq;

namespace BureautiqueApp;

/// <summary>
/// Description d'un thème du launcher : couleurs, particules, guirlande, petit accessoire sur le nom…
/// (les dessins eux-mêmes sont dans ThemeArt / ParticleLayer / GarlandLayer).
/// </summary>
public sealed record ThemeInfo(
    string Key,
    string Name,
    string Description,
    string Accent,       // couleur principale des boutons / jauges
    string GlowA,        // lueur en haut à gauche
    string GlowB,        // lueur en bas à droite
    string Particles,    // none | snow | leaves | petals | bats | sparkles | fireflies
    string Garland,      // none | christmas | halloween | flowers | bunting | leaves | icicles
    string Badge,        // accessoire sur le nom : santa | witch | flower | sunglasses | leaf | peak | beanie
    bool SnowCaps,       // neige posée sur les titres et les cartes
    string Scene,        // none | mountain | snowmountain | cardboard | arena | retrowave (grand décor dessiné)
    string CardDecor = "none");  // none | stitch (coutures autour des cartes)

public static class ThemeCatalog
{
    public static readonly ThemeInfo Classic = new("none", "Classique", "Le launcher sans décor.",
        "", "", "", "none", "none", "", false, "none");

    public static readonly ThemeInfo[] All =
    {
        Classic,
        new("christmas", "Noël", "Neige qui tombe et se pose sur les textes, guirlande de sapin lumineuse, bonnet de Père Noël.",
            "#E23B3B", "#B91C1C", "#166534", "snow", "christmas", "santa", true, "none"),
        new("halloween", "Halloween", "Chauves-souris, toiles d'araignée, guirlande orange et violette, chapeau de sorcière.",
            "#FF7A1A", "#6B21A8", "#C2410C", "bats", "halloween", "witch", false, "none"),
        new("spring", "Printemps", "Pétales de cerisier qui volent, guirlande de fleurs pastel.",
            "#F472B6", "#DB2777", "#16A34A", "petals", "flowers", "flower", false, "none"),
        new("summer", "Été", "Lumière chaude, éclats de soleil, fanions colorés et lunettes de soleil.",
            "#F59E0B", "#EA580C", "#0891B2", "sparkles", "bunting", "sunglasses", false, "none"),
        new("autumn", "Automne", "Feuilles d'érable qui tombent en tourbillonnant, guirlande de feuilles.",
            "#EA580C", "#9A3412", "#713F12", "leaves", "leaves", "leaf", false, "none"),
        new("mountain", "Montagne", "Coucher de soleil sur les sommets, forêts de sapins et lucioles.",
            "#34D399", "#7C3AED", "#F97316", "fireflies", "none", "peak", false, "mountain"),
        new("snowmountain", "Montagne enneigée", "Sommets et sapins sous la neige, clair de lune, stalactites de glace.",
            "#7DD3FC", "#1D4ED8", "#38BDF8", "snow", "icicles", "beanie", true, "snowmountain"),

        // ----- Thèmes « univers » (dessins originaux) -----
        new("atelier", "Atelier", "Tout est fait main : fond en carton, cartes cousues, ruban de feutre à boutons, confettis de papier.",
            "#E8A33D", "#C2410C", "#1E3A8A", "confetti", "stitch", "button", false, "cardboard", "stitch"),
        new("isart", "ISART", "Esprit école de jeu vidéo : pixels qui montent, barre de vie en haut, manette sur le nom.",
            "#22D3EE", "#7C3AED", "#0891B2", "pixels", "pixels", "gamepad", false, "none"),
        new("hacker", "Terminal", "Écran de hacker : code hexadécimal qui défile, invite de commande qui clignote, lueur verte.",
            "#22C55E", "#14532D", "#7F1D1D", "code", "terminal", "terminal", false, "none"),
        new("arena", "Néon Arena", "Stade futuriste : sol en grille néon, projecteurs, traînées de vitesse cyan et magenta.",
            "#22D3EE", "#DB2777", "#0E7490", "streaks", "none", "bolt", false, "arena"),
        new("retro", "Horizon Rétro", "Ambiance années 80 : soleil rayé au couchant, grille qui file vers l'horizon, étoiles.",
            "#F472B6", "#7C3AED", "#F97316", "stars", "none", "sunset", false, "retrowave"),
    };

    public static ThemeInfo Get(string? key) => All.FirstOrDefault(t => t.Key == key) ?? Classic;

    /// <summary>Le thème qui correspond à la période de l'année (mode automatique).</summary>
    public static string ForDate(DateTime date)
    {
        int d = date.Month * 100 + date.Day; // ex : 1213 = 13 décembre
        if (d >= 1201 || d <= 106) return "christmas";      // 1er déc → 6 janv
        if (d >= 1015 && d <= 1102) return "halloween";     // 15 oct → 2 nov
        if (d >= 320 && d <= 620) return "spring";
        if (d >= 621 && d <= 922) return "summer";
        if (d >= 923 && d <= 1130) return "autumn";
        return "snowmountain";                              // 7 janv → 19 mars : plein hiver
    }
}
