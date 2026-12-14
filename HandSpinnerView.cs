using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;
using System.Windows.Shapes;

namespace BureautiqueApp;

/// <summary>
/// Hand spinner en vraie 3D : corps épais aux bords arrondis, roulements à billes en métal
/// (bagues, billes, flasques), capuchon central, lumières et reflets. Il tourne avec une vraie inertie.
/// Attrape-le et lance-le (ou molette), clique dessus pour le freiner.
/// </summary>
public sealed class HandSpinnerView : Grid
{
    private IReadOnlyDictionary<string, string> _v = new Dictionary<string, string>();

    private readonly Viewport3D _viewport = new() { ClipToBounds = false, IsHitTestVisible = false };
    private readonly PerspectiveCamera _camera = new() { FieldOfView = 30 };
    private readonly ModelVisual3D _visual = new();
    private readonly Model3DGroup _scene = new();
    private readonly AxisAngleRotation3D _rotation = new(new Vector3D(0, 0, 1), 0);
    private readonly TranslateTransform3D _shake = new();
    private readonly Model3DGroup _ghosts = new();
    private readonly List<AxisAngleRotation3D> _ghostRotations = new();
    private readonly Ellipse _shadow;
    private readonly Canvas _overlay = new() { IsHitTestVisible = false };
    private readonly Random _random = new();

    private int _arms = 3;
    private double _length, _radius, _tilt;

    private double _angle, _omega, _shownAngle, _strobeClock;
    private bool _dragging, _holding, _moved, _hooked;
    private double _lastPointerAngle, _omegaSample;
    private DateTime _lastMove;
    private TimeSpan _lastFrame;
    private int _lastArmIndex;

    public double Rpm => Math.Abs(_omega) / 6;
    public event Action? SpeedChanged;

