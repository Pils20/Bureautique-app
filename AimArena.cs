using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace BureautiqueApp;

public enum AimMode { Gridshot, Reflex, Tracking }
public enum AimDifficulty { Easy, Normal, Hard }

/// <summary>Un résultat d'aim trainer (les 10 derniers sont sauvegardés).</summary>
public class AimResult
{
    public DateTime Date { get; set; }
    public AimMode Mode { get; set; }
    public AimDifficulty Difficulty { get; set; }
    public int Seconds { get; set; }
    public double Score { get; set; }
    public double Accuracy { get; set; }        // 0..1
    public double? ReactionMs { get; set; }
}

/// <summary>
/// La zone de jeu de l'aim trainer. 3 modes :
/// - Gridshot : 3 cibles en même temps, on enchaîne ;
/// - Réflexe : une cible apparaît au hasard et rétrécit, il faut cliquer avant qu'elle disparaisse ;
/// - Tracking : une cible bouge, il faut garder la souris dessus.
/// </summary>
public sealed class AimArena : Canvas
{
    private sealed class Target
    {
        public required Grid Visual { get; init; }
        public required Ellipse Body { get; init; }
        public required ScaleTransform Scale { get; init; }
        public double X, Y, Radius, Vx, Vy, Life, Age, TurnIn;
        public DateTime Spawned;
    }

    private readonly List<Target> _targets = new();
    private readonly Random _rng = new();
    private AimMode _mode;
    private AimDifficulty _difficulty;
    private bool _running;
    private TimeSpan _lastFrame;
    private double _waitBeforeSpawn;

    // Statistiques
    public double Duration { get; private set; }
    public double TimeLeft { get; private set; }
    public int Hits { get; private set; }
    public int Misses { get; private set; }
    private readonly List<double> _reactions = new();
    private double _onTarget;

    public event Action? Finished;
    public event Action? StatsChanged;

