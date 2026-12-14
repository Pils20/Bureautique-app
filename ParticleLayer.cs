using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace BureautiqueApp;

/// <summary>
/// Particules animées par-dessus la fenêtre : neige, feuilles, pétales, chauves-souris, éclats de soleil, lucioles.
/// Économe : 30 images/s maximum, et l'animation s'arrête toute seule quand la fenêtre est cachée ou réduite.
/// </summary>
public sealed class ParticleLayer : FrameworkElement
{
    private sealed class Particle
    {
        public double X, Y, Vx, Vy, Size, Angle, Spin, Phase, Alpha;
        public int Variant;
    }

    private readonly List<Particle> _particles = new();
    private readonly Random _random = new();
    private string _kind = "none";
    private double _density = 0.6;
    private bool _hooked;
    private TimeSpan _last;
    private double _time;

    private static readonly Brush[] LeafBrushes =
        { ThemeArt.Solid("#F97316"), ThemeArt.Solid("#DC2626"), ThemeArt.Solid("#F59E0B"), ThemeArt.Solid("#92400E"), ThemeArt.Solid("#EA580C") };
    private static readonly Brush[] PetalBrushes =
        { ThemeArt.Solid("#FBCFE8"), ThemeArt.Solid("#F9A8D4"), ThemeArt.Solid("#FFFFFF", 0.95), ThemeArt.Solid("#FDE2F3") };
    private static readonly Brush BatBrush = ThemeArt.Solid("#0B0614", 0.85);
    private static readonly Brush SnowBrush = MakeSoft("#FFFFFF");
    private static readonly Brush EmberBrush = MakeSoft("#FB923C");
    private static readonly Brush SunBrush = MakeSoft("#FDE68A");
    private static readonly Brush FireflyBrush = MakeSoft("#D9F99D");

