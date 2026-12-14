using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

namespace BureautiqueApp;

/// <summary>
/// Tableau de dessin : pinceau, feutre, surligneur, gommes, sélection, pipette, formes rapides
/// (ligne, flèche, rectangle, ellipse, triangle, étoile, cœur), toutes les couleurs, annuler / rétablir,
/// fonds, enregistrement en image. Le dessin est gardé automatiquement d'une fois sur l'autre.
/// </summary>
public sealed class DrawingBoard : Grid
{
    private enum Tool { Brush, Marker, Highlighter, Eraser, StrokeEraser, Select, Picker, Line, Arrow, Rect, Ellipse, Triangle, Star, Heart }

    private interface IAction { void Undo(); void Redo(); }

    private sealed record StrokesAction(InkCanvas Canvas, StrokeCollection Added, StrokeCollection Removed) : IAction
    {
        public void Undo() { Canvas.Strokes.Remove(Added); Canvas.Strokes.Add(Removed); }
        public void Redo() { Canvas.Strokes.Remove(Removed); Canvas.Strokes.Add(Added); }
    }

    private sealed record ElementsAction(InkCanvas Canvas, UIElement[] Added, UIElement[] Removed) : IAction
    {
        public void Undo() { foreach (var e in Added) Canvas.Children.Remove(e); foreach (var e in Removed) Canvas.Children.Add(e); }
        public void Redo() { foreach (var e in Removed) Canvas.Children.Remove(e); foreach (var e in Added) Canvas.Children.Add(e); }
    }

    private sealed record ManyAction(IAction[] Actions) : IAction
    {
        public void Undo() { foreach (var a in Actions.Reverse()) a.Undo(); }
        public void Redo() { foreach (var a in Actions) a.Redo(); }
    }

    private readonly InkCanvas _ink = new();
    private readonly Border _surface;
    private readonly Stack<IAction> _undo = new(), _redo = new();
    private bool _replaying;
    private Tool _tool = Tool.Brush;
    private Color _color = Color.FromRgb(0x3B, 0x82, 0xF6);
    private double _size = 6, _opacity = 1;
    private bool _fill;
    private readonly Border _colorButton = new();
    private readonly Dictionary<Tool, ToggleButtonLike> _toolButtons = new();
    private readonly WrapPanel _recentPanel = new();
    private Path? _preview;
    private Point _shapeStart;
    private string _background = "Sombre";

    private static readonly string SaveFolder = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BureautiqueApp");
    private readonly string _name; // « dessin » (page Bonus) ou « dessin-widget » : chacun garde son propre dessin
    private string InkFile => System.IO.Path.Combine(SaveFolder, _name + ".isf");
    private string ShapesFile => System.IO.Path.Combine(SaveFolder, _name + "-formes.xaml");

    /// <summary>Petit bouton d'outil qui reste « allumé » quand il est choisi.</summary>
    private sealed class ToggleButtonLike : Border
    {
        public bool Selected
        {
            set
            {
                if (value) SetResourceReference(BackgroundProperty, "AccentBrush");
                else Background = (Brush)Application.Current.FindResource("ControlBrush");
            }
        }
    }

    public DrawingBoard(string name = "dessin")
    {
        _name = name;
        Unloaded += (_, _) => Save(); // fenêtre ou widget fermé : le dessin est gardé
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());

        // ----- Surface de dessin -----
        _ink.Background = Brushes.Transparent;
        _ink.UseCustomCursor = true;
        _ink.Cursor = Cursors.Pen;
        _ink.Strokes.StrokesChanged += OnStrokesChanged;
        _ink.PreviewMouseLeftButtonDown += OnShapeDown;
        _ink.PreviewMouseMove += OnShapeMove;
        _ink.PreviewMouseLeftButtonUp += OnShapeUp;
        _surface = new Border { CornerRadius = new CornerRadius(12), ClipToBounds = true, Child = _ink, Margin = new Thickness(0, 10, 0, 0) };
        SetRow(_surface, 1);
        Children.Add(_surface);

