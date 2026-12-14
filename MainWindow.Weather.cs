using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace BureautiqueApp;

/// <summary>Accueil : météo de la ville choisie sur 7 jours, heure par heure.</summary>
public partial class MainWindow
{
    private WeatherForecast? _weather;
    private static WeatherForecast? s_weather; // gardée si la fenêtre est fermée puis rouverte
    private bool _weatherLoading;
    private DateTime _weatherDay = DateTime.Today;
    private static readonly CultureInfo FrCulture = CultureInfo.GetCultureInfo("fr-FR");

    private async Task LoadWeatherAsync()
    {
        if (_weatherLoading) return;
        if (_weather == null && s_weather != null && DateTime.Now - s_weather.Updated < TimeSpan.FromMinutes(30))
        {
            _weather = s_weather;
            ShowWeather();
            return;
        }
        var cfg = _app.Config;
        if (cfg.HomeWeatherCity.Length == 0)
        {
            // Nouveau PC : on demande la ville au lieu d'afficher celle de quelqu'un d'autre.
            WeatherNowLabel.Text = "Choisis ta ville pour voir la météo de la semaine.";
            WeatherCityForm.Visibility = Visibility.Visible;
            return;
        }
        _weatherLoading = true;
        try
        {
            var forecast = await WeatherService.GetAsync(cfg.HomeWeatherCity, cfg.HomeWeatherLat, cfg.HomeWeatherLon);
            if (forecast != null)
            {
                _weather = s_weather = forecast;
                ShowWeather();
            }
            else if (_weather == null) WeatherNowLabel.Text = "Météo indisponible (pas d'Internet ?)";
        }
        finally
        {
            _weatherLoading = false;
        }
    }

    private void WeatherCityToggle_Click(object sender, RoutedEventArgs e)
    {
        WeatherCityForm.Visibility = WeatherCityForm.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        WeatherCityStatus.Text = "";
        if (WeatherCityForm.Visibility == Visibility.Visible)
        {
            WeatherHomeCityBox.Text = _app.Config.HomeWeatherCity;
            WeatherHomeCityBox.Focus();
            WeatherHomeCityBox.SelectAll();
        }
    }

