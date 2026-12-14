using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Media3D;

namespace BureautiqueApp;

/// <summary>
/// Le fidget cube en vraie 3D : corps aux arêtes arrondies + pièces en relief éclairées.
/// Glisser sur le corps (ou autour) le fait tourner dans tous les sens ; lancé, il continue sur
/// sa lancée et ralentit tout seul. Il flotte doucement quand on ne le touche pas.
/// </summary>
public sealed class FidgetCube : Grid
{
    private const double DegreesPerPixel = 0.45;
    private const double Friction = 0.9;
    private const double MaxSpeed = 1500;

    private static readonly Quaternion StartRotation =
        new Quaternion(new Vector3D(1, 0, 0), 22) * new Quaternion(new Vector3D(0, 1, 0), -32);

    private readonly Viewport3D _viewport;
    private readonly QuaternionRotation3D _rotation = new();
    private Quaternion _q = StartRotation;

    private bool _dragging;
    private Point _last;
    private DateTime _lastMove;
    private Vector3D _spinAxis = new(0, 1, 0);
    private double _spinSpeed;
    private bool _animating;
    private TimeSpan _lastFrame;

    public FidgetCube()
    {
        Background = Brushes.Transparent;
        Unloaded += (_, _) => StopAnimation(); // fenêtre fermée : on arrête l'animation

        _viewport = new Viewport3D
        {
            Camera = new PerspectiveCamera(new Point3D(0, 0, 6.4), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 38)
        };

        // Lumières : douce partout, principale en haut à gauche, et un contre-jour léger.
        var lights = new Model3DGroup();
        lights.Children.Add(new AmbientLight(Color.FromRgb(0x5C, 0x5C, 0x66)));
        lights.Children.Add(new DirectionalLight(Color.FromRgb(0xE0, 0xE0, 0xE8), new Vector3D(-0.4, -0.6, -1)));
        lights.Children.Add(new DirectionalLight(Color.FromRgb(0x48, 0x48, 0x58), new Vector3D(0.6, 0.4, -0.3)));
        _viewport.Children.Add(new ModelVisual3D { Content = lights });

        var bob = new TranslateTransform3D();
        var cube = new ContainerUIElement3D
        {
            Transform = new Transform3DGroup { Children = { new RotateTransform3D(_rotation), bob } }
        };

        // Le corps du cube (non cliquable : glisser dessus = faire tourner).
        cube.Children.Add(new ModelVisual3D
        {
            Content = new GeometryModel3D(Fidget3D.ToWpf(FidgetLayout.CubeBody()), Fidget3D.Material(FidgetLayout.Body, 0.25))
        });

        // Les 6 faces : (droite, haut, normale) vues de l'extérieur.
        AddFace(cube, new(1, 0, 0), new(0, 1, 0), new(0, 0, 1), FidgetFaces.Buttons);
        AddFace(cube, new(0, 0, -1), new(0, 1, 0), new(1, 0, 0), FidgetFaces.Switches);
        AddFace(cube, new(-1, 0, 0), new(0, 1, 0), new(0, 0, -1), FidgetFaces.Joystick);
        AddFace(cube, new(0, 0, 1), new(0, 1, 0), new(-1, 0, 0), FidgetFaces.Gears);
        AddFace(cube, new(1, 0, 0), new(0, 0, -1), new(0, 1, 0), FidgetFaces.Dial);
        AddFace(cube, new(1, 0, 0), new(0, 0, 1), new(0, -1, 0), FidgetFaces.BallAndSlider);

        _viewport.Children.Add(cube);
        Children.Add(_viewport);
        _rotation.Quaternion = _q;

        // Il flotte doucement de haut en bas : ça le rend « vivant ».
        bob.BeginAnimation(TranslateTransform3D.OffsetYProperty, new DoubleAnimation(-0.04, 0.04, TimeSpan.FromSeconds(2.6))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        });