    private static Brush MakeSoft(string hex)
    {
        var c = ThemeArt.C(hex);
        var b = new RadialGradientBrush();
        b.GradientStops.Add(new GradientStop(c, 0));
        b.GradientStops.Add(new GradientStop(c, 0.45));
        b.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1));
        b.Freeze();
        return b;
    }

    public ParticleLayer()
    {
        IsHitTestVisible = false;
        IsVisibleChanged += (_, _) => UpdateHook();
        Unloaded += (_, _) => Unhook();
        Loaded += (_, _) =>
        {
            // Fenêtre réduite puis rouverte : on relance / arrête l'animation.
            if (Window.GetWindow(this) is { } window)
            {
                window.StateChanged -= OnWindowStateChanged;
                window.StateChanged += OnWindowStateChanged;
            }
            UpdateHook();
        };
        SizeChanged += (_, _) => { if (_particles.Count == 0) Reset(); };
    }

    private void OnWindowStateChanged(object? sender, EventArgs e) => UpdateHook();

    /// <summary>Choisit le type de particules (« none » = aucune) et leur quantité (0 à 1).</summary>
    public void Configure(string kind, double density, bool animate)
    {
        _kind = animate ? kind : "none";
        _density = Math.Clamp(density, 0, 1);
        Reset();
        UpdateHook();
        InvalidateVisual();
    }

    private int TargetCount() => _kind switch
    {
        "snow" => (int)(30 + 120 * _density),
        "leaves" => (int)(6 + 30 * _density),
        "petals" => (int)(8 + 40 * _density),
        "bats" => (int)(4 + 10 * _density),
        "sparkles" => (int)(10 + 45 * _density),
        "fireflies" => (int)(8 + 35 * _density),
        _ => 0
    };

    private void Reset()
    {
        _particles.Clear();
        if (ActualWidth < 10 || ActualHeight < 10) return;
        int n = TargetCount();
        for (int i = 0; i < n; i++) _particles.Add(Spawn(initial: true));
    }

    private Particle Spawn(bool initial)
    {
        double w = Math.Max(1, ActualWidth), h = Math.Max(1, ActualHeight);
        var r = _random;
        var p = new Particle { Phase = r.NextDouble() * Math.PI * 2, Angle = r.NextDouble() * 360, Variant = r.Next(8) };
        switch (_kind)
        {
            case "snow":
                p.Size = 1.2 + Math.Pow(r.NextDouble(), 2) * 3.6;
                p.X = r.NextDouble() * w;
                p.Y = initial ? r.NextDouble() * h : -10;
                p.Vy = 18 + p.Size * 11;
                p.Vx = 4 + r.NextDouble() * 8;
                p.Alpha = 0.45 + r.NextDouble() * 0.5;
                break;
            case "leaves":
            case "petals":
                bool leaf = _kind == "leaves";
                p.Size = leaf ? 0.9 + r.NextDouble() * 0.7 : 0.8 + r.NextDouble() * 0.7;
                p.X = r.NextDouble() * w * 1.1 - w * 0.1;
                p.Y = initial ? r.NextDouble() * h : -20;
                p.Vy = leaf ? 30 + r.NextDouble() * 35 : 16 + r.NextDouble() * 20;
                p.Vx = leaf ? 8 + r.NextDouble() * 18 : 18 + r.NextDouble() * 22;
                p.Spin = (r.NextDouble() - 0.5) * (leaf ? 160 : 220);
                p.Alpha = 0.75 + r.NextDouble() * 0.25;
                break;
            case "bats":
                p.Size = 0.9 + r.NextDouble() * 1.1;
                p.X = initial ? r.NextDouble() * w : -30;
                p.Y = 30 + r.NextDouble() * h * 0.6;
                p.Vx = 40 + r.NextDouble() * 50;
                p.Vy = (r.NextDouble() - 0.5) * 10;
                p.Alpha = 0.7 + r.NextDouble() * 0.3;
                break;
            case "sparkles":
                p.Size = 2 + r.NextDouble() * 5;
                p.X = r.NextDouble() * w;
                p.Y = initial ? r.NextDouble() * h : h + 10;
                p.Vy = -(8 + r.NextDouble() * 16);
                p.Vx = (r.NextDouble() - 0.5) * 8;
                p.Alpha = 0.35 + r.NextDouble() * 0.5;
                break;
            case "fireflies":
                p.Size = 2.5 + r.NextDouble() * 3;
                p.X = r.NextDouble() * w;
                p.Y = h * (0.45 + r.NextDouble() * 0.55);
                p.Vx = (r.NextDouble() - 0.5) * 18;
                p.Vy = (r.NextDouble() - 0.5) * 12;
                p.Alpha = 1;
                break;
        }
        // Halloween : quelques braises orange en plus des chauves-souris.
        if (_kind == "bats" && p.Variant < 3)
        {
            p.Variant = -1; // braise
            p.Size = 1.5 + r.NextDouble() * 2.5;
            p.X = r.NextDouble() * w;
            p.Y = initial ? r.NextDouble() * h : h + 10;
            p.Vy = -(12 + r.NextDouble() * 20);
            p.Vx = (r.NextDouble() - 0.5) * 10;
            p.Alpha = 0.5 + r.NextDouble() * 0.5;
        }
        return p;
    }

    private void UpdateHook()
    {
        bool want = _kind != "none" && IsVisible && IsLoaded && Window.GetWindow(this)?.WindowState != WindowState.Minimized;
        if (want && !_hooked)
        {
            _hooked = true;
            _last = TimeSpan.Zero;
            CompositionTarget.Rendering += OnFrame;
        }
        else if (!want) Unhook();
    }

    private void Unhook()
    {
        if (!_hooked) return;
        _hooked = false;
        CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (_last == TimeSpan.Zero) { _last = now; return; }
        double dt = (now - _last).TotalSeconds;
        if (dt < UiFrameRate.MinInterval) return;  // fenêtre active : chaque image de l'écran (240 Hz) ; sinon 30 images/s
        _last = now;
        dt = Math.Min(dt, 0.1);
        _time += dt;

        if (Window.GetWindow(this) is { WindowState: WindowState.Minimized })
        {
            Unhook();
            return;
        }

        double w = ActualWidth, h = ActualHeight;
        for (int i = 0; i < _particles.Count; i++)
        {
            var p = _particles[i];
            switch (_kind)
            {
                case "snow":
                    p.X += (p.Vx * 0.3 + Math.Sin(_time * 0.9 + p.Phase) * p.Vx) * dt;
                    p.Y += p.Vy * dt;
                    break;
                case "leaves":
                case "petals":
                    p.X += (p.Vx + Math.Sin(_time * 1.3 + p.Phase) * 30) * dt;
                    p.Y += (p.Vy + Math.Cos(_time * 1.7 + p.Phase) * 10) * dt;
                    p.Angle += p.Spin * dt;
                    break;
                case "bats":
                    if (p.Variant == -1) goto case "sparkles";
                    p.X += p.Vx * dt;
                    p.Y += (p.Vy + Math.Sin(_time * 3 + p.Phase) * 22) * dt;
                    break;
                case "sparkles":
                    p.X += (p.Vx + Math.Sin(_time * 0.8 + p.Phase) * 6) * dt;
                    p.Y += p.Vy * dt;
                    break;
                case "fireflies":
                    p.Vx += (_random.NextDouble() - 0.5) * 40 * dt;
                    p.Vy += (_random.NextDouble() - 0.5) * 40 * dt;
                    p.Vx = Math.Clamp(p.Vx, -16, 16);
                    p.Vy = Math.Clamp(p.Vy, -12, 12);
                    p.X += p.Vx * dt;
                    p.Y += p.Vy * dt;
                    if (p.Y < h * 0.35) p.Vy = Math.Abs(p.Vy);
                    break;
            }

            bool gone = p.Y > h + 25 || p.Y < -30 || p.X > w + 40 || p.X < -60;
            if (gone) _particles[i] = Spawn(initial: false);
        }

        // Le nombre de particules suit la taille de la fenêtre / la densité.
        int target = TargetCount();
        while (_particles.Count < target) _particles.Add(Spawn(initial: false));
        if (_particles.Count > target) _particles.RemoveRange(target, _particles.Count - target);

        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        foreach (var p in _particles)
        {
            switch (_kind)
            {
                case "snow":
                    dc.PushOpacity(p.Alpha);
                    dc.DrawEllipse(SnowBrush, null, new Point(p.X, p.Y), p.Size, p.Size);
                    dc.Pop();
                    break;

                case "leaves":
                case "petals":
                {
                    bool leaf = _kind == "leaves";
                    // « Retournement » de la feuille : on écrase la largeur en fonction du temps.
                    double flip = Math.Cos(_time * 2.2 + p.Phase);
                    dc.PushTransform(new TranslateTransform(p.X, p.Y));
                    dc.PushTransform(new RotateTransform(p.Angle));
                    dc.PushTransform(new ScaleTransform(p.Size * (0.25 + 0.75 * Math.Abs(flip)), p.Size));
                    dc.PushOpacity(p.Alpha);
                    if (leaf)
                        dc.DrawGeometry(LeafBrushes[p.Variant % LeafBrushes.Length], null, p.Variant % 3 == 0 ? ThemeArt.OvalLeaf : ThemeArt.MapleLeaf);
                    else
                        dc.DrawGeometry(PetalBrushes[p.Variant % PetalBrushes.Length], null, ThemeArt.Petal);
                    dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop();
                    break;
                }

                case "bats" when p.Variant == -1:
                case "sparkles":
                {
                    double twinkle = 0.55 + 0.45 * Math.Sin(_time * 3 + p.Phase);
                    dc.PushOpacity(p.Alpha * twinkle);
                    dc.DrawEllipse(_kind == "bats" ? EmberBrush : SunBrush, null, new Point(p.X, p.Y), p.Size, p.Size);
                    dc.Pop();
                    break;
                }

                case "bats":
                {
                    double flap = 0.35 + 0.65 * Math.Abs(Math.Sin(_time * 11 + p.Phase)); // battement d'ailes
                    dc.PushTransform(new TranslateTransform(p.X, p.Y));
                    dc.PushTransform(new ScaleTransform(p.Size * 1.3, p.Size * 1.3 * flap));
                    dc.PushOpacity(p.Alpha);
                    dc.DrawGeometry(BatBrush, null, ThemeArt.Bat);
                    dc.Pop(); dc.Pop(); dc.Pop();
                    break;
                }

                case "fireflies":
                {
                    double glow = Math.Max(0, Math.Sin(_time * 1.6 + p.Phase));
                    if (glow < 0.05) break;
                    dc.PushOpacity(glow);
                    dc.DrawEllipse(FireflyBrush, null, new Point(p.X, p.Y), p.Size * 2.2, p.Size * 2.2);
                    dc.Pop();
                    break;
                }
            }
        }
    }
}
