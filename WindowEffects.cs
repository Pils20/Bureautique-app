using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace BureautiqueApp;

/// <summary>
/// Donne aux fenêtres WPF le look Windows 11 : fond flou « acrylique » transparent,
/// coins arrondis, thème sombre. Sur Windows 10, on retombe sur un fond sombre uni.
/// </summary>
internal static class WindowEffects
{
    /// <summary>Effet de fond : 3 = acrylique (flou), 2 = mica, 1 = aucun (fond uni).</summary>
    public static int Backdrop { get; set; } = 3;

    public static void Attach(Window window)
    {
        window.SourceInitialized += (_, _) => Apply(window);
    }

    private static void Apply(Window window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;

        // Le fond de la fenêtre devient transparent pour laisser voir le flou.
        var source = HwndSource.FromHwnd(hwnd);
        if (source?.CompositionTarget != null)
            source.CompositionTarget.BackgroundColor = Colors.Transparent;

        // Cache les boutons Windows d'origine : on dessine les nôtres.
        int style = Native.GetWindowLong(hwnd, Native.GWL_STYLE);
        Native.SetWindowLong(hwnd, Native.GWL_STYLE, style & ~Native.WS_SYSMENU);

        int dark = 1;
        Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));

        int round = 2;
        Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));

        SetBackdrop(window, hwnd);
    }

    /// <summary>Réapplique l'effet de fond (après un changement dans les paramètres).</summary>
    public static void Refresh(Window window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd != IntPtr.Zero) SetBackdrop(window, hwnd);
    }

    private static void SetBackdrop(Window window, IntPtr hwnd)
    {
        int backdrop = Backdrop;
        int result = Native.DwmSetWindowAttribute(hwnd, Native.DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int));

        // Pas d'effet (ou Windows 10) : fond sombre uni sous le voile.
        window.Background = result != 0 || backdrop == 1
            ? new SolidColorBrush(Color.FromRgb(0x17, 0x17, 0x20))
            : Brushes.Transparent;
    }
}