    public AimArena()
    {
        Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)); // presque transparent mais cliquable
        ClipToBounds = true;
        Cursor = Cursors.Cross;
        MouseLeftButtonDown += OnClick;
    }

    public double Score => _mode == AimMode.Tracking ? Math.Round(OnTargetRatio * 100, 1) : Hits;
    public double Accuracy => _mode == AimMode.Tracking ? OnTargetRatio : Hits + Misses == 0 ? 0 : (double)Hits / (Hits + Misses);
    public double? AverageReaction => _reactions.Count == 0 ? null : _reactions.Average();
    private double OnTargetRatio => Duration - TimeLeft <= 0 ? 0 : _onTarget / (Duration - TimeLeft);

    public AimResult Result() => new()
    {
        Date = DateTime.Now, Mode = _mode, Difficulty = _difficulty, Seconds = (int)Duration,
        Score = Score, Accuracy = Accuracy, ReactionMs = AverageReaction
    };

    public void Start(AimMode mode, AimDifficulty difficulty, int seconds)
    {
        Stop();
        _mode = mode;
        _difficulty = difficulty;
        Duration = seconds;
        TimeLeft = seconds;
        Hits = 0;
        Misses = 0;
        _onTarget = 0;
        _reactions.Clear();
        _waitBeforeSpawn = 0.3;

        if (mode == AimMode.Gridshot) for (int i = 0; i < 3; i++) Spawn();
        if (mode == AimMode.Tracking) Spawn();

        _running = true;
        _lastFrame = TimeSpan.Zero;
        CompositionTarget.Rendering += OnFrame;
        StatsChanged?.Invoke();
    }

    public void Stop()
    {
        if (_running) CompositionTarget.Rendering -= OnFrame;
        _running = false;
        foreach (var t in _targets) Children.Remove(t.Visual);
        _targets.Clear();
    }

    // =====================================================================
    //  Réglages selon la difficulté
    // =====================================================================

    private double Radius => (_mode, _difficulty) switch
    {
        (AimMode.Gridshot, AimDifficulty.Easy) => 34, (AimMode.Gridshot, AimDifficulty.Normal) => 25, (AimMode.Gridshot, _) => 17,
        (AimMode.Reflex, AimDifficulty.Easy) => 30, (AimMode.Reflex, AimDifficulty.Normal) => 22, (AimMode.Reflex, _) => 15,
        (_, AimDifficulty.Easy) => 42, (_, AimDifficulty.Normal) => 31, _ => 22
    };

    private double ReflexLife => _difficulty switch { AimDifficulty.Easy => 1.2, AimDifficulty.Normal => 0.85, _ => 0.6 };
    private double TrackingSpeed => _difficulty switch { AimDifficulty.Easy => 170, AimDifficulty.Normal => 270, _ => 390 };

    // =====================================================================
    //  Cibles
    // =====================================================================

    private void Spawn()
    {
        double r = Radius;
        double w = Math.Max(ActualWidth, 4 * r + 20), h = Math.Max(ActualHeight, 4 * r + 20);
        double x = 0, y = 0;
        for (int attempt = 0; attempt < 25; attempt++)
        {
            x = r + 12 + _rng.NextDouble() * (w - 2 * r - 24);
            y = r + 12 + _rng.NextDouble() * (h - 2 * r - 24);
            if (_targets.All(t => Math.Sqrt((t.X - x) * (t.X - x) + (t.Y - y) * (t.Y - y)) > t.Radius + r + 30)) break;
        }

        var accent = (Application.Current.TryFindResource("AccentBrush") as SolidColorBrush)?.Color ?? Color.FromRgb(0x8B, 0x5C, 0xF6);
        var body = new Ellipse
        {
            Fill = new RadialGradientBrush(Lighter(accent), accent) { GradientOrigin = new Point(0.35, 0.3) },
            Stroke = Brushes.White, StrokeThickness = 2
        };
        var scale = new ScaleTransform(0, 0);
        var visual = new Grid
        {
            Width = 2 * r, Height = 2 * r, IsHitTestVisible = false,
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = scale
        };
        visual.Children.Add(body);
        visual.Children.Add(new Ellipse { Width = r * 0.9, Height = r * 0.9, Stroke = new SolidColorBrush(Color.FromArgb(0xA0, 0xFF, 0xFF, 0xFF)), StrokeThickness = 1.5 });
        visual.Children.Add(new Ellipse { Width = 5, Height = 5, Fill = Brushes.White });

        var target = new Target { Visual = visual, Body = body, Scale = scale, X = x, Y = y, Radius = r, Spawned = DateTime.UtcNow };
        if (_mode == AimMode.Reflex) target.Life = ReflexLife;
        if (_mode == AimMode.Tracking) NewDirection(target);

        Place(target);
        Children.Add(visual);
        _targets.Add(target);

        // Apparition « pop ».
        var appear = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(130)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 } };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, appear);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, appear);
    }

    private void NewDirection(Target t)
    {
        double angle = _rng.NextDouble() * Math.PI * 2;
        double speed = TrackingSpeed * (0.75 + _rng.NextDouble() * 0.5);
        t.Vx = Math.Cos(angle) * speed;
        t.Vy = Math.Sin(angle) * speed;
        t.TurnIn = 0.5 + _rng.NextDouble() * 0.9;
    }

    private static void Place(Target t)
    {
        SetLeft(t.Visual, t.X - t.Radius);
        SetTop(t.Visual, t.Y - t.Radius);
    }

    private void Remove(Target t, bool hit)
    {
        _targets.Remove(t);
        // Petite explosion : grossit et disparaît.
        t.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        t.Scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        var grow = new DoubleAnimation(hit ? 1.35 : 0.6, TimeSpan.FromMilliseconds(140));
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(140));
        fade.Completed += (_, _) => Children.Remove(t.Visual);
        t.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        t.Scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        t.Visual.BeginAnimation(OpacityProperty, fade);
    }

    // =====================================================================
    //  Clic
    // =====================================================================

    private void OnClick(object sender, MouseButtonEventArgs e)
    {
        if (!_running || _mode == AimMode.Tracking) return;
        e.Handled = true;
        var p = e.GetPosition(this);
        var hit = _targets.FirstOrDefault(t => (t.X - p.X) * (t.X - p.X) + (t.Y - p.Y) * (t.Y - p.Y) <= t.Radius * t.Radius * EffectiveScale(t) * EffectiveScale(t));
        if (hit != null)
        {
            Hits++;
            _reactions.Add((DateTime.UtcNow - hit.Spawned).TotalMilliseconds);
            Remove(hit, true);
            FidgetSounds.Play(FidgetSound.Snap);
            if (_mode == AimMode.Gridshot) Spawn();
            else _waitBeforeSpawn = 0.35 + _rng.NextDouble() * 0.75;
        }
        else
        {
            Misses++;
            FidgetSounds.Play(FidgetSound.Release);
        }
        StatsChanged?.Invoke();
    }

    /// <summary>En mode Réflexe, la cible rétrécit : on en tient compte pour savoir si on l'a touchée.</summary>
    private double EffectiveScale(Target t) => _mode == AimMode.Reflex && t.Life > 0 ? Math.Max(0.35, 1 - 0.65 * t.Age / t.Life) : 1;

    // =====================================================================
    //  Boucle du jeu
    // =====================================================================

    private void OnFrame(object? sender, EventArgs e)
    {
        var time = ((RenderingEventArgs)e).RenderingTime;
        double dt = _lastFrame == TimeSpan.Zero ? 1 / 60.0 : (time - _lastFrame).TotalSeconds;
        _lastFrame = time;
        if (dt <= 0) return;
        dt = Math.Min(dt, 0.05);

        TimeLeft = Math.Max(0, TimeLeft - dt);

        if (_mode == AimMode.Reflex) UpdateReflex(dt);
        if (_mode == AimMode.Tracking) UpdateTracking(dt);

        StatsChanged?.Invoke();
        if (TimeLeft <= 0)
        {
            Stop();
            FidgetSounds.Play(FidgetSound.Switch);
            Finished?.Invoke();
        }
    }

    private void UpdateReflex(double dt)
    {
        if (_targets.Count == 0)
        {
            _waitBeforeSpawn -= dt;
            if (_waitBeforeSpawn <= 0) Spawn();
            return;
        }
        var t = _targets[0];
        t.Age += dt;
        double s = EffectiveScale(t);
        if (t.Age > 0.13) // après l'animation d'apparition
        {
            t.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            t.Scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            t.Scale.ScaleX = s;
            t.Scale.ScaleY = s;
        }
        if (t.Age >= t.Life)
        {
            Misses++; // trop lent
            Remove(t, false);
            _waitBeforeSpawn = 0.35 + _rng.NextDouble() * 0.75;
        }
    }

    private void UpdateTracking(double dt)
    {
        if (_targets.Count == 0) return;
        var t = _targets[0];
        t.TurnIn -= dt;
        if (t.TurnIn <= 0) NewDirection(t);

        t.X += t.Vx * dt;
        t.Y += t.Vy * dt;
        // Rebond sur les bords.
        if (t.X < t.Radius) { t.X = t.Radius; t.Vx = Math.Abs(t.Vx); }
        if (t.X > ActualWidth - t.Radius) { t.X = ActualWidth - t.Radius; t.Vx = -Math.Abs(t.Vx); }
        if (t.Y < t.Radius) { t.Y = t.Radius; t.Vy = Math.Abs(t.Vy); }
        if (t.Y > ActualHeight - t.Radius) { t.Y = ActualHeight - t.Radius; t.Vy = -Math.Abs(t.Vy); }
        Place(t);

        var mouse = Mouse.GetPosition(this);
        bool on = (t.X - mouse.X) * (t.X - mouse.X) + (t.Y - mouse.Y) * (t.Y - mouse.Y) <= t.Radius * t.Radius;
        if (on) _onTarget += dt;
        t.Visual.Opacity = on ? 1 : 0.7; // la cible « s'allume » quand on est dessus
    }

    private static Color Lighter(Color c) => Color.FromRgb((byte)(c.R + (255 - c.R) * 0.45), (byte)(c.G + (255 - c.G) * 0.45), (byte)(c.B + (255 - c.B) * 0.45));
}
