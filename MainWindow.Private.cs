using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace BureautiqueApp;

/// <summary>
/// Page « Private Client » : un faux menu de triche pour rire (voir PrivateClient).
/// Verrou par mot de passe, onglets en haut (Aim, ESP, World, Misc, Config),
/// tous les réglages modifiables et enregistrés, aperçu ESP sur un mannequin inventé.
/// </summary>
public partial class MainWindow
{
    private string _privateTab = "aim";
    private PrivatePreview? _privatePreview;

    private void InitPrivateClient()
    {
        PrivateClient.Values = _app.Config.PrivateClient;   // même dictionnaire : chaque réglage est enregistré
        PrivateTabs.Children.Clear();
        foreach (var tab in PrivateClient.Tabs)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(new TextBlock
            {
                Text = tab.Icon, FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0),
            });
            content.Children.Add(new TextBlock { Text = tab.Title, VerticalAlignment = VerticalAlignment.Center });
            var button = new RadioButton
            {
                Style = (Style)FindResource("TabPill"), Content = content, GroupName = "PrivateTabs",
                IsChecked = tab.Key == _privateTab,
            };
            button.Checked += (_, _) => { _privateTab = tab.Key; BuildPrivateTab(); };
            PrivateTabs.Children.Add(button);
        }
    }

    private void ShowPrivateState()
    {
        bool open = PrivateClient.Unlocked;
        PrivateLock.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
        PrivateMenu.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (open)
        {
            if (PrivateContent.Children.Count == 0) BuildPrivateTab();
        }
        else
        {
            PrivatePassword.Clear();
            PrivateError.Visibility = Visibility.Collapsed;
            Dispatcher.BeginInvoke(new Action(() => PrivatePassword.Focus()), System.Windows.Threading.DispatcherPriority.Input);
        }
    }

    private void PrivatePassword_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) PrivateUnlock_Click(sender, e);
    }

    private void PrivateUnlock_Click(object sender, RoutedEventArgs e)
    {
        if (PrivateClient.CheckPassword(PrivatePassword.Password))
        {
            PrivateClient.Unlocked = true;
            ShowPrivateState();
            return;
        }
        // Mauvais mot de passe : la carte tremble.
        PrivateError.Visibility = Visibility.Visible;
        PrivatePassword.SelectAll();
        var shake = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(0.4) };
        foreach (var (t, x) in new[] { (0.0, 0.0), (0.05, -12.0), (0.12, 10.0), (0.19, -8.0), (0.26, 6.0), (0.33, -3.0), (0.4, 0.0) })
            shake.KeyFrames.Add(new LinearDoubleKeyFrame(x, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(t))));
        PrivateShake.BeginAnimation(TranslateTransform.XProperty, shake);
    }

    private void PrivateLock_Click(object sender, RoutedEventArgs e)
    {
        PrivateClient.Unlocked = false;
        PrivateContent.Children.Clear();
        _privatePreview = null;
        ShowPrivateState();
    }

    // =====================================================================
    //  Construction d'un onglet
    // =====================================================================

    private void BuildPrivateTab()
    {
        var tab = PrivateClient.Tabs.First(t => t.Key == _privateTab);
        PrivateContent.Children.Clear();
        PrivateContent.ColumnDefinitions.Clear();
        _privatePreview = null;

        PrivateContent.ColumnDefinitions.Add(new ColumnDefinition());
        PrivateContent.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        PrivateContent.ColumnDefinitions.Add(new ColumnDefinition());
        if (tab.Preview)
        {
            PrivateContent.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            PrivateContent.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
        }

        var left = new StackPanel();
        var right = new StackPanel();
        Grid.SetColumn(right, 2);
        foreach (var group in tab.Groups) (group.Right ? right : left).Children.Add(BuildGroup(group));
        PrivateContent.Children.Add(left);
        PrivateContent.Children.Add(right);
        if (tab.Preview)
        {
            var preview = BuildPreviewCard();
            Grid.SetColumn(preview, 4);
            PrivateContent.Children.Add(preview);
        }

        // Petite apparition.
        PrivateContent.Opacity = 0;
        PrivateContent.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.25)));
    }

    private Border BuildGroup(PcGroup group)
    {
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = group.Title, FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new Thickness(0, 0, 0, 10) });
        var line = new Border { Height = 1, Background = (Brush)FindResource("CardBorderBrush"), Margin = new Thickness(0, 0, 0, 6) };
        stack.Children.Add(line);
        foreach (var item in group.Items) stack.Children.Add(BuildItem(item));
        return new Border { Style = (Style)FindResource("Card"), Padding = new Thickness(16, 14, 16, 10), Margin = new Thickness(0, 0, 0, 14), Child = stack };
    }

    private FrameworkElement BuildItem(PcItem item)
    {
        var row = new Grid { Margin = new Thickness(0, 5, 0, 5), MinHeight = 30 };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var label = new TextBlock { Text = item.Label, VerticalAlignment = VerticalAlignment.Center, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis };
        row.Children.Add(label);

        switch (item.Kind)
        {
            case PcKind.Toggle:
            {
                var colors = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                if (item.ColorKey != null) colors.Children.Add(ColorDot(item.ColorKey, item.ColorKey2 != null ? "Visible" : "Couleur"));
                if (item.ColorKey2 != null) colors.Children.Add(ColorDot(item.ColorKey2, "Derrière un mur"));
                Grid.SetColumn(colors, 1);
                row.Children.Add(colors);

                var toggle = new CheckBox { Style = (Style)FindResource("Switch"), IsChecked = PrivateClient.On(item.Key), VerticalAlignment = VerticalAlignment.Center };
                toggle.Click += (_, _) => Save(item.Key, toggle.IsChecked == true ? "1" : "0");
                Grid.SetColumn(toggle, 2);
                row.Children.Add(toggle);
                return row;
            }

            case PcKind.Slider:
            {
                var value = new TextBlock
                {
                    VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold, FontSize = 12,
                    MinWidth = 56, TextAlignment = TextAlignment.Right,
                };
                var box = new Border
                {
                    CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3, 8, 3), Background = (Brush)FindResource("ControlBrush"),
                    BorderBrush = (Brush)FindResource("ControlBorderBrush"), BorderThickness = new Thickness(1), Child = value,
                };
                Grid.SetColumn(box, 2);
                row.Children.Add(box);

                var slider = new Slider
                {
                    Minimum = item.Min, Maximum = item.Max, Value = PrivateClient.Num(item.Key),
                    IsSnapToTickEnabled = true, TickFrequency = item.Max - item.Min > 20 ? 1 : 0.5, Margin = new Thickness(0, 6, 0, 0),
                };
                void Show() => value.Text = slider.Value.ToString(slider.TickFrequency < 1 ? "0.0" : "0", CultureInfo.CurrentCulture) + item.Unit;
                Show();
                slider.ValueChanged += (_, _) =>
                {
                    Show();
                    Save(item.Key, slider.Value.ToString(CultureInfo.InvariantCulture));
                };
                var stack = new StackPanel { Margin = new Thickness(0, 4, 0, 6) };
                stack.Children.Add(row);
                stack.Children.Add(slider);
                row.Margin = new Thickness(0);
                return stack;
            }

            case PcKind.Choice:
            {
                var combo = new ComboBox { Width = 150, ItemsSource = item.Options, SelectedItem = PrivateClient.Get(item.Key), Height = 32 };
                combo.SelectionChanged += (_, _) => { if (combo.SelectedItem is string v) Save(item.Key, v); };
                Grid.SetColumn(combo, 2);
                row.Children.Add(combo);
                return row;
            }

            case PcKind.Key:
            {
                var key = new Button
                {
                    Content = PrivateClient.Get(item.Key), MinWidth = 96, Padding = new Thickness(12, 4, 12, 4), FontSize = 12,
                    ToolTip = "Clic : touche suivante · clic droit : précédente",
                };
                key.Click += (_, _) => { var k = PrivateClient.KeyName(PrivateClient.Get(item.Key), 1); key.Content = k; Save(item.Key, k); };
                key.MouseRightButtonUp += (_, _) => { var k = PrivateClient.KeyName(PrivateClient.Get(item.Key), -1); key.Content = k; Save(item.Key, k); };
                Grid.SetColumn(key, 2);
                row.Children.Add(key);
                return row;
            }

            default: // bouton
            {
                var button = new Button { Content = item.Label, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 4, 0, 4) };
                button.Click += (_, _) =>
                {
                    PrivateClient.Reset();
                    _app.ScheduleSave();
                    BuildPrivateTab();
                    ToastWindow.Notify("Private Client : réglages par défaut");
                };
                return button;
            }
        }
    }

    /// <summary>Pastille de couleur : clic = sélecteur de couleur.</summary>
    private FrameworkElement ColorDot(string key, string tip)
    {
        var color = ColorPicker.TryParse(PrivateClient.Get(key), out var c) ? c : Colors.White;
        var dot = new Border
        {
            Width = 18, Height = 18, CornerRadius = new CornerRadius(5), Margin = new Thickness(0, 0, 10, 0), Cursor = Cursors.Hand,
            Background = new SolidColorBrush(color), BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, 255, 255, 255)),
            BorderThickness = new Thickness(1), ToolTip = tip, VerticalAlignment = VerticalAlignment.Center,
        };
        dot.MouseLeftButtonUp += (_, _) =>
        {
            var current = ColorPicker.TryParse(PrivateClient.Get(key), out var cc) ? cc : Colors.White;
            ColorPicker.Open(dot, current, picked =>
            {
                dot.Background = new SolidColorBrush(picked);
                Save(key, ColorPicker.ToHex(picked));
            });
        };
        return dot;
    }

    private void Save(string key, string value)
    {
        PrivateClient.Set(key, value);
        _app.ScheduleSave();
    }

    /// <summary>Carte « Aperçu ESP » : Ennemis / Coéquipiers, Visible / Derrière un mur, mannequin animé.</summary>
    private FrameworkElement BuildPreviewCard()
    {
        _privatePreview = new PrivatePreview { Height = 440 };
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = "Aperçu ESP", FontWeight = FontWeights.SemiBold, FontSize = 14 });
        stack.Children.Add(new TextBlock
        {
            Text = "Mannequin d'entraînement", FontSize = 11, Margin = new Thickness(0, 2, 0, 10),
            Foreground = (Brush)FindResource("SubtleTextBrush"),
        });

        UniformGrid Segment(string a, string b, Action<bool> onChange)
        {
            var grid = new UniformGrid { Rows = 1, Margin = new Thickness(0, 0, 0, 8) };
            string group = "pv" + a;
            var first = new RadioButton { Style = (Style)FindResource("TabPill"), Content = a, GroupName = group, IsChecked = true, Margin = new Thickness(0, 0, 4, 0) };
            var second = new RadioButton { Style = (Style)FindResource("TabPill"), Content = b, GroupName = group, Margin = new Thickness(4, 0, 0, 0) };
            second.Checked += (_, _) => onChange(true);
            first.Checked += (_, _) => onChange(false);
            grid.Children.Add(first);
            grid.Children.Add(second);
            return grid;
        }

        stack.Children.Add(Segment("Ennemis", "Coéquipiers", v => _privatePreview!.Teammate = v));
        stack.Children.Add(Segment("Visible", "Derrière un mur", v => _privatePreview!.BehindWall = v));
        stack.Children.Add(new Border { CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = _privatePreview, Margin = new Thickness(0, 4, 0, 0) });

        return new Border { Style = (Style)FindResource("Card"), Padding = new Thickness(14), VerticalAlignment = VerticalAlignment.Top, Child = stack };
    }
}
