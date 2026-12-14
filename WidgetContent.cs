using System;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace BureautiqueApp;

/// <summary>
/// Le contenu des widgets prédéfinis (horloge, météo, post-it, compte à rebours).
/// Chaque contenu a une taille de base ; le widget l'agrandit / le réduit avec la « taille ».
/// </summary>
internal static class WidgetContent
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");
    private static readonly FontFamily Display = new("Segoe UI Variable Display, Segoe UI");
    private static readonly FontFamily Text = new("Segoe UI Variable Text, Segoe UI");

    public static (Border Content, Size BaseSize) Create(WidgetConfig config, Action onChanged) => config.Kind switch
    {
        WidgetKind.Clock => (Clock(), new Size(280, 150)),
        WidgetKind.Weather => (Weather(config), new Size(300, 150)),
        WidgetKind.Note => (Note(config, onChanged), new Size(240, 230)),
        WidgetKind.Countdown => (Countdown(config), new Size(300, 160)),
        _ => InteractiveWidgets.Create(config) ?? (new Border(), new Size(100, 100))
    };

    public static string Glyph(WidgetKind kind) => kind switch
    {
        WidgetKind.Clock => "",
        WidgetKind.Weather => "",
        WidgetKind.Note => "",
        WidgetKind.Countdown => "",
        _ => ""
    };

    // =====================================================================
    //  Horloge
    // =====================================================================

    private static Border Clock()
    {
        var time = new TextBlock { FontFamily = Display, FontSize = 60, FontWeight = FontWeights.Light, Foreground = Brushes.White };
        var seconds = new TextBlock
        {
            FontFamily = Display, FontSize = 22, Foreground = new SolidColorBrush(Color.FromRgb(0xB5, 0x9C, 0xFF)),
            Margin = new Thickness(4, 0, 0, 12), VerticalAlignment = VerticalAlignment.Bottom
        };
        var date = new TextBlock { FontFamily = Text, FontSize = 14, Foreground = Subtle(), HorizontalAlignment = HorizontalAlignment.Center };

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        row.Children.Add(time);
        row.Children.Add(seconds);
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(row);
        stack.Children.Add(date);

        void Update()
        {
            var now = DateTime.Now;
            time.Text = now.ToString("HH:mm");
            seconds.Text = now.ToString(":ss");
            string d = now.ToString("dddd d MMMM", French);
            date.Text = char.ToUpper(d[0]) + d[1..];
        }
        Update();
        var root = Card("#2B2B33", "#16161B", stack);
        Tick(root, TimeSpan.FromSeconds(1), Update);
        return root;
    }

    // =====================================================================
    //  Météo (Open-Meteo : gratuit, sans compte)
    // =====================================================================

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    /// <summary>Trouve une ville → (nom, latitude, longitude). null si introuvable / pas d'Internet.</summary>
    public static async Task<(string Name, double Lat, double Lon)?> GeocodeAsync(string city)
    {
        try
        {
            string url = $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(city)}&count=1&language=fr";
            using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
            if (!doc.RootElement.TryGetProperty("results", out var results) || results.GetArrayLength() == 0) return null;
            var r = results[0];
            return (r.GetProperty("name").GetString() ?? city, r.GetProperty("latitude").GetDouble(), r.GetProperty("longitude").GetDouble());
        }
        catch
        {
            return null;
        }
    }

    private static Border Weather(WidgetConfig config)
    {
        var icon = new TextBlock
        {
            FontFamily = new FontFamily("Segoe UI Symbol"), FontSize = 56, Foreground = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 14, 0), Text = "…"
        };
        var city = new TextBlock { FontFamily = Text, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, Text = config.City };
        var temp = new TextBlock { FontFamily = Display, FontSize = 40, FontWeight = FontWeights.Light, Foreground = Brushes.White, Text = "--°" };
        var desc = new TextBlock { FontFamily = Text, FontSize = 13, Foreground = Subtle(), Text = "Chargement…" };
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(city);
        info.Children.Add(temp);
        info.Children.Add(desc);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(icon);
        Grid.SetColumn(info, 1);
        grid.Children.Add(info);

        async void Refresh()
        {
            try
            {
                string url = string.Format(CultureInfo.InvariantCulture,
                    "https://api.open-meteo.com/v1/forecast?latitude={0}&longitude={1}&current=temperature_2m,weather_code,wind_speed_10m,is_day&timezone=auto",
                    config.Latitude, config.Longitude);
                using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
                var current = doc.RootElement.GetProperty("current");
                double t = current.GetProperty("temperature_2m").GetDouble();
                int code = current.GetProperty("weather_code").GetInt32();
                double wind = current.GetProperty("wind_speed_10m").GetDouble();
                bool day = current.GetProperty("is_day").GetInt32() == 1;

                var (glyph, label) = Describe(code, day);
                icon.Text = glyph;
                temp.Text = $"{Math.Round(t)}°";
                desc.Text = $"{label} · vent {Math.Round(wind)} km/h";
            }
            catch
            {
                desc.Text = "Météo indisponible (Internet ?)";
            }
        }
        Refresh();
        var root = Card("#24507F", "#0F1D33", grid);
        Tick(root, TimeSpan.FromMinutes(15), Refresh);
        return root;
    }

    /// <summary>Codes météo WMO → symbole + texte.</summary>
    private static (string Glyph, string Label) Describe(int code, bool day) => code switch
    {
        0 => (day ? "☀" : "☾", day ? "Ensoleillé" : "Ciel dégagé"),
        1 or 2 => ("⛅", "Partiellement nuageux"),
        3 => ("☁", "Couvert"),
        45 or 48 => ("≋", "Brouillard"),
        >= 51 and <= 57 => ("☂", "Bruine"),
        >= 61 and <= 67 => ("☂", "Pluie"),
        >= 71 and <= 77 => ("❄", "Neige"),
        >= 80 and <= 82 => ("☂", "Averses"),
        85 or 86 => ("❄", "Averses de neige"),
        >= 95 => ("⚡", "Orage"),
        _ => ("☁", "Nuageux")
    };

    // =====================================================================
    //  Post-it
    // =====================================================================

    private static Border Note(WidgetConfig config, Action onChanged)
    {
        var header = new Border
        {
            Height = 28, Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.SizeAll,
            Child = new TextBlock
            {
                Text = "• • •", FontSize = 12, Foreground = new SolidColorBrush(Color.FromArgb(0x70, 0x5A, 0x48, 0x00)),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            }
        };
        var box = new TextBox
        {
            Style = new Style(typeof(TextBox)), // pas le style sombre de l'appli
            Text = config.Text,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = new SolidColorBrush(Color.FromRgb(0x3A, 0x30, 0x00)),
            CaretBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x30, 0x00)),
            FontFamily = new FontFamily("Segoe Print, Segoe UI"),
            FontSize = 15,
            Padding = new Thickness(14, 0, 14, 12),
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden
        };
        box.TextChanged += (_, _) =>
        {
            config.Text = box.Text;
            onChanged();
        };

        var dock = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        dock.Children.Add(header);
        dock.Children.Add(box);
        return Card("#FFEC7A", "#FFD23F", dock);
    }

    // =====================================================================
    //  Compte à rebours
    // =====================================================================

    private static Border Countdown(WidgetConfig config)
    {
        var title = new TextBlock
        {
            FontFamily = Text, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White,
            Text = string.IsNullOrWhiteSpace(config.Text) ? "Compte à rebours" : config.Text,
            HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
        };
        var remaining = new TextBlock { FontFamily = Display, FontSize = 36, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center };
        var target = new TextBlock { FontFamily = Text, FontSize = 12, Foreground = Subtle(), HorizontalAlignment = HorizontalAlignment.Center };
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0) };
        stack.Children.Add(title);
        stack.Children.Add(remaining);
        stack.Children.Add(target);

        void Update()
        {
            var when = config.Target ?? DateTime.Now;
            target.Text = "jusqu'au " + when.ToString("dddd d MMMM yyyy · HH:mm", French);
            var left = when - DateTime.Now;
            remaining.Text = left <= TimeSpan.Zero
                ? "C'est l'heure !"
                : left.TotalDays >= 1 ? $"{(int)left.TotalDays} j {left:hh\\:mm\\:ss}" : left.ToString(@"hh\:mm\:ss");
        }
        Update();
        var root = Card("#4C2F8F", "#1B1238", stack);
        Tick(root, TimeSpan.FromSeconds(1), Update);
        return root;
    }

    // =====================================================================
    //  Outils
    // =====================================================================

    private static Border Card(string top, string bottom, UIElement child) => new()
    {
        Background = new LinearGradientBrush(Parse(top), Parse(bottom), 90),
        Child = child
    };

    private static Brush Subtle() => new SolidColorBrush(Color.FromArgb(0xC0, 0xFF, 0xFF, 0xFF));

    private static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    /// <summary>Mise à jour régulière, arrêtée quand le widget est fermé.</summary>
    private static void Tick(FrameworkElement owner, TimeSpan interval, Action action)
    {
        var timer = new DispatcherTimer { Interval = interval };
        timer.Tick += (_, _) => action();
        owner.Loaded += (_, _) => timer.Start();
        owner.Unloaded += (_, _) => timer.Stop();
    }
}
