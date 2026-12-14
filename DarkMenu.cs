using System.Drawing;
using System.Windows.Forms;

namespace BureautiqueApp;

/// <summary>Menus clic droit (widgets + icône près de l'horloge) en thème sombre, coins arrondis.</summary>
internal static class DarkMenu
{
    private static readonly ToolStripProfessionalRenderer Renderer = new(new DarkMenuColors()) { RoundedEdges = true };

    public static void Apply(ToolStripDropDown menu)
    {
        menu.Renderer = Renderer;
        menu.Font = new Font("Segoe UI", 10f);
        menu.Opened += (_, _) => RoundCorners(menu);

        foreach (ToolStripItem item in menu.Items)
        {
            item.ForeColor = Color.FromArgb(240, 240, 248);
            item.Padding = new Padding(4, 3, 4, 3);
            if (item is ToolStripMenuItem sub && sub.HasDropDownItems)
                Apply(sub.DropDown);
        }
    }

    private static void RoundCorners(Control menu)
    {
        int round = 2; // coins arrondis (Windows 11)
        Native.DwmSetWindowAttribute(menu.Handle, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
    }

    private sealed class DarkMenuColors : ProfessionalColorTable
    {
        private static readonly Color Back = Color.FromArgb(28, 28, 38);
        private static readonly Color Hover = Color.FromArgb(64, 52, 110);
        private static readonly Color Line = Color.FromArgb(58, 58, 74);
        private static readonly Color Accent = Color.FromArgb(139, 92, 246);

        public override Color ToolStripDropDownBackground => Back;
        public override Color ImageMarginGradientBegin => Back;
        public override Color ImageMarginGradientMiddle => Back;
        public override Color ImageMarginGradientEnd => Back;
        public override Color MenuBorder => Line;
        public override Color MenuItemBorder => Hover;
        public override Color MenuItemSelected => Hover;
        public override Color MenuItemSelectedGradientBegin => Hover;
        public override Color MenuItemSelectedGradientEnd => Hover;
        public override Color MenuItemPressedGradientBegin => Hover;
        public override Color MenuItemPressedGradientEnd => Hover;
        public override Color SeparatorDark => Line;
        public override Color SeparatorLight => Back;
        public override Color CheckBackground => Accent;
        public override Color CheckSelectedBackground => Accent;
        public override Color CheckPressedBackground => Accent;
    }
}
