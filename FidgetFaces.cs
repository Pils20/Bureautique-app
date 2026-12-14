using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Media3D;

namespace BureautiqueApp;

/// <summary>Conversion des formes (FidgetLayout) en objets 3D WPF, avec leurs matières.</summary>
internal static class Fidget3D
{
    public static MeshGeometry3D ToWpf(MeshData m)
    {
        var mesh = new MeshGeometry3D
        {
            Positions = new Point3DCollection(m.Positions.Select(p => new Point3D(p.X, p.Y, p.Z))),
            Normals = new Vector3DCollection(m.Normals.Select(n => new Vector3D(n.X, n.Y, n.Z))),
            TriangleIndices = new Int32Collection(m.Indices)
        };
        mesh.Freeze();
        return mesh;
    }

    /// <summary>Plastique : couleur + reflet blanc plus ou moins fort (shine).</summary>
    public static Material Material(string hex, double shine)
    {
        var group = new MaterialGroup();
        group.Children.Add(new DiffuseMaterial(new SolidColorBrush(Parse(hex))));
        if (shine > 0)
            group.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromArgb((byte)(shine * 210), 0xFF, 0xFF, 0xFF)), 45));
        group.Freeze();
        return group;
    }

    /// <summary>Construit une pièce. Les couches « lumineuses » renvoient leur pinceau pour pouvoir les allumer.</summary>
    public static Model3DGroup Build(Piece piece, List<SolidColorBrush> glows)
    {
        var group = new Model3DGroup();
        foreach (var layer in piece.Layers)
        {
            Material material;
            if (layer.Glow)
            {
                var glow = new SolidColorBrush(Parse(layer.Color)) { Opacity = 0 };
                glows.Add(glow);
                var m = new MaterialGroup();
                m.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(0x12, 0x12, 0x15))));
                m.Children.Add(new EmissiveMaterial(glow));
                material = m;
            }
            else
            {
                material = Material(layer.Color, layer.Shine);
            }
            group.Children.Add(new GeometryModel3D(ToWpf(layer.Mesh), material));
        }
        return group;
    }

    public static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);
}

/// <summary>
/// Les 6 faces : chaque pièce est un objet 3D qui réagit à la souris (ModelUIElement3D).
/// Les pièces « attrapent » le clic (e.Handled) pour ne pas faire tourner le cube en même temps.
/// </summary>
internal static class FidgetFaces
{
    // =====================================================================
    //  Face 1 : 5 boutons qui s'enfoncent
    // =====================================================================

    public static IEnumerable<Visual3D> Buttons(FaceContext ctx)
    {
        foreach (var piece in FidgetLayout.Buttons())
        {
            if (piece.Name == "deco") { yield return Deco(piece); continue; }
            yield return PressButton(piece, FidgetLayout.ButtonTravel, FidgetSound.Press, FidgetSound.Release);
        }
    }

