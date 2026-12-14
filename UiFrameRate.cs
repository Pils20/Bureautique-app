namespace BureautiqueApp;

/// <summary>
/// Fluidité de l'interface : quand tu cliques sur la fenêtre (elle est « active »), tout s'anime
/// à la fréquence de ton écran (jusqu'à 240 images/s sur un écran 240 Hz).
/// Quand tu es sur autre chose (un jeu…), les animations décoratives retombent à 30 images/s.
/// </summary>
public static class UiFrameRate
{
    /// <summary>Plafond des animations de l'appli (WPF anime à 60 images/s par défaut).</summary>
    public const int Max = 240;

    /// <summary>Vrai quand la fenêtre principale a le focus.</summary>
    public static bool Active { get; set; }

    /// <summary>Temps minimal entre deux images pour les animations décoratives (particules des thèmes).</summary>
    public static double MinInterval => Active ? 0 : 1 / 30.0;
}
