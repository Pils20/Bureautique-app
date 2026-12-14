using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace BureautiqueApp;

/// <summary>
/// « Garder ce mode d'affichage ? » avec compte à rebours.
/// Si l'écran devient noir et qu'on ne peut pas cliquer, ça revient tout seul en arrière.
/// </summary>
public partial class ConfirmWindow : Window
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private int _secondsLeft;
    private bool _done;

    private readonly string? _hotkeyHint;

    public ConfirmWindow(int seconds, string? hotkeyHint = null)
    {
        InitializeComponent();
        WindowEffects.Attach(this);

        _hotkeyHint = hotkeyHint;
        _secondsLeft = seconds;
        UpdateText();

        _timer.Tick += (_, _) =>
        {
            _secondsLeft--;
            UpdateText();
            if (_secondsLeft <= 0) Finish(false);
        };

        Loaded += (_, _) =>
        {
            _timer.Start();
            BarScale.BeginAnimation(ScaleTransform.ScaleXProperty,
                new DoubleAnimation(1, 0, TimeSpan.FromSeconds(seconds)));
        };
    }

    private void UpdateText() =>
        CountdownText.Text = $"Le nouveau mode est appliqué. Retour automatique à l'ancien réglage dans {_secondsLeft} s."
                             + (_hotkeyHint != null ? $"\nRaccourci pour valider : {_hotkeyHint}" : "");

    /// <summary>Valide depuis l'extérieur (raccourci clavier).</summary>
    public void Confirm() => Finish(true);

    private void Keep_Click(object sender, RoutedEventArgs e) => Finish(true);

    private void Revert_Click(object sender, RoutedEventArgs e) => Finish(false);

    private void Finish(bool keep)
    {
        if (_done) return;
        _done = true;
        _timer.Stop();
        DialogResult = keep;
    }
}
