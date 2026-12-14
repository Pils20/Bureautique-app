using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace BureautiqueApp;

/// <summary>Page Bonus : onglets Fidget cube / Hand spinner 3D / Dessin.</summary>
public partial class MainWindow
{
    private sealed record BonusTab(string Key, string Name, string Subtitle)
    {
        public override string ToString() => Name;
    }

    private static readonly BonusTab[] BonusTabsList =
    {
        new("cube", "Fidget cube", "Glisse autour des boutons pour le faire tourner, lance-le fort : il tourne jusqu'à s'arrêter tout seul."),
        new("spinner", "Hand spinner", "En 3D. Attrape-le et lance-le (ou molette de la souris), clique dessus pour le freiner. Chaque pièce se règle à droite : curseur ou valeur tapée à la main."),
        new("drawing", "Dessin", "Pinceau, feutre, surligneur, formes rapides (Maj = forme parfaite), toutes les couleurs. Ctrl+Z / Ctrl+Y, Suppr pour effacer la sélection. Ton dessin est gardé."),
    };

    private HandSpinnerView? _spinner;
    private DrawingBoard? _drawing;
    private string _spinnerPiece = "body";
    private StackPanel? _spinnerRows;
    private TextBlock? _rpmText;

    private void InitBonusTabs()
    {
        BonusTabs.ItemsSource = BonusTabsList;
        BonusTabs.SelectedItem = BonusTabsList.FirstOrDefault(t => t.Key == _app.Config.BonusTab) ?? BonusTabsList[0];
    }

    private void BonusTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (BonusTabs.SelectedItem is not BonusTab tab) return;
        _app.Config.BonusTab = tab.Key;
        _app.SaveSoon();
        BonusSubtitle.Text = tab.Subtitle;
        CubePanel.Visibility = tab.Key == "cube" ? Visibility.Visible : Visibility.Collapsed;
        SpinnerPanel.Visibility = tab.Key == "spinner" ? Visibility.Visible : Visibility.Collapsed;
        DrawingPanel.Visibility = tab.Key == "drawing" ? Visibility.Visible : Visibility.Collapsed;

