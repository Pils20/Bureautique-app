using System.Collections.Generic;

namespace BureautiqueApp;

/// <summary>Une couche de pièce : une forme + sa matière.</summary>
public sealed record Layer(MeshData Mesh, string Color, double Shine, bool Glow = false);

/// <summary>
/// Une pièce du cube (un bouton, un engrenage…). Les pièces dont le nom commence par « deco »
/// sont décoratives (on peut cliquer dessus pour faire tourner le cube).
/// </summary>
public sealed class Piece
{
    public string Name { get; }
    public List<Layer> Layers { get; } = new();
    public double X { get; init; }   // centre sur la face (pour les rotations / déplacements)
    public double Y { get; init; }

    public Piece(string name) => Name = name;

    public Piece With(MeshData mesh, string color, double shine, bool glow = false)
    {
        Layers.Add(new Layer(mesh, color, shine, glow));
        return this;
    }
}

/// <summary>
/// Où sont les pièces et à quoi elles ressemblent. Sans WPF : on peut faire un rendu de test.
/// Coordonnées d'une face : de -1 à 1, la partie plate va de -0,78 à 0,78. Z = 0 : surface du cube.
/// </summary>
public static class FidgetLayout
{
    public const double CubeRadius = 0.22;      // arrondi des arêtes du cube
    public const string Body = "#1C1C21";
    public const string Plastic = "#2F2F37";
    public const string Hole = "#09090B";
    public const string Rim = "#3A3A44";

    public static MeshData CubeBody() => FidgetMeshes.RoundedBox(1, 1, 1, CubeRadius, 18);

    // ---------- Face 1 : boutons ----------
    public static readonly (double X, double Y, double R)[] ButtonSpots =
    {
        (-0.5, 0.3, 0.18), (0, 0.3, 0.2), (0.5, 0.3, 0.18), (-0.26, -0.3, 0.19), (0.26, -0.3, 0.19)
    };
    public const double ButtonTravel = 0.055;

    public static List<Piece> Buttons()
    {
        var pieces = new List<Piece>();
        var deco = new Piece("deco");
        for (int i = 0; i < ButtonSpots.Length; i++)
        {
            var (x, y, r) = ButtonSpots[i];
            deco.With(FidgetMeshes.Disc(r + 0.045, 0.003, 48, x, y), Hole, 0);
            pieces.Add(new Piece($"button{i}") { X = x, Y = y }
                .With(FidgetMeshes.Cylinder(r, -0.07, 0.085, 0.04, 48, x, y), Plastic, 0.5)
                .With(FidgetMeshes.Dish(r * 0.62, 0.0855, 0.012, 40, x, y), "#28282F", 0.3));
        }
        pieces.Insert(0, deco);
        return pieces;
    }

    // ---------- Face 2 : interrupteurs ----------
    public static readonly (double Y, double Scale)[] SwitchSpots = { (0.32, 1.0), (-0.34, 0.78) };
    public const double SwitchHalfLength = 0.5, SwitchHalfWidth = 0.17, SwitchKnob = 0.135;
    public static double SwitchTravel(double scale) => (SwitchHalfLength - SwitchHalfWidth) * scale;

    public static List<Piece> Switches()
    {
        var pieces = new List<Piece>();
        for (int i = 0; i < SwitchSpots.Length; i++)
        {
            var (y, s) = SwitchSpots[i];
            pieces.Add(new Piece($"switch{i}-track") { Y = y }
                .With(FidgetMeshes.Extrude(FidgetMeshes.Stadium(SwitchHalfLength * s, SwitchHalfWidth * s), 0, 0.028, true, 0, y), Hole, 0.15)
                .With(FidgetMeshes.Extrude(FidgetMeshes.Stadium((SwitchHalfLength - 0.05) * s, (SwitchHalfWidth - 0.05) * s), 0.028, 0.03, true, 0, y), "#22C55E", 0, glow: true));
            pieces.Add(new Piece($"switch{i}-knob") { X = -SwitchTravel(s), Y = y }
                .With(FidgetMeshes.Cylinder(SwitchKnob * s, -0.01, 0.16 * s, 0.07 * s, 48, 0, y), Plastic, 0.6));
        }
        return pieces;
    }

    // ---------- Face 3 : joystick ----------
    public const double JoystickMaxTilt = 24; // degrés