        Children.Add(BuildToolbar());
        ApplyBackground();
        SelectTool(Tool.Brush);
        Load();

        // Raccourcis : Ctrl+Z / Ctrl+Y / Suppr.
        Focusable = true;
        PreviewKeyDown += (_, e) =>
        {
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Z) { Undo(); e.Handled = true; }
            else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Y) { Redo(); e.Handled = true; }
            else if (e.Key == Key.Delete) { DeleteSelection(); e.Handled = true; }
        };
        _ink.MouseEnter += (_, _) => Focus();
    }

    // =====================================================================
    //  Barre d'outils
    // =====================================================================

    private UIElement BuildToolbar()
    {
        var bar = new WrapPanel();

        void Group(params UIElement[] items)
        {
            var g = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 6) };
            foreach (var i in items) g.Children.Add(i);
            bar.Children.Add(g);
        }

        Group(ToolButton(Tool.Brush, "", "Pinceau (trait lissé)"),
              ToolButton(Tool.Marker, "", "Feutre (trait régulier)"),
              ToolButton(Tool.Highlighter, "", "Surligneur (transparent)"),
              ToolButton(Tool.Eraser, "", "Gomme"),
              ToolButton(Tool.StrokeEraser, "", "Gomme à traits (efface un trait entier)"),
              ToolButton(Tool.Select, "", "Sélection (déplacer, agrandir, Suppr pour effacer)"),
              ToolButton(Tool.Picker, "", "Pipette (prendre une couleur du dessin)"));

        // Icônes des formes dessinées en vectoriel (identiques à ce que l'outil trace).
        Group(ShapeButton(Tool.Line, "M3,15 L15,3", "Ligne (Maj = droite parfaite)"),
              ShapeButton(Tool.Arrow, "M3,15 L15,3 M8,3 L15,3 L15,10", "Flèche"),
              ShapeButton(Tool.Rect, "M2.5,4 H15.5 V14 H2.5 Z", "Rectangle (Maj = carré)"),
              ShapeButton(Tool.Ellipse, "M2.5,9 A6.5,5.5 0 1 1 15.5,9 A6.5,5.5 0 1 1 2.5,9 Z", "Ellipse (Maj = cercle)"),
              ShapeButton(Tool.Triangle, "M9,2.5 L15.5,15 L2.5,15 Z", "Triangle"),
              ShapeButton(Tool.Star, "M9,1.5 L11,6.8 L16.5,7 L12.2,10.4 L13.7,16 L9,12.8 L4.3,16 L5.8,10.4 L1.5,7 L7,6.8 Z", "Étoile"),
              ShapeButton(Tool.Heart, "M9,15.5 C3,11.5 1,8 2.5,5 C4,2.5 7.5,2.8 9,5.6 C10.5,2.8 14,2.5 15.5,5 C17,8 15,11.5 9,15.5 Z", "Cœur"));

        // Couleur actuelle (ouvre le sélecteur complet) + couleurs rapides.
        _colorButton.Width = 34;
        _colorButton.Height = 34;
        _colorButton.CornerRadius = new CornerRadius(17);
        _colorButton.BorderBrush = Brushes.White;
        _colorButton.BorderThickness = new Thickness(2);
        _colorButton.Cursor = Cursors.Hand;
        _colorButton.ToolTip = "Toutes les couleurs";
        _colorButton.MouseLeftButtonUp += (_, _) => ColorPicker.Open(_colorButton, _color, SetColor);
        var quick = new WrapPanel { Width = 168, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        foreach (var hex in new[] { "#FFFFFF", "#111827", "#EF4444", "#F97316", "#FACC15", "#22C55E", "#14B8A6", "#3B82F6", "#8B5CF6", "#EC4899", "#A16207", "#94A3B8" })
            quick.Children.Add(QuickColor((Color)ColorConverter.ConvertFromString(hex)));
        Group(_colorButton, quick);

        // Taille + opacité.
        var size = Slider(1, 60, _size, v => { _size = v; ApplyAttributes(); });
        var opacity = Slider(10, 100, 100, v => { _opacity = v / 100; ApplyAttributes(); });
        Group(Label("Taille"), size, Label("Opacité"), opacity);

        var fill = new CheckBox { Content = "Remplir les formes", Style = (Style)Application.Current.FindResource("SmallSwitch"), VerticalAlignment = VerticalAlignment.Center };
        fill.Click += (_, _) => _fill = fill.IsChecked == true;
        var background = new ComboBox { Width = 120, ItemsSource = new[] { "Sombre", "Blanc", "Quadrillage", "Points", "Papier" }, SelectedIndex = 0, VerticalAlignment = VerticalAlignment.Center };
        background.SelectionChanged += (_, _) => { _background = (string)background.SelectedItem; ApplyBackground(); };
        Group(fill, Label("Fond"), background);

        Group(ActionButton("", "Annuler (Ctrl+Z)", Undo),
              ActionButton("", "Rétablir (Ctrl+Y)", Redo),
              ActionButton("", "Tout effacer", ClearAll),
              ActionButton("", "Copier l'image", CopyImage),
              ActionButton("", "Enregistrer en image (PNG)", SaveImage));

        UpdateColorButton();
        return bar;
    }

    private ToggleButtonLike ToolButton(Tool tool, string glyph, string tip)
    {
        var b = new ToggleButtonLike
        {
            Width = 36, Height = 34, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 4, 0), Cursor = Cursors.Hand, ToolTip = tip,
            Child = new TextBlock { Text = glyph, FontFamily = (FontFamily)Application.Current.FindResource("IconFont"), FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        b.MouseLeftButtonUp += (_, _) => SelectTool(tool);
        _toolButtons[tool] = b;
        return b;
    }

    private ToggleButtonLike ShapeButton(Tool tool, string data, string tip)
    {
        var icon = new Path
        {
            Data = Geometry.Parse(data), Width = 18, Height = 18, Stroke = (Brush)Application.Current.FindResource("TextBrush"),
            StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        var b = new ToggleButtonLike { Width = 36, Height = 34, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 4, 0), Cursor = Cursors.Hand, ToolTip = tip, Child = icon };
        b.MouseLeftButtonUp += (_, _) => SelectTool(tool);
        _toolButtons[tool] = b;
        return b;
    }

    private static Button ActionButton(string glyph, string tip, Action action)
    {
        var b = new Button { Style = (Style)Application.Current.FindResource("IconButton"), Width = 36, Height = 34, Content = glyph, ToolTip = tip };
        b.Click += (_, _) => action();
        return b;
    }

    private Border QuickColor(Color c)
    {
        var b = new Border
        {
            Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 4, 4), Cursor = Cursors.Hand,
            Background = new SolidColorBrush(c), BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), BorderThickness = new Thickness(1)
        };
        b.MouseLeftButtonUp += (_, _) => SetColor(c);
        return b;
    }

    private static TextBlock Label(string text) => new() { Text = text, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 6, 0), FontSize = 12 };

    private static Slider Slider(double min, double max, double value, Action<double> changed)
    {
        var s = new Slider { Minimum = min, Maximum = max, Value = value, Width = 110, VerticalAlignment = VerticalAlignment.Center };
        s.ValueChanged += (_, e) => changed(e.NewValue);
        return s;
    }

    // =====================================================================
    //  Outils
    // =====================================================================

    private void SelectTool(Tool tool)
    {
        _tool = tool;
        foreach (var (t, b) in _toolButtons) b.Selected = t == tool;
        _ink.EditingMode = tool switch
        {
            Tool.Brush or Tool.Marker or Tool.Highlighter => InkCanvasEditingMode.Ink,
            Tool.Eraser => InkCanvasEditingMode.EraseByPoint,
            Tool.StrokeEraser => InkCanvasEditingMode.EraseByStroke,
            Tool.Select => InkCanvasEditingMode.Select,
            _ => InkCanvasEditingMode.None
        };
        _ink.Cursor = tool is Tool.Picker or Tool.Line or Tool.Arrow or Tool.Rect or Tool.Ellipse or Tool.Triangle or Tool.Star or Tool.Heart
            ? Cursors.Cross : Cursors.Pen;
        ApplyAttributes();
    }

    private void SetColor(Color c)
    {
        _color = c;
        UpdateColorButton();
        ApplyAttributes();
    }

    private void UpdateColorButton() => _colorButton.Background = new SolidColorBrush(_color);

    private void ApplyAttributes()
    {
        var color = Color.FromArgb((byte)(_opacity * 255), _color.R, _color.G, _color.B);
        var attributes = new DrawingAttributes
        {
            Color = color, Width = _size, Height = _size, FitToCurve = _tool == Tool.Brush, IgnorePressure = _tool != Tool.Brush,
            StylusTip = StylusTip.Ellipse
        };
        if (_tool == Tool.Highlighter)
        {
            attributes.IsHighlighter = true;
            attributes.StylusTip = StylusTip.Rectangle;
            attributes.Width = _size * 2.2;
            attributes.Height = _size * 3.2;
        }
        _ink.DefaultDrawingAttributes = attributes;
        _ink.EraserShape = new EllipseStylusShape(Math.Max(6, _size * 2), Math.Max(6, _size * 2));
    }

    // =====================================================================
    //  Formes rapides
    // =====================================================================

    private bool IsShapeTool => _tool is Tool.Line or Tool.Arrow or Tool.Rect or Tool.Ellipse or Tool.Triangle or Tool.Star or Tool.Heart;

    private void OnShapeDown(object sender, MouseButtonEventArgs e)
    {
        if (_tool == Tool.Picker)
        {
            PickColor(e.GetPosition(_surface));
            e.Handled = true;
            return;
        }
        if (!IsShapeTool) return;
        _shapeStart = e.GetPosition(_ink);
        _preview = new Path
        {
            Stroke = new SolidColorBrush(Color.FromArgb((byte)(_opacity * 255), _color.R, _color.G, _color.B)),
            StrokeThickness = _size, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            Fill = _fill && _tool is not (Tool.Line or Tool.Arrow) ? new SolidColorBrush(Color.FromArgb((byte)(_opacity * 255), _color.R, _color.G, _color.B)) : null
        };
        _ink.Children.Add(_preview);
        _ink.CaptureMouse();
        e.Handled = true;
    }

    private void OnShapeMove(object sender, MouseEventArgs e)
    {
        if (_preview == null) return;
        var end = e.GetPosition(_ink);
        bool square = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        _preview.Data = ShapeGeometry(_tool, _shapeStart, end, square);
    }

    private void OnShapeUp(object sender, MouseButtonEventArgs e)
    {
        if (_preview == null) return;
        _ink.ReleaseMouseCapture();
        var end = e.GetPosition(_ink);
        if ((end - _shapeStart).Length < 3) _ink.Children.Remove(_preview);
        else Record(new ElementsAction(_ink, new UIElement[] { _preview }, Array.Empty<UIElement>()));
        _preview = null;
        e.Handled = true;
    }

    private static Geometry ShapeGeometry(Tool tool, Point a, Point b, bool square)
    {
        if (square && tool is not (Tool.Line or Tool.Arrow))
        {
            double side = Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));
            b = new Point(a.X + Math.Sign(b.X - a.X) * side, a.Y + Math.Sign(b.Y - a.Y) * side);
        }
        if (square && tool is Tool.Line or Tool.Arrow)
        {
            // Maj : ligne horizontale, verticale ou à 45°.
            var d = b - a;
            double angle = Math.Round(Math.Atan2(d.Y, d.X) / (Math.PI / 4)) * (Math.PI / 4);
            b = a + new Vector(Math.Cos(angle), Math.Sin(angle)) * d.Length;
        }
        var r = new Rect(a, b);
        double cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
        switch (tool)
        {
            case Tool.Line: return new LineGeometry(a, b);
            case Tool.Arrow:
            {
                var d = b - a;
                if (d.Length < 1) return new LineGeometry(a, b);
                d.Normalize();
                var n = new Vector(-d.Y, d.X);
                double head = 18;
                var g = new GeometryGroup();
                g.Children.Add(new LineGeometry(a, b));
                g.Children.Add(new LineGeometry(b, b - d * head + n * head * 0.55));
                g.Children.Add(new LineGeometry(b, b - d * head - n * head * 0.55));
                return g;
            }
            case Tool.Rect: return new RectangleGeometry(r, 4, 4);
            case Tool.Ellipse: return new EllipseGeometry(r);
            case Tool.Triangle:
                return Poly(new Point(cx, r.Top), new Point(r.Right, r.Bottom), new Point(r.Left, r.Bottom));
            case Tool.Star:
            {
                var pts = new Point[10];
                for (int i = 0; i < 10; i++)
                {
                    double ang = (-90 + i * 36) * Math.PI / 180, k = i % 2 == 0 ? 1 : 0.42;
                    pts[i] = new Point(cx + Math.Cos(ang) * r.Width / 2 * k, cy + Math.Sin(ang) * r.Height / 2 * k);
                }
                return Poly(pts);
            }
            case Tool.Heart:
            {
                double w = r.Width, h = r.Height, x = r.X, y = r.Y;
                // Deux moitiés du cœur, chacune formatée avec des points (pas des virgules françaises).
                string left = FormattableString.Invariant(
                    $"M{x + w / 2},{y + h} C{x - w * 0.1},{y + h * 0.55} {x + w * 0.05},{y - h * 0.1} {x + w / 2},{y + h * 0.28} ");
                string right = FormattableString.Invariant(
                    $"C{x + w * 0.95},{y - h * 0.1} {x + w * 1.1},{y + h * 0.55} {x + w / 2},{y + h} Z");
                return Geometry.Parse(left + right);
            }
        }
        return Geometry.Empty;
    }

    private static Geometry Poly(params Point[] points)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(points[0], true, true);
            foreach (var p in points.Skip(1)) ctx.LineTo(p, true, true);
        }
        return g;
    }

    // =====================================================================
    //  Pipette, annuler, effacer
    // =====================================================================

    private void PickColor(Point at)
    {
        var bitmap = Render();
        if (bitmap == null) return;
        int x = (int)Math.Clamp(at.X * bitmap.PixelWidth / _surface.ActualWidth, 0, bitmap.PixelWidth - 1);
        int y = (int)Math.Clamp(at.Y * bitmap.PixelHeight / _surface.ActualHeight, 0, bitmap.PixelHeight - 1);
        var pixel = new byte[4];
        bitmap.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
        SetColor(Color.FromRgb(pixel[2], pixel[1], pixel[0]));
        SelectTool(Tool.Brush);
    }

    private void OnStrokesChanged(object? sender, StrokeCollectionChangedEventArgs e)
    {
        if (_replaying) return;
        Record(new StrokesAction(_ink, new StrokeCollection(e.Added), new StrokeCollection(e.Removed)));
    }

    private void Record(IAction action)
    {
        _undo.Push(action);
        _redo.Clear();
    }

    private void Undo()
    {
        if (_undo.Count == 0) return;
        var a = _undo.Pop();
        _replaying = true;
        a.Undo();
        _replaying = false;
        _redo.Push(a);
    }

    private void Redo()
    {
        if (_redo.Count == 0) return;
        var a = _redo.Pop();
        _replaying = true;
        a.Redo();
        _replaying = false;
        _undo.Push(a);
    }

    private void DeleteSelection()
    {
        var strokes = _ink.GetSelectedStrokes();
        var elements = _ink.GetSelectedElements().ToArray();
        if (strokes.Count == 0 && elements.Length == 0) return;
        _replaying = true;
        _ink.Strokes.Remove(strokes);
        foreach (var el in elements) _ink.Children.Remove(el);
        _replaying = false;
        Record(new ManyAction(new IAction[] { new StrokesAction(_ink, new StrokeCollection(), strokes), new ElementsAction(_ink, Array.Empty<UIElement>(), elements) }));
    }

    private void ClearAll()
    {
        if (_ink.Strokes.Count == 0 && _ink.Children.Count == 0) return;
        var strokes = new StrokeCollection(_ink.Strokes);
        var elements = _ink.Children.Cast<UIElement>().ToArray();
        _replaying = true;
        _ink.Strokes.Clear();
        _ink.Children.Clear();
        _replaying = false;
        Record(new ManyAction(new IAction[] { new StrokesAction(_ink, new StrokeCollection(), strokes), new ElementsAction(_ink, Array.Empty<UIElement>(), elements) }));
    }

    // =====================================================================
    //  Fond
    // =====================================================================

    private void ApplyBackground()
    {
        Brush brush;
        switch (_background)
        {
            case "Blanc": brush = Brushes.White; break;
            case "Papier": brush = new SolidColorBrush(Color.FromRgb(0xF7, 0xF1, 0xE3)); break;
            case "Quadrillage":
            case "Points":
            {
                bool dots = _background == "Points";
                var tile = new DrawingGroup();
                using (var dc = tile.Open())
                {
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1F)), null, new Rect(0, 0, 24, 24));
                    var line = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255));
                    if (dots) dc.DrawEllipse(line, null, new Point(12, 12), 1.3, 1.3);
                    else
                    {
                        dc.DrawRectangle(line, null, new Rect(0, 0, 24, 1));
                        dc.DrawRectangle(line, null, new Rect(0, 0, 1, 24));
                    }
                }
                brush = new DrawingBrush(tile) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 24, 24), ViewportUnits = BrushMappingMode.Absolute };
                break;
            }
            default: brush = new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1F)); break;
        }
        _surface.Background = brush;
    }

    // =====================================================================
    //  Image : copier / enregistrer
    // =====================================================================

    private RenderTargetBitmap? Render()
    {
        if (_surface.ActualWidth < 1) return null;
        double dpi = VisualTreeHelper.GetDpi(_surface).PixelsPerDip;
        var bmp = new RenderTargetBitmap((int)(_surface.ActualWidth * dpi), (int)(_surface.ActualHeight * dpi), 96 * dpi, 96 * dpi, PixelFormats.Pbgra32);
        bmp.Render(_surface);
        return bmp;
    }

    private void CopyImage()
    {
        if (Render() is { } bmp)
        {
            Clipboard.SetImage(bmp);
            ToastWindow.Notify("Dessin copié : colle-le où tu veux (Ctrl+V)");
        }
    }

    private void SaveImage()
    {
        if (Render() is not { } bmp) return;
        string folder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "BlopbLauncher");
        Directory.CreateDirectory(folder);
        string file = System.IO.Path.Combine(folder, $"Dessin {DateTime.Now:yyyy-MM-dd HH-mm-ss}.png");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using (var stream = File.Create(file)) encoder.Save(stream);
        ToastWindow.Notify("Image enregistrée dans Images › BlopbLauncher");
        try { System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{file}\""); } catch { }
    }

    // =====================================================================
    //  Sauvegarde automatique
    // =====================================================================

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(SaveFolder);
            using (var stream = File.Create(InkFile)) _ink.Strokes.Save(stream);
            var holder = new Canvas();
            foreach (var path in _ink.Children.OfType<Path>())
                holder.Children.Add((UIElement)XamlReader.Parse(XamlWriter.Save(path)));
            File.WriteAllText(ShapesFile, XamlWriter.Save(holder));
        }
        catch
        {
            // pas grave : le dessin ne sera juste pas retrouvé
        }
    }

    private void Load()
    {
        try
        {
            _replaying = true;
            if (File.Exists(InkFile))
                using (var stream = File.OpenRead(InkFile)) _ink.Strokes.Add(new StrokeCollection(stream));
            if (File.Exists(ShapesFile) && XamlReader.Parse(File.ReadAllText(ShapesFile)) is Canvas holder)
            {
                var shapes = holder.Children.Cast<UIElement>().ToList();
                holder.Children.Clear();
                foreach (var s in shapes) _ink.Children.Add(s);
            }
        }
        catch { }
        finally
        {
            _replaying = false;
        }
    }
}
