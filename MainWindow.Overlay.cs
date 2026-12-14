using System.Windows;
using System.Windows.Controls;

namespace BureautiqueApp;

/// <summary>Page « Overlay FPS » de la fenêtre principale.</summary>
public partial class MainWindow
{
    private bool _loadingOverlay;

    private void InitOverlayPage()
    {
        _loadingOverlay = true;
        var o = _app.Config.Overlay;
        OverlaySwitch.IsChecked = o.Enabled;
        OvFps.IsChecked = o.ShowFps;
        OvLow.IsChecked = o.ShowLow;
        OvFrameTime.IsChecked = o.ShowFrameTime;
        OvGpu.IsChecked = o.ShowGpu;
        OvCpu.IsChecked = o.ShowCpu;
        OvVram.IsChecked = o.ShowVram;
        OvGpuTemp.IsChecked = o.ShowGpuTemp;
        OvGame.IsChecked = o.ShowGame;
        OvCpuTemp.IsChecked = o.ShowCpuTemp;
        OvPing.IsChecked = o.ShowPing;
        OvJitter.IsChecked = o.ShowJitter;
        OvLoss.IsChecked = o.ShowLoss;
        OvWifi.IsChecked = o.ShowWifi;
        OvLocked.IsChecked = o.Locked;
        OvHorizontal.IsChecked = o.Horizontal;
        OvHideValorant.IsChecked = o.HideInValorant;
        OvScale.Value = o.Scale * 100;
        OvOpacity.Value = o.Opacity * 100;
        OvScaleText.Text = $"{OvScale.Value:0} %";
        OvOpacityText.Text = $"{OvOpacity.Value:0} %";
        _loadingOverlay = false;

        _app.FpsOverlayChanged += OnFpsOverlayChanged;
        UpdateFpsStatus();
    }

    private void OnFpsOverlayChanged()
    {
        OverlaySwitch.IsChecked = _app.Config.Overlay.Enabled;
        UpdateFpsStatus();
    }

    private void UpdateFpsStatus()
    {
        bool admin = FpsMonitor.IsAdministrator();
        bool member = FpsMonitor.IsPerformanceLogUser();

        if (_app.FpsRunning)
        {
            FpsStatusIcon.Text = ""; // coche
            FpsStatusTitle.Text = "Lecture des FPS active";
            FpsStatusText.Text = "Lance un jeu : l'overlay suit automatiquement le jeu au premier plan.";
            FpsPermissionButtons.Visibility = Visibility.Collapsed;
        }
        else if (admin || member)
        {
            FpsStatusIcon.Text = ""; // info
            FpsStatusTitle.Text = _app.Config.Overlay.Enabled ? "FPS indisponibles" : "Prêt";
            FpsStatusText.Text = _app.Config.Overlay.Enabled
                ? (_app.FpsError ?? "La lecture des FPS n'a pas démarré.") + " Essaie « Réessayer »."
                : "Les droits sont bons. Active l'overlay pour voir tes FPS.";
            FpsPermissionButtons.Visibility = _app.Config.Overlay.Enabled ? Visibility.Visible : Visibility.Collapsed;
        }
        else
        {
            FpsStatusIcon.Text = ""; // attention
            FpsStatusTitle.Text = "Un réglage Windows à faire une seule fois";
            FpsStatusText.Text =
                "Pour lire les FPS, Windows demande d'être administrateur ou membre du groupe « Utilisateurs du journal de performances ». " +
                "Clique « Autoriser une fois pour toutes » (Windows te demande l'accord), puis déconnecte-toi de ta session Windows et reconnecte-toi. " +
                "En attendant, le CPU / GPU / VRAM s'affichent déjà.";
            FpsPermissionButtons.Visibility = Visibility.Visible;
        }
    }

    private void OverlaySwitch_Click(object sender, RoutedEventArgs e)
    {
        _app.SetFpsOverlayEnabled(OverlaySwitch.IsChecked == true);
        UpdateFpsStatus();
    }

    private void OverlayOption_Click(object sender, RoutedEventArgs e)
    {
        if (_loadingOverlay) return;
        var o = _app.Config.Overlay;
        o.ShowFps = OvFps.IsChecked == true;
        o.ShowLow = OvLow.IsChecked == true;
        o.ShowFrameTime = OvFrameTime.IsChecked == true;
        o.ShowGpu = OvGpu.IsChecked == true;
        o.ShowCpu = OvCpu.IsChecked == true;
        o.ShowVram = OvVram.IsChecked == true;
        o.ShowGpuTemp = OvGpuTemp.IsChecked == true;
        o.ShowGame = OvGame.IsChecked == true;
        o.ShowCpuTemp = OvCpuTemp.IsChecked == true;
        o.ShowPing = OvPing.IsChecked == true;
        o.ShowJitter = OvJitter.IsChecked == true;
        o.ShowLoss = OvLoss.IsChecked == true;
        o.ShowWifi = OvWifi.IsChecked == true;
        o.Locked = OvLocked.IsChecked == true;
        o.Horizontal = OvHorizontal.IsChecked == true;
        o.HideInValorant = OvHideValorant.IsChecked == true;
        _app.UpdateFpsOverlay();
    }

    private void OverlaySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (OvScaleText == null || OvOpacityText == null) return; // pendant la construction de la fenêtre
        OvScaleText.Text = $"{OvScale.Value:0} %";
        OvOpacityText.Text = $"{OvOpacity.Value:0} %";
        if (_loadingOverlay || !_ready) return;
        _app.Config.Overlay.Scale = OvScale.Value / 100;
        _app.Config.Overlay.Opacity = OvOpacity.Value / 100;
        _app.UpdateFpsOverlay();
    }

    private void OverlayResetPosition_Click(object sender, RoutedEventArgs e) => _app.ResetFpsOverlayPosition();

    private void FpsGrant_Click(object sender, RoutedEventArgs e)
    {
        if (_app.GrantFpsPermission())
            MessageBox.Show(this,
                "C'est fait !\n\nDéconnecte-toi de ta session Windows (Démarrer → ton nom → Se déconnecter) puis reconnecte-toi : les FPS marcheront ensuite à chaque fois, sans rien refaire.",
                "Overlay FPS", MessageBoxButton.OK, MessageBoxImage.Information);
        else
            MessageBox.Show(this, "Le réglage n'a pas pu être fait (fenêtre administrateur refusée ?).",
                "Overlay FPS", MessageBoxButton.OK, MessageBoxImage.Warning);
        UpdateFpsStatus();
    }

    private void FpsAdmin_Click(object sender, RoutedEventArgs e) => _app.RestartAsAdmin();

    private void FpsRetry_Click(object sender, RoutedEventArgs e)
    {
        _app.RetryFps();
        UpdateFpsStatus();
    }
}
