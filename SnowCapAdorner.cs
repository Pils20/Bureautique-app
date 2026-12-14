using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace BureautiqueApp;

/// <summary>
/// Un petit tas de neige posé sur le haut d'un élément (titre ou carte), avec des bosses et quelques gouttes.
/// Dessiné une seule fois par taille : ne coûte rien.
/// </summary>
public sealed class SnowCapAdorner : Adorner
{
    private readonly int _seed;
    private Geometry? _cap;
    private double _width = -1;

    private static readonly Brush SnowBrush = MakeSnow();
    private static readonly Brush ShadowBrush = ThemeArt.Solid("#0B1220", 0.25);

    private static Brush MakeSnow()
    {
        var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        b.GradientStops.Add(new GradientStop(Colors.White, 0));
        b.GradientStops.Add(new GradientStop(ThemeArt.C("#E6F0FA"), 0.7));
        b.GradientStops.Add(new GradientStop(ThemeArt.C("#C9DCEF"), 1));
        b.Freeze();
        return b;
    }

    public SnowCapAdorner(UIElement element) : base(element)
    {
        IsHitTestVisible = false;
        _seed = element.GetHashCode();
        element.IsVisibleChanged += (_, _) => InvalidateVisual();
    }

    /// <summary>Largeur couverte : la largeur du texte pour un titre, toute la largeur pour une carte.</summary>
    private double CoveredWidth()
    {
        if (AdornedElement is TextBlock text)
        {
            var formatted = new FormattedText(text.Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch), text.FontSize, Brushes.White,
                VisualTreeHelper.GetDpi(text).PixelsPerDip);
            return Math.Min(formatted.Width, text.ActualWidth);
        }
        return ((FrameworkElement)AdornedElement).ActualWidth;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!AdornedElement.IsVisible) return;
        double width = CoveredWidth();
        if (width < 20) return;
        if (_cap == null || Math.Abs(width - _width) > 0.5)
        {
            _width = width;
            _cap = Build(width, AdornedElement is TextBlock);
        }
        bool isText = AdornedElement is TextBlock;
        // Sur un texte, la neige se pose sur le haut des lettres (pas sur l'espace vide au-dessus).
        double y = AdornedElement is TextBlock t ? t.FontSize * 0.2 : 0;
        dc.PushTransform(new TranslateTransform(isText ? 0 : 6, y + (isText ? 1.5 : 1)));
        dc.DrawGeometry(ShadowBrush, null, _cap);
        dc.Pop();
        dc.PushTransform(new TranslateTransform(0, y));
        dc.DrawGeometry(SnowBrush, null, _cap);
        dc.Pop();
    }

    private Geometry Build(double width, bool text)
    {
        var random = new Random(_seed);
        double inset = text ? 0 : 10;     // sur une carte, la neige ne déborde pas des coins arrondis
        double left = inset, right = width - inset;
        double height = text ? 7 : 8;
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            // Bord du haut : bosses arrondies.
            ctx.BeginFigure(new Point(left, 2), true, true);
            double x = left;
            while (x < right)
            {
                double step = Math.Min(right - x, 10 + random.NextDouble() * 16);
                double bump = height * (0.5 + random.NextDouble() * 0.6);
                ctx.QuadraticBezierTo(new Point(x + step / 2, 2 - bump), new Point(x + step, 2), true, true);
                x += step;
            }
            // Bord du bas : posé sur l'élément, avec quelques gouttes qui pendent.
            x = right;
            while (x > left)
            {
                double step = Math.Min(x - left, 8 + random.NextDouble() * 14);
                double drip = random.NextDouble() < (text ? 0.15 : 0.22) ? 3 + random.NextDouble() * 5 : 0.5 + random.NextDouble() * 1.5;
                ctx.QuadraticBezierTo(new Point(x - step / 2, 3 + drip * 1.6), new Point(x - step, 3), true, true);
                x -= step;
            }
        }
        g.Freeze();
        return g;
    }
}