    private void WeatherHomeCityBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter) WeatherCitySave_Click(sender, e);
    }

    private async void WeatherCitySave_Click(object sender, RoutedEventArgs e)
    {
        string city = WeatherHomeCityBox.Text.Trim();
        if (city.Length == 0) { WeatherCityStatus.Text = "Écris le nom d'une ville."; return; }
        WeatherCityStatus.Text = "Recherche…";
        var place = await WidgetContent.GeocodeAsync(city);
        if (place is not { } p) { WeatherCityStatus.Text = "Ville introuvable (ou pas d'Internet)."; return; }
        _app.Config.HomeWeatherCity = p.Name;
        _app.Config.HomeWeatherLat = p.Lat;
        _app.Config.HomeWeatherLon = p.Lon;
        _app.Config.Save();
        WeatherCityForm.Visibility = Visibility.Collapsed;
        _weather = s_weather = null;
        await LoadWeatherAsync();
    }

    private void ShowWeather()
    {
        if (_weather == null) return;
        var w = _weather;
        WeatherTitle.Text = "Météo · " + w.Place;
        WeatherUpdated.Text = $"mise à jour à {w.Updated:HH:mm}";

        var (glyph, color, label) = WeatherService.Describe(w.Now.Code, w.Now.IsDay);
        WeatherNowIcon.Text = glyph;
        WeatherNowIcon.Foreground = new SolidColorBrush(ThemeArt.C(color));
        WeatherNowTemp.Text = $"{Math.Round(w.Now.Temp)}°";
        WeatherNowLabel.Text = label;

        var today = w.Days.FirstOrDefault(d => d.Date.Date == DateTime.Today);
        WeatherNowFacts.Children.Clear();
        void Fact(string name, string value)
        {
            var box = new StackPanel { Width = 118, Margin = new Thickness(0, 2, 10, 6) };
            box.Children.Add(new TextBlock { Text = name, FontSize = 11, Foreground = (Brush)FindResource("SubtleTextBrush") });
            box.Children.Add(new TextBlock { Text = value, FontWeight = FontWeights.SemiBold });
            WeatherNowFacts.Children.Add(box);
        }
        Fact("Ressenti", $"{Math.Round(w.Now.Feels)}°");
        Fact("Vent / rafales", $"{Math.Round(w.Now.Wind)} / {Math.Round(w.Now.Gust)} km/h");
        Fact("Humidité", $"{w.Now.Humidity} %");
        Fact("Pression", $"{Math.Round(w.Now.Pressure)} hPa");
        if (today != null)
        {
            Fact("Lever / coucher", $"{today.Sunrise:HH:mm} / {today.Sunset:HH:mm}");
            Fact("Indice UV max", $"{Math.Round(today.UvMax)}");
        }

        if (!w.Days.Any(d => d.Date.Date == _weatherDay.Date)) _weatherDay = DateTime.Today;
        BuildWeatherDays();
        ShowWeatherDay();
    }

    private void BuildWeatherDays()
    {
        if (_weather == null) return;
        WeatherDays.Children.Clear();
        foreach (var day in _weather.Days)
        {
            bool selected = day.Date.Date == _weatherDay.Date;
            var (glyph, color, label) = WeatherService.Describe(day.Code, true);
            string name = day.Date.Date == DateTime.Today ? "Aujourd'hui"
                        : day.Date.Date == DateTime.Today.AddDays(1) ? "Demain"
                        : FrCulture.TextInfo.ToTitleCase(day.Date.ToString("ddd d", FrCulture).Replace(".", ""));
            var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            panel.Children.Add(new TextBlock { Text = name, FontSize = 12, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center });
            panel.Children.Add(new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe UI Symbol"), FontSize = 24, Foreground = new SolidColorBrush(ThemeArt.C(color)),
                                               HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 2) });
            var temps = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, FontSize = 12.5 };
            temps.Inlines.Add(new System.Windows.Documents.Run($"{Math.Round(day.Max)}°") { FontWeight = FontWeights.SemiBold });
            temps.Inlines.Add(new System.Windows.Documents.Run($"  {Math.Round(day.Min)}°") { Foreground = (Brush)FindResource("SubtleTextBrush") });
            panel.Children.Add(temps);
            panel.Children.Add(new TextBlock
            {
                Text = day.RainChance > 0 ? $"☂ {day.RainChance} %" : " ", FontSize = 10.5, HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromRgb(0x7D, 0xD3, 0xFC))
            });
            var tile = new Border
            {
                Child = panel, Padding = new Thickness(4, 8, 4, 8), Margin = new Thickness(0, 0, 6, 0), CornerRadius = new CornerRadius(10),
                Cursor = Cursors.Hand, BorderThickness = new Thickness(1.5), ToolTip = label,
                Background = selected ? new SolidColorBrush(Color.FromArgb(0x26, 255, 255, 255)) : new SolidColorBrush(Color.FromArgb(0x0C, 255, 255, 255)),
                BorderBrush = selected ? (Brush)FindResource("AccentBrush") : Brushes.Transparent
            };
            var date = day.Date;
            tile.MouseLeftButtonUp += (_, _) =>
            {
                _weatherDay = date;
                BuildWeatherDays();
                ShowWeatherDay();
            };
            WeatherDays.Children.Add(tile);
        }
    }

    private void ShowWeatherDay()
    {
        if (_weather == null) return;
        var hours = _weather.Hours.Where(h => h.Time.Date == _weatherDay.Date).ToList();
        var day = _weather.Days.FirstOrDefault(d => d.Date.Date == _weatherDay.Date);
        string title = FrCulture.TextInfo.ToTitleCase(_weatherDay.ToString("dddd d MMMM", FrCulture));
        WeatherDayTitle.Text = day == null ? title
            : $"{title} · {WeatherService.Describe(day.Code, true).Label} · pluie {day.RainMm:0.#} mm · vent jusqu'à {Math.Round(day.WindMax)} km/h";
        WeatherHours.Set(hours);
    }
}
