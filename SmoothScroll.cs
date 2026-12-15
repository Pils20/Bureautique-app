using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace BureautiqueApp;

/// <summary>
/// Défilement fluide pour toutes les zones qui défilent de l'appli (launcher, Big Picture, fenêtres externes).
/// Au lieu de sauter d'un coup à chaque cran de molette, la zone glisse vers sa destination en douceur
/// (≈ 0,15 s, ralentit à l'arrivée). Plusieurs crans rapides s'additionnent, ce qui donne une petite accélération.
/// - Une seule installation au démarrage (<see cref="Install"/>) : ça s'applique à tous les ScrollViewer.
/// - Les éléments qui utilisent eux-mêmes la molette (fidgets, zone de test de l'autoclicker…) gardent la main.
/// - Si la zone sous la souris ne peut pas défiler, c'est la zone parente qui défile (ex. une liste déjà en bas).
/// - Les listes qui défilent « par élément » (CanContentScroll) gardent le défilement normal de Windows.
/// </summary>
public static class SmoothScroll
{
    /// <summary>Vitesse de rattrapage : plus c'est grand, plus c'est vif (14 ≈ 0,15 s pour arriver).</summary>
    private const double Sharpness = 14;
    /// <summary>Pixels par cran de molette et par ligne de défilement Windows (3 lignes par défaut → 96 px).</summary>
    private const double PixelsPerLine = 32;

    private sealed class State
    {
        public double Target;
        public double LastSet;
    }

    private static readonly Dictionary<ScrollViewer, State> s_active = new();
    private static readonly Stopwatch s_clock = new();
    private static TimeSpan s_lastFrame;
    private static bool s_installed, s_hooked;

    /// <summary>Active le défilement fluide partout dans l'appli (à appeler une fois).</summary>
    public static void Install()
    {
        if (s_installed) return;
        s_installed = true;
        // Événement « montant » : les enfants qui gèrent déjà la molette passent avant et la gardent.
        EventManager.RegisterClassHandler(typeof(ScrollViewer), UIElement.MouseWheelEvent,
            new MouseWheelEventHandler(OnMouseWheel), handledEventsToo: false);
    }

    private static void OnMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || e.Delta == 0 || sender is not ScrollViewer start) return;
        if (Keyboard.Modifiers != ModifierKeys.None) return;   // Ctrl+molette (zoom), Maj+molette… : comportement normal

        var viewer = FindTarget(start, e.Delta);
        if (viewer == null) return;   // rien à faire défiler en fluide : Windows s'en occupe comme avant

        int lines = SystemParameters.WheelScrollLines;
        double step = lines <= 0 ? viewer.ViewportHeight : lines * PixelsPerLine;
        ScrollBy(viewer, -e.Delta / 120.0 * step);
        e.Handled = true;
    }

    /// <summary>Remonte depuis la zone sous la souris jusqu'à la première qui peut encore défiler dans ce sens.</summary>
    private static ScrollViewer? FindTarget(ScrollViewer start, int delta)
    {
        for (DependencyObject? d = start; d != null; d = VisualTreeHelper.GetParent(d))
        {
            if (d is not ScrollViewer sv || sv.ScrollableHeight <= 0) continue;
            if (sv.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled) continue;
            double pos = s_active.TryGetValue(sv, out var st) ? st.Target : sv.VerticalOffset;
            bool canMove = delta > 0 ? pos > 0.5 : pos < sv.ScrollableHeight - 0.5;
            if (!canMove) continue;
            if (sv.CanContentScroll && sv.Content is IScrollInfo) return null;   // défilement par élément : on ne touche pas
            return sv;
        }
        return null;
    }

    /// <summary>Fait glisser la zone de <paramref name="delta"/> pixels (s'additionne à un glissement en cours).</summary>
    public static void ScrollBy(ScrollViewer viewer, double delta)
    {
        double from = s_active.TryGetValue(viewer, out var st) ? st.Target : viewer.VerticalOffset;
        ScrollTo(viewer, from + delta);
    }

    /// <summary>Fait glisser la zone jusqu'à la position <paramref name="offset"/>.</summary>
    public static void ScrollTo(ScrollViewer viewer, double offset)
    {
        double target = Math.Clamp(offset, 0, Math.Max(0, viewer.ScrollableHeight));
        if (viewer.CanContentScroll && viewer.Content is IScrollInfo)
        {
            viewer.ScrollToVerticalOffset(target);   // défilement par élément : pas d'animation possible
            return;
        }
        if (!s_active.TryGetValue(viewer, out var st))
        {
            if (Math.Abs(target - viewer.VerticalOffset) < 0.5) return;
            st = new State { LastSet = viewer.VerticalOffset };
            s_active[viewer] = st;
            viewer.Unloaded += Viewer_Unloaded;
        }
        st.Target = target;
        Hook();
    }

    /// <summary>Arrête net un glissement en cours (la zone reste où elle est).</summary>
    public static void Stop(ScrollViewer viewer)
    {
        if (s_active.Remove(viewer)) viewer.Unloaded -= Viewer_Unloaded;
        if (s_active.Count == 0) Unhook();
    }

    private static void Viewer_Unloaded(object sender, RoutedEventArgs e)
    {
        if (sender is ScrollViewer sv) Stop(sv);
    }

    private static void Hook()
    {
        if (s_hooked) return;
        s_hooked = true;
        s_clock.Restart();
        s_lastFrame = TimeSpan.Zero;
        CompositionTarget.Rendering += OnRendering;
    }

    private static void Unhook()
    {
        if (!s_hooked) return;
        s_hooked = false;
        CompositionTarget.Rendering -= OnRendering;
        s_clock.Stop();
    }

    private static readonly List<ScrollViewer> s_done = new();

    private static void OnRendering(object? sender, EventArgs e)
    {
        var now = s_clock.Elapsed;
        double dt = Math.Clamp((now - s_lastFrame).TotalSeconds, 0.001, 0.05);
        s_lastFrame = now;
        double blend = 1 - Math.Exp(-dt * Sharpness);

        s_done.Clear();
        foreach (var (viewer, st) in s_active)
        {
            double current = viewer.VerticalOffset;
            // Barre de défilement attrapée, clavier, page qui change de taille… : on laisse la main.
            if (Math.Abs(current - st.LastSet) > 1.5) { s_done.Add(viewer); continue; }

            double target = Math.Clamp(st.Target, 0, Math.Max(0, viewer.ScrollableHeight));
            st.Target = target;
            double diff = target - current;
            double next = Math.Abs(diff) < 0.5 ? target : current + diff * blend;
            viewer.ScrollToVerticalOffset(next);
            st.LastSet = next;
            if (next == target) s_done.Add(viewer);
        }
        foreach (var viewer in s_done) Stop(viewer);
    }
}
