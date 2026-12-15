using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace BureautiqueApp;

/// <summary>
/// Petits outils communs aux pages à onglets (Optimisation, Jeux, Outils, Réseau) :
/// barre d'onglets en pastilles, contenu construit seulement à la 1re ouverture de l'onglet,
/// cartes, lignes, boutons.
/// </summary>
public partial class MainWindow
{
    private sealed record TabDef(string Title, string Icon, Func<FrameworkElement> Build);

    /// <summary>Crée les onglets. Chaque contenu n'est construit qu'à sa première ouverture, puis gardé.</summary>
    private void SetupTabs(Panel tabsHost, Decorator contentHost, IReadOnlyList<TabDef> tabs, Action<int>? onShow = null)
    {
        tabsHost.Children.Clear();
        var built = new FrameworkElement?[tabs.Count];
        string group = "tabs" + Guid.NewGuid().ToString("N");
        for (int i = 0; i < tabs.Count; i++)
        {
            int index = i;
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(new TextBlock
            {
                Text = tabs[i].Icon, FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0),
            });
            content.Children.Add(new TextBlock { Text = tabs[i].Title, VerticalAlignment = VerticalAlignment.Center });
            var pill = new RadioButton { Style = (Style)FindResource("TabPill"), Content = content, GroupName = group, Margin = new Thickness(0, 0, 8, 8) };
            pill.Checked += (_, _) =>
            {
                built[index] ??= tabs[index].Build();
                contentHost.Child = built[index];
                built[index]!.Opacity = 0;
                built[index]!.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.22)));
                onShow?.Invoke(index);
            };
            tabsHost.Children.Add(pill);
        }
        if (tabsHost.Children.Count > 0) ((RadioButton)tabsHost.Children[0]).IsChecked = true;
    }

    // ----- Briques d'interface -----

    private Border UiCard(UIElement child, string? title = null, string? subtitle = null)
    {
        var stack = new StackPanel();
        if (title != null)
            stack.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 14 });
        if (subtitle != null)
            stack.Children.Add(UiHint(subtitle, new Thickness(0, 2, 0, 10)));
        else if (title != null)
            stack.Children.Add(new Border { Height = 10 });
        stack.Children.Add(child);
        return new Border { Style = (Style)FindResource("Card"), Child = stack, Margin = new Thickness(0, 0, 0, 14) };
    }

    private TextBlock UiHint(string text, Thickness? margin = null) => new()
    {
        Text = text, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = margin ?? new Thickness(0),
        Foreground = (Brush)FindResource("SubtleTextBrush"),
    };

    private Button UiButton(string text, string? icon, RoutedEventHandler click, bool accent = false)
    {
        object content = text;
        if (icon != null)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new TextBlock { Text = icon, FontFamily = (FontFamily)FindResource("IconFont"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            row.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            content = row;
        }
        var button = new Button { Content = content, Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 8, 0) };
        if (accent) button.Style = (Style)FindResource("AccentButton");
        button.Click += click;
        return button;
    }

    /// <summary>Ligne « titre + détail à gauche, contrôle à droite ».</summary>
    private Grid UiRow(string title, string? detail, UIElement? right, string? tooltip = null)
    {
        var grid = new Grid { Margin = new Thickness(0, 6, 0, 6), ToolTip = tooltip };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        if (!string.IsNullOrEmpty(detail))
            left.Children.Add(new TextBlock
            {
                Text = detail, FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0),
                Foreground = (Brush)FindResource("SubtleTextBrush"),
            });
        grid.Children.Add(left);
        if (right != null)
        {
            Grid.SetColumn(right, 1);
            if (right is FrameworkElement fe) { fe.VerticalAlignment = VerticalAlignment.Center; fe.Margin = new Thickness(12, 0, 0, 0); }
            grid.Children.Add(right);
        }
        return grid;
    }

    private Border UiSeparator() => new() { Height = 1, Background = (Brush)FindResource("CardBorderBrush"), Margin = new Thickness(0, 2, 0, 2) };

    private CheckBox UiSwitch(bool value, Action<bool> onChange)
    {
        var box = new CheckBox { Style = (Style)FindResource("Switch"), IsChecked = value };
        box.Click += (_, _) => onChange(box.IsChecked == true);
        return box;
    }
}
