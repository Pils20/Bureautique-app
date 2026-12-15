using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using static BureautiqueApp.AvatarView;

namespace BureautiqueApp;

/// <summary>
/// Une carte à collectionner (modèle vierge pour l'instant) : 20 classiques (c01 … c20) et leur version dorée (g01 … g20).
/// Dessinée dans une boîte de 160 × 230, mise à l'échelle. Dos, face classique, face dorée, ou silhouette « pas encore trouvée ».
/// </summary>
public sealed class CardView : FrameworkElement
{
    public string Card { get; set; }
    public bool FaceUp { get; set; } = true;
    public bool Locked { get; set; }
    public int Count { get; set; }

    public bool Gold => Card.StartsWith("g");
    public int Number => int.TryParse(Card.AsSpan(1), out int n) ? n : 0;

    public CardView(string card) { Card = card; }

    private static readonly Brush BackBrush = Frozen(new LinearGradientBrush(Color.FromRgb(0x4C, 0x1D, 0x95), Color.FromRgb(0x1E, 0x1B, 0x4B), 60));
    private static readonly Brush SilverFrame = Frozen(new LinearGradientBrush(new GradientStopCollection
    {
        new(Color.FromRgb(0xE5, 0xE7, 0xEB), 0), new(Color.FromRgb(0x9C, 0xA3, 0xAF), 0.5), new(Color.FromRgb(0xF3, 0xF4, 0xF6), 1),
    }, 45));
    private static readonly Brush GoldFrame = Frozen(new LinearGradientBrush(new GradientStopCollection
    {
        new(Color.FromRgb(0xFE, 0xF3, 0xC7), 0), new(Color.FromRgb(0xCA, 0x8A, 0x04), 0.45), new(Color.FromRgb(0xFD, 0xE6, 0x8A), 0.7), new(Color.FromRgb(0xA1, 0x62, 0x07), 1),
    }, 45));
    private static readonly Brush ClassicInner = Frozen(new LinearGradientBrush(Color.FromRgb(0xF8, 0xFA, 0xFC), Color.FromRgb(0xCB, 0xD5, 0xE1), 90));
    private static readonly Brush GoldInner = Frozen(new LinearGradientBrush(Color.FromRgb(0xFF, 0xFB, 0xEB), Color.FromRgb(0xFC, 0xD3, 0x4D), 90));
    private static readonly Brush Shine = Frozen(new LinearGradientBrush(new GradientStopCollection
    {
        new(Color.FromArgb(0, 255, 255, 255), 0.35), new(Color.FromArgb(150, 255, 255, 255), 0.5), new(Color.FromArgb(0, 255, 255, 255), 0.65),
    }, 35));
    private static readonly Brush LockedBrush = Frozen(new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)));

    private static FormattedText T(string text, double size, string color, bool bold = true) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal), size, B(color), 1.25);

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 4 || ActualHeight < 4) return;
        double k = Math.Min(ActualWidth / 160, ActualHeight / 230);
        dc.PushTransform(new TranslateTransform((ActualWidth - 160 * k) / 2, (ActualHeight - 230 * k) / 2));
        dc.PushTransform(new ScaleTransform(k, k));
        var outer = new Rect(0, 0, 160, 230);

        if (Locked)
        {
            dc.DrawRoundedRectangle(LockedFill, new Pen(LockedBrush, 2) { DashStyle = DashStyles.Dash }, outer, 14, 14);
            var q = T("?", 64, "#6B7280");
            dc.DrawText(q, new Point(80 - q.Width / 2, 115 - q.Height / 2));
            var n = T($"N° {Number:00}", 14, "#6B7280");
            dc.DrawText(n, new Point(80 - n.Width / 2, 195));
        }
        else if (!FaceUp)
        {
            dc.DrawRoundedRectangle(BackBrush, P("#A78BFA", 3), outer, 14, 14);
            for (int i = 0; i < 6; i++) dc.DrawEllipse(null, P("#7C3AED", 1.2), new Point(80, 115), 18 + i * 12, 18 + i * 12);
            dc.DrawEllipse(R("#E5484D"), P("#FDE68A", 3), new Point(80, 115), 30, 30);
            var b = T("B", 34, "#FFFFFF");
            dc.DrawText(b, new Point(80 - b.Width / 2, 115 - b.Height / 2));
        }
        else
        {
            bool gold = Gold;
            dc.DrawRoundedRectangle(gold ? GoldFrame : SilverFrame, P(gold ? "#854D0E" : "#4B5563", 2), outer, 14, 14);
            var inner = new Rect(10, 10, 140, 210);
            dc.DrawRoundedRectangle(gold ? GoldInner : ClassicInner, null, inner, 9, 9);
            // Emplacement du portrait (à remplir plus tard : un élève par carte).
            dc.DrawRoundedRectangle(B(gold ? "#FEF3C7" : "#E2E8F0"), P(gold ? "#CA8A04" : "#94A3B8", 1.5), new Rect(22, 40, 116, 116), 10, 10);
            dc.DrawEllipse(B(gold ? "#F59E0B" : "#94A3B8", -0.3), null, new Point(80, 82), 22, 22);
            dc.DrawGeometry(B(gold ? "#F59E0B" : "#94A3B8", -0.3), null, G("M 44,156 Q 44,112 80,112 Q 116,112 116,156 Z"));
            var num = T($"N° {Number:00}", 13, gold ? "#78350F" : "#334155");
            dc.DrawText(num, new Point(18, 17));
            if (gold)
            {
                var star = T("★ RARE", 12, "#92400E");
                dc.DrawText(star, new Point(142 - star.Width, 18));
            }
            var name = T($"Élève {Number}", 17, gold ? "#78350F" : "#1E293B");
            dc.DrawText(name, new Point(80 - name.Width / 2, 166));
            var sub = T(gold ? "Édition dorée" : "Carte à venir", 11, gold ? "#A16207" : "#64748B", bold: false);
            dc.DrawText(sub, new Point(80 - sub.Width / 2, 192));
            if (gold) dc.DrawRoundedRectangle(Shine, null, outer, 14, 14);
        }

        if (Count > 1 && !Locked)
        {
            dc.DrawEllipse(B("#E5484D"), P("#FFFFFF", 2), new Point(146, 14), 14, 14);
            var c = T($"×{Count}", 11, "#FFFFFF");
            dc.DrawText(c, new Point(146 - c.Width / 2, 14 - c.Height / 2));
        }
        dc.Pop();
        dc.Pop();
    }

    private static readonly Brush LockedFill = Frozen(new SolidColorBrush(Color.FromArgb(0x30, 0x00, 0x00, 0x00)));
}
