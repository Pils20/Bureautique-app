using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BureautiqueApp;

/// <summary>
/// Allègement automatique : si l'interface n'arrive pas à suivre (portable, petite carte graphique, grand écran),
/// les effets les plus coûteux sont réduits un par un jusqu'à ce que ça redevienne fluide.
/// Rien n'est changé dans tes réglages : ça ne vaut que pour cette session, sur ce PC.
/// </summary>
public partial class MainWindow
{
    /// <summary>0 = tout, 1 = décorations à 60 i/s, 2 = sans flou derrière la fenêtre, 3 = décorations à 30 i/s, 4 = sans particules.</summary>
    private static int s_qualityLevel;
    private const int MaxQualityLevel = 4;
    private const double SlowFps = 45;     // en dessous, on considère que ça rame

    private bool _qualityHooked;
    private int _qualityFrames;
    private int _slowSamples;
    private TimeSpan _qualityStart;
    private TimeSpan _qualityLast;
    private CheckBox? _autoQualityBox;
    private TextBlock? _autoQualityText;

    private void InitAutoQuality()
    {
        Activated += (_, _) => UpdateAutoQuality();
        Deactivated += (_, _) => UpdateAutoQuality();
        IsVisibleChanged += (_, _) => UpdateAutoQuality();
        GameWatch.Changed += UpdateAutoQuality;
        Closed += (_, _) => { GameWatch.Changed -= UpdateAutoQuality; StopQualityWatch(); };

        // Réglage dans Paramètres → Apparence, sous « Toujours fluide ».
        if (AlwaysSmoothBox.Parent is Panel panel)
        {
            _autoQualityBox = new CheckBox
            {
                Style = (Style)FindResource("SmallSwitch"), Margin = new Thickness(0, 0, 0, 4), IsChecked = _app.Config.Appearance.AutoQuality,
                Content = new TextBlock { Text = "Alléger les effets tout seul si ça rame (conseillé sur portable)" },
                ToolTip = "Si l'interface descend sous 45 images/s : décorations moins rapides, puis sans flou, puis sans particules.",
            };
            _autoQualityBox.Click += (_, _) =>
            {
                _app.Config.Appearance.AutoQuality = _autoQualityBox.IsChecked == true;
                _app.ScheduleSave();
                if (!_app.Config.Appearance.AutoQuality) SetQualityLevel(0);   // retour à tous les effets
                UpdateAutoQuality();
            };
            _autoQualityText = new TextBlock { FontSize = 12, Foreground = (Brush)FindResource("SubtleTextBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
            int index = panel.Children.IndexOf(AlwaysSmoothBox) + 1;
            panel.Children.Insert(index, _autoQualityBox);
            panel.Children.Insert(index + 1, _autoQualityText);
        }

        if (s_qualityLevel > 0) ApplyQualityLevel();   // fenêtre rouverte : on garde le niveau trouvé
        UpdateQualityText();
    }

    /// <summary>On ne mesure que quand ça compte : fenêtre visible et active, des particules qui bougent, pas de jeu.</summary>
    private void UpdateAutoQuality()
    {
        bool want = _app.Config.Appearance.AutoQuality && IsVisible && IsActive && !GameWatch.InGame
                    && s_qualityLevel < MaxQualityLevel && ThemeParticles.IsAnimating;
        if (want && !_qualityHooked)
        {
            _qualityHooked = true;
            _qualityFrames = 0;
            _slowSamples = 0;
            _qualityStart = TimeSpan.Zero;
            CompositionTarget.Rendering += QualityFrame;
        }
        else if (!want) StopQualityWatch();
    }

    private void StopQualityWatch()
    {
        if (!_qualityHooked) return;
        _qualityHooked = false;
        CompositionTarget.Rendering -= QualityFrame;
    }

    private void QualityFrame(object? sender, EventArgs e)
    {
        var time = ((RenderingEventArgs)e).RenderingTime;
        if (time == _qualityLast) return;
        _qualityLast = time;
        if (_qualityStart == TimeSpan.Zero) { _qualityStart = time; return; }
        _qualityFrames++;
        double seconds = (time - _qualityStart).TotalSeconds;
        if (seconds < 2) return;

        double fps = _qualityFrames / seconds;
        _qualityFrames = 0;
        _qualityStart = time;
        // Deux mesures lentes de suite (4 s) avant d'agir : un simple à-coup (ouverture d'une page) ne compte pas.
        if (fps >= SlowFps) { _slowSamples = 0; return; }
        if (++_slowSamples < 2) return;
        _slowSamples = 0;
        SetQualityLevel(s_qualityLevel + 1);
        if (s_qualityLevel >= MaxQualityLevel) StopQualityWatch();
    }

    private void SetQualityLevel(int level)
    {
        int previous = s_qualityLevel;
        s_qualityLevel = Math.Clamp(level, 0, MaxQualityLevel);
        ApplyQualityLevel();
        if (previous == 0 && s_qualityLevel > 0)
            ToastWindow.Notify("L'interface ramait : effets allégés automatiquement (Paramètres → Apparence pour changer).");
        UpdateQualityText();
    }

    private void ApplyQualityLevel()
    {
        UiFrameRate.DecorCap = s_qualityLevel >= 3 ? 1 / 30.0 : s_qualityLevel >= 1 ? 1 / 60.0 : 0;
        // Le flou « acrylique » derrière la fenêtre est ce qui coûte le plus sur un grand écran.
        bool noBlur = s_qualityLevel >= 2;
        if (ThemeManager.ForceNoBlur != noBlur)
        {
            ThemeManager.ForceNoBlur = noBlur;
            ThemeManager.Apply(_app.Config.Appearance);
        }
        ThemeParticles.Visibility = s_qualityLevel >= 4 || GameWatch.InGame ? Visibility.Hidden : Visibility.Visible;
    }

    /// <summary>Pour le mode Big Picture : l'allègement maximum (sans particules) vaut aussi pour lui.</summary>
    internal static bool ParticlesAllowedNow => s_qualityLevel < MaxQualityLevel;

    /// <summary>Les particules restent cachées au niveau 4, même après un jeu.</summary>
    private bool ParticlesAllowed => s_qualityLevel < MaxQualityLevel;

    private void UpdateQualityText()
    {
        if (_autoQualityText == null) return;
        _autoQualityText.Text = s_qualityLevel switch
        {
            0 => "Tous les effets sont actifs.",
            1 => "Allégé : décorations à 60 images/s.",
            2 => "Allégé : décorations à 60 images/s, sans flou derrière la fenêtre.",
            3 => "Allégé : décorations à 30 images/s, sans flou derrière la fenêtre.",
            _ => "Allégé au maximum : sans particules ni flou (décorations à 30 images/s).",
        };
    }
}
