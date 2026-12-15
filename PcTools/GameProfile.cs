namespace BureautiqueApp.PcTools;

/// <summary>
/// Réglages appliqués automatiquement quand un jeu passe en plein écran, puis annulés en sortant.
/// Chaque réglage vide (ou 0) = « ne pas changer ».
/// </summary>
public sealed class GameProfile
{
    public string Name { get; set; } = "";
    public string Process { get; set; } = "";       // nom du processus, ex. « cs2 », « VALORANT-Win64-Shipping »
    public bool Enabled { get; set; } = true;
    public string CrosshairId { get; set; } = "";
    public int Hz { get; set; }
    public string ColorPreset { get; set; } = "";
    public string PowerPlan { get; set; } = "";
}
