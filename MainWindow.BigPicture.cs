using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BureautiqueApp;

/// <summary>
/// Accès au mode Big Picture depuis la fenêtre normale : carte en haut de l'accueil
/// et réglage « ouvrir au démarrage » dans les paramètres (sous « Lancer au démarrage de Windows »).
/// </summary>
public partial class MainWindow
{
    private CheckBox? _bpStartupSwitch;

    private void BigPicture_Click(object sender, RoutedEventArgs e) => _app.ShowBigPicture();

    // =====================================================================
    //  Pages « prêtées » au mode Big Picture : la vraie page du launcher (mêmes réglages, même code)
    //  est déplacée dans le mode Big Picture, puis remise ici quand on en sort.
    // =====================================================================

    private RadioButton? _hostedNav;
    private Panel? _pagesParent;

    /// <summary>Une page prêtée demande d'aller vers une autre page (ex. un lien « Ouvrir Crosshair ») : le Big Picture suit.</summary>
    public event Action<string>? HostedNavigation;

    /// <summary>Prépare la page (comme un clic dans le menu) et la détache de cette fenêtre. Null si elle n'existe pas.</summary>
    public FrameworkElement? TakePage(string navName)
    {
        if (FindName(navName) is not RadioButton nav || FindName(navName[3..] + "Page") is not FrameworkElement page) return null;
        _hostedNav = nav;
        if (nav.IsChecked == true) nav.IsChecked = false;
        nav.IsChecked = true;   // ShowPage : construit la page si besoin et lance ses mises à jour (Wi-Fi, monitoring…)
        if (page.Parent is Panel parent)
        {
            _pagesParent ??= parent;
            parent.Children.Remove(page);
        }
        page.Visibility = Visibility.Visible;
        return page;
    }

    /// <summary>Reprend une page prêtée et revient à l'accueil (les mises à jour de la page s'arrêtent).</summary>
    public void ReturnPage(FrameworkElement page)
    {
        switch (page.Parent)
        {
            case Decorator d: d.Child = null; break;
            case Panel p: p.Children.Remove(page); break;
            case ContentControl c: c.Content = null; break;
        }
        if (_pagesParent != null && page.Parent == null) _pagesParent.Children.Add(page);
        _hostedNav = null;
        LandingNav().IsChecked = true;
    }

    /// <summary>Appelé au début de Nav_Checked : pendant un prêt, un changement de page est relayé au Big Picture.</summary>
    private void RelayHostedNavigation(object sender)
    {
        if (_hostedNav == null || sender is not RadioButton nav || nav == _hostedNav) return;
        string name = nav.Name;
        Dispatcher.BeginInvoke(new Action(() => HostedNavigation?.Invoke(name)));
    }

    /// <summary>Affiche une page du menu (nom du bouton, ex. « NavCrosshair »), appelée depuis le mode Big Picture.</summary>
    public void GoToPage(string navName)
    {
        if (FindName(navName) is not RadioButton nav) return;
        if (nav.IsChecked == true) { nav.IsChecked = false; }   // pour que la page se recharge bien
        nav.IsChecked = true;
        nav.BringIntoView();
        Activate();
    }

    private void InitBigPictureCards()
    {
        // ----- Accueil -----
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = "Mode Big Picture", FontWeight = FontWeights.SemiBold, FontSize = 15 });
        text.Children.Add(new TextBlock
        {
            Text = "Plein écran façon console : jeux, launchers et applis rangés tout seuls, à la manette ou au clavier.",
            FontSize = 12, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("SubtleTextBrush"), Margin = new Thickness(0, 2, 0, 0),
        });
        var open = UiButton("Ouvrir", "", (_, _) => _app.ShowBigPicture(), accent: true);
        open.Margin = new Thickness(16, 0, 0, 0);
        open.VerticalAlignment = VerticalAlignment.Center;

        var icon = new TextBlock { Text = "", FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 26, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        icon.SetResourceReference(TextBlock.ForegroundProperty, "AccentLightBrush");

        var row = new DockPanel();
        DockPanel.SetDock(icon, Dock.Left);
        DockPanel.SetDock(open, Dock.Right);
        row.Children.Add(icon);
        row.Children.Add(open);
        row.Children.Add(text);
        var card = new Border { Style = (Style)FindResource("Card"), Child = row, Margin = new Thickness(0, 0, 0, 18), Padding = new Thickness(18, 14, 18, 14) };
        HomeSections.Children.Insert(0, card);

        // ----- Paramètres : sous « Lancer au démarrage de Windows » -----
        if (StartupSwitch.Parent is Border startupCard && startupCard.Parent is Panel settings)
        {
            _bpStartupSwitch = new CheckBox { Style = (Style)FindResource("Switch"), IsChecked = _app.Config.BigPicture.OpenAtStartup };
            var label = new StackPanel();
            label.Children.Add(new TextBlock { Text = "Démarrer le PC en mode Big Picture", FontWeight = FontWeights.SemiBold });
            label.Children.Add(new TextBlock
            {
                Text = "Le launcher s'ouvre en plein écran dès que tu allumes le PC (active aussi « Lancer au démarrage de Windows »). Raccourci clavier possible plus bas.",
                FontSize = 12, Foreground = (Brush)FindResource("SubtleTextBrush"), TextWrapping = TextWrapping.Wrap,
            });
            _bpStartupSwitch.Content = label;
            _bpStartupSwitch.Click += (_, _) =>
            {
                bool on = _bpStartupSwitch.IsChecked == true;
                _app.Config.BigPicture.OpenAtStartup = on;
                if (on && !_app.StartWithWindows)
                {
                    _app.StartWithWindows = true;
                    StartupSwitch.IsChecked = true;
                }
                _app.ScheduleSave();
            };
            var bpCard = new Border { Style = (Style)FindResource("Card"), Margin = new Thickness(0, 6, 0, 0), Padding = new Thickness(18, 14, 18, 14), Child = _bpStartupSwitch };
            settings.Children.Insert(settings.Children.IndexOf(startupCard) + 1, bpCard);
        }
    }
}
