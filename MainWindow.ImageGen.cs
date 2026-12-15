using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace BureautiqueApp;

/// <summary>
/// Page « IA Image Gen » : un espace générique pour les outils d'IA locale (image / vidéo) qui ont une interface web.
/// On dépose un dossier ou un lanceur, « Lancer » l'ouvre dans sa propre console, et dès que son interface répond
/// elle s'affiche dans le launcher. Le lecteur web n'existe que quand la page est affichée.
/// </summary>
public partial class MainWindow
{
    // Les outils lancés continuent de tourner même si la fenêtre du launcher est fermée.
    private static readonly Dictionary<string, Process> s_genRunning = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HttpClient s_genHttp = new() { Timeout = TimeSpan.FromSeconds(1.5) };
    private WebView2? _genWeb;
    private bool _genExpanded;
    private CancellationTokenSource? _genWaitCts;

    private void InitImageGenPage()
    {
        GenUrlBox.Text = _app.Config.ImageGenUrl;
        InitComfyCard();
        InitFaceFusionCard();
        BuildGenTools();
    }

    private void UpdateImageGenPage(bool visible)
    {
        if (visible)
        {
            BuildGenTools();
            if (_genWeb == null && _app.Config.ImageGenUrl.Length > 0) _ = ConnectGenIfAliveAsync(_app.Config.ImageGenUrl);
        }
        else
        {
            CloseImageGenView();
        }
    }

    // =====================================================================
    //  Outils déposés
    // =====================================================================

    private void GenDrop_DragEnter(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        GenDropZone.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
        e.Handled = true;
    }

