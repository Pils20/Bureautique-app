using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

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
        new("Games", "Mes jeux", NavGames, GamesPage),
        new("Crosshair", "Crosshair", NavCrosshair, CrosshairPage),
        new("Overlay", "Overlay FPS", NavOverlay, OverlayPage),
        new("Aim", "Aim trainer", NavAim, AimPage),
        new("Display", "Affichage", NavDisplay, DisplayPage),
        new("Colors", "Couleurs", NavColors, ColorsPage),
        new("Widgets", "Widgets", NavWidgets, WidgetsPage),
        new("Themes", "Thèmes", NavThemes, ThemesPage),
        new("Monitoring", "Monitoring", NavMonitoring, MonitoringPage),
        new("Wifi", "Wi-Fi", NavWifi, WifiPage),
        new("Network", "Réseau", NavNetwork, NetworkPage),
        new("Remote", "Accès à distance", NavRemote, RemotePage),
        new("Sleep", "Veille", NavSleep, SleepPage),
        new("Deadlines", "Rendus ISART", NavDeadlines, DeadlinesPage),
        new("Class", "Ma classe", NavClass, ClassPage),
        new("Shop", "Boutique", NavShop, ShopPage),
        new("Profile", "Mon profil", NavProfile, ProfilePage),
        new("House", "Ma maison", NavHouse, HousePage),
        new("Village", "Village", NavVillage, VillagePage),
        new("LocalAi", "IA locale", NavLocalAi, LocalAiPage),
        new("ImageGen", "IA Image Gen", NavImageGen, ImageGenPage),
        new("LiveNature", "Live Nature (webcams)", NavLiveNature, LiveNaturePage),
        new("Bonus", "Bonus", NavBonus, BonusPage),
        new("Private", "Private Client", NavPrivate, PrivatePage),
        new("AutoClick", "Autoclicker", NavAutoClick, AutoClickPage),
        new("Optimize", "Optimisation PC", NavOptimize, OptimizePage),
        new("Tools", "Outils", NavTools, ToolsPage),
    };

    private void InitCategories()
    {
        CategoriesPanel.Children.Clear();
        string mode = _app.Config.PerfMode;
        foreach (var c in Categories())
        {
            bool allowed = AppModes.Allows(mode, c.Key);
            var box = new CheckBox
            {
                Style = (Style)FindResource("SmallSwitch"),
                Content = new TextBlock { Text = c.Label },
                IsChecked = !_app.Config.HiddenCategories.Contains(c.Key),
                Margin = new Thickness(0, 0, 22, 10),
                MinWidth = 150,
                // Catégorie retirée par le mode : l'interrupteur est grisé (ton choix est gardé pour plus tard).
                IsEnabled = allowed,
                Opacity = allowed ? 1 : 0.45,
                ToolTip = allowed ? null : $"Pas disponible en mode {AppModes.Name(mode)} (page Modes)",
            };
            box.Click += (_, _) => SetCategoryVisible(c, box.IsChecked == true);
            CategoriesPanel.Children.Add(box);
        }
        ApplyCategories();
    }

    /// <summary>Page d'arrivée : l'accueil, ou la 1re page visible si l'accueil est masqué (mode Performance).</summary>
    private RadioButton LandingNav()
    {
        if (NavHome.Visibility == Visibility.Visible) return NavHome;
        foreach (var child in NavPanel.Children)
            if (child is RadioButton rb && rb != NavModes && rb.Visibility == Visibility.Visible) return rb;
        return NavSettings;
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
    /// <summary>Pages retirées du menu par les interrupteurs ou par le mode (la recherche s'y ajoute).</summary>
    private readonly HashSet<RadioButton> _navHidden = new();

    private void ApplyCategories()
    {
        var hidden = _app.Config.HiddenCategories;
        string mode = _app.Config.PerfMode;
        _navHidden.Clear();
        bool homeShown = AppModes.Allows(mode, "Home");
        if (!homeShown) _navHidden.Add(NavHome);
        bool leavePage = !homeShown && HomePage.Visibility == Visibility.Visible;
        foreach (var c in Categories())
        {
            bool show = !hidden.Contains(c.Key) && AppModes.Allows(mode, c.Key);
            if (!show) _navHidden.Add(c.Nav);
            // La page affichée vient d'être désactivée : on la quitte (ce qui arrête tout ce qu'elle faisait tourner).
            if (!show && c.Page.Visibility == Visibility.Visible) leavePage = true;
        }
        ApplyNavFilter();
        if (_shortcuts.Count > 0) UpdateHomeShortcuts();
        if (leavePage && _ready) LandingNav().IsChecked = true;
    }

    // ----- Recherche dans le menu -----

    private void NavSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        NavSearchHint.Visibility = NavSearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ApplyNavFilter();
    }

    /// <summary>Entrée : ouvre la 1re page trouvée. Échap : efface la recherche.</summary>
    private void NavSearch_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { NavSearchBox.Clear(); e.Handled = true; }
        else if (e.Key == Key.Enter)
        {
            foreach (var child in NavPanel.Children)
                if (child is RadioButton rb && rb.Visibility == Visibility.Visible)
                {
                    rb.IsChecked = true;
                    NavSearchBox.Clear();
                    break;
                }
            e.Handled = true;
        }
    }

    /// <summary>Texte d'un bouton du menu (le dernier TextBlock, après l'icône).</summary>
    private static string NavLabel(RadioButton rb)
    {
        if (rb.Content is Panel panel)
            for (int i = panel.Children.Count - 1; i >= 0; i--)
                if (panel.Children[i] is TextBlock t) return t.Text;
        return rb.Content as string ?? "";
    }

    /// <summary>Minuscules sans accents : « écran » trouve « Ecran ».</summary>
    private static string Simplify(string text)
    {
        var decomposed = text.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(decomposed.Length);
        foreach (char ch in decomposed)
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) != System.Globalization.UnicodeCategory.NonSpacingMark)
                sb.Append(ch);
        return sb.ToString();
    }

    /// <summary>Affiche les pages permises par les réglages et le mode, qui correspondent à la recherche.</summary>
    private void ApplyNavFilter()
    {
        string query = Simplify(NavSearchBox?.Text.Trim() ?? "");
        TextBlock? header = null;
        bool any = false, headerMatches = false;

        void CloseSection()
        {
            if (header != null) header.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        }

        // 1er passage : chaque page (un titre de section qui correspond montre toute sa section).
        foreach (var child in NavPanel.Children)
        {
            if (child is TextBlock tb)
                headerMatches = query.Length > 0 && Simplify(tb.Text).Contains(query);
            else if (child is Border)
                headerMatches = false;
            else if (child is RadioButton rb)
            {
                bool match = query.Length == 0 || headerMatches || Simplify(NavLabel(rb)).Contains(query);
                rb.Visibility = !_navHidden.Contains(rb) && match ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        // 2e passage : un titre de section (JEU, ÉCRAN…) disparaît si toutes ses pages sont masquées.
        foreach (var child in NavPanel.Children)
        {
            if (child is TextBlock tb)
            {
                CloseSection();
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
                CloseSection();
                header = null;
            }
        }
        CloseSection();
    }

    private void RunFirstRunWizard_Click(object sender, RoutedEventArgs e)
    {
        new FirstRunWindow(_app) { Owner = this }.ShowDialog();
    }

}
