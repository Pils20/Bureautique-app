using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace BureautiqueApp;

/// <summary>Statut « Launcher à jour / Mise à jour disponible » sous le nom de l'appli.</summary>
public partial class MainWindow
{
    private static readonly Color UpdGreen = Color.FromRgb(0x22, 0xC5, 0x5E), UpdGreenText = Color.FromRgb(0x86, 0xEF, 0xAC);
    private static readonly Color UpdOrange = Color.FromRgb(0xF9, 0x73, 0x16), UpdOrangeText = Color.FromRgb(0xFD, 0xBA, 0x74);
    private static readonly Color UpdGrey = Color.FromRgb(0x9C, 0xA3, 0xAF), UpdGreyText = Color.FromRgb(0xA6, 0xA6, 0xBC);

    private void InitUpdatePanel()
    {
        UpdateChecker.Changed += ShowUpdateState;
        ShowUpdateState();
    }

    private void CloseUpdatePanel() => UpdateChecker.Changed -= ShowUpdateState;

    /// <summary>« Vérifier » ou, si une version est prête, « Installer » : téléchargement puis redémarrage.</summary>
    private async void UpdateCheck_Click(object sender, RoutedEventArgs e)
    {
        if (UpdateInstaller.CanInstall) await UpdateInstaller.InstallAsync(_app.Quit);
        else await UpdateChecker.CheckAsync();
    }

    /// <summary>Clic sur « Mise à jour disponible » : ouvre la liste des nouveautés sur GitHub.</summary>
    private void UpdateStatus_Click(object sender, MouseButtonEventArgs e)
    {
        if (UpdateChecker.State == UpdateState.Available) OpenUrl(UpdateChecker.CommitsUrl);
    }

    private void ShowUpdateState()
    {
        var state = UpdateChecker.State;
        bool busy = state is UpdateState.Checking or UpdateState.Installing;
        bool canInstall = UpdateInstaller.CanInstall;

        var (led, text, label) = state switch
        {
            UpdateState.Available  => (UpdOrange, UpdOrangeText, "Mise à jour disponible"),
            UpdateState.Installing => (UpdOrange, UpdOrangeText, "Mise à jour en cours"),
            UpdateState.UpToDate   => (UpdGreen, UpdGreenText, "Launcher à jour"),
            UpdateState.Checking   => (UpdGrey, UpdGreyText, "Vérification…"),
            UpdateState.Error      => (UpdGrey, UpdGreyText, "Vérification impossible"),
            _                      => (UpdGrey, UpdGreyText, "Pas encore vérifié"),
        };
        if (state == UpdateState.Error && UpdateChecker.Detail.StartsWith("Mise à jour impossible")) label = "Mise à jour impossible";

        UpToDateLed.Fill = new SolidColorBrush(led);
        UpToDateLed.Effect = new DropShadowEffect { Color = led, BlurRadius = 8, ShadowDepth = 0, Opacity = 0.9 };
        UpdateStatusText.Text = label;
        UpdateStatusText.Foreground = new SolidColorBrush(text);

        bool clickable = state == UpdateState.Available;
        UpdateStatusText.Cursor = clickable ? Cursors.Hand : null;
        UpdateStatusText.TextDecorations = clickable ? TextDecorations.Underline : null;

        // Infobulle : la précision (nouveautés, raison d'une erreur), quoi faire, l'heure et la version.
        var tip = new System.Collections.Generic.List<string>();
        if (UpdateChecker.Detail.Length > 0 && state != UpdateState.Installing) tip.Add(UpdateChecker.Detail);
        if (clickable)
        {
            tip.Add("Clique ici pour voir les nouveautés.");
            if (UpdateChecker.IsDevBuild) tip.Add("Version de développement : fais un Pull dans GitHub Desktop, puis F5.");
            else if (UpdateChecker.DownloadUrl == null) tip.Add("La nouvelle version se prépare sur GitHub, réessaie dans quelques minutes.");
        }
        if (UpdateChecker.LastCheck is DateTime last) tip.Add($"Vérifié à {last:HH:mm}");
        tip.Add($"Version {UpdateChecker.ShortSha}");
        UpdateStatusText.ToolTip = string.Join("\n", tip);

        // Bouton : Vérifier / Installer / progression.
        UpdateCheckButton.IsEnabled = !busy;
        UpdateCheckIcon.Text = canInstall ? "\uE896" : "\uE72C";   // téléchargement / actualiser
        UpdateCheckText.Text = state switch
        {
            UpdateState.Checking   => "Recherche en cours…",
            UpdateState.Installing => UpdateChecker.Detail,
            _ when canInstall      => "Installer la mise à jour",
            _                      => "Vérifier les mises à jour",
        };
        UpdateCheckButton.ToolTip = canInstall
            ? "Télécharge la nouvelle version, puis relance le launcher"
            : "Compare ta version avec la dernière sur GitHub";
        if (canInstall || state == UpdateState.Installing) UpdateCheckButton.Foreground = new SolidColorBrush(UpdOrangeText);
        else UpdateCheckButton.ClearValue(ForegroundProperty);

        // L'icône tourne pendant la recherche (pendant l'installation, le pourcentage suffit).
        var spin = (RotateTransform)UpdateCheckIcon.RenderTransform;
        if (state == UpdateState.Installing) UpdateCheckIcon.Text = "\uE896";
        if (state == UpdateState.Checking)
        {
            var anim = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = RepeatBehavior.Forever };
            Timeline.SetDesiredFrameRate(anim, 30);
            spin.BeginAnimation(RotateTransform.AngleProperty, anim);
        }
        else spin.BeginAnimation(RotateTransform.AngleProperty, null);
    }
}