        MouseLeftButtonDown += OnDown;
        MouseMove += OnMove;
        MouseLeftButtonUp += OnUp;
        LostMouseCapture += (_, _) => _dragging = false;
        Unloaded += (_, _) => StopAnimation();
    }

    public void ResetView()
    {
        _spinSpeed = 0;
        _q = StartRotation;
        _rotation.Quaternion = _q;
    }

    private void AddFace(ContainerUIElement3D cube, Vector3D right, Vector3D up, Vector3D normal,
                         Func<FaceContext, IEnumerable<Visual3D>> build)
    {
        // Passe des coordonnées « face » (X droite, Y haut, Z dehors) à celles du cube, à la surface.
        var matrix = new Matrix3D(right.X, right.Y, right.Z, 0,
                                  up.X, up.Y, up.Z, 0,
                                  normal.X, normal.Y, normal.Z, 0,
                                  normal.X, normal.Y, normal.Z, 1);
        var face = new ContainerUIElement3D { Transform = new MatrixTransform3D(matrix) };
        var anchor = new ModelVisual3D(); // repère sans transformation : sert à projeter les points à l'écran
        face.Children.Add(anchor);
        foreach (var visual in build(new FaceContext(_viewport, anchor))) face.Children.Add(visual);
        cube.Children.Add(face);
    }

    // =====================================================================
    //  Rotation à la souris + élan
    // =====================================================================

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        _dragging = true;
        _spinSpeed = 0;
        _last = e.GetPosition(this);
        _lastMove = DateTime.UtcNow;
        CaptureMouse();
        e.Handled = true;
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        var pos = e.GetPosition(this);
        Vector delta = pos - _last;
        if (delta.Length < 0.5) return;

        var axis = new Vector3D(delta.Y, delta.X, 0);
        double angle = delta.Length * DegreesPerPixel;
        Rotate(axis, angle);

        var now = DateTime.UtcNow;
        double dt = Math.Max(0.001, (now - _lastMove).TotalSeconds);
        _spinAxis = axis;
        _spinSpeed = _spinSpeed * 0.5 + Math.Min(MaxSpeed, angle / dt) * 0.5;
        _last = pos;
        _lastMove = now;
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        ReleaseMouseCapture();
        if ((DateTime.UtcNow - _lastMove).TotalMilliseconds > 80) _spinSpeed = 0;
        if (_spinSpeed > 5) StartAnimation();
    }

    private void Rotate(Vector3D axis, double angle)
    {
        if (axis.Length < 1e-9) return;
        _q = new Quaternion(axis, angle) * _q;
        _q.Normalize();
        _rotation.Quaternion = _q;
    }

    private void StartAnimation()
    {
        if (_animating) return;
        _animating = true;
        _lastFrame = TimeSpan.Zero;
        CompositionTarget.Rendering += OnFrame;
    }

    private void StopAnimation()
    {
        if (!_animating) return;
        _animating = false;
        CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var time = ((RenderingEventArgs)e).RenderingTime;
        double dt = _lastFrame == TimeSpan.Zero ? 1 / 60.0 : (time - _lastFrame).TotalSeconds;
        _lastFrame = time;
        if (dt <= 0) return;
        dt = Math.Min(dt, 0.05);

        if (_dragging || _spinSpeed < 2)
        {
            StopAnimation();
            return;
        }
        Rotate(_spinAxis, _spinSpeed * dt);
        _spinSpeed *= Math.Exp(-Friction * dt);
    }
}

/// <summary>Aide pour une face : projeter ses points à l'écran et convertir la souris en coordonnées de face.</summary>
internal sealed class FaceContext
{
    public Viewport3D Viewport { get; }
    private readonly ModelVisual3D _anchor;

    public FaceContext(Viewport3D viewport, ModelVisual3D anchor)
    {
        Viewport = viewport;
        _anchor = anchor;
    }

    public Point? Project(double x, double y, double z)
    {
        var transform = _anchor.TransformToAncestor(Viewport);
        return transform != null && transform.TryTransform(new Point3D(x, y, z), out var p) ? p : null;
    }

