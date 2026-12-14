using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace BureautiqueApp;

/// <summary>Fond personnalisé de l'appli (image fixe ou GIF animé).</summary>
public partial class MainWindow
{
    private GifFrames? _bgFrames;
    private int _bgFrame;
    private readonly DispatcherTimer _bgTimer = new(DispatcherPriority.Render);
    private bool _bgTimerHooked;

    /// <summary>Charge le fond choisi dans les réglages (ou retire le fond s'il n'y en a pas).</summary>
    private void ApplyBackground()
    {
        var a = _app.Config.Appearance;
        _bgTimer.Stop();
        _bgFrames?.Dispose();
        _bgFrames = null;

        // Mode Performance : pas d'image de fond (le réglage est gardé pour plus tard).
        if (!ThemeManager.Lightweight && a.BackgroundPath.Length > 0 && File.Exists(a.BackgroundPath))
            _bgFrames = GifFrames.Load(a.BackgroundPath, 1920);

        if (_bgFrames == null)
        {
            BackgroundImage.Source = null;
        }
        else
        {
            _bgFrame = 0;
            BackgroundImage.Source = _bgFrames.GetFrame(0);
            if (_bgFrames.Count > 1)
            {
                if (!_bgTimerHooked)
                {
                    _bgTimer.Tick += NextBackgroundFrame;
                    _bgTimerHooked = true;
                }
                _bgTimer.Interval = TimeSpan.FromMilliseconds(_bgFrames.Delay(0));
                _bgTimer.Start();
            }
        }
        UpdateBackgroundLayers(); // tient compte du décor du thème (montagnes)
        LoadBackgroundControls();
    }

    private void NextBackgroundFrame(object? sender, EventArgs e)
    {
        if (_bgFrames == null) return;
        // Pas besoin d'animer quand la fenêtre est cachée ou réduite (économise le CPU).
        if (!IsVisible || WindowState == WindowState.Minimized) return;
        _bgFrame = (_bgFrame + 1) % _bgFrames.Count;
        BackgroundImage.Source = _bgFrames.GetFrame(_bgFrame);
        _bgTimer.Interval = TimeSpan.FromMilliseconds(_bgFrames.Delay(_bgFrame));
    }

    private void LoadBackgroundControls()
    {
        var a = _app.Config.Appearance;
        bool has = _bgFrames != null;
        BackgroundInfoText.Text = has
            ? $"Fond actuel : {Path.GetFileName(a.BackgroundPath)}{(_bgFrames!.Count > 1 ? " (GIF animé)" : "")}"
            : "Aucun fond : l'appli utilise l'effet de flou de Windows.";
        BackgroundRemoveButton.IsEnabled = has;
        BackgroundDimRow.IsEnabled = has;
        _loadingSettings = true;
        BackgroundDimSlider.Value = a.BackgroundDim;
        _loadingSettings = false;
        BackgroundDimText.Text = $"{a.BackgroundDim} %";
    }

    private void BackgroundPick_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choisis le fond de l'appli",
            Filter = "Images et GIF|*.gif;*.png;*.jpg;*.jpeg;*.bmp|Tous les fichiers|*.*"
        };
        if (dialog.ShowDialog(this) != true) return;

        using (var test = GifFrames.Load(dialog.FileName, 64))
        {
            if (test == null)
            {
                MessageBox.Show(this, "Cette image n'a pas pu être ouverte.", "Fond de l'appli", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }
        _app.Config.Appearance.BackgroundPath = dialog.FileName;
        _app.SaveSoon();
        ApplyBackground();
    }

    private void BackgroundRemove_Click(object sender, RoutedEventArgs e)
    {
        _app.Config.Appearance.BackgroundPath = "";
        _app.SaveSoon();
        ApplyBackground();
    }

    private void BackgroundDimSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready || _loadingSettings) return;
        _app.Config.Appearance.BackgroundDim = (int)BackgroundDimSlider.Value;
        BackgroundDimText.Text = $"{_app.Config.Appearance.BackgroundDim} %";
        BackgroundDimLayer.Opacity = _app.Config.Appearance.BackgroundDim / 100.0;
        _app.SaveSoon();
    }
}
