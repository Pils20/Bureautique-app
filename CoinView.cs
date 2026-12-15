using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using static BureautiqueApp.AvatarView;

namespace BureautiqueApp;

/// <summary>
/// La pièce de BlopbLauncher (dessin original, ambiance école de jeu vidéo) : tranche dorée crantée,
/// face en relief avec un insigne rouge « play » et une petite étoile. Remplace l'emoji 🪙 partout.
/// </summary>
public sealed class CoinView : FrameworkElement
{
    private static readonly Brush Rim = Frozen(new LinearGradientBrush(new GradientStopCollection
    {
        new(Color.FromRgb(0xFE, 0xF0, 0x8A), 0), new(Color.FromRgb(0xD9, 0x9A, 0x06), 0.55), new(Color.FromRgb(0x92, 0x5C, 0x05), 1),
    }, 60));
    private static readonly Brush Face = Frozen(new RadialGradientBrush(Color.FromRgb(0xFF, 0xF4, 0xB8), Color.FromRgb(0xE8, 0xA8, 0x0C)) { GradientOrigin = new Point(0.35, 0.3) });
    private static readonly Brush Badge = Frozen(new RadialGradientBrush(Color.FromRgb(0xF8, 0x71, 0x71), Color.FromRgb(0xB9, 0x1C, 0x1C)) { GradientOrigin = new Point(0.35, 0.3) });
    private static readonly Brush Gleam = Frozen(new LinearGradientBrush(new GradientStopCollection
    {
        new(Color.FromArgb(0, 255, 255, 255), 0.3), new(Color.FromArgb(120, 255, 255, 255), 0.45), new(Color.FromArgb(0, 255, 255, 255), 0.6),
    }, 45));
    private static readonly Pen RimPen = Freeze(new Pen(B("#7C4A03"), 1.6));
    private static readonly Pen NotchPen = Freeze(new Pen(B("#A16207"), 1.4));
    private static readonly Pen InnerPen = Freeze(new Pen(B("#B45309"), 1.2) { DashStyle = new DashStyle(new double[] { 1.2, 1.6 }, 0) });
    private static readonly Pen BadgePen = Freeze(new Pen(B("#FEF3C7"), 1.6));

    private static Pen Freeze(Pen p) { p.Freeze(); return p; }

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size < 2) return;
        // Dessinée dans une boîte de 40 × 40.
        double k = size / 40;
        dc.PushTransform(new TranslateTransform((ActualWidth - size) / 2, (ActualHeight - size) / 2));
        dc.PushTransform(new ScaleTransform(k, k));
        var c = new Point(20, 20);
        dc.DrawEllipse(Shadow, null, new Point(20, 22), 19, 19);
        dc.DrawEllipse(Rim, RimPen, c, 19, 19);
        for (int i = 0; i < 24; i++)   // tranche crantée
        {
            double a = i * Math.PI / 12;
            dc.DrawLine(NotchPen, new Point(20 + Math.Cos(a) * 16.4, 20 + Math.Sin(a) * 16.4), new Point(20 + Math.Cos(a) * 18.4, 20 + Math.Sin(a) * 18.4));
        }
        dc.DrawEllipse(Face, null, c, 15.5, 15.5);
        dc.DrawEllipse(null, InnerPen, c, 13, 13);
        dc.DrawEllipse(Badge, BadgePen, c, 8.6, 8.6);
        dc.DrawGeometry(B("#FFFFFF"), null, G("M 17.6,15.6 L 24.4,20 L 17.6,24.4 Z"));        // « play »
        dc.DrawGeometry(B("#FEF3C7"), null, G("M 29,9 L 29.9,11.1 L 32,12 L 29.9,12.9 L 29,15 L 28.1,12.9 L 26,12 L 28.1,11.1 Z"));   // étoile
        dc.DrawEllipse(Gleam, null, c, 18, 18);
        dc.Pop();
        dc.Pop();
    }

    private static readonly Brush Shadow = Frozen(new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)));
}

/// <summary>Remplace l'emoji 🪙 d'un texte par la vraie pièce dessinée.</summary>
public static class CoinText
{
    public const string Coin = "🪙";

    public static void Set(TextBlock target, string text)
    {
        target.Inlines.Clear();
        var parts = text.Split(Coin);
        double size = Math.Round(target.FontSize * 1.2);
        for (int i = 0; i < parts.Length; i++)
        {
            if (i > 0)
                target.Inlines.Add(new InlineUIContainer(new CoinView { Width = size, Height = size, Margin = new Thickness(0, 0, 1, -2) }) { BaselineAlignment = BaselineAlignment.Center });
            if (parts[i].Length > 0) target.Inlines.Add(new Run(parts[i]));
        }
    }

    public static TextBlock Make(string text, double fontSize = 13)
    {
        var block = new TextBlock { FontSize = fontSize };
        Set(block, text);
        return block;
    }
}