    /// <summary>
    /// Où est la souris sur la face (plan à la hauteur z) ? On regarde comment 2 petits pas sur la face
    /// apparaissent à l'écran, puis on fait le chemin inverse. Marche quel que soit l'angle du cube.
    /// </summary>
    public Point? ToLocal(MouseEventArgs e, double ox, double oy, double z)
    {
        var screen = e.GetPosition(Viewport);
        if (Project(ox, oy, z) is not { } o || Project(ox + 0.1, oy, z) is not { } px || Project(ox, oy + 0.1, z) is not { } py)
            return null;
        Vector ex = px - o, ey = py - o, d = screen - o;
        double det = ex.X * ey.Y - ex.Y * ey.X;
        if (Math.Abs(det) < 1e-3) return null; // face vue par la tranche
        double a = (d.X * ey.Y - d.Y * ey.X) / det;
        double b = (ex.X * d.Y - ex.Y * d.X) / det;
        return new Point(ox + a * 0.1, oy + b * 0.1);
    }
}

/// <summary>
/// Une pièce qui tourne (engrenages, molette) : « tic » tous les N degrés, et elle continue
/// sur sa lancée quand on la lâche.
/// </summary>
internal sealed class Spinner
{
    private readonly Action<double> _apply;
    private readonly double _tickStep;
    private readonly FidgetSound _sound;
    private readonly double _friction;
    private double _angle;
    private double _sinceTick;
    private DateTime _lastInput;

    public double Velocity { get; private set; }
    public bool Held { get; private set; }

    public Spinner(Action<double> apply, double tickStep, FidgetSound sound, double friction = 1.6)
    {
        _apply = apply;
        _tickStep = tickStep;
        _sound = sound;
        _friction = friction;
        _apply(0);
    }

    public void Grab()
    {
        Held = true;
        Velocity = 0;
        _lastInput = DateTime.UtcNow;
    }

    public void Drag(double degrees)
    {
        var now = DateTime.UtcNow;
        double dt = Math.Max(0.001, (now - _lastInput).TotalSeconds);
        Velocity = Velocity * 0.5 + Math.Clamp(degrees / dt, -2500, 2500) * 0.5;
        _lastInput = now;
        Turn(degrees);
    }

    public void Release()
    {
        Held = false;
        if ((DateTime.UtcNow - _lastInput).TotalMilliseconds > 80) Velocity = 0;
        if (Math.Abs(Velocity) > 10) SpinAnimator.Add(this);
    }

    public void Nudge(double velocity)
    {
        Velocity += velocity;
        SpinAnimator.Add(this);
    }

    private void Turn(double degrees)
    {
        _angle += degrees;
        _apply(_angle);
        _sinceTick += Math.Abs(degrees);
        if (_sinceTick >= _tickStep)
        {
            _sinceTick %= _tickStep;
            FidgetSounds.Play(_sound);
        }
    }

    internal bool Step(double dt)
    {
        if (Held || Math.Abs(Velocity) < 8)
        {
            if (!Held) Velocity = 0;
            return false;
        }
        Turn(Velocity * dt);
        Velocity *= Math.Exp(-_friction * dt);
        return true;
    }
}

/// <summary>Fait avancer toutes les pièces lancées, à chaque image de l'écran.</summary>
internal static class SpinAnimator
{
    private static readonly List<Spinner> Active = new();
    private static TimeSpan _lastFrame;
    private static bool _hooked;

    public static void Add(Spinner spinner)
    {
        if (!Active.Contains(spinner)) Active.Add(spinner);
        if (_hooked) return;
        _hooked = true;
        _lastFrame = TimeSpan.Zero;
        CompositionTarget.Rendering += OnFrame;
    }

    private static void OnFrame(object? sender, EventArgs e)
    {
        var time = ((RenderingEventArgs)e).RenderingTime;
        double dt = _lastFrame == TimeSpan.Zero ? 1 / 60.0 : (time - _lastFrame).TotalSeconds;
        _lastFrame = time;
        if (dt <= 0) return;
        dt = Math.Min(dt, 0.05);

        Active.RemoveAll(s => !s.Step(dt));
        if (Active.Count == 0)
        {
            _hooked = false;
            CompositionTarget.Rendering -= OnFrame;
        }
    }
}
