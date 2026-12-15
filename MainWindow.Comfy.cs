using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using BureautiqueApp.PcTools;

namespace BureautiqueApp;

/// <summary>
/// Carte « ComfyUI » de la page IA Image Gen : création d'images en local.
/// Installation / mise à jour en un clic, téléchargement de modèles, lancement (l'interface s'ouvre dans la page).
/// </summary>
public partial class MainWindow
{
    private TextBlock? _cfStatus;
    private TextBlock? _cfTip;
    private ComboBox? _cfModels;
    private Button? _cfLaunch;
    private Button? _cfDownload;
    private CancellationTokenSource? _cfDownloadCts;

    private void InitComfyCard()
    {
        var cfg = _app.Config;
        if (cfg.ComfyDir.Length == 0) cfg.ComfyDir = ComfySetup.DefaultFolder;

        _cfStatus = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)FindResource("SubtleTextBrush") };
        _cfTip = new TextBlock { FontSize = 12, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("SubtleTextBrush") };
        _cfModels = new ComboBox { Width = 290, Margin = new Thickness(0, 0, 8, 0), ToolTip = "Modèle à télécharger (tu peux aussi en ajouter d'autres dans le dossier des modèles)" };
        FillComfyModels();
        _cfModels.SelectionChanged += (_, _) => ShowComfyTip();

        _cfLaunch = UiButton("Lancer", "", (_, _) => LaunchComfy(), accent: true);
        var install = UiButton("Installer / mettre à jour", "", (_, _) =>
        {
            ComfySetup.InstallOrUpdate(cfg.ComfyDir, GpuVendor.Current);
            _cfStatus!.Text = "Installation en cours dans la console… Reviens ici quand elle affiche « Terminé ».";
        });
        var folder = UiButton("Dossier…", "", (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Dossier d'installation de ComfyUI", InitialDirectory = Path.GetDirectoryName(cfg.ComfyDir) };
            if (dialog.ShowDialog(this) != true) return;
            // Dossier déjà installé (ex. une version portable existante) : on le prend tel quel. Sinon on installe dans un sous-dossier « comfyui ».
            cfg.ComfyDir = ComfySetup.IsInstalled(dialog.FolderName) || Path.GetFileName(dialog.FolderName).Equals("comfyui", StringComparison.OrdinalIgnoreCase)
                ? dialog.FolderName : Path.Combine(dialog.FolderName, "comfyui");
            _app.ScheduleSave();
            FillComfyModels();
            ShowComfyState();
        });
        var openModels = UiButton("Dossier des modèles", "", (_, _) =>
        {
            if (!ComfySetup.IsInstalled(cfg.ComfyDir)) { ShowComfyState("Installe ComfyUI d'abord."); return; }
            string dir = Path.Combine(ComfySetup.ModelsDir(cfg.ComfyDir), "checkpoints");
            Directory.CreateDirectory(dir);
            OpenShell(dir);
        });

        _cfDownload = UiButton("Télécharger", "", async (_, _) =>
        {
            if (_cfDownloadCts != null) { _cfDownloadCts.Cancel(); return; }   // le bouton sert aussi à annuler
            if (_cfModels.SelectedItem is not ComboBoxItem { Tag: ComfyModel model }) return;
            if (!ComfySetup.IsInstalled(cfg.ComfyDir)) { ShowComfyState("Installe ComfyUI d'abord."); return; }
            if (ComfySetup.HasModel(cfg.ComfyDir, model)) { ShowComfyState($"{model.FileName} est déjà là."); return; }

            var cts = _cfDownloadCts = new CancellationTokenSource();
            SetDownloadButton(downloading: true);
            var progress = new Progress<(long Done, long Total)>(p =>
            {
                double go = p.Done / 1073741824.0;
                _cfStatus!.Text = p.Total > 0
                    ? $"Téléchargement… {go:0.0} / {p.Total / 1073741824.0:0.0} Go ({100.0 * p.Done / p.Total:0} %)"
                    : $"Téléchargement… {go:0.0} Go";
            });
            string? error = await ComfySetup.DownloadModelAsync(cfg.ComfyDir, model, progress, cts.Token);
            _cfDownloadCts = null;
            cts.Dispose();
            SetDownloadButton(downloading: false);
            FillComfyModels(model);
            ShowComfyState(error == null ? $"{model.FileName} prêt. Choisis-le dans « Load Checkpoint » de ComfyUI." : "Échec : " + error);
        });
        var page = UiButton("Page du modèle", "", (_, _) =>
        {
            if (_cfModels.SelectedItem is ComboBoxItem { Tag: ComfyModel model }) OpenShell(model.Page);
        });

        var row1 = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        row1.Children.Add(_cfLaunch);
        row1.Children.Add(install);
        row1.Children.Add(folder);
        row1.Children.Add(openModels);

        var row2 = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        row2.Children.Add(_cfModels);
        row2.Children.Add(_cfDownload);
        row2.Children.Add(page);

        var title = new DockPanel();
        DockPanel.SetDock(_cfStatus, Dock.Right);
        title.Children.Add(_cfStatus);
        title.Children.Add(new TextBlock { Text = "ComfyUI (officiel)", FontWeight = FontWeights.SemiBold, FontSize = 14 });

        var stack = new StackPanel();
        stack.Children.Add(title);
        stack.Children.Add(UiHint("Création d'images en local, sur ta carte graphique : rien ne part sur Internet. Télécharge un modèle, lance, puis écris ta description dans le nœud de texte et clique sur « Run ». Tu peux aussi déposer d'autres modèles (.safetensors) dans le dossier des modèles.",
            new Thickness(0, 4, 0, 0)));
        stack.Children.Add(row1);
        stack.Children.Add(row2);
        stack.Children.Add(_cfTip);

        GenHeader.Children.Add(new Border { Style = (Style)FindResource("Card"), Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 14, 0, 0), Child = stack });
        ShowComfyState();
        ShowComfyTip();
    }

    private void FillComfyModels(ComfyModel? select = null)
    {
        if (_cfModels == null) return;
        var previous = select ?? (_cfModels.SelectedItem as ComboBoxItem)?.Tag as ComfyModel;
        _cfModels.Items.Clear();
        foreach (var m in ComfySetup.Models)
        {
            bool present = ComfySetup.HasModel(_app.Config.ComfyDir, m);
            _cfModels.Items.Add(new ComboBoxItem { Content = $"{(present ? "✓ " : "")}{m.Label} · {m.Size}", Tag = m });
        }
        _cfModels.SelectedItem = _cfModels.Items.Cast<ComboBoxItem>().FirstOrDefault(i => i.Tag == previous) ?? _cfModels.Items[0];
    }

    private void ShowComfyTip()
    {
        if (_cfTip == null || _cfModels?.SelectedItem is not ComboBoxItem { Tag: ComfyModel model }) return;
        _cfTip.Text = model.Tip;
    }

    private void SetDownloadButton(bool downloading)
    {
        if (_cfDownload == null) return;
        // Le contenu du bouton est construit par UiButton : on change juste son texte s'il y en a un.
        var label = FindTextBlock(_cfDownload.Content);
        if (label != null) label.Text = downloading ? "Annuler" : "Télécharger";
        if (_cfLaunch != null) _cfLaunch.IsEnabled = !downloading && ComfySetup.IsInstalled(_app.Config.ComfyDir);
    }

    private static TextBlock? FindTextBlock(object? content) => content switch
    {
        TextBlock t => t,
        Panel p => p.Children.OfType<TextBlock>().LastOrDefault(),
        _ => null,
    };

    private void ShowComfyState(string? message = null)
    {
        if (_cfStatus == null || _cfLaunch == null) return;
        string dir = _app.Config.ComfyDir;
        bool installed = ComfySetup.IsInstalled(dir);
        _cfLaunch.IsEnabled = installed && _cfDownloadCts == null;
        if (message != null) { _cfStatus.Text = message; return; }
        if (!installed) { _cfStatus.Text = $"Pas installé · {dir}"; return; }
        int count = ComfySetup.CountCheckpoints(dir);
        _cfStatus.Text = count == 0 ? $"Installé · aucun modèle encore · {dir}" : $"Installé · {count} modèle{(count > 1 ? "s" : "")} · {dir}";
    }

    private void LaunchComfy()
    {
        var cfg = _app.Config;
        if (!ComfySetup.IsInstalled(cfg.ComfyDir)) { ShowComfyState("Installe ComfyUI d'abord (bouton « Installer »)."); return; }
        if (ComfySetup.CountCheckpoints(cfg.ComfyDir) == 0) ShowComfyState("Aucun modèle : ComfyUI s'ouvrira, mais télécharge un modèle pour générer.");
        string launcher = ComfySetup.WriteLauncher(cfg.ComfyDir, GpuVendor.Current);

        // Même mécanique que les outils déposés : console, attente de l'interface, affichage dans la page.
        var tool = cfg.ImageTools.FirstOrDefault(t => string.Equals(t.Path, cfg.ComfyDir, StringComparison.OrdinalIgnoreCase));
        if (tool == null)
        {
            tool = new LocalTool { Name = "ComfyUI", Path = cfg.ComfyDir, Url = ComfySetup.Url };
            cfg.ImageTools.Insert(0, tool);
        }
        tool.LaunchFile = launcher;
        _app.ScheduleSave();
        if (s_genRunning.TryGetValue(tool.Path, out var running) && IsAlive(running)) { ConnectGen(tool.Url); return; }   // déjà lancé : on réaffiche son interface
        StartGenTool(tool);
    }

    private static void OpenShell(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); } catch { }
    }
}
