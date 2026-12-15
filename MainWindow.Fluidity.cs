using System;
using System.Windows;
using System.Windows.Media;

namespace BureautiqueApp;

/// <summary>Compteur d'images/s de l'interface (affiché dans Paramètres → Apparence).</summary>
public partial class MainWindow
{
    private bool _settingsVisible;
    private bool _fpsHooked;
    private int _uiFrames;
    private TimeSpan _uiFpsStart;
    private TimeSpan _lastRenderTime;

    /// <summary>
    /// On ne compte les images que quand la page Paramètres est affichée et la fenêtre active :
    /// compter oblige WPF à dessiner en continu, inutile le reste du temps.
    /// </summary>
    private void UpdateUiFpsMeter()
    {
        bool want = _settingsVisible && UiFrameRate.Active && IsVisible;
        if (want && !_fpsHooked)
        {
            _fpsHooked = true;
            _uiFrames = 0;
            _uiFpsStart = TimeSpan.Zero;
            CompositionTarget.Rendering += CountFrame;
        }
        else if (!want) StopUiFpsMeter();

        if (!want && UiFpsText != null)
            UiFpsText.Text = UiFrameRate.AlwaysSmooth
                ? $"Fluidité : jusqu'à {UiFrameRate.Max} images/s (selon la fréquence de ton écran), même quand tu es sur une autre fenêtre."
                : $"Fluidité : jusqu'à {UiFrameRate.Max} images/s quand la fenêtre est active, 30 images/s pour les décorations quand tu es sur autre chose.";
    }

    private void StopUiFpsMeter()
    {
        if (!_fpsHooked) return;
        _fpsHooked = false;
        CompositionTarget.Rendering -= CountFrame;
    }

    private void CountFrame(object? sender, EventArgs e)
    {
        var time = ((RenderingEventArgs)e).RenderingTime;
        if (time == _lastRenderTime) return; // WPF peut appeler 2 fois pour la même image
        _lastRenderTime = time;
        if (_uiFpsStart == TimeSpan.Zero) _uiFpsStart = time;
        _uiFrames++;
        double seconds = (time - _uiFpsStart).TotalSeconds;
        if (seconds < 1) return;
        UiFpsText.Text = $"Fluidité : {_uiFrames / seconds:0} images/s en ce moment (fenêtre active, max {UiFrameRate.Max}). " +
                         "Quand tu es sur autre chose, les décorations passent à 30 images/s.";
        _uiFrames = 0;
        _uiFpsStart = time;
    }

    private void AlwaysSmooth_Click(object sender, RoutedEventArgs e)
    {
        _app.Config.Appearance.AlwaysSmooth = AlwaysSmoothBox.IsChecked == true;
        UiFrameRate.AlwaysSmooth = _app.Config.Appearance.AlwaysSmooth;
        _app.ScheduleSave();
        UpdateUiFpsMeter();
    }

    /// <summary>
    /// Un jeu passe au premier plan (plein écran) : la fenêtre est cachée derrière, donc on met en pause
    /// tout ce qui s'anime ou se rafraîchit (particules, fond animé, accueil). Tout reprend au retour.
    /// </summary>
    private void OnGameFocusChanged()
    {
        bool game = GameWatch.InGame;
        ThemeParticles.Visibility = game || !ParticlesAllowed ? Visibility.Hidden : Visibility.Visible;
        ThemeGarland.Visibility = game ? Visibility.Hidden : Visibility.Visible;
        if (game) _bgTimer.Stop();
        else if (_bgFrames != null && _bgFrames.Count > 1) _bgTimer.Start();
        UpdateHomeTimer();
    }
}
