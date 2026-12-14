using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace BureautiqueApp;

/// <summary>
/// Thème Atelier : une couture en pointillés à l'intérieur du bord des cartes, comme sur un morceau de feutre.
/// Un simple rectangle en pointillés : ne coûte rien.
/// </summary>
public sealed class StitchAdorner : Adorner
{
    private static readonly Pen Thread = MakeThread("#FEF3C7", 0.55);
    private static readonly Pen Shadow = MakeThread("#000000", 0.35);

    private static Pen MakeThread(string hex, double opacity)
    {
        var pen = new Pen(ThemeArt.Solid(hex, opacity), 1.6)
        {
            DashStyle = new DashStyle(new[] { 3.0, 2.4 }, 0),
            DashCap = PenLineCap.Round,
        };
        pen.Freeze();
        return pen;
    }

    public StitchAdorner(UIElement element) : base(element)
    {
        IsHitTestVisible = false;
        element.IsVisibleChanged += (_, _) => InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!AdornedElement.IsVisible) return;
        var size = AdornedElement.RenderSize;
        if (size.Width < 30 || size.Height < 20) return;
        var rect = new Rect(6, 6, size.Width - 12, size.Height - 12);
        dc.DrawRoundedRectangle(null, Shadow, new Rect(rect.X + 0.8, rect.Y + 1, rect.Width, rect.Height), 8, 8);
        dc.DrawRoundedRectangle(null, Thread, rect, 8, 8);
    }
}
