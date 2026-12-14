using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace BureautiqueApp;

/// <summary>
/// Paramètres → Catégories du menu : chaque catégorie peut être retirée du menu.
/// Une page masquée n'est plus jamais affichée, donc ses minuteurs / webcams / terminal ne tournent pas.
/// </summary>
public partial class MainWindow
{
    private sealed record Category(string Key, string Label, RadioButton Nav, FrameworkElement Page);

    private List<Category> Categories() => new()
    {
        new("Crosshair", "Crosshair", NavCrosshair, CrosshairPage),
        new("Overlay", "Overlay FPS", NavOverlay, OverlayPage),
        new("Aim", "Aim trainer", NavAim, AimPage),
        new("Display", "Affichage", NavDisplay, DisplayPage),
        new("Colors", "Couleurs", NavColors, ColorsPage),
        new("Widgets", "Widgets", NavWidgets, WidgetsPage),
        new("Themes", "Thèmes", NavThemes, ThemesPage),
        new("Monitoring", "Monitoring", NavMonitoring, MonitoringPage),
        new("Wifi", "Wi-Fi", NavWifi, WifiPage),
        new("Sleep", "Veille", NavSleep, SleepPage),
        new("Deadlines", "Rendus ISART", NavDeadlines, DeadlinesPage),
        new("LocalAi", "IA locale", NavLocalAi, LocalAiPage),
        new("ImageGen", "IA Image Gen", NavImageGen, ImageGenPage),
        new("LiveNature", "Live Nature (webcams)", NavLiveNature, LiveNaturePage),
        new("Bonus", "Bonus", NavBonus, BonusPage),
    };

    private void InitCategories()
    {
        CategoriesPanel.Children.Clear();
        foreach (var c in Categories())
        {
            var box = new CheckBox
            {
                Style = (Style)FindResource("SmallSwitch"),
                Content = new TextBlock { Text = c.Label },
                IsChecked = !_app.Config.HiddenCategories.Contains(c.Key),
                Margin = new Thickness(0, 0, 22, 10),
                MinWidth = 150,
            };
            box.Click += (_, _) => SetCategoryVisible(c, box.IsChecked == true);
            CategoriesPanel.Children.Add(box);
        }
        ApplyCategories();
    }

    private void SetCategoryVisible(Category c, bool visible)
    {
        var hidden = _app.Config.HiddenCategories;
        hidden.Remove(c.Key);
        if (!visible) hidden.Add(c.Key);
        _app.Config.Save();
        ApplyCategories();
    }

    /// <summary>Cache les boutons du menu (et les titres de section devenus vides).</summary>
    private void ApplyCategories()
    {
        var hidden = _app.Config.HiddenCategories;
        foreach (var c in Categories())
        {
            bool show = !hidden.Contains(c.Key);
            c.Nav.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            // La page affichée vient d'être désactivée : retour à l'accueil (ce qui arrête tout ce qu'elle faisait tourner).
            if (!show && c.Page.Visibility == Visibility.Visible) NavHome.IsChecked = true;
        }

        // Un titre de section (JEU, ÉCRAN…) disparaît si toutes ses pages sont masquées.
        TextBlock? header = null;
        bool any = false;
        foreach (var child in NavPanel.Children)
        {
            if (child is TextBlock tb)
            {
                if (header != null) header.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
                header = tb;
                any = false;
            }
            else if (child is RadioButton rb && rb.Visibility == Visibility.Visible)
            {
                any = true;
            }
            else if (child is Border && header != null)
            {
                // Séparateur avant « Paramètres » : fin de la dernière section.
                header.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
                header = null;
            }
        }
        if (header != null) header.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RunFirstRunWizard_Click(object sender, RoutedEventArgs e)
    {
        new FirstRunWindow(_app) { Owner = this }.ShowDialog();
    }

}
