using System;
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
            UiFpsText.Text = $"Fluidité : jusqu'à {UiFrameRate.Max} images/s quand la fenêtre est active (selon la fréquence de ton écran), 30 images/s pour les décorations quand tu es sur autre chose.";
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
}