    private void GenDrop_DragLeave(object sender, DragEventArgs e) =>
        GenDropZone.BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));

    private void GenDrop_Drop(object sender, DragEventArgs e)
    {
        GenDrop_DragLeave(sender, e);
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
        foreach (var p in paths) AddGenTool(p);
    }

    private void GenBrowse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Dossier de l'outil d'IA locale" };
        if (dlg.ShowDialog(this) == true) AddGenTool(dlg.FolderName);
    }

    private void AddGenTool(string path)
    {
        if (_app.Config.ImageTools.Any(t => string.Equals(t.Path, path, StringComparison.OrdinalIgnoreCase))) return;
        var tool = LocalToolDetector.FromDrop(path);
        if (tool.LaunchFile.Length == 0)
        {
            // Pas de lanceur évident : on demande lequel utiliser.
            var pick = new Microsoft.Win32.OpenFileDialog
            {
                Title = $"Quel fichier lance « {tool.Name} » ?",
                Filter = "Lanceurs (*.bat;*.cmd;*.exe;*.ps1)|*.bat;*.cmd;*.exe;*.ps1",
                InitialDirectory = Directory.Exists(path) ? path : Path.GetDirectoryName(path) ?? "",
            };
            if (pick.ShowDialog(this) != true) return;
            tool.LaunchFile = pick.FileName;
        }
        _app.Config.ImageTools.Add(tool);
        _app.Config.Save();
        BuildGenTools();
    }

    private void BuildGenTools()
    {
        GenToolsPanel.Children.Clear();
        foreach (var tool in _app.Config.ImageTools) GenToolsPanel.Children.Add(BuildGenTile(tool));
        GenToolsPanel.Margin = new Thickness(0, 0, 0, _app.Config.ImageTools.Count > 0 ? 6 : 0);
    }

    private Border BuildGenTile(LocalTool tool)
    {
        bool running = s_genRunning.TryGetValue(tool.Path, out var proc) && IsAlive(proc);
        var panel = new StackPanel();

        var title = new DockPanel();
        var dot = new System.Windows.Shapes.Ellipse
        {
            Width = 8, Height = 8, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
            Fill = new SolidColorBrush(running ? Color.FromRgb(0x4A, 0xDE, 0x80) : Color.FromRgb(0x6B, 0x6B, 0x80)),
        };
        title.Children.Add(dot);
        title.Children.Add(new TextBlock { Text = tool.Name, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        panel.Children.Add(title);

        var info = new TextBlock
        {
            Text = (running ? "En marche · " : "") + tool.Url.Replace("http://", ""),
            FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(16, 2, 0, 8),
            ToolTip = $"{tool.LaunchFile}\n{tool.Url}",
        };
        info.SetResourceReference(TextBlock.ForegroundProperty, "SubtleTextBrush");
        panel.Children.Add(info);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var start = new Button { Content = running ? "Arrêter" : "Lancer", Padding = new Thickness(12, 4, 12, 4), FontSize = 12 };
        if (!running) start.SetResourceReference(StyleProperty, "AccentButton");
        start.Click += (_, _) => { if (running) StopGenTool(tool); else StartGenTool(tool); };
        buttons.Children.Add(start);
        buttons.Children.Add(GenIcon("", "Afficher son interface", () => ConnectGen(tool.Url)));
        buttons.Children.Add(GenIcon("", "Modifier (nom, lanceur, adresse)", () => EditGenTool(tool)));
        buttons.Children.Add(GenIcon("", "Ouvrir son dossier", () => OpenPath(Directory.Exists(tool.Path) ? tool.Path : Path.GetDirectoryName(tool.Path) ?? tool.Path)));
        buttons.Children.Add(GenIcon("", "Retirer de la liste (ne supprime aucun fichier)", () =>
        {
            _app.Config.ImageTools.Remove(tool);
            _app.Config.Save();
            BuildGenTools();
        }));
        panel.Children.Add(buttons);

        return new Border
        {
            Width = 300, Padding = new Thickness(12, 10, 10, 10), Margin = new Thickness(0, 0, 10, 10), CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1),
            Child = panel,
        };
    }

    private Button GenIcon(string glyph, string tip, Action action)
    {
        var b = new Button { Content = glyph, Width = 30, Height = 28, Margin = new Thickness(4, 0, 0, 0), ToolTip = tip };
        b.SetResourceReference(StyleProperty, "IconButton");
        b.Click += (_, _) => action();
        return b;
    }

    private static bool IsAlive(Process? p)
    {
        try { return p != null && !p.HasExited; } catch { return false; }
    }

    /// <summary>Lance l'outil dans sa propre console (on y voit ses messages), puis attend que son interface réponde.</summary>
    private void StartGenTool(LocalTool tool)
    {
        if (!File.Exists(tool.LaunchFile))
        {
            GenPlaceholderText.Text = $"Lanceur introuvable : {tool.LaunchFile}. Clique sur ✎ pour en choisir un autre.";
            GenPlaceholder.Visibility = Visibility.Visible;
            return;
        }
        string ext = Path.GetExtension(tool.LaunchFile).ToLowerInvariant();
        string dir = Path.GetDirectoryName(tool.LaunchFile) ?? tool.Path;
        var psi = ext switch
        {
            ".bat" or ".cmd" => new ProcessStartInfo("cmd.exe", $"/k \"\"{tool.LaunchFile}\"\""),
            ".ps1" => new ProcessStartInfo(LocalAi.LocalAiLauncher.PowerShellPath, $"-NoExit -ExecutionPolicy Bypass -File \"{tool.LaunchFile}\""),
            _ => new ProcessStartInfo(tool.LaunchFile),
        };
        psi.WorkingDirectory = dir;
        psi.UseShellExecute = false;
        psi.CreateNoWindow = false;
        try
        {
            var p = Process.Start(psi);
            if (p == null) return;
            s_genRunning[tool.Path] = p;
            p.EnableRaisingEvents = true;
            p.Exited += (_, _) => Dispatcher.BeginInvoke(new Action(BuildGenTools));
            BuildGenTools();
            _ = WaitForGenUiAsync(tool);
        }
        catch (Exception ex)
        {
            GenPlaceholderText.Text = "Impossible de lancer l'outil : " + ex.Message;
            GenPlaceholder.Visibility = Visibility.Visible;
        }
    }

    private void StopGenTool(LocalTool tool)
    {
        if (s_genRunning.Remove(tool.Path, out var p))
        {
            try { p.Kill(entireProcessTree: true); } catch { }
            p.Dispose();
        }
        BuildGenTools();
    }

    /// <summary>Attend (jusqu'à 10 min, le temps des téléchargements au premier lancement) que l'interface réponde.</summary>
    private async Task WaitForGenUiAsync(LocalTool tool)
    {
        _genWaitCts?.Cancel();
        var cts = _genWaitCts = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        GenPlaceholder.Visibility = Visibility.Visible;
        GenPlaceholderText.Text = $"« {tool.Name} » démarre… (sa console affiche la progression). L'interface s'ouvrira ici toute seule.";
        var candidates = new List<string> { tool.Url };
        candidates.AddRange(LocalToolDetector.CommonPorts.Select(port => $"http://127.0.0.1:{port}").Where(u => !string.Equals(u, tool.Url.TrimEnd('/'), StringComparison.OrdinalIgnoreCase)));

        while (!cts.IsCancellationRequested)
        {
            if (!s_genRunning.TryGetValue(tool.Path, out var p) || !IsAlive(p))
            {
                GenPlaceholderText.Text = $"« {tool.Name} » s'est arrêté. Regarde sa console pour l'erreur.";
                return;
            }
            foreach (var url in candidates)
            {
                if (await IsUpAsync(url))
                {
                    if (!string.Equals(tool.Url, url, StringComparison.OrdinalIgnoreCase))
                    {
                        tool.Url = url;
                        _app.Config.Save();
                        BuildGenTools();
                    }
                    ConnectGen(url);
                    return;
                }
            }
            try { await Task.Delay(2000, cts.Token); } catch (TaskCanceledException) { return; }
        }
    }

    private static async Task<bool> IsUpAsync(string url)
    {
        try
        {
            using var r = await s_genHttp.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
            return (int)r.StatusCode < 500;
        }
        catch
        {
            return false;
        }
    }

    private void EditGenTool(LocalTool tool)
    {
        var name = Microsoft.VisualBasic.Interaction.InputBox("Nom affiché :", "Modifier l'outil", tool.Name);
        if (name.Length == 0) return; // Annuler
        var url = Microsoft.VisualBasic.Interaction.InputBox("Adresse de son interface (ex. http://127.0.0.1:7860) :", "Modifier l'outil", tool.Url);
        if (url.Length == 0) return;
        if (MessageBox.Show(this, $"Lanceur actuel :\n{tool.LaunchFile}\n\nEn choisir un autre ?", "Modifier l'outil",
                            MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            var pick = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Lanceurs (*.bat;*.cmd;*.exe;*.ps1)|*.bat;*.cmd;*.exe;*.ps1",
                InitialDirectory = Path.GetDirectoryName(tool.LaunchFile) ?? "",
            };
            if (pick.ShowDialog(this) == true) tool.LaunchFile = pick.FileName;
        }
        tool.Name = name.Trim();
        tool.Url = NormalizeUrl(url);
        _app.Config.Save();
        BuildGenTools();
    }

    // =====================================================================
    //  Interface web de l'outil
    // =====================================================================

    private static string NormalizeUrl(string url)
    {
        url = url.Trim();
        if (url.Length > 0 && !url.Contains("://")) url = "http://" + url;
        return url;
    }

    private void GenConnect_Click(object sender, RoutedEventArgs e) => ConnectGen(GenUrlBox.Text);

    private void GenUrlBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ConnectGen(GenUrlBox.Text);
    }

    private async Task ConnectGenIfAliveAsync(string url)
    {
        if (await IsUpAsync(NormalizeUrl(url))) ConnectGen(url);
    }

    private async void ConnectGen(string url)
    {
        url = NormalizeUrl(url);
        if (url.Length == 0) return;
        GenUrlBox.Text = url;
        _app.Config.ImageGenUrl = url;
        _app.Config.Save();
        if (ImageGenPage.Visibility != Visibility.Visible) return;

        GenPlaceholder.Visibility = Visibility.Visible;
        GenPlaceholderText.Text = $"Connexion à {url}…";
        if (_genWeb == null)
        {
            var web = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, 14, 14, 22) };
            _genWeb = web;
            GenHost.Children.Add(web);
            try
            {
                string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BureautiqueApp", "WebView2");
                var env = await CoreWebView2Environment.CreateAsync(null, data);
                await web.EnsureCoreWebView2Async(env);
                if (_genWeb != web) return;
                web.CoreWebView2.Settings.IsStatusBarEnabled = false;
                web.CoreWebView2.NewWindowRequested += (_, e) => { e.Handled = true; OpenUrl(e.Uri); };
                web.CoreWebView2.NavigationCompleted += (_, e) =>
                {
                    GenPlaceholder.Visibility = e.IsSuccess ? Visibility.Collapsed : Visibility.Visible;
                    if (!e.IsSuccess)
                        GenPlaceholderText.Text = $"Rien ne répond à {GenUrlBox.Text}. L'outil est-il lancé ? Son adresse est écrite dans sa console (« Running on local URL: … »).";
                };
            }
            catch (WebView2RuntimeNotFoundException)
            {
                GenPlaceholderText.Text = "WebView2 manque : installe-le depuis IA locale → Dépendances, ou utilise le bouton « navigateur ».";
                return;
            }
            catch (Exception ex)
            {
                GenPlaceholderText.Text = "Affichage impossible : " + ex.Message;
                return;
            }
        }
        try { _genWeb.CoreWebView2?.Navigate(url); }
        catch (Exception ex) { GenPlaceholderText.Text = "Adresse invalide : " + ex.Message; }
    }

    private void GenReload_Click(object sender, RoutedEventArgs e)
    {
        if (_genWeb?.CoreWebView2 != null) _genWeb.CoreWebView2.Reload();
        else ConnectGen(GenUrlBox.Text);
    }

    private void GenOpenBrowser_Click(object sender, RoutedEventArgs e) => OpenUrl(NormalizeUrl(GenUrlBox.Text));

    private void GenExpand_Click(object sender, RoutedEventArgs e)
    {
        _genExpanded = !_genExpanded;
        var v = _genExpanded ? Visibility.Collapsed : Visibility.Visible;
        GenHeader.Visibility = v;
        GenDropZone.Visibility = v;
        GenExpandIcon.Text = _genExpanded ? "" : "";
    }

    /// <summary>Libère l'affichage web (les outils lancés continuent de tourner dans leur console).</summary>
    private void CloseImageGenView()
    {
        // L'attente d'un outil qui démarre continue : son interface s'affichera au retour sur la page.
        if (_genWeb == null) return;
        var web = _genWeb;
        _genWeb = null;
        GenHost.Children.Remove(web);
        try { web.Dispose(); } catch { }
        GenPlaceholder.Visibility = Visibility.Visible;
        GenPlaceholderText.Text = "En attente d'une adresse…";
    }
}
