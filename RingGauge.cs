using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace BureautiqueApp;

/// <summary>Jauge en anneau (accueil) : un arc coloré qui se remplit en douceur, avec la valeur au centre.</summary>
public sealed class RingGauge : FrameworkElement
{
    public static readonly DependencyProperty FractionProperty = DependencyProperty.Register(
        nameof(Fraction), typeof(double), typeof(RingGauge), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Fraction
    {
        get => (double)GetValue(FractionProperty);
        set => SetValue(FractionProperty, value);
    }

    public string ValueText { get; private set; } = "--";
    public string Unit { get; private set; } = "";
    public Color? Warning { get; private set; }

    public RingGauge()
    {
        Width = 120;
        Height = 120;
    }

    /// <summary>Change la valeur (0..1) avec une petite animation, et le texte affiché.</summary>
    public void Set(double fraction, string text, string unit, Color? warning = null)
    {
        ValueText = text;
        Unit = unit;
        Warning = warning;
        BeginAnimation(FractionProperty, new DoubleAnimation(Math.Clamp(fraction, 0, 1), TimeSpan.FromMilliseconds(500))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        double thickness = Math.Max(5, size * 0.085);
        double radius = size / 2 - thickness / 2 - 1;
        var center = new Point(ActualWidth / 2, ActualHeight / 2);

        // Fond de l'anneau.
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)), thickness), center, radius, radius);

        // Arc rempli (départ en haut, sens horaire).
        double f = Math.Clamp(Fraction, 0, 0.9999);
        if (f > 0.001)
        {
            var accent = Warning ?? (Application.Current.TryFindResource("AccentBrush") as SolidColorBrush)?.Color ?? Colors.MediumPurple;
            double angle = f * 2 * Math.PI;
            var start = new Point(center.X, center.Y - radius);
            var end = new Point(center.X + radius * Math.Sin(angle), center.Y - radius * Math.Cos(angle));
            var figure = new PathFigure { StartPoint = start, IsClosed = false };
            figure.Segments.Add(new ArcSegment(end, new Size(radius, radius), 0, f > 0.5, SweepDirection.Clockwise, true));
            var geometry = new PathGeometry(new[] { figure });
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(accent), thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, geometry);
        }

        // Texte au centre.
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var value = new FormattedText(ValueText, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI Variable Display, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
            Math.Max(11, size * 0.22), Brushes.White, dpi);
        var unit = new FormattedText(Unit, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), Math.Max(9, size * 0.1), new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF)), dpi);
        double gap = size * 0.05;
        dc.DrawText(value, new Point(center.X - value.Width / 2, center.Y - value.Height / 2 - gap));
        dc.DrawText(unit, new Point(center.X - unit.Width / 2, center.Y + value.Height / 2 - gap * 1.4));
    }
}
