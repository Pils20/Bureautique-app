using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace BureautiqueApp;

/// <summary>
/// Pop-up « Nouvelle mise à jour disponible » : liste des nouveautés, et le choix Oui (installer maintenant,
/// le launcher redémarre tout seul) ou Non (plus tard : le bouton « Installer la mise à jour » reste dans le launcher).
/// Fenêtre opaque (pas de transparence : voir CLAUDE.md, gels sur le PC portable).
/// </summary>
public sealed class UpdatePromptWindow : Window
{
    public bool Accepted { get; private set; }

    public UpdatePromptWindow()
    {
        Title = "Mise à jour de BlopbLauncher";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        ShowInTaskbar = true;
        Background = new SolidColorBrush(Color.FromRgb(0x16, 0x16, 0x1C));
        BorderThickness = new Thickness(1);
        SetResourceReference(BorderBrushProperty, "AccentBrush");
        Foreground = Brushes.White;
        FontFamily = new FontFamily("Segoe UI");

        var stack = new StackPanel { Width = 420, Margin = new Thickness(24, 20, 24, 20) };
        stack.Children.Add(new TextBlock { Text = "🎉 Nouvelle mise à jour disponible", FontSize = 19, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap });
        stack.Children.Add(new TextBlock
        {
            Text = UpdateChecker.Detail.Length > 0 ? UpdateChecker.Detail : "Une nouvelle version du launcher est prête.",
            FontSize = 13, Opacity = 0.8, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 10),
        });
        var changes = UpdateChecker.Changes.Take(6).ToList();
        if (changes.Count > 0)
        {
            stack.Children.Add(new TextBlock { Text = "Nouveautés :", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) });
            foreach (var c in changes)
                stack.Children.Add(new TextBlock { Text = "• " + c, FontSize = 13, TextWrapping = TextWrapping.Wrap, Opacity = 0.9, Margin = new Thickness(0, 0, 0, 2) });
        }
        stack.Children.Add(new TextBlock
        {
            Text = "L'installer maintenant ? Le launcher se fermera et redémarrera tout seul (environ 30 secondes).",
            FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 14),
        });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var yes = new Button { Content = "Oui, installer", Padding = new Thickness(16, 7, 16, 7), Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        if (TryFindResource("AccentButton") is Style accent) yes.Style = accent;
        var no = new Button { Content = "Non, plus tard", Padding = new Thickness(16, 7, 16, 7), IsCancel = true };
        yes.Click += (_, _) => { Accepted = true; Close(); };
        no.Click += (_, _) => Close();
        buttons.Children.Add(yes);
        buttons.Children.Add(no);
        stack.Children.Add(buttons);
        Content = stack;

        SourceInitialized += (_, _) =>
        {
            try
            {
                int round = 2;
                DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 33, ref round, sizeof(int));
            }
            catch { }
        };
        MouseLeftButtonDown += (_, e) => { if (e.OriginalSource is not Button) try { DragMove(); } catch (InvalidOperationException) { } };
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