    /// <summary>Une pièce qui s'enfonce quand on clique, et se soulève un peu au survol.</summary>
    private static ModelUIElement3D PressButton(Piece piece, double travel, FidgetSound down, FidgetSound up)
    {
        var move = new TranslateTransform3D();
        var element = new ModelUIElement3D { Model = Fidget3D.Build(piece, new()), Transform = move };
        bool pressed = false;

        void MoveTo(double z, int ms, IEasingFunction? ease = null) =>
            move.BeginAnimation(TranslateTransform3D.OffsetZProperty, new DoubleAnimation(z, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease });

        element.MouseEnter += (_, _) => { if (!pressed) MoveTo(0.012, 120); };
        element.MouseLeave += (_, _) => { if (!pressed) MoveTo(0, 160); };
        element.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            pressed = true;
            element.CaptureMouse();
            MoveTo(-travel, 45);
            FidgetSounds.Play(down);
        };
        void Up()
        {
            if (!pressed) return;
            pressed = false;
            element.ReleaseMouseCapture();
            MoveTo(element.IsMouseOver ? 0.012 : 0, 220, new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.7 });
            FidgetSounds.Play(up);
        }
        element.MouseLeftButtonUp += (_, e) => { e.Handled = true; Up(); };
        element.LostMouseCapture += (_, _) => Up();
        return element;
    }

    // =====================================================================
    //  Face 2 : 2 interrupteurs (la piste s'allume en vert)
    // =====================================================================

    public static IEnumerable<Visual3D> Switches(FaceContext ctx)
    {
        var pieces = FidgetLayout.Switches();
        for (int i = 0; i < FidgetLayout.SwitchSpots.Length; i++)
        {
            double travel = FidgetLayout.SwitchTravel(FidgetLayout.SwitchSpots[i].Scale);
            var glows = new List<SolidColorBrush>();
            var track = new ModelUIElement3D { Model = Fidget3D.Build(pieces.First(p => p.Name == $"switch{i}-track"), glows) };
            var slide = new TranslateTransform3D(-travel, 0, 0);
            var knob = new ModelUIElement3D { Model = Fidget3D.Build(pieces.First(p => p.Name == $"switch{i}-knob"), new()), Transform = slide };

            bool on = false;
            void Toggle(MouseButtonEventArgs e)
            {
                e.Handled = true;
                on = !on;
                slide.BeginAnimation(TranslateTransform3D.OffsetXProperty, new DoubleAnimation(on ? travel : -travel, TimeSpan.FromMilliseconds(200))
                {
                    EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.45 }
                });
                foreach (var glow in glows)
                    glow.BeginAnimation(Brush.OpacityProperty, new DoubleAnimation(on ? 0.95 : 0, TimeSpan.FromMilliseconds(160)));
                FidgetSounds.Play(FidgetSound.Switch);
            }
            track.MouseLeftButtonDown += (_, e) => Toggle(e);
            knob.MouseLeftButtonDown += (_, e) => Toggle(e);
            track.MouseLeftButtonUp += (_, e) => e.Handled = true;
            knob.MouseLeftButtonUp += (_, e) => e.Handled = true;

            yield return track;
            yield return knob;
        }
    }

    // =====================================================================
    //  Face 3 : joystick qui s'incline et revient en rebondissant
    // =====================================================================

    public static IEnumerable<Visual3D> Joystick(FaceContext ctx)
    {
        foreach (var piece in FidgetLayout.Joystick())
        {
            if (piece.Name == "deco") { yield return Deco(piece); continue; }

            var tilt = new AxisAngleRotation3D(new Vector3D(1, 0, 0), 0);
            var stick = new ModelUIElement3D { Model = Fidget3D.Build(piece, new()), Transform = new RotateTransform3D(tilt) };
            bool held = false, atEdge = false;

            stick.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                held = true;
                double current = tilt.Angle;
                tilt.BeginAnimation(AxisAngleRotation3D.AngleProperty, null);
                tilt.Angle = current;
                stick.CaptureMouse();
                FidgetSounds.Play(FidgetSound.Press);
            };
            stick.MouseMove += (_, e) =>
            {
                if (!held || ctx.ToLocal(e, 0, 0, 0.3) is not { } p) return;
                double length = Math.Sqrt(p.X * p.X + p.Y * p.Y);
                if (length < 0.005) return;
                // Incliné vers la souris : l'axe est perpendiculaire à la direction tirée.
                double angle = Math.Min(FidgetLayout.JoystickMaxTilt, length * 75);
                tilt.Axis = new Vector3D(-p.Y, p.X, 0);
                tilt.Angle = angle;
                bool edge = angle >= FidgetLayout.JoystickMaxTilt;
                if (edge && !atEdge) FidgetSounds.Play(FidgetSound.Thunk);
                atEdge = edge;
            };
            void Let()
            {
                if (!held) return;
                held = false;
                atEdge = false;
                stick.ReleaseMouseCapture();
                tilt.BeginAnimation(AxisAngleRotation3D.AngleProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(550))
                {
                    EasingFunction = new ElasticEase { Oscillations = 2, Springiness = 5, EasingMode = EasingMode.EaseOut }
                });
                FidgetSounds.Play(FidgetSound.Release);
            }
            stick.MouseLeftButtonUp += (_, e) => { e.Handled = true; Let(); };
            stick.LostMouseCapture += (_, _) => Let();
            yield return stick;
        }
    }

    // =====================================================================
    //  Face 4 : 3 engrenages qui s'engrènent (celui du milieu tourne à l'envers)
    // =====================================================================

    public static IEnumerable<Visual3D> Gears(FaceContext ctx)
    {
        var pieces = FidgetLayout.Gears();
        yield return Deco(pieces.First(p => p.Name == "deco"));

        var centers = FidgetLayout.GearCenters;
        var rotations = centers.Select(_ => new AxisAngleRotation3D(new Vector3D(0, 0, 1), 0)).ToArray();
        double halfTooth = 180.0 / FidgetLayout.GearTeeth;
        var spinner = new Spinner(angle =>
        {
            rotations[0].Angle = angle;
            rotations[1].Angle = -angle + halfTooth; // décalé d'une demi-dent pour que les dents s'emboîtent
            rotations[2].Angle = angle;
        }, halfTooth, FidgetSound.Tick);

        for (int i = 0; i < centers.Length; i++)
        {
            int index = i;
            double cx = centers[i];
            double direction = i == 1 ? -1 : 1;
            var gear = new ModelUIElement3D
            {
                Model = Fidget3D.Build(pieces.First(p => p.Name == $"gear{i}"), new()),
                Transform = new RotateTransform3D(rotations[i], new Point3D(cx, 0, 0))
            };
            bool held = false;
            double lastAngle = 0;
            double? AngleAt(MouseEventArgs e) =>
                ctx.ToLocal(e, cx, 0, 0.1) is { } p ? Math.Atan2(p.Y, p.X - cx) * 180 / Math.PI : null;

            gear.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                if (AngleAt(e) is not { } a) return;
                held = true;
                lastAngle = a;
                gear.CaptureMouse();
                spinner.Grab();
            };
            gear.MouseMove += (_, e) =>
            {
                if (!held || AngleAt(e) is not { } a) return;
                double d = Wrap(a - lastAngle);
                lastAngle = a;
                spinner.Drag(d * direction);
            };
            void Let()
            {
                if (!held) return;
                held = false;
                gear.ReleaseMouseCapture();
                spinner.Release();
            }
            gear.MouseLeftButtonUp += (_, e) => { e.Handled = true; Let(); };
            gear.LostMouseCapture += (_, _) => Let();
            gear.MouseWheel += (_, e) => { e.Handled = true; spinner.Nudge((e.Delta > 0 ? 380 : -380) * direction); };
            _ = index;
            yield return gear;
        }
    }

    // =====================================================================
    //  Face 5 : grosse molette crantée
    // =====================================================================

    public static IEnumerable<Visual3D> Dial(FaceContext ctx)
    {
        foreach (var piece in FidgetLayout.Dial())
        {
            if (piece.Name == "deco") { yield return Deco(piece); continue; }

            var rotation = new AxisAngleRotation3D(new Vector3D(0, 0, 1), 0);
            var glows = new List<SolidColorBrush>();
            var dial = new ModelUIElement3D { Model = Fidget3D.Build(piece, glows), Transform = new RotateTransform3D(rotation) };
            foreach (var glow in glows) glow.Opacity = 0.9; // le repère violet est toujours allumé

            var spinner = new Spinner(angle => rotation.Angle = angle, 12, FidgetSound.Detent, friction: 1.3);
            bool held = false;
            double lastAngle = 0;
            double? AngleAt(MouseEventArgs e) =>
                ctx.ToLocal(e, 0, 0, 0.19) is { } p ? Math.Atan2(p.Y, p.X) * 180 / Math.PI : null;

            dial.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                if (AngleAt(e) is not { } a) return;
                held = true;
                lastAngle = a;
                dial.CaptureMouse();
                spinner.Grab();
            };
            dial.MouseMove += (_, e) =>
            {
                if (!held || AngleAt(e) is not { } a) return;
                spinner.Drag(Wrap(a - lastAngle));
                lastAngle = a;
            };
            void Let()
            {
                if (!held) return;
                held = false;
                dial.ReleaseMouseCapture();
                spinner.Release();
            }
            dial.MouseLeftButtonUp += (_, e) => { e.Handled = true; Let(); };
            dial.LostMouseCapture += (_, _) => Let();
            dial.MouseWheel += (_, e) => { e.Handled = true; spinner.Nudge(e.Delta > 0 ? 300 : -300); };
            yield return dial;
        }
    }

    // =====================================================================
    //  Face 6 : bille à clic profond + curseur 3 positions
    // =====================================================================

    public static IEnumerable<Visual3D> BallAndSlider(FaceContext ctx)
    {
        foreach (var piece in FidgetLayout.BallAndSlider())
        {
            if (piece.Name == "deco") { yield return Deco(piece); continue; }
            if (piece.Name == "ball") { yield return PressButton(piece, FidgetLayout.BallTravel, FidgetSound.Ball, FidgetSound.Release); continue; }

            // Le curseur.
            var stops = FidgetLayout.SliderStops;
            var slide = new TranslateTransform3D(stops[0], 0, 0);
            var knob = new ModelUIElement3D { Model = Fidget3D.Build(piece, new()), Transform = slide };
            bool held = false;
            int index = 0;
            int Nearest(double x) => Enumerable.Range(0, stops.Length).OrderBy(i => Math.Abs(stops[i] - x)).First();

            knob.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                held = true;
                double current = slide.OffsetX;
                slide.BeginAnimation(TranslateTransform3D.OffsetXProperty, null);
                slide.OffsetX = current;
                knob.CaptureMouse();
            };
            knob.MouseMove += (_, e) =>
            {
                if (!held || ctx.ToLocal(e, 0, FidgetLayout.SliderY, 0.1) is not { } p) return;
                slide.OffsetX = Math.Clamp(p.X, stops[0], stops[^1]);
                int now = Nearest(slide.OffsetX);
                if (now != index)
                {
                    index = now;
                    FidgetSounds.Play(FidgetSound.Tick); // on passe un cran
                }
            };
            void Let()
            {
                if (!held) return;
                held = false;
                knob.ReleaseMouseCapture();
                index = Nearest(slide.OffsetX);
                double from = slide.OffsetX;
                slide.OffsetX = stops[index];
                slide.BeginAnimation(TranslateTransform3D.OffsetXProperty, new DoubleAnimation(from, stops[index], TimeSpan.FromMilliseconds(170))
                {
                    EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 }
                });
                FidgetSounds.Play(FidgetSound.Snap);
            }
            knob.MouseLeftButtonUp += (_, e) => { e.Handled = true; Let(); };
            knob.LostMouseCapture += (_, _) => Let();
            yield return knob;
        }
    }

    // =====================================================================
    //  Outils
    // =====================================================================

    /// <summary>Pièce décorative (creux, socles) : pas cliquable, donc glisser dessus fait tourner le cube.</summary>
    private static ModelVisual3D Deco(Piece piece) => new() { Content = Fidget3D.Build(piece, new()) };

    /// <summary>Ramène un écart d'angle entre -180° et 180° (passage de 179° à -179°).</summary>
    private static double Wrap(double degrees)
    {
        while (degrees > 180) degrees -= 360;
        while (degrees < -180) degrees += 360;
        return degrees;
    }
}
