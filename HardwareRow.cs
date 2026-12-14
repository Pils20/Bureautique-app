using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace BureautiqueApp;

/// <summary>
/// Une ligne de l'accueil pour un composant : illustration encadrée, nom, anneaux de mesures,
/// et un menu « Plus de détails » qui se déplie (pour ne pas surcharger la page).
/// </summary>
internal sealed class HardwareRow
{
    public Border Root { get; }
    public TextBlock Title { get; }
    public TextBlock Detail { get; }
    /// <summary>Contenu libre dans les détails (ex : les cœurs du processeur).</summary>
    public StackPanel Extra { get; } = new();

    private readonly StackPanel _info;
    private readonly WrapPanel _rings = new();
    private readonly Dictionary<string, RingGauge> _gauges = new();
    private readonly Dictionary<string, TextBlock> _ringLabels = new();
    private readonly WrapPanel _facts = new();
    private readonly Dictionary<string, TextBlock> _factValues = new();
    private readonly Border _details;

    private static Brush Subtle => (Brush)Application.Current.FindResource("SubtleTextBrush");

    public HardwareRow(string kind, string title, bool expandable = true)
    {
        // Cadre avec l'illustration.
        var frame = new Border
        {
            Width = 230, Height = 136, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1),
            Background = (Brush)Application.Current.FindResource("HardwareFrameBrush"),
            BorderBrush = (Brush)Application.Current.FindResource("CardBorderBrush"),
            VerticalAlignment = VerticalAlignment.Top,
            Child = new HardwareArt { Kind = kind, Margin = new Thickness(10) }
        };

        Title = new TextBlock
        {
            Text = title, FontSize = 18, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis,
            FontFamily = (FontFamily)Application.Current.FindResource("TitleFont")
        };
        Detail = new TextBlock { FontSize = 12, Foreground = Subtle, Margin = new Thickness(0, 2, 0, 10), TextTrimming = TextTrimming.CharacterEllipsis };

        _info = new StackPanel { Margin = new Thickness(20, 0, 0, 0) };
        _info.Children.Add(Title);
        _info.Children.Add(Detail);
        _info.Children.Add(_rings);

        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition());
        top.Children.Add(frame);
        Grid.SetColumn(_info, 1);
        top.Children.Add(_info);

        var content = new StackPanel();
        content.Children.Add(top);

        // Détails repliables.
        var detailsContent = new StackPanel();
        detailsContent.Children.Add(_facts);
        detailsContent.Children.Add(Extra);
        _details = new Border
        {
            Visibility = Visibility.Collapsed, Margin = new Thickness(0, 14, 0, 0), Padding = new Thickness(14, 12, 14, 12),
            CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Color.FromArgb(0x18, 0, 0, 0)),
            Child = detailsContent
        };

        if (expandable)
        {
            var chevron = new TextBlock
            {
                Text = "", FontFamily = (FontFamily)Application.Current.FindResource("IconFont"), FontSize = 10,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
                RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new RotateTransform()
            };
            var label = new TextBlock { Text = "Plus de détails" };
            var header = new StackPanel { Orientation = Orientation.Horizontal };
            header.Children.Add(label);
            header.Children.Add(chevron);
            var toggle = new Button { Content = header, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 12, 0, 0), Padding = new Thickness(14, 6, 14, 6) };
            toggle.Click += (_, _) =>
            {
                bool open = _details.Visibility != Visibility.Visible;
                _details.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                label.Text = open ? "Moins de détails" : "Plus de détails";
                ((RotateTransform)chevron.RenderTransform).BeginAnimation(RotateTransform.AngleProperty,
                    new DoubleAnimation(open ? 180 : 0, TimeSpan.FromMilliseconds(200)));
                if (open)
                    _details.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
            };
            content.Children.Add(toggle);
            content.Children.Add(_details);
        }

        Root = new Border
        {
            Style = (Style)Application.Current.FindResource("Card"),
            Margin = new Thickness(0, 0, 0, 12),
            Child = content
        };
    }

    /// <summary>Ajoute un élément tout en bas des anneaux (ex : un conseil).</summary>
    public void AddUnderRings(UIElement element) => _info.Children.Add(element);

    /// <summary>Ajoute un élément sous le nom (ex : le champ de la référence de l'alim).</summary>
    public void AddUnderTitle(UIElement element) => _info.Children.Insert(2, element);

    /// <param name="size">Taille de l'anneau (plus grand = plus visible, ex : la température du CPU).</param>
    public void Ring(string key, string label, double size = 76)
    {
        var gauge = new RingGauge { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center };
        var text = new TextBlock
        {
            Text = label, FontSize = 11, Foreground = Subtle, HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0)
        };
        var tile = new StackPanel { Width = Math.Max(96, size + 20), Margin = new Thickness(0, 0, 8, 6) };
        tile.Children.Add(gauge);
        tile.Children.Add(text);
        _rings.Children.Add(tile);
        _gauges[key] = gauge;
        _ringLabels[key] = text;
    }

    public void SetRing(string key, double fraction, string value, string unit, Color? warning = null, string? label = null)
    {
        if (!_gauges.TryGetValue(key, out var gauge)) return;
        gauge.Set(fraction, value, unit, warning);
        if (label != null) _ringLabels[key].Text = label;
    }

    /// <summary>Une info « nom : valeur » dans les détails (créée la 1re fois, mise à jour ensuite).</summary>
    public void Fact(string key, string label, string value)
    {
        if (!_factValues.TryGetValue(key, out var valueText))
        {
            valueText = new TextBlock { FontWeight = FontWeights.SemiBold, FontSize = 13 };
            var box = new StackPanel { Width = 170, Margin = new Thickness(0, 0, 12, 10) };
            box.Children.Add(new TextBlock { Text = label, FontSize = 11, Foreground = Subtle });
            box.Children.Add(valueText);
            _facts.Children.Add(box);
            _factValues[key] = valueText;
        }
        valueText.Text = value;
    }
}
