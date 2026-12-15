using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using BureautiqueApp.PcTools;

namespace BureautiqueApp;

/// <summary>
/// Carte « FaceFusion » en haut de la page IA Image Gen : installation / mise à jour en un clic,
/// choix du modèle d'échange de visage, lancement (l'interface s'ouvre dans la page, comme les autres outils).
/// </summary>
public partial class MainWindow
{
    private TextBlock? _ffStatus;
    private ComboBox? _ffModels;
    private Button? _ffLaunch;

    private void InitFaceFusionCard()
    {
        var cfg = _app.Config;
        if (cfg.FaceFusionDir.Length == 0) cfg.FaceFusionDir = FaceFusionSetup.DefaultFolder;

        _ffStatus = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)FindResource("SubtleTextBrush") };
        _ffModels = new ComboBox { Width = 210, ToolTip = "Modèle d'échange de visage (tous restent changeables dans l'interface de FaceFusion)" };
        FillFaceFusionModels();
        _ffModels.SelectionChanged += (_, _) =>
        {
            if (_ffModels.SelectedItem is ComboBoxItem { Tag: string model }) { cfg.FaceFusionModel = model; _app.ScheduleSave(); }
        };

        _ffLaunch = UiButton("Lancer", "\uE768", (_, _) => LaunchFaceFusion(), accent: true);
        var install = UiButton("Installer / mettre à jour", "\uE896", (_, _) =>
        {
            FaceFusionSetup.InstallOrUpdate(cfg.FaceFusionDir);
            _ffStatus!.Text = "Installation en cours dans la console… (10 à 20 min la 1re fois). Reviens ici quand elle affiche « Terminé ».";
        });
        var refresh = UiButton("Lire les modèles", "\uE72C", async (_, _) =>
        {
            string? conda = FaceFusionSetup.FindConda();
            if (conda == null || !FaceFusionSetup.IsInstalled(cfg.FaceFusionDir)) { _ffStatus!.Text = "Installe FaceFusion d'abord."; return; }
            _ffStatus!.Text = "Lecture des modèles…";
            var models = await FaceFusionSetup.ReadModelsAsync(cfg.FaceFusionDir, conda);
            if (models.Count > 0) { cfg.FaceFusionModels = models; _app.ScheduleSave(); FillFaceFusionModels(); }
            ShowFaceFusionState(models.Count > 0 ? $"{models.Count} modèles disponibles." : "Liste introuvable (l'installation est-elle terminée ?).");
        });
        var folder = UiButton("Dossier…", "\uE838", (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Dossier d'installation de FaceFusion (sans espace dans le chemin)", InitialDirectory = Path.GetDirectoryName(cfg.FaceFusionDir) };
            if (dialog.ShowDialog(this) != true) return;
            if (dialog.FolderName.Contains(' ')) { _ffStatus!.Text = "Choisis un chemin sans espace (ex. C:\\IA\\facefusion) : conda ne les supporte pas."; return; }
            cfg.FaceFusionDir = Path.GetFileName(dialog.FolderName).Equals("facefusion", StringComparison.OrdinalIgnoreCase)
                ? dialog.FolderName : Path.Combine(dialog.FolderName, "facefusion");
            _app.ScheduleSave();
            ShowFaceFusionState();
        });

        var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        buttons.Children.Add(_ffLaunch);
        buttons.Children.Add(_ffModels);
        _ffModels.Margin = new Thickness(0, 0, 8, 0);
        buttons.Children.Add(refresh);
        buttons.Children.Add(install);
        buttons.Children.Add(folder);

        var stack = new StackPanel();
        var title = new DockPanel();
        DockPanel.SetDock(_ffStatus, Dock.Right);
        title.Children.Add(_ffStatus);
        title.Children.Add(new TextBlock { Text = "FaceFusion (officiel)", FontWeight = FontWeights.SemiBold, FontSize = 14 });
        stack.Children.Add(title);
        stack.Children.Add(UiHint("Échange de visage en photo et vidéo, en local. Modèles au choix, interface ouverte ici. Utilise des images de personnes d'accord : publier le visage de quelqu'un sans son accord est puni par la loi.",
            new Thickness(0, 4, 0, 0)));
        stack.Children.Add(buttons);

        GenHeader.Children.Add(new Border { Style = (Style)FindResource("Card"), Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 14, 0, 0), Child = stack });
        ShowFaceFusionState();
    }

    private void FillFaceFusionModels()
    {
        if (_ffModels == null) return;
        _ffModels.Items.Clear();
        _ffModels.Items.Add(new ComboBoxItem { Content = "Modèle par défaut", Tag = "" });
        foreach (var m in _app.Config.FaceFusionModels) _ffModels.Items.Add(new ComboBoxItem { Content = m, Tag = m });
        _ffModels.SelectedItem = _ffModels.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == _app.Config.FaceFusionModel) ?? _ffModels.Items[0];
    }

    private void ShowFaceFusionState(string? message = null)
    {
        if (_ffStatus == null || _ffLaunch == null) return;
        bool installed = FaceFusionSetup.IsInstalled(_app.Config.FaceFusionDir);
        _ffLaunch.IsEnabled = installed;
        _ffStatus.Text = message ?? (installed ? $"Installé · {_app.Config.FaceFusionDir}" : $"Pas installé · {_app.Config.FaceFusionDir}");
    }

    private void LaunchFaceFusion()
    {
        var cfg = _app.Config;
        string? conda = FaceFusionSetup.FindConda();
        if (conda == null || !FaceFusionSetup.IsInstalled(cfg.FaceFusionDir))
        {
            ShowFaceFusionState("Installe FaceFusion d'abord (bouton « Installer »).");
            return;
        }
        string launcher = FaceFusionSetup.WriteLauncher(cfg.FaceFusionDir, conda, cfg.FaceFusionModel);

        // Réutilise la mécanique des outils déposés : console, attente de l'interface, affichage dans la page.
        var tool = cfg.ImageTools.FirstOrDefault(t => string.Equals(t.Path, cfg.FaceFusionDir, StringComparison.OrdinalIgnoreCase));
        if (tool == null)
        {
            tool = new LocalTool { Name = "FaceFusion", Path = cfg.FaceFusionDir, Url = FaceFusionSetup.Url };
            cfg.ImageTools.Insert(0, tool);
        }
        tool.LaunchFile = launcher;
        _app.ScheduleSave();
        if (s_genRunning.TryGetValue(tool.Path, out var running) && IsAlive(running)) StopGenTool(tool);   // relance avec le nouveau modèle
        StartGenTool(tool);
    }
}