    public static List<Piece> Joystick() => new()
    {
        new Piece("deco")
            .With(FidgetMeshes.Cylinder(0.56, -0.01, 0.03, 0.02, 64), "#141418", 0.2)
            .With(FidgetMeshes.Dish(0.46, 0.031, 0.02, 64), Hole, 0.1),
        new Piece("stick")
            .With(FidgetMeshes.Cylinder(0.085, 0, 0.26, 0, 32), "#24242A", 0.4)
            .With(FidgetMeshes.Cylinder(0.27, 0.2, 0.34, 0.07, 56), Plastic, 0.6)
            .With(FidgetMeshes.Dish(0.18, 0.3405, 0.025, 48), "#26262D", 0.3),
    };

    // ---------- Face 4 : engrenages ----------
    public const int GearTeeth = 10;
    public const double GearRoot = 0.2, GearTip = 0.265, GearSpacing = 0.465;
    public static readonly double[] GearCenters = { -GearSpacing, 0, GearSpacing };

    public static List<Piece> Gears()
    {
        var pieces = new List<Piece>();
        var deco = new Piece("deco");
        foreach (double x in GearCenters) deco.With(FidgetMeshes.Disc(0.3, 0.003, 48, x, 0), Hole, 0);
        pieces.Add(deco);
        for (int i = 0; i < GearCenters.Length; i++)
        {
            double x = GearCenters[i];
            pieces.Add(new Piece($"gear{i}") { X = x }
                .With(FidgetMeshes.Extrude(FidgetMeshes.GearOutline(GearTeeth, GearRoot, GearTip), 0, 0.1, false, x, 0), Plastic, 0.55)
                .With(FidgetMeshes.Cylinder(0.08, 0.1, 0.145, 0.025, 32, x, 0), "#4A4A55", 0.7)
                .With(FidgetMeshes.Disc(0.028, 0.1455, 24, x + 0.13, 0), "#4A4A55", 0.4)); // petit repère pour voir tourner
        }
        return pieces;
    }

    // ---------- Face 5 : molette ----------
    public const double DialRadius = 0.6;

    public static List<Piece> Dial() => new()
    {
        new Piece("deco").With(FidgetMeshes.Disc(0.7, 0.003, 64), Hole, 0),
        new Piece("dial")
            .With(FidgetMeshes.Extrude(FidgetMeshes.GearOutline(48, DialRadius - 0.012, DialRadius + 0.012), 0, 0.15, false), Plastic, 0.45)
            .With(FidgetMeshes.Cylinder(DialRadius - 0.02, 0.1, 0.19, 0.045, 64), Plastic, 0.6)
            .With(FidgetMeshes.Dish(0.36, 0.1905, 0.03, 56), "#27272E", 0.3)
            .With(FidgetMeshes.Cylinder(0.045, 0.18, 0.205, 0.012, 24, 0, 0.46), "#A78BFA", 0.8, glow: true),
    };

    // ---------- Face 6 : bille + curseur ----------
    public const double BallY = 0.3, BallRadius = 0.25, BallTravel = 0.08;
    public const double SliderY = -0.42, SliderHalfLength = 0.58, SliderHalfWidth = 0.13, SliderKnob = 0.12;
    public static readonly double[] SliderStops = { -0.42, 0, 0.42 };

    public static List<Piece> BallAndSlider() => new()
    {
        new Piece("deco")
            .With(FidgetMeshes.Disc(BallRadius + 0.05, 0.003, 56, 0, BallY), Hole, 0)
            .With(FidgetMeshes.Extrude(FidgetMeshes.Stadium(SliderHalfLength, SliderHalfWidth), 0, 0.02, true, 0, SliderY), Hole, 0.15)
            .With(FidgetMeshes.Disc(0.025, 0.0205, 16, SliderStops[0], SliderY), "#3A3A44", 0)
            .With(FidgetMeshes.Disc(0.025, 0.0205, 16, SliderStops[1], SliderY), "#3A3A44", 0)
            .With(FidgetMeshes.Disc(0.025, 0.0205, 16, SliderStops[2], SliderY), "#3A3A44", 0),
        new Piece("ball") { Y = BallY }
            .With(FidgetMeshes.Sphere(BallRadius, -0.05, 56, 28, 0, BallY), "#34343C", 0.85),
        new Piece("slider") { Y = SliderY }
            .With(FidgetMeshes.Cylinder(SliderKnob, -0.01, 0.13, 0.055, 48, 0, SliderY), Plastic, 0.6),
    };
}