        // Chaque jouet n'est construit que la première fois qu'on l'ouvre.
        if (tab.Key == "spinner" && _spinner == null) BuildSpinnerPanel();
        if (tab.Key == "drawing" && _drawing == null)
        {
            _drawing = new DrawingBoard();
            DrawingPanel.Child = new Border { Style = (Style)FindResource("Card"), Padding = new Thickness(14), Child = _drawing };
        }
    }

    /// <summary>Appelé à la fermeture de la fenêtre : on garde le dessin.</summary>
    private void SaveBonus() => _drawing?.Save();

    // =====================================================================
    //  Hand spinner
    // =====================================================================

    private void BuildSpinnerPanel()
    {
        // Réglages d'une ancienne version (spinner 2D) : on repart du spinner noir par défaut.
        if (!_app.Config.SpinnerValues.TryGetValue("version", out var version) || version != SpinnerModel.Version)
        {
            _app.Config.SpinnerValues.Clear();
            _app.Config.SpinnerValues["version"] = SpinnerModel.Version;
        }
        _spinner = new HandSpinnerView();
        _spinner.Apply(_app.Config.SpinnerValues);
        _rpmText = new TextBlock
        {
            FontFamily = (FontFamily)FindResource("TitleFont"), FontSize = 22, FontWeight = FontWeights.SemiBold, Margin = new Thickness(16, 0, 0, 12),
            VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left, Text = "0 tr/min", IsHitTestVisible = false
        };
        _spinner.SpeedChanged += () => _rpmText.Text = $"{_spinner.Rpm:0} tr/min";
        var stop = new Button { Content = "Stop", HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 12, 12) };
        stop.Click += (_, _) => _spinner.Stop();

        var stage = new Grid();
        stage.Children.Add(_spinner);
        stage.Children.Add(_rpmText);
        stage.Children.Add(stop);
        var left = new Border
        {
            Style = (Style)FindResource("Card"), Padding = new Thickness(0), ClipToBounds = true, Child = stage,
            Background = new RadialGradientBrush(Color.FromArgb(0x26, 255, 255, 255), Color.FromArgb(0x05, 255, 255, 255))
        };

        // ----- Réglages -----
        var pieces = new ListBox { Style = (Style)FindResource("ChipList"), ItemsSource = SpinnerModel.Pieces.Select(p => p.Name).ToList(), SelectedIndex = 0 };
        _spinnerRows = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        pieces.SelectionChanged += (_, _) =>
        {
            _spinnerPiece = SpinnerModel.Pieces[Math.Max(0, pieces.SelectedIndex)].Key;
            BuildSpinnerRows();
        };

        var random = new Button { Content = "Aléatoire", Margin = new Thickness(0, 0, 8, 0) };
        random.Click += (_, _) =>
        {
            SpinnerModel.Randomize(_app.Config.SpinnerValues, new Random());
            SpinnerChanged();
            BuildSpinnerRows();
        };
        var resetPiece = new Button { Content = "Réinitialiser la pièce", Margin = new Thickness(0, 0, 8, 0) };
        resetPiece.Click += (_, _) =>
        {
            foreach (var p in SpinnerModel.All.Where(p => p.Piece == _spinnerPiece)) _app.Config.SpinnerValues.Remove(p.Id);
            SpinnerChanged();
            BuildSpinnerRows();
        };
        var resetAll = new Button { Content = "Tout réinitialiser" };
        resetAll.Click += (_, _) =>
        {
            _app.Config.SpinnerValues.Clear();
            _app.Config.SpinnerValues["version"] = SpinnerModel.Version;
            SpinnerChanged();
            BuildSpinnerRows();
        };
        var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        buttons.Children.Add(random);
        buttons.Children.Add(resetPiece);
        buttons.Children.Add(resetAll);

        var settings = new StackPanel();
        settings.Children.Add(pieces);
        settings.Children.Add(_spinnerRows);
        settings.Children.Add(buttons);
        var right = new Border
        {
            Style = (Style)FindResource("Card"), Width = 380, Margin = new Thickness(12, 0, 0, 0), Padding = new Thickness(14),
            Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = settings }
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(left);
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        SpinnerPanel.Child = grid;
        BuildSpinnerRows();
    }

    private void SpinnerChanged()
    {
        _spinner?.Apply(_app.Config.SpinnerValues);
        _app.SaveSoon();
    }

    private void SetSpinnerValue(string id, string value)
    {
        _app.Config.SpinnerValues[id] = value;
        SpinnerChanged();
    }

    /// <summary>Les 10 réglages de la pièce choisie (curseur + valeur modifiable à la main).</summary>
    private void BuildSpinnerRows()
    {
        if (_spinnerRows == null) return;
        _spinnerRows.Children.Clear();
        var values = _app.Config.SpinnerValues;
        foreach (var param in SpinnerModel.All.Where(p => p.Piece == _spinnerPiece))
        {
            var row = new Grid { Margin = new Thickness(0, 4, 0, 6), MinHeight = 32 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(new TextBlock { Text = param.Label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, FontSize = 12.5 });
            FrameworkElement editor = param.Kind switch
            {
                SpinnerParamKind.Number => NumberEditor(param, values),
                SpinnerParamKind.Color => ColorEditor(param, values),
                SpinnerParamKind.Choice => ChoiceEditor(param, values),
                _ => ToggleEditor(param, values)
            };
            Grid.SetColumn(editor, 1);
            row.Children.Add(editor);
            _spinnerRows.Children.Add(row);
        }
    }

    private FrameworkElement NumberEditor(SpinnerParam param, Dictionary<string, string> values)
    {
        double value = SpinnerModel.Num(values, param.Id);
        bool integer = param.Max - param.Min >= 10 || param.Key is "arms" or "balls";
        var slider = new Slider { Minimum = param.Min, Maximum = param.Max, Value = value, VerticalAlignment = VerticalAlignment.Center,
                                  IsSnapToTickEnabled = integer, TickFrequency = 1 };
        var box = new TextBox { Width = 58, Height = 28, Margin = new Thickness(8, 0, 0, 0), Text = Format(value), VerticalContentAlignment = VerticalAlignment.Center,
                                ToolTip = $"Tape une valeur entre {Format(param.Min)} et {Format(param.Max)} puis Entrée" };
        var unit = new TextBlock { Text = param.Unit, Width = 44, Margin = new Thickness(6, 0, 0, 0), FontSize = 11, VerticalAlignment = VerticalAlignment.Center,
                                   Foreground = (Brush)FindResource("SubtleTextBrush") };
        bool syncing = false;
        slider.ValueChanged += (_, e) =>
        {
            if (syncing) return;
            syncing = true;
            box.Text = Format(e.NewValue);
            syncing = false;
            SetSpinnerValue(param.Id, e.NewValue.ToString(CultureInfo.InvariantCulture));
        };
        void Commit()
        {
            if (!double.TryParse(box.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var typed)) { box.Text = Format(slider.Value); return; }
            typed = Math.Clamp(typed, param.Min, param.Max);
            syncing = true;
            slider.Value = typed;
            box.Text = Format(typed);
            syncing = false;
            SetSpinnerValue(param.Id, typed.ToString(CultureInfo.InvariantCulture));
        }
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Commit(); };
        box.LostFocus += (_, _) => Commit();

        var panel = new DockPanel();
        DockPanel.SetDock(unit, Dock.Right);
        DockPanel.SetDock(box, Dock.Right);
        panel.Children.Add(unit);
        panel.Children.Add(box);
        panel.Children.Add(slider);
        return panel;
    }

    private static string Format(double v) => Math.Abs(v - Math.Round(v)) < 0.001 ? $"{v:0}" : v.ToString("0.#", CultureInfo.GetCultureInfo("fr-FR"));

    private FrameworkElement ColorEditor(SpinnerParam param, Dictionary<string, string> values)
    {
        ColorPicker.TryParse(SpinnerModel.Raw(values, param.Id), out var color);
        var swatch = new Border { Width = 40, Height = 26, CornerRadius = new CornerRadius(6), Background = new SolidColorBrush(color), Cursor = Cursors.Hand,
                                  BorderBrush = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), BorderThickness = new Thickness(1), ToolTip = "Choisir la couleur" };
        var box = new TextBox { Width = 90, Height = 28, Margin = new Thickness(8, 0, 0, 0), Text = ColorPicker.ToHex(color), FontFamily = new FontFamily("Consolas"),
                                VerticalContentAlignment = VerticalAlignment.Center, ToolTip = "Code couleur, ex : #E11D48" };
        void Set(Color c, bool fromBox)
        {
            swatch.Background = new SolidColorBrush(c);
            if (!fromBox) box.Text = ColorPicker.ToHex(c);
            SetSpinnerValue(param.Id, ColorPicker.ToHex(c));
        }
        swatch.MouseLeftButtonUp += (_, _) =>
        {
            ColorPicker.TryParse(SpinnerModel.Raw(_app.Config.SpinnerValues, param.Id), out var current);
            ColorPicker.Open(swatch, current, c => Set(c, false));
        };
        box.TextChanged += (_, _) => { if (box.IsKeyboardFocused && ColorPicker.TryParse(box.Text, out var c)) Set(c, true); };
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(swatch);
        panel.Children.Add(box);
        return panel;
    }

    private FrameworkElement ChoiceEditor(SpinnerParam param, Dictionary<string, string> values)
    {
        var combo = new ComboBox { ItemsSource = param.Choices, SelectedItem = SpinnerModel.Raw(values, param.Id), Height = 30 };
        combo.SelectionChanged += (_, _) => { if (combo.SelectedItem is string s) SetSpinnerValue(param.Id, s); };
        return combo;
    }

    private FrameworkElement ToggleEditor(SpinnerParam param, Dictionary<string, string> values)
    {
        var check = new CheckBox { Style = (Style)FindResource("SmallSwitch"), IsChecked = SpinnerModel.On(values, param.Id), VerticalAlignment = VerticalAlignment.Center };
        check.Click += (_, _) => SetSpinnerValue(param.Id, check.IsChecked == true ? "1" : "0");
        return check;
    }
}
