using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace BureautiqueApp;

/// <summary>
/// Dessine un crosshair au centre de la zone. Utilisé pour l'overlay (1 unité = 1 pixel de l'écran)
/// et pour les aperçus (UnitSize plus grand = zoom).
/// </summary>
public sealed class CrosshairView : FrameworkElement
{
    public static readonly DependencyProperty CrosshairProperty = DependencyProperty.Register(
        nameof(Crosshair), typeof(CrosshairStyle), typeof(CrosshairView),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty UnitSizeProperty = DependencyProperty.Register(
        nameof(UnitSize), typeof(double), typeof(CrosshairView),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public CrosshairStyle? Crosshair
    {
        get => (CrosshairStyle?)GetValue(CrosshairProperty);
        set => SetValue(CrosshairProperty, value);
    }

    /// <summary>Taille d'un « pixel de crosshair » en unités WPF.</summary>
    public double UnitSize
    {
        get => (double)GetValue(UnitSizeProperty);
        set => SetValue(UnitSizeProperty, value);
    }

    public CrosshairView()
    {
        SnapsToDevicePixels = true;
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased); // bords nets, pas de flou
        IsHitTestVisible = false;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var s = Crosshair;
        if (s == null) return;

        double k = s.Scale / 100.0;
        int Px(int value, int min = 0) => Math.Max(min, (int)Math.Round(value * k));

        int length = Px(s.Length, 1);
        int thickness = Px(s.Thickness, 1);
        int gap = Px(s.Gap);
        int dot = Px(s.DotSize, 1);
        int radius = Px(s.CircleRadius, 2);
        int outline = Math.Max(1, s.OutlineThickness);
        double u = UnitSize;

        double cx = Math.Round(ActualWidth / 2);
        double cy = Math.Round(ActualHeight / 2);

        // Tous les rectangles, en pixels, relatifs au centre.
        var rects = new List<Rect>();
        if (s.Lines)
        {
            double half = thickness / 2.0;
            rects.Add(new Rect(gap, -half, length, thickness));                 // droite
            rects.Add(new Rect(-gap - length, -half, length, thickness));       // gauche
            rects.Add(new Rect(-half, gap, thickness, length));                 // bas
            if (!s.TShape) rects.Add(new Rect(-half, -gap - length, thickness, length)); // haut
        }
        if (s.Dot)
            rects.Add(new Rect(-dot / 2.0, -dot / 2.0, dot, dot));

        Rect ToScreen(Rect r, double inflate) =>
            new(cx + (r.X - inflate) * u, cy + (r.Y - inflate) * u, (r.Width + inflate * 2) * u, (r.Height + inflate * 2) * u);

        var color = ParseColor(s.Color);
        var brush = new SolidColorBrush(color) { Opacity = Math.Clamp(s.Opacity, 0, 100) / 100.0 };
        var black = new SolidColorBrush(Colors.Black) { Opacity = brush.Opacity };
        brush.Freeze();
        black.Freeze();

        var center = new Point(cx, cy);

        // 1) Contours noirs derrière.
        if (s.Outline)
        {
            foreach (var r in rects) dc.DrawRectangle(black, null, ToScreen(r, outline));
            if (s.Circle)
                dc.DrawEllipse(null, new Pen(black, (thickness + outline * 2) * u), center, radius * u, radius * u);
        }

        // 2) Le crosshair en couleur.
        if (s.Circle)
            dc.DrawEllipse(null, new Pen(brush, thickness * u), center, radius * u, radius * u);
        foreach (var r in rects) dc.DrawRectangle(brush, null, ToScreen(r, 0));
    }

    public static Color ParseColor(string? hex)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(hex))
            {
                var c = ColorConverter.ConvertFromString(hex.StartsWith('#') ? hex : "#" + hex);
                if (c is Color color) return color;
            }
        }
        catch
        {
            // couleur invalide → blanc
        }
        return Colors.White;
    }
}