    public HandSpinnerView()
    {
        Background = Brushes.Transparent; // toute la zone est cliquable
        ClipToBounds = true;
        Cursor = Cursors.Hand;

        _shadow = new Ellipse
        {
            Fill = new RadialGradientBrush(Color.FromArgb(150, 0, 0, 0), Color.FromArgb(0, 0, 0, 0)),
            IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        Children.Add(_shadow);

        var transform = new Transform3DGroup();
        transform.Children.Add(new RotateTransform3D(_rotation));
        transform.Children.Add(_shake);
        _scene.Transform = transform;
        var root = new Model3DGroup();
        root.Children.Add(new AmbientLight(Color.FromRgb(0x50, 0x50, 0x58)));
        root.Children.Add(new DirectionalLight(Color.FromRgb(0xC8, 0xC8, 0xCC), new Vector3D(-0.35, 0.55, -1)));
        root.Children.Add(new DirectionalLight(Color.FromRgb(0x40, 0x46, 0x55), new Vector3D(0.6, -0.3, -0.4)));   // contre-jour bleuté
        root.Children.Add(new PointLight(Color.FromRgb(0xFF, 0xFF, 0xFF), new Point3D(-120, -160, 260)));        // reflets
        root.Children.Add(_scene);
        root.Children.Add(_ghosts);
        _visual.Content = root;
        _viewport.Children.Add(_visual);
        _viewport.Camera = _camera;
        Children.Add(_viewport);
        Children.Add(_overlay);

        SizeChanged += (_, _) => UpdateCamera();
        Unloaded += (_, _) => Unhook();
    }

    private double N(string id) => SpinnerModel.Num(_v, id);
    private string S(string id) => SpinnerModel.Raw(_v, id);
    private bool B(string id) => SpinnerModel.On(_v, id);
    private Color C(string id) => ColorPicker.TryParse(S(id), out var c) ? c : (ColorPicker.TryParse(SpinnerModel.Get(id).Default, out var d) ? d : Colors.Gray);

    // =====================================================================
    //  Réglages → modèle 3D
    // =====================================================================

    public void Apply(IReadOnlyDictionary<string, string> values)
    {
        _v = values;
        Build();
        UpdateCamera();
    }

    private void Build()
    {
        _arms = (int)Math.Round(N("body.arms"));
        _length = N("body.length");
        double width = N("body.width"), waist = N("body.waist") / 100, thick = N("body.thickness"), bevel = Math.Min(N("body.bevel"), thick * 0.45);
        double centerR = N("center.size") / 2, tipBearingR = N("weights.size") / 2;
        double hubR = Math.Max(centerR + 8, width / 2 + 3);
        double tipR = Math.Max(width / 2 + 1, tipBearingR + 6);
        _radius = _length + tipR;
        double top = thick / 2, bottom = -thick / 2;

        // ----- Corps : moyeu + bras + logements des roulements -----
        var body = new MeshBuilder(_radius);
        body.Annulus(new Point(0, 0), centerR, a => hubR, top, bottom, bevel);
        for (int i = 0; i < _arms; i++)
        {
            double a = (i * 360.0 / _arms + 90) * Math.PI / 180;   // 1er bras vers le haut de l'écran
            var dir = new Vector(Math.Cos(a), Math.Sin(a));
            var tip = (Point)(dir * _length);
            string shape = S("body.tipShape");
            body.Annulus(tip, tipBearingR, ang => TipShape(shape, ang - a, tipR), top, bottom, bevel);

            // Bras : du milieu de l'anneau central au milieu de l'anneau du bout (cachés dans la matière).
            double start = (centerR + hubR) / 2, end = _length - (tipBearingR + tipR) / 2;
            var normal = new Vector(-dir.Y, dir.X);
            var left = new List<Point>();
            var right = new List<Point>();
            const int steps = 20;
            for (int k = 0; k <= steps; k++)
            {
                double t = (double)k / steps;
                double along = start + (end - start) * t;
                double global = along / _length;                                       // position sur tout le bras
                double half = width / 2 * (1 - waist * 0.85 * Math.Sin(Math.PI * Math.Clamp(global, 0, 1)));
                var c = (Point)(dir * along);
                left.Add(c + normal * half);
                right.Add(c - normal * half);
            }
            body.Arm(left, right, top, bottom, bevel);
        }
        var bodyMesh = body.ToMesh();
        var bodyMaterial = BodyMaterial();

        // ----- Roulements -----
        var chromeCenter = Chrome(C("center.race"), N("center.shine"));
        var bearings = new Model3DGroup();
        bearings.Children.Add(Bearing(new Point(0, 0), centerR, thick, chromeCenter, Chrome(C("center.race"), N("center.shine")),
                                      (int)N("center.balls"), "Ouvert (billes visibles)", Colors.Black));
        AddCap(bearings, centerR, thick);
        var tipRace = Chrome(C("weights.race"), N("weights.shine"));
        var tipBalls = Chrome(C("weights.ballColor"), N("weights.shine"));
        for (int i = 0; i < _arms; i++)
        {
            double a = (i * 360.0 / _arms + 90) * Math.PI / 180;
            var tip = new Point(Math.Cos(a) * _length, Math.Sin(a) * _length);
            bearings.Children.Add(Bearing(tip, tipBearingR, thick, tipRace, tipBalls, (int)N("weights.balls"), S("weights.type"), C("weights.shield")));
            if (B("weights.led"))
            {
                // Anneau lumineux autour du roulement.
                var led = new MeshBuilder(_radius);
                led.Annulus(tip, tipBearingR + 0.6, _ => tipBearingR + 2.6, top + 0.15, top - 0.5, 0);
                bearings.Children.Add(new GeometryModel3D(led.ToMesh(), new EmissiveMaterial(new SolidColorBrush(C("weights.ledColor")))));
            }
        }

        _scene.Children.Clear();
        _scene.Children.Add(new GeometryModel3D(bodyMesh, bodyMaterial) { BackMaterial = bodyMaterial });
        _scene.Children.Add(bearings);

        // ----- Copies « fantômes » pour le flou de vitesse (corps seul, semi-transparent) -----
        _ghosts.Children.Clear();
        _ghostRotations.Clear();
        var c1 = C("body.color1");
        for (int g = 0; g < 3; g++)
        {
            var rotation = new AxisAngleRotation3D(new Vector3D(0, 0, 1), 0);
            _ghostRotations.Add(rotation);
            var ghostBrush = new SolidColorBrush(Color.FromArgb(0, c1.R, c1.G, c1.B));
            var ghost = new GeometryModel3D(bodyMesh, new DiffuseMaterial(ghostBrush)) { Transform = new RotateTransform3D(rotation) };
            _ghosts.Children.Add(ghost);
        }
        UpdatePose();
    }

    /// <summary>Contour autour d'un roulement (rayon selon l'angle) : rond, hexagone, étoile…</summary>
    private static double TipShape(string shape, double angle, double r) => shape switch
    {
        "Hexagone" => r * 1.04 * Math.Cos(Math.PI / 6) / Math.Cos(Mod(angle, Math.PI / 3) - Math.PI / 6),
        "Carré arrondi" => r * 0.98 / Math.Pow(Math.Pow(Math.Abs(Math.Cos(angle)), 4) + Math.Pow(Math.Abs(Math.Sin(angle)), 4), 0.25),
        "Étoile" => r * (0.97 + 0.16 * Math.Cos(5 * angle)),
        "Engrenage" => r * (Math.Cos(10 * angle) > 0 ? 1.07 : 0.95),
        _ => r
    };

    private static double Mod(double a, double m) => ((a % m) + m) % m;

    private Material BodyMaterial()
    {
        Color c1 = C("body.color1"), c2 = C("body.color2");
        var group = new MaterialGroup();
        switch (S("body.finish"))
        {
            case "Mat":
                group.Children.Add(new DiffuseMaterial(new LinearGradientBrush(c1, c2, 45)));
                break;
            case "Métal":
            {
                var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
                for (int i = 0; i <= 8; i++) brush.GradientStops.Add(new GradientStop(i % 2 == 0 ? Mix(c1, Colors.White, 0.35) : c2, i / 8.0));
                group.Children.Add(new DiffuseMaterial(brush));
                group.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromRgb(0xF0, 0xF0, 0xF0)), 60));
                break;
            }
            case "Carbone":
            {
                var tile = new DrawingGroup();
                using (var t = tile.Open())
                {
                    t.DrawRectangle(new SolidColorBrush(Mix(c1, Colors.Black, 0.3)), null, new Rect(0, 0, 8, 8));
                    t.DrawRectangle(new SolidColorBrush(Mix(c2, Colors.Black, 0.1)), null, new Rect(0, 0, 4, 4));
                    t.DrawRectangle(new SolidColorBrush(Mix(c2, Colors.Black, 0.1)), null, new Rect(4, 4, 4, 4));
                }
                group.Children.Add(new DiffuseMaterial(new DrawingBrush(tile) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 0.03, 0.03), ViewportUnits = BrushMappingMode.RelativeToBoundingBox }));
                group.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromRgb(0x90, 0x90, 0x90)), 35));
                break;
            }
            case "Holographique":
            {
                var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
                string[] rainbow = { "#F472B6", "#A78BFA", "#60A5FA", "#34D399", "#FDE047", "#FB923C", "#F472B6" };
                for (int i = 0; i < rainbow.Length; i++) brush.GradientStops.Add(new GradientStop(Mix(ThemeArt.C(rainbow[i]), c1, 0.3), i / 6.0));
                group.Children.Add(new DiffuseMaterial(brush));
                group.Children.Add(new SpecularMaterial(Brushes.White, 45));
                break;
            }
            default: // Brillant : plastique laqué
                group.Children.Add(new DiffuseMaterial(new LinearGradientBrush(c1, c2, 45)));
                group.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromRgb(0xB8, 0xB8, 0xBC)), 38));
                break;
        }
        return group;
    }

    /// <summary>Métal poli : couleur sombre + gros reflet blanc (plus la brillance est forte, plus le reflet est net).</summary>
    private static Material Chrome(Color color, double shine)
    {
        var group = new MaterialGroup();
        var bands = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        bands.GradientStops.Add(new GradientStop(Mix(color, Colors.White, 0.25), 0));
        bands.GradientStops.Add(new GradientStop(Mix(color, Colors.Black, 0.35), 0.35));
        bands.GradientStops.Add(new GradientStop(Mix(color, Colors.White, 0.4), 0.55));
        bands.GradientStops.Add(new GradientStop(Mix(color, Colors.Black, 0.3), 0.8));
        bands.GradientStops.Add(new GradientStop(color, 1));
        group.Children.Add(new DiffuseMaterial(bands));
        group.Children.Add(new SpecularMaterial(Brushes.White, 20 + shine * 0.9));
        return group;
    }

    /// <summary>
    /// Un roulement à billes comme un vrai 608 : bague extérieure, billes (ou flasque), bague intérieure, trou au centre.
    /// </summary>
    private Model3DGroup Bearing(Point c, double r, double thick, Material race, Material balls, int count, string type, Color shield)
    {
        var group = new Model3DGroup();
        double h = thick * 0.47;
        var dark = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(0x14, 0x15, 0x18)));

        var outer = new MeshBuilder(_radius);
        outer.Annulus(c, r * 0.8, _ => r, h, -h, 0.6);
        group.Children.Add(new GeometryModel3D(outer.ToMesh(), race));

        var inner = new MeshBuilder(_radius);
        inner.Annulus(c, r * 0.34, _ => r * 0.55, h * 0.95, -h * 0.95, 0.5);
        group.Children.Add(new GeometryModel3D(inner.ToMesh(), race));

        // Fond sombre entre les bagues (la cage) + trou central.
        var floor = new MeshBuilder(_radius);
        floor.Annulus(c, r * 0.52, _ => r * 0.82, -h * 0.35, -h * 0.5, 0);
        floor.Annulus(c, 0.1, _ => r * 0.35, -h * 0.6, -h * 0.7, 0);
        group.Children.Add(new GeometryModel3D(floor.ToMesh(), dark));

        if (type == "Ouvert (billes visibles)" || type == "Céramique")
        {
            var sphere = new MeshBuilder(_radius);
            double ballR = r * 0.115;
            for (int i = 0; i < count; i++)
            {
                double a = i * 2 * Math.PI / count;
                sphere.Sphere(new Point3D(c.X + Math.Cos(a) * r * 0.675, c.Y + Math.Sin(a) * r * 0.675, h * 0.05), ballR);
            }
            var ballMaterial = type == "Céramique"
                ? new MaterialGroup { Children = { new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(0x22, 0x22, 0x26))), new SpecularMaterial(Brushes.White, 90) } }
                : balls;
            group.Children.Add(new GeometryModel3D(sphere.ToMesh(), ballMaterial));
        }
        else
        {
            // Flasque (couvercle) entre les deux bagues.
            var cover = new MeshBuilder(_radius);
            cover.Annulus(c, r * 0.54, _ => r * 0.81, h * 0.78, h * 0.6, 0);
            Material coverMaterial = type == "Flasque métal"
                ? Chrome(Color.FromRgb(0xB8, 0xBD, 0xC5), 70)
                : new MaterialGroup { Children = { new DiffuseMaterial(new SolidColorBrush(shield)), new SpecularMaterial(new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55)), 20) } };
            group.Children.Add(new GeometryModel3D(cover.ToMesh(), coverMaterial));
        }
        return group;
    }

    /// <summary>Capuchon central (on le tient entre deux doigts) avec son motif.</summary>
    private void AddCap(Model3DGroup group, double centerR, double thick)
    {
        double capR = centerR * 0.62;
        double rise = 1 + N("center.capHeight") / 100 * 4.5;
        double baseZ = thick * 0.47;
        string shape = S("center.capShape");

        var capBrush = new RadialGradientBrush(C("center.cap1"), C("center.cap2")) { GradientOrigin = new Point(0.35, 0.3), Center = new Point(0.5, 0.5), RadiusX = 0.6, RadiusY = 0.6 };
        // Le motif est dessiné dans la texture du dessus du capuchon.
        var drawing = new DrawingGroup();
        using (var dc = drawing.Open())
        {
            dc.DrawRectangle(capBrush, null, new Rect(-1, -1, 2, 2));
            var logo = Logo(S("center.logo"), 0.55);
            if (logo != null) dc.DrawGeometry(new SolidColorBrush(C("center.logoColor")), null, logo);
        }
        var texture = new DrawingBrush(drawing) { Stretch = Stretch.Fill, Viewbox = new Rect(-1, -1, 2, 2), ViewboxUnits = BrushMappingMode.Absolute };
        var material = new MaterialGroup();
        material.Children.Add(new DiffuseMaterial(texture));
        material.Children.Add(new SpecularMaterial(Brushes.White, 30 + N("center.shine") * 0.7));

        var cap = new MeshBuilder(capR);
        cap.Cap(new Point(0, 0), capR, baseZ, rise, shape);
        group.Children.Add(new GeometryModel3D(cap.ToMesh(localUv: true), material));
    }

    private static Geometry? Logo(string kind, double r)
    {
        switch (kind)
        {
            case "B":
            {
                var text = new FormattedText("B", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI"), FontStyles.Italic, FontWeights.Black, FontStretches.Normal), r * 1.9, Brushes.Black, 1);
                return text.BuildGeometry(new Point(-text.Width / 2, -text.Height / 2));
            }
            case "Étoile":
            {
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                    for (int i = 0; i < 10; i++)
                    {
                        double a = (-90 + i * 36) * Math.PI / 180, k = i % 2 == 0 ? r : r * 0.45;
                        var p = new Point(Math.Cos(a) * k, Math.Sin(a) * k);
                        if (i == 0) ctx.BeginFigure(p, true, true); else ctx.LineTo(p, true, true);
                    }
                return g;
            }
            case "Éclair":
                return Geometry.Parse(FormattableString.Invariant(
                    $"M{r * 0.15},{-r} L{-r * 0.55},{r * 0.12} L{-r * 0.05},{r * 0.12} L{-r * 0.2},{r} L{r * 0.55},{-r * 0.18} L{r * 0.05},{-r * 0.18} Z"));
            case "Cercle":
                return Geometry.Combine(new EllipseGeometry(new Point(0, 0), r * 0.8, r * 0.8), new EllipseGeometry(new Point(0, 0), r * 0.55, r * 0.55), GeometryCombineMode.Exclude, null);
            case "Spirale":
            {
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    ctx.BeginFigure(new Point(0, 0), false, false);
                    for (double t = 0; t < 4 * Math.PI; t += 0.15)
                        ctx.LineTo(new Point(Math.Cos(t) * r * t / (4 * Math.PI), Math.Sin(t) * r * t / (4 * Math.PI)), true, true);
                }
                return g.GetWidenedPathGeometry(new Pen(Brushes.Black, r * 0.14) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
            }
            default: return null;
        }
    }

    private static Color Mix(Color a, Color b, double t) =>
        Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    // =====================================================================
    //  Caméra / ombre
    // =====================================================================

    private void UpdateCamera()
    {
        if (_radius <= 0) return;
        _tilt = N("physics.tilt") * Math.PI / 180;
        double aspect = ActualHeight > 0 ? ActualWidth / ActualHeight : 1;
        double fit = _radius * 1.18 / Math.Tan(_camera.FieldOfView / 2 * Math.PI / 180) / Math.Min(1, aspect);
        var position = new Point3D(0, -Math.Sin(_tilt) * fit, Math.Cos(_tilt) * fit);
        _camera.Position = position;
        _camera.LookDirection = new Vector3D(-position.X, -position.Y, -position.Z);
        _camera.UpDirection = new Vector3D(0, 1, 0);

        double size = Math.Min(ActualWidth, ActualHeight) * 0.78;
        _shadow.Width = size;
        _shadow.Height = size * (0.35 + 0.65 * Math.Cos(_tilt));
        _shadow.Margin = new Thickness(size * 0.06, size * 0.14, 0, 0);
    }

    private void UpdatePose()
    {
        _rotation.Angle = -_shownAngle;
        double speed = Math.Abs(_omega);
        double blur = N("physics.blur") / 100;
        double step = Math.Min(360.0 / _arms / 4, speed / 200) * Math.Sign(_omega);
        for (int g = 0; g < _ghostRotations.Count; g++)
        {
            _ghostRotations[g].Angle = -(_shownAngle - step * (g + 1));
            byte alpha = (byte)(speed > 300 ? Math.Min(255, blur * 70 * Math.Min(1, speed / 2500)) : 0);
            if (_ghosts.Children[g] is GeometryModel3D model && model.Material is DiffuseMaterial { Brush: SolidColorBrush brush } && !brush.IsFrozen)
                brush.Color = Color.FromArgb(alpha, brush.Color.R, brush.Color.G, brush.Color.B);
        }
        DrawTrail(speed);
    }

    /// <summary>Traînée lumineuse derrière les roulements (dessinée en 2D par-dessus la vue 3D).</summary>
    private void DrawTrail(double speed)
    {
        _overlay.Children.Clear();
        if (!B("physics.trail") || speed < 150) return;
        if (_visual.TransformToAncestor(_viewport) is not GeneralTransform3DTo2D to2D) return;
        var color = B("weights.led") ? C("weights.ledColor") : Mix(C("body.color2"), Colors.White, 0.5);
        double sweep = Math.Min(160, speed * 0.045) * Math.PI / 180 * Math.Sign(_omega);
        for (int i = 0; i < _arms; i++)
        {
            double a0 = (i * 360.0 / _arms + 90 - _shownAngle) * Math.PI / 180;
            var points = new PointCollection();
            for (int k = 0; k <= 14; k++)
            {
                double a = a0 + sweep * k / 14;
                points.Add(to2D.Transform(new Point3D(Math.Cos(a) * _length, Math.Sin(a) * _length, 0)));
            }
            _overlay.Children.Add(new Polyline
            {
                Points = points, StrokeThickness = 10, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                Stroke = new LinearGradientBrush(Color.FromArgb(150, color.R, color.G, color.B), Color.FromArgb(0, color.R, color.G, color.B), 0),
                Effect = new BlurEffect { Radius = 6 }
            });
        }
    }

    // =====================================================================
    //  Souris
    // =====================================================================

    private Point Center => new(ActualWidth / 2, ActualHeight / 2);

    /// <summary>Angle du pointeur autour du spinner (on « redresse » l'inclinaison de la vue).</summary>
    private double PointerAngle(Point p) =>
        Math.Atan2((p.Y - Center.Y) / Math.Max(0.3, Math.Cos(_tilt)), p.X - Center.X) * 180 / Math.PI;

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        CaptureMouse();
        _dragging = true;
        _moved = false;
        _holding = Math.Abs(_omega) > 30;
        _lastPointerAngle = PointerAngle(e.GetPosition(this));
        _lastMove = DateTime.Now;
        _omegaSample = 0;
        FidgetSounds.Play(FidgetSound.Press);
        Hook();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!_dragging) return;
        var p = e.GetPosition(this);
        if ((p - Center).Length < 10) return;
        double a = PointerAngle(p);
        double delta = a - _lastPointerAngle;
        if (delta > 180) delta -= 360;
        if (delta < -180) delta += 360;
        var now = DateTime.Now;
        double dt = Math.Max(0.004, (now - _lastMove).TotalSeconds);
        if (Math.Abs(delta) > 0.5) { _moved = true; _holding = false; }
        if (_moved)
        {
            _angle += delta;
            _omega = 0;
            _omegaSample = _omegaSample * 0.5 + delta / dt * 0.5;
        }
        _lastPointerAngle = a;
        _lastMove = now;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        _holding = false;
        ReleaseMouseCapture();
        if (_moved && (DateTime.Now - _lastMove).TotalMilliseconds < 120)
        {
            _omega = Limit(_omegaSample * N("physics.power") / 100 * (1.25 - N("weights.mass") / 20));
            if (Math.Abs(_omega) > 900) FidgetSounds.Play(FidgetSound.Whoosh);
        }
        FidgetSounds.Play(FidgetSound.Release);
        e.Handled = true;
        Hook();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        _omega = Limit(_omega + e.Delta * 1.6 * N("physics.power") / 100);
        Hook();
        e.Handled = true;
    }

    private double Limit(double omega)
    {
        string direction = S("physics.direction");
        if (direction == "Horaire") omega = Math.Max(0, omega);
        if (direction == "Anti-horaire") omega = Math.Min(0, omega);
        double max = N("physics.maxRpm") * 6;
        return Math.Clamp(omega, -max, max);
    }

    public void Stop()
    {
        _omega = 0;
        UpdatePose();
        SpeedChanged?.Invoke();
    }

    // =====================================================================
    //  Animation (seulement quand il tourne)
    // =====================================================================

    private void Hook()
    {
        if (_hooked) return;
        _hooked = true;
        _lastFrame = TimeSpan.Zero;
        CompositionTarget.Rendering += OnFrame;
    }

    private void Unhook()
    {
        if (!_hooked) return;
        _hooked = false;
        CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var time = ((RenderingEventArgs)e).RenderingTime;
        if (_lastFrame == TimeSpan.Zero) { _lastFrame = time; return; }
        double dt = Math.Min(0.05, (time - _lastFrame).TotalSeconds);
        if (dt <= 0) return;
        _lastFrame = time;

        if (!_dragging || _holding)
        {
            double friction = N("physics.friction") / 100, mass = N("weights.mass") / 5;
            double decay = _holding ? 6 : (0.03 + friction * 0.8) / mass;
            _omega *= Math.Exp(-decay * dt);
            double constant = (5 + friction * 36) / mass * dt;
            _omega = Math.Abs(_omega) <= constant ? 0 : _omega - Math.Sign(_omega) * constant;
            _angle += _omega * dt;
        }
        _angle %= 360;

        if (B("physics.strobe") && Math.Abs(_omega) > 200)
        {
            _strobeClock += dt;
            if (_strobeClock >= 1 / 24.0) { _strobeClock = 0; _shownAngle = _angle; }
        }
        else _shownAngle = _angle;

        double wobble = N("physics.wobble") / 100 * Math.Min(1, Math.Abs(_omega) / 9000) * 1.6;
        _shake.OffsetX = (_random.NextDouble() - 0.5) * wobble;
        _shake.OffsetY = (_random.NextDouble() - 0.5) * wobble;

        int armIndex = (int)Math.Floor((_angle + 720) / (360.0 / _arms));
        if (armIndex != _lastArmIndex)
        {
            _lastArmIndex = armIndex;
            string sound = S("physics.sound");
            if (Math.Abs(_omega) < 1500 && sound != "Silence")
                FidgetSounds.Play(sound == "Doux" ? FidgetSound.Release : FidgetSound.Tick);
        }

        UpdatePose();
        SpeedChanged?.Invoke();
        if (!_dragging && _omega == 0) Unhook();
    }
}

