using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace BureautiqueApp;

/// <summary>
/// Écran de placement des points de l'autoclicker : un voile transparent sur tous les écrans,
/// avec des ronds numérotés à faire glisser là où il faut cliquer. Autant de points qu'on veut.
/// Clic droit sur un rond = le retirer ; double-clic dans le vide = ajouter un point à cet endroit ; Échap ou « Terminé » = fermer.
/// </summary>
public sealed class ClickPointsEditor : Window
{
    private const double Radius = 22;

    private readonly Canvas _canvas = new();
    private readonly List<Border> _rings = new();
    private readonly TextBlock _count = new() { FontSize = 14, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
    private readonly Color _accent;
    private Border? _dragging;
    private Point _grab;

    /// <summary>Les points placés (coordonnées écran de Windows), dans l'ordre des clics.</summary>
    public List<ClickPoint> Points { get; private set; }

    public ClickPointsEditor(IEnumerable<ClickPoint> points)
    {
        Points = points.Select(p => new ClickPoint { X = p.X, Y = p.Y }).ToList();
        _accent = (Application.Current.TryFindResource("AccentBrush") as SolidColorBrush)?.Color ?? Color.FromRgb(0xE5, 0x48, 0x4D);

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        ShowInTaskbar = false;
        Background = new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0));   // léger voile : on voit l'écran dessous
        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;
        Cursor = Cursors.Cross;
        FontFamily = (FontFamily)Application.Current.FindResource("TitleFont");

        var root = new Grid();
        root.Children.Add(_canvas);
        _canvas.Background = Brushes.Transparent;   // pour recevoir le double-clic dans le vide
        root.Children.Add(BuildToolbar());
        Content = root;

        _canvas.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2 && e.OriginalSource == _canvas) AddRing(e.GetPosition(_canvas));
        };
        MouseMove += OnMove;
        MouseLeftButtonUp += (_, _) => EndDrag();
        KeyDown += (_, e) => { if (e.Key is Key.Escape or Key.Enter) Finish(); };
        Loaded += (_, _) =>
        {
            foreach (var p in Points.ToList()) AddRing(PointFromScreen(new Point(p.X, p.Y)), store: false);
            if (_rings.Count == 0) AddRing(new Point(ActualWidth / 2, ActualHeight / 2));
            UpdateCount();
            Activate();
        };
    }

    private FrameworkElement BuildToolbar()
    {
        Button Btn(string text, Action act, bool accent = false)
        {
            var b = new Button { Content = text, Padding = new Thickness(16, 8, 16, 8), Margin = new Thickness(0, 0, 8, 0), Cursor = Cursors.Hand };
            if (accent && Application.Current.TryFindResource("AccentButton") is Style style) b.Style = style;
            b.Click += (_, _) => act();
            return b;
        }
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(_count);
        row.Children.Add(Btn("+ Ajouter un point", () => AddRing(Nudge(Mouse.GetPosition(_canvas)))));
        row.Children.Add(Btn("Tout effacer", ClearAll));
        row.Children.Add(Btn("Terminé", Finish, accent: true));

        var stack = new StackPanel();
        stack.Children.Add(row);
        stack.Children.Add(new TextBlock
        {
            Text = "Glisse les ronds là où il faut cliquer (ils sont cliqués dans l'ordre 1, 2, 3…).  Double-clic dans le vide : nouveau point.  Clic droit sur un rond : le retirer.  Échap : terminer.",
            Foreground = Brushes.White, Opacity = 0.8, FontSize = 12.5, Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap, MaxWidth = 720,
        });
        return new Border
        {
            Child = stack, Padding = new Thickness(18, 14, 18, 14), CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 30, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Cursor = Cursors.Arrow,
            Background = new SolidColorBrush(Color.FromArgb(0xEE, 20, 20, 26)), BorderBrush = new SolidColorBrush(_accent), BorderThickness = new Thickness(1),
        };
    }

    /// <summary>Un nouveau point ajouté avec le bouton : un peu à côté de la souris, pour ne pas tomber sous la barre d'outils.</summary>
    private Point Nudge(Point p) => new(Math.Clamp(p.X, 40, ActualWidth - 40), Math.Clamp(p.Y + 160, 40, ActualHeight - 40));

    private void AddRing(Point center, bool store = true)
    {
        var number = new TextBlock
        {
            FontSize = 15, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        var dot = new Border { Width = 4, Height = 4, CornerRadius = new CornerRadius(2), Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var inner = new Grid();
        inner.Children.Add(dot);
        inner.Children.Add(number);
        var ring = new Border
        {
            Width = Radius * 2, Height = Radius * 2, CornerRadius = new CornerRadius(Radius), Child = inner, Cursor = Cursors.SizeAll,
            BorderThickness = new Thickness(3), BorderBrush = new SolidColorBrush(_accent),
            Background = new SolidColorBrush(Color.FromArgb(0x66, _accent.R, _accent.G, _accent.B)),
            Effect = new DropShadowEffect { Color = _accent, BlurRadius = 18, ShadowDepth = 0, Opacity = 0.8 },
            ToolTip = "Glisser pour déplacer · clic droit pour retirer",
        };
        // Le numéro est au-dessus du rond, le petit point blanc au centre montre l'endroit exact du clic.
        number.VerticalAlignment = VerticalAlignment.Top;
        number.Margin = new Thickness(0, -30, 0, 0);
        inner.ClipToBounds = false;

        Canvas.SetLeft(ring, center.X - Radius);
        Canvas.SetTop(ring, center.Y - Radius);
        ring.MouseLeftButtonDown += (_, e) =>
        {
            _dragging = ring;
            _grab = e.GetPosition(ring);
            ring.CaptureMouse();
            e.Handled = true;
        };
        ring.MouseRightButtonUp += (_, e) =>
        {
            _canvas.Children.Remove(ring);
            _rings.Remove(ring);
            Save();
            e.Handled = true;
        };
        _canvas.Children.Add(ring);
        _rings.Add(ring);
        if (store) Save();
        else UpdateCount();
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (_dragging == null) return;
        var p = e.GetPosition(_canvas);
        Canvas.SetLeft(_dragging, Math.Clamp(p.X - _grab.X, -Radius, ActualWidth - Radius));
        Canvas.SetTop(_dragging, Math.Clamp(p.Y - _grab.Y, -Radius, ActualHeight - Radius));
    }

    private void EndDrag()
    {
        if (_dragging == null) return;
        _dragging.ReleaseMouseCapture();
        _dragging = null;
        Save();
    }

    private void ClearAll()
    {
        _canvas.Children.Clear();
        _rings.Clear();
        Save();
    }

    /// <summary>Recalcule la liste (centre de chaque rond → coordonnées écran) et renumérote.</summary>
    private void Save()
    {
        var list = new List<ClickPoint>();
        for (int i = 0; i < _rings.Count; i++)
        {
            var ring = _rings[i];
            var center = new Point(Canvas.GetLeft(ring) + Radius, Canvas.GetTop(ring) + Radius);
            var screen = PointToScreen(center);
            list.Add(new ClickPoint { X = (int)Math.Round(screen.X), Y = (int)Math.Round(screen.Y) });
            if (((Grid)ring.Child).Children[1] is TextBlock number) number.Text = (i + 1).ToString();
        }
        Points = list;
        UpdateCount();
    }

    private void UpdateCount() => _count.Text = _rings.Count switch
    {
        0 => "Aucun point : ajoute-en au moins un",
        1 => "1 point",
        int n => $"{n} points",
    };

    private void Finish() => Close();
}
