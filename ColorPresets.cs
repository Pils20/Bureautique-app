using System.Collections.Generic;

namespace BureautiqueApp;

/// <summary>
/// Préréglages de couleurs, basés sur les recommandations trouvées en ligne (décembre 2026) :
/// - Valorant : saturation AMD 160, contraste et luminosité neutres (guide AMD Adrenalin de bo3.gg).
/// - CS2 : « digital vibrance » 65–80 % côté NVIDIA ≈ saturation 160–180 côté AMD, gamma 1.00–1.10
///   pour mieux voir dans les coins sombres (guides skin.land / tradeit.gg).
/// - Autres jeux (Roblox, Fortnite, Rust…) : un boost plus léger, pour garder des couleurs agréables.
/// - GTA 6 / open world : rendu « ciné » un peu plus saturé et légèrement chaud (les guides TV
///   conseillent une température « chaude » plutôt qu'une saturation poussée).
/// </summary>
public static class ColorPresets
{
    public static readonly Dictionary<string, ColorSettings> All = new()
    {
        ["normal"] = new ColorSettings(),
        ["valorant"] = new ColorSettings { Saturation = 160 },
        ["cs2"] = new ColorSettings { Saturation = 170, Gamma = 106, Brightness = 2 },
        ["autres"] = new ColorSettings { Saturation = 135, Contrast = 105, Gamma = 102 },
        ["gta6"] = new ColorSettings { Saturation = 115, Contrast = 104, Gamma = 96, Blue = 96 },
    };

    public static string Label(string key) => key switch
    {
        "normal" => "Normal",
        "valorant" => "Valorant",
        "cs2" => "CS2",
        "autres" => "Autres jeux",
        "gta6" => "GTA 6",
        _ => key
    };
}
