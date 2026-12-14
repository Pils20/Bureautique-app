using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace BureautiqueApp;

/// <summary>
/// Fenêtre sans bordure qui remplit tout l'écran où se trouve l'appli, pour l'aim trainer.
/// On y « prête » la zone de jeu de la page Aim trainer, puis on la rend avec <see cref="Release"/>.
/// </summary>
public sealed class AimFullscreenWindow : Window
{
    private readonly Grid _root;

    /// <summary>Échap : on arrête la partie et on revient à l'appli.</summary>
    public event Action? EscapePressed;

    public AimFullscreenWindow(Window owner, UIElement playArea)
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Title = "Aim trainer";
        Background = new RadialGradientBrush(Color.FromRgb(0x1E, 0x1E, 0x28), Color.FromRgb(0x0B, 0x0B, 0x10));
        Foreground = Brushes.White;

        // On s'ouvre d'abord sur l'écran de l'appli, puis on s'agrandit : Windows remplit alors cet écran-là.
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = owner.Left + 40;
        Top = owner.Top + 40;
        Width = 600;
        Height = 400;
        Loaded += (_, _) => WindowState = WindowState.Maximized;

        var hint = new TextBlock
        {
            Text = "Échap pour quitter", FontSize = 12, Opacity = 0.6, Margin = new Thickness(0, 0, 0, 10),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false
        };
        _root = new Grid { Margin = new Thickness(36, 24, 36, 34) };
        _root.Children.Add(playArea);
        var outer = new Grid();
        outer.Children.Add(_root);
        outer.Children.Add(hint);
        Content = outer;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            EscapePressed?.Invoke();
        };
    }

    /// <summary>Rend la zone de jeu (avant de fermer la fenêtre).</summary>
    public void Release() => _root.Children.Clear();
}
