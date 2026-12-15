using System.Collections.Generic;

namespace BureautiqueApp;

/// <summary>
/// Les 3 modes de l'appli : ce que chacun garde dans le menu.
///  - Performance : Jeu + Écran + Monitoring + Wi-Fi, sans thème, sans fond, sans widgets (le plus léger).
///  - Équilibré  : Performance + Accueil, Widgets, Thèmes et Veille.
///  - Ultra      : tout.
/// </summary>
public static class AppModes
{
    public const string Performance = "performance";
    public const string Balanced = "balanced";
    public const string Ultra = "ultra";

    public static readonly string[] All = { Performance, Balanced, Ultra };

    private static readonly HashSet<string> PerformanceKeys = new()
    {
        "Games", "Crosshair", "Overlay", "Aim", "Display", "Colors", "Monitoring", "Wifi", "Network", "Remote", "AutoClick",
    };

    private static readonly HashSet<string> BalancedKeys = new(PerformanceKeys)
    {
        "Home", "Widgets", "Themes", "Sleep", "Optimize", "Tools", "Class", "Shop", "Profile", "House", "Village",
    };

    public static bool IsPerformance(string mode) => mode == Performance;

    /// <summary>La catégorie (clé de MainWindow.Categories, ou « Home ») est-elle disponible dans ce mode ?</summary>
    public static bool Allows(string mode, string key) => mode switch
    {
        Performance => PerformanceKeys.Contains(key),
        Balanced => BalancedKeys.Contains(key),
        _ => true,
    };

    public static string Name(string mode) => mode switch
    {
        Performance => "Performance",
        Balanced => "Équilibré",
        _ => "Ultra",
    };

    public static string Icon(string mode) => mode switch
    {
        Performance => "",   // éclair
        Balanced => "",      // curseurs
        _ => "",             // étoile
    };

    public static string Description(string mode) => mode switch
    {
        Performance => "Le plus léger possible, pour jouer. Pas de thème, pas de fond, pas de flou, widgets coupés.",
        Balanced => "Les outils de jeu avec un peu de confort : accueil, widgets et thèmes.",
        _ => "Tout le launcher : IA locale, rendus ISART, webcams, bonus…",
    };

    public static string Contents(string mode) => mode switch
    {
        Performance => "Crosshair · Overlay FPS · Aim trainer · Affichage · Couleurs · Monitoring · Wi-Fi",
        Balanced => "Tout Performance + Accueil · Widgets · Thèmes · Veille",
        _ => "Toutes les catégories",
    };
}