/// <summary>Petit outil pour fabriquer les maillages 3D (triangles + normales + coordonnées de texture).</summary>
internal sealed class MeshBuilder
{
    private readonly Point3DCollection _positions = new();
    private readonly Vector3DCollection _normals = new();
    private readonly PointCollection _uv = new();
    private readonly Int32Collection _indices = new();
    private readonly double _extent;
    private const int Segments = 72;

    public MeshBuilder(double extent) => _extent = Math.Max(1, extent);

    private int Vertex(Point3D p, Vector3D n)
    {
        _positions.Add(p);
        n.Normalize();
        _normals.Add(n);
        _uv.Add(new Point(p.X / (2 * _extent) + 0.5, -p.Y / (2 * _extent) + 0.5));
        return _positions.Count - 1;
    }

    private void Quad(int a, int b, int c, int d)
    {
        _indices.Add(a); _indices.Add(b); _indices.Add(c);
        _indices.Add(a); _indices.Add(c); _indices.Add(d);
    }

    /// <summary>
    /// Anneau épais (dessus, dessous, bord extérieur biseauté, bord intérieur) :
    /// trou rond de rayon <paramref name="inner"/>, bord extérieur de rayon variable selon l'angle.
    /// </summary>
    public void Annulus(Point c, double inner, Func<double, double> outer, double top, double bottom, double bevel)
    {
        int n = Segments;
        var outerPts = new Point[n];
        var normals2D = new Vector[n];
        for (int i = 0; i < n; i++)
        {
            double a = i * 2 * Math.PI / n;
            double r = outer(a);
            outerPts[i] = new Point(c.X + Math.Cos(a) * r, c.Y + Math.Sin(a) * r);
        }
        for (int i = 0; i < n; i++)
        {
            var t = outerPts[(i + 1) % n] - outerPts[(i - 1 + n) % n];
            var nn = new Vector(t.Y, -t.X);
            nn.Normalize();
            normals2D[i] = nn;
        }

        // Dessus et dessous : entre le trou et le bord (rétréci du biseau).
        Ring(c, inner, outerPts, normals2D, bevel, top, new Vector3D(0, 0, 1));
        Ring(c, inner, outerPts, normals2D, bevel, bottom, new Vector3D(0, 0, -1));

        // Bord extérieur arrondi.
        SideProfile(outerPts, normals2D, top, bottom, bevel, closed: true);

        // Bord intérieur (le trou), normales vers le centre.
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            double a1 = i * 2 * Math.PI / n, a2 = j * 2 * Math.PI / n;
            var n1 = new Vector3D(-Math.Cos(a1), -Math.Sin(a1), 0);
            var n2 = new Vector3D(-Math.Cos(a2), -Math.Sin(a2), 0);
            int v0 = Vertex(new Point3D(c.X + Math.Cos(a1) * inner, c.Y + Math.Sin(a1) * inner, top), n1);
            int v1 = Vertex(new Point3D(c.X + Math.Cos(a2) * inner, c.Y + Math.Sin(a2) * inner, top), n2);
            int v2 = Vertex(new Point3D(c.X + Math.Cos(a2) * inner, c.Y + Math.Sin(a2) * inner, bottom), n2);
            int v3 = Vertex(new Point3D(c.X + Math.Cos(a1) * inner, c.Y + Math.Sin(a1) * inner, bottom), n1);
            Quad(v0, v1, v2, v3);
        }
    }

    private void Ring(Point c, double inner, Point[] outer, Vector[] normals, double bevel, double z, Vector3D normal)
    {
        int n = outer.Length;
        bool up = normal.Z > 0;
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            double a1 = i * 2 * Math.PI / n, a2 = j * 2 * Math.PI / n;
            var o1 = outer[i] - normals[i] * bevel;
            var o2 = outer[j] - normals[j] * bevel;
            int v0 = Vertex(new Point3D(c.X + Math.Cos(a1) * inner, c.Y + Math.Sin(a1) * inner, z), normal);
            int v1 = Vertex(new Point3D(o1.X, o1.Y, z), normal);
            int v2 = Vertex(new Point3D(o2.X, o2.Y, z), normal);
            int v3 = Vertex(new Point3D(c.X + Math.Cos(a2) * inner, c.Y + Math.Sin(a2) * inner, z), normal);
            if (up) Quad(v0, v1, v2, v3); else Quad(v3, v2, v1, v0);
        }
    }

    /// <summary>Bord biseauté : 4 « étages » (dessus rentré, haut, bas, dessous rentré) pour un bord arrondi.</summary>
    private void SideProfile(IReadOnlyList<Point> pts, IReadOnlyList<Vector> normals, double top, double bottom, double bevel, bool closed)
    {
        int n = pts.Count;
        var levels = new (double Inset, double Z, double Nz)[]
        {
            (bevel, top, 0.85), (0, top - bevel, 0.25), (0, bottom + bevel, -0.25), (bevel, bottom, -0.85)
        };
        int count = closed ? n : n - 1;
        for (int i = 0; i < count; i++)
        {
            int j = (i + 1) % n;
            for (int l = 0; l < levels.Length - 1; l++)
            {
                var (inA, zA, nzA) = levels[l];
                var (inB, zB, nzB) = levels[l + 1];
                int a = Vertex(At(pts[i], normals[i], inA, zA), N3(normals[i], nzA));
                int b = Vertex(At(pts[j], normals[j], inA, zA), N3(normals[j], nzA));
                int cc = Vertex(At(pts[j], normals[j], inB, zB), N3(normals[j], nzB));
                int d = Vertex(At(pts[i], normals[i], inB, zB), N3(normals[i], nzB));
                Quad(a, d, cc, b);
            }
        }
    }

    private static Point3D At(Point p, Vector n, double inset, double z) => new(p.X - n.X * inset, p.Y - n.Y * inset, z);
    private static Vector3D N3(Vector n, double z) => new(n.X * (1 - Math.Abs(z)), n.Y * (1 - Math.Abs(z)), z);

    /// <summary>Un bras : bande entre le bord gauche et le bord droit, avec côtés biseautés.</summary>
    public void Arm(List<Point> left, List<Point> right, double top, double bottom, double bevel)
    {
        int n = left.Count;
        var nl = new Vector[n];
        var nr = new Vector[n];
        for (int i = 0; i < n; i++)
        {
            var across = left[i] - right[i];
            across.Normalize();
            nl[i] = across;
            nr[i] = -across;
        }
        foreach (var (z, normal) in new[] { (top, new Vector3D(0, 0, 1)), (bottom, new Vector3D(0, 0, -1)) })
        {
            for (int i = 0; i < n - 1; i++)
            {
                int a = Vertex(At(left[i], nl[i], bevel, z), normal);
                int b = Vertex(At(left[i + 1], nl[i + 1], bevel, z), normal);
                int c = Vertex(At(right[i + 1], nr[i + 1], bevel, z), normal);
                int d = Vertex(At(right[i], nr[i], bevel, z), normal);
                if (normal.Z > 0) Quad(a, d, c, b); else Quad(a, b, c, d);
            }
        }
        // Sens de parcours : la face extérieure doit être « à droite » du chemin (comme pour les anneaux),
        // sinon Windows la considère comme une face arrière et ne la dessine pas.
        var reversed = Enumerable.Range(0, n).Reverse().ToList();
        SideProfile(reversed.Select(i => left[i]).ToList(), reversed.Select(i => nl[i]).ToList(), top, bottom, bevel, closed: false);
        SideProfile(right, nr, top, bottom, bevel, closed: false);
    }

    public void Sphere(Point3D c, double r)
    {
        const int stacks = 10, slices = 16;
        int start = _positions.Count;
        for (int i = 0; i <= stacks; i++)
        {
            double phi = Math.PI * i / stacks;
            for (int j = 0; j <= slices; j++)
            {
                double theta = 2 * Math.PI * j / slices;
                var n = new Vector3D(Math.Sin(phi) * Math.Cos(theta), Math.Sin(phi) * Math.Sin(theta), Math.Cos(phi));
                Vertex(c + n * r, n);
            }
        }
        for (int i = 0; i < stacks; i++)
            for (int j = 0; j < slices; j++)
            {
                int a = start + i * (slices + 1) + j, b = a + slices + 1;
                Quad(a, b, b + 1, a + 1);
            }
    }

    /// <summary>Capuchon : disque avec dessus bombé (dôme), plat, ou creusé (bouton).</summary>
    public void Cap(Point c, double r, double baseZ, double rise, string shape)
    {
        const int rings = 8, n = 64;
        double Height(double t) => shape switch
        {
            "Plat" => rise * (t < 0.88 ? 1 : 1 - (t - 0.88) / 0.12 * 0.6),
            "Bouton creux" => rise * (t < 0.7 ? 0.55 + 0.45 * Math.Pow(t / 0.7, 2) : 1 - (t - 0.7) / 0.3 * 0.5),
            _ => rise * Math.Sqrt(Math.Max(0, 1 - t * t * 0.85))
        };
        int start = _positions.Count;
        for (int k = 0; k <= rings; k++)
        {
            double t = (double)k / rings;
            double z = baseZ + Height(t);
            double dz = (Height(Math.Min(1, t + 0.05)) - Height(Math.Max(0, t - 0.05))) / (0.1 * r);
            for (int i = 0; i <= n; i++)
            {
                double a = i * 2 * Math.PI / n;
                var normal = new Vector3D(-Math.Cos(a) * dz, -Math.Sin(a) * dz, 1);
                Vertex(new Point3D(c.X + Math.Cos(a) * r * t, c.Y + Math.Sin(a) * r * t, z), normal);
            }
        }
        for (int k = 0; k < rings; k++)
            for (int i = 0; i < n; i++)
            {
                int a = start + k * (n + 1) + i, b = a + n + 1;
                Quad(a, b, b + 1, a + 1);
            }
        // Tour du capuchon (jusqu'au roulement).
        int side = _positions.Count;
        for (int i = 0; i <= n; i++)
        {
            double a = i * 2 * Math.PI / n;
            var normal = new Vector3D(Math.Cos(a), Math.Sin(a), 0);
            Vertex(new Point3D(c.X + Math.Cos(a) * r, c.Y + Math.Sin(a) * r, baseZ + Height(1)), normal);
            Vertex(new Point3D(c.X + Math.Cos(a) * r, c.Y + Math.Sin(a) * r, baseZ - 0.5), normal);
        }
        for (int i = 0; i < n; i++)
        {
            int a = side + i * 2;
            Quad(a, a + 1, a + 3, a + 2);
        }
    }

    public MeshGeometry3D ToMesh(bool localUv = false)
    {
        var mesh = new MeshGeometry3D { Positions = _positions, Normals = _normals, TriangleIndices = _indices, TextureCoordinates = _uv };
        mesh.Freeze();
        return mesh;
    }
}
