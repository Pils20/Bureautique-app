using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace BureautiqueApp;

/// <summary>Un crosshair : forme, taille, couleur. Les tailles sont en pixels (à 100 %).</summary>
public class CrosshairStyle
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Mon crosshair";
    public string Game { get; set; } = "perso";
    public string Note { get; set; } = "";

    public string Color { get; set; } = "#00FFFF";
    public int Opacity { get; set; } = 100;      // %
    public int Scale { get; set; } = 100;        // % (taille globale)

    public bool Lines { get; set; } = true;
    public int Length { get; set; } = 4;
    public int Thickness { get; set; } = 2;
    public int Gap { get; set; } = 2;
    public bool TShape { get; set; }             // pas de trait du haut

    public bool Dot { get; set; }
    public int DotSize { get; set; } = 2;

    public bool Outline { get; set; }
    public int OutlineThickness { get; set; } = 1;

    public bool Circle { get; set; }
    public int CircleRadius { get; set; } = 10;

    [JsonIgnore]
    public bool IsCustom => Game == "perso";

    public CrosshairStyle Clone() => (CrosshairStyle)MemberwiseClone();
}

public class CrosshairSettings
{
    public bool Enabled { get; set; }
    public bool AutoHideInValorant { get; set; } = true;
    public string Monitor { get; set; } = "";   // écran du crosshair ("" = écran principal)
    public CrosshairStyle Current { get; set; } = CrosshairPresets.BuiltIn[0].Clone();
    public List<CrosshairStyle> Custom { get; set; } = new();
}

/// <summary>
/// 3 crosshairs par jeu.
/// - Valorant : reproductions de crosshairs de pros (2026) : TenZ (croix cyan), croix pleine blanche, point d'aspas.
/// - CS2 : styles inspirés des pros (petite croix statique).
/// - ROB RUN : jeu sans réglage de crosshair avancé → l'overlay est là le plus utile.
/// </summary>
public static class CrosshairPresets
{
    public static readonly string[] Games = { "valorant", "cs2", "robrun", "perso" };

    public static string GameLabel(string game) => game switch
    {
        "valorant" => "Valorant",
        "cs2" => "CS2",
        "robrun" => "ROB RUN",
        _ => "Mes presets"
    };

    public static readonly List<CrosshairStyle> BuiltIn = new()
    {
        // ---------- Valorant ----------
        new CrosshairStyle
        {
            Id = "val-tenz", Game = "valorant", Name = "TenZ", Note = "Croix fine cyan",
            Color = "#00FFFF", Length = 4, Thickness = 2, Gap = 2
        },
        new CrosshairStyle
        {
            Id = "val-plein", Game = "valorant", Name = "Croix pleine", Note = "Blanche, sans écart",
            Color = "#FFFFFF", Length = 4, Thickness = 2, Gap = 0
        },
        new CrosshairStyle
        {
            Id = "val-aspas", Game = "valorant", Name = "aspas", Note = "Point blanc + contour",
            Color = "#FFFFFF", Lines = false, Dot = true, DotSize = 2, Outline = true
        },

        // ---------- CS2 ----------
        new CrosshairStyle
        {
            Id = "cs2-classique", Game = "cs2", Name = "Classique vert", Note = "Petite croix + contour",
            Color = "#00FF00", Length = 3, Thickness = 1, Gap = 1, Outline = true
        },
        new CrosshairStyle
        {
            Id = "cs2-compact", Game = "cs2", Name = "Compact cyan", Note = "Croix serrée",
            Color = "#00E5FF", Length = 2, Thickness = 1, Gap = 0
        },
        new CrosshairStyle
        {
            Id = "cs2-point", Game = "cs2", Name = "Croix + point", Note = "Jaune, point central",
            Color = "#FFE14D", Length = 3, Thickness = 1, Gap = 2, Dot = true, DotSize = 1, Outline = true
        },

        // ---------- ROB RUN ----------
        new CrosshairStyle
        {
            Id = "rr-point", Game = "robrun", Name = "Point rouge", Note = "Gros point visible",
            Color = "#FF3B3B", Lines = false, Dot = true, DotSize = 4, Outline = true
        },
        new CrosshairStyle
        {
            Id = "rr-cercle", Game = "robrun", Name = "Croix + cercle", Note = "Pour viser à distance",
            Color = "#FFFFFF", Length = 5, Thickness = 2, Gap = 4, Circle = true, CircleRadius = 14, Outline = true
        },
        new CrosshairStyle
        {
            Id = "rr-t", Game = "robrun", Name = "Mini T", Note = "Forme en T, vert",
            Color = "#7CFF4D", Length = 5, Thickness = 2, Gap = 2, TShape = true, Dot = true, DotSize = 2, Outline = true
        },
    };
}
