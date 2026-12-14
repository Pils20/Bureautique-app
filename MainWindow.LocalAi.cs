using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using BureautiqueApp.LocalAi;

namespace BureautiqueApp;

/// <summary>
/// Onglet « IA locale » : profils LM Studio + Claude Code, bascule de modèle en un clic,
/// état en direct et terminal PowerShell intégré (plusieurs onglets).
/// </summary>
public partial class MainWindow
{
    private sealed class AiTab
    {
        public required TerminalSession Session { get; init; }
        public override string ToString() => (Session.IsClaude ? "✻ " : "› ") + Session.Title + (Session.HasExited ? " (terminé)" : "");
    }

    private readonly LmStudioService _lm = new();
    private readonly DispatcherTimer _aiTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly ObservableCollection<AiTab> _aiTabs = new();
    private TerminalPanel? _terminal;
    private List<LmModel> _aiModels = new();
    private List<LmLoaded> _aiLoaded = new();
    private bool _aiServerUp;
    private bool _aiStatusBusy;
    private bool _aiBusy;
    private bool _aiModelsLoaded;
    private bool _aiExpanded;
    private bool _aiUpdatingUi;
    private LocalAiProfile? _aiEditing; // profil ouvert dans l'éditeur (null = nouveau)

    private LocalAiSettings AiCfg => _app.Config.LocalAi;

    private void InitLocalAiPage()
    {
        AiCfg.EnsureDefaults();
        _lm.Port = AiCfg.Port;
        _lm.LmsCustomPath = AiCfg.LmsPath;
        _aiTimer.Tick += async (_, _) => await RefreshAiStatusAsync();
        AiTabs.ItemsSource = _aiTabs;
        AiAutoLoadSwitch.IsChecked = AiCfg.AutoLoadModel;
        TerminalSession.ListChanged += OnTerminalListChanged;
        LocalAiPage.SizeChanged += (_, _) => UpdateAiTopHeight();
        IsVisibleChanged += (_, _) => UpdateLocalAiPage(LocalAiPage.Visibility == Visibility.Visible);
        RefreshAiProfiles();
        UpdateAiFolder();
        RefreshAiTabs();
        _aiLogTimer.Tick += (_, _) => PollAiLog();
    }

    /// <summary>Appelé à chaque changement de page : on ne surveille LM Studio que si la page est affichée.</summary>
    private void UpdateLocalAiPage(bool visible)
    {
        if (visible && IsVisible)
        {
            EnsureTerminal();
            if (!_aiTimer.IsEnabled)
            {
                _aiTimer.Start();
                _ = RefreshAiStatusAsync();
            }
            if (!_aiModelsLoaded) _ = RefreshAiModelsAsync();
            if (!_aiDepsChecked) _ = RefreshAiDepsAsync();
            if (!_aiLogTimer.IsEnabled) { _aiLogTimer.Start(); PollAiLog(); }
            if (_terminal?.ActiveId != null) Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => _terminal?.FocusTerminal()));
        }
        else
        {
            _aiTimer.Stop();
            _aiLogTimer.Stop();
        }
    }

    private void CloseLocalAiPage()
    {
        _aiTimer.Stop();
        _aiLogTimer.Stop();
        TerminalSession.ListChanged -= OnTerminalListChanged;
        _terminal?.DisposeView(); // les sessions continuent : Claude Code n'est pas coupé quand tu fermes la fenêtre
        _terminal = null;
    }

    // =====================================================================
    //  Profils
    // =====================================================================

    private LocalAiProfile CurrentAiProfile =>
        AiCfg.Profiles.FirstOrDefault(p => p.Name == AiCfg.SelectedProfile) ?? AiCfg.Profiles[0];

    private void RefreshAiProfiles()
    {
        _aiUpdatingUi = true;
        AiProfilesList.ItemsSource = null;
        AiProfilesList.ItemsSource = AiCfg.Profiles;
        AiProfilesList.SelectedItem = CurrentAiProfile;
        _aiUpdatingUi = false;
        UpdateAiProfileInfo();
    }

    private void AiProfilesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_aiUpdatingUi || AiProfilesList.SelectedItem is not LocalAiProfile p) return;
        AiCfg.SelectedProfile = p.Name;
        _app.Config.Save();
        if (AiEditor.Visibility == Visibility.Visible) OpenAiEditor(p);
        UpdateAiProfileInfo();
    }

    private void UpdateAiProfileInfo()
    {
        var p = CurrentAiProfile;
        var m = _aiModels.FirstOrDefault(x => LmStudioService.SameModel(x.Key, p.Model));
        string model = m == null ? p.Model : $"{m.Display} · {m.Quant} · {m.SizeText}".Replace(" ·  ·", " ·").TrimEnd(' ', '·');
        string warn = "";
        if (_aiModelsLoaded && _aiModels.Count > 0 && m == null) warn = "   ⚠ modèle introuvable dans LM Studio";
        else if (m != null && m.MaxContext > 0 && p.Context > m.MaxContext) warn = $"   ⚠ ce modèle accepte {m.MaxContext:N0} tokens max";
        else if (p.Context < 32768) warn = "   ⚠ moins de 32k : trop petit pour Claude Code";
        string perm = p.PermissionMode switch { "bypassPermissions" => "tout autorisé", "default" => "tout demander", _ => "modifs auto" };
        AiProfileInfo.Text = $"{model}  ·  contexte {p.Context:N0} tokens  ·  délai {p.TimeoutMinutes} min  ·  {perm}{warn}";
        AiProfileInfo.Margin = new Thickness(2, AiCfg.Profiles.Count > 0 ? 0 : 6, 0, 0);
        UpdateAiLoadButton();
    }

    private void AiEditProfile_Click(object sender, RoutedEventArgs e)
    {
        if (AiEditor.Visibility == Visibility.Visible) { AiEditor.Visibility = Visibility.Collapsed; return; }
        OpenAiEditor(CurrentAiProfile);
    }

    private void AiNewProfile_Click(object sender, RoutedEventArgs e) => OpenAiEditor(null);

    private void OpenAiEditor(LocalAiProfile? p)
    {
        _aiEditing = p;
        var src = p ?? new LocalAiProfile { Name = UniqueAiName("Nouveau profil"), Model = CurrentAiProfile.Model };
        AiEditName.Text = src.Name;
        AiEditModel.Text = src.Model;
        AiEditContext.Text = src.Context.ToString();
        AiEditTimeout.Text = src.TimeoutMinutes.ToString();
        AiEditOutput.Text = src.MaxOutputTokens.ToString();
        AiEditPermission.ItemsSource = LocalAiProfile.PermissionModes.Select(m => m.Label).ToArray();
        int pi = Array.FindIndex(LocalAiProfile.PermissionModes, m => m.Mode == src.PermissionMode);
        AiEditPermission.SelectedIndex = pi >= 0 ? pi : 0;
        FillAiModelPicker();
        AiEditor.Visibility = Visibility.Visible;
        AiEditName.Focus();
    }

    private void FillAiModelPicker()
    {
        _aiUpdatingUi = true;
        AiEditModelPick.ItemsSource = _aiModels.Count == 0
            ? new[] { "(ouvre LM Studio pour voir tes modèles)" }
            : _aiModels.Select(m => $"{m.Display}  ·  {m.Quant}  ·  {m.SizeText}").ToArray();
        AiEditModelPick.SelectedIndex = -1;
        _aiUpdatingUi = false;
    }

    private void AiEditModelPick_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_aiUpdatingUi) return;
        int i = AiEditModelPick.SelectedIndex;
        if (i >= 0 && i < _aiModels.Count) AiEditModel.Text = _aiModels[i].Key;
    }

    private void AiEditPermission_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        AiEditPermissionHint.Text = AiEditPermission.SelectedIndex switch
        {
            0 => "Conseillé. Lit et modifie les fichiers du dossier de travail sans demander ; demande avant de lancer une commande.",
            1 => "⚠ Claude Code peut tout faire sans te demander (modifier, supprimer, lancer des commandes). Choisis un dossier de travail précis et garde ton projet sur Git.",
            _ => "Demande ton accord pour chaque modification et chaque commande.",
        };
    }

    private void AiContextPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string v }) AiEditContext.Text = v;
    }

    private void AiSaveProfile_Click(object sender, RoutedEventArgs e)
    {
        string name = AiEditName.Text.Trim();
        string model = AiEditModel.Text.Trim();
        if (name.Length == 0) { ShowAiStatus("Donne un nom au profil."); return; }
        if (model.Length == 0) { ShowAiStatus("Indique le modèle LM Studio (ou choisis-le dans la liste)."); return; }
        if (!int.TryParse(AiEditContext.Text.Replace(" ", "").Replace(" ", ""), out int ctx) || ctx < 4096)
        { ShowAiStatus("Contexte invalide (nombre de tokens, ex. 131072)."); return; }
        if (!int.TryParse(AiEditTimeout.Text, out int timeout) || timeout < 1) { ShowAiStatus("Délai invalide (en minutes)."); return; }
        if (!int.TryParse(AiEditOutput.Text.Replace(" ", ""), out int output) || output < 1024) { ShowAiStatus("Réponse max invalide (ex. 16384)."); return; }
        if (AiCfg.Profiles.Any(p => p != _aiEditing && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        { ShowAiStatus("Un autre profil porte déjà ce nom."); return; }

        var target = _aiEditing ?? new LocalAiProfile();
        target.Name = name;
        target.Model = model;
        target.Context = ctx;
        target.TimeoutMinutes = timeout;
        target.MaxOutputTokens = output;
        int perm = AiEditPermission.SelectedIndex;
        target.PermissionMode = LocalAiProfile.PermissionModes[perm >= 0 ? perm : 0].Mode;
        if (_aiEditing == null) AiCfg.Profiles.Add(target);
        AiCfg.SelectedProfile = name;
        _app.Config.Save();
        AiEditor.Visibility = Visibility.Collapsed;
        RefreshAiProfiles();
        ShowAiStatus($"Profil « {name} » enregistré.");
    }

    private void AiDuplicateProfile_Click(object sender, RoutedEventArgs e)
    {
        var copy = (_aiEditing ?? CurrentAiProfile).Clone();
        copy.Name = UniqueAiName(copy.Name + " (copie)");
        AiCfg.Profiles.Add(copy);
        AiCfg.SelectedProfile = copy.Name;
        _app.Config.Save();
        RefreshAiProfiles();
        OpenAiEditor(copy);
    }

    private void AiDeleteProfile_Click(object sender, RoutedEventArgs e)
    {
        if (_aiEditing == null) { AiEditor.Visibility = Visibility.Collapsed; return; }
        if (AiCfg.Profiles.Count <= 1) { ShowAiStatus("Il faut garder au moins un profil."); return; }
        AiCfg.Profiles.Remove(_aiEditing);
        AiCfg.SelectedProfile = AiCfg.Profiles[0].Name;
        _app.Config.Save();
        AiEditor.Visibility = Visibility.Collapsed;
        RefreshAiProfiles();
    }

    private void AiCancelEdit_Click(object sender, RoutedEventArgs e) => AiEditor.Visibility = Visibility.Collapsed;

    private string UniqueAiName(string baseName)
    {
        string name = baseName;
        for (int i = 2; AiCfg.Profiles.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); i++) name = $"{baseName} {i}";
        return name;
    }

    // =====================================================================
    //  Dossier de travail
    // =====================================================================

    private void UpdateAiFolder()
    {
        AiFolderText.Text = AiCfg.WorkingFolder;
        AiFolderText.ToolTip = AiCfg.WorkingFolder;
    }

    private void AiFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Dossier où Claude Code va travailler",
            InitialDirectory = Directory.Exists(AiCfg.WorkingFolder) ? AiCfg.WorkingFolder : "",
        };
        if (dlg.ShowDialog(this) != true) return;
        AiCfg.WorkingFolder = dlg.FolderName;
        _app.Config.Save();
        UpdateAiFolder();
    }

    // =====================================================================
    //  État en direct (toutes les 2 s, seulement quand la page est affichée)
    // =====================================================================

    private async Task RefreshAiStatusAsync()
    {
        if (_aiStatusBusy) return;
        _aiStatusBusy = true;
        try
        {
            _aiServerUp = await _lm.IsServerUpAsync();
            _aiLoaded = _aiServerUp ? await _lm.GetLoadedAsync() : new List<LmLoaded>();

            AiServerDot.Fill = new SolidColorBrush(_aiServerUp ? Color.FromRgb(0x4A, 0xDE, 0x80) : Color.FromRgb(0x6B, 0x6B, 0x80));
            AiServerText.Text = _aiServerUp ? $"En marche · port {AiCfg.Port}" : "Arrêté";
            AiServerButton.Content = _aiServerUp ? "Arrêter" : "Démarrer";

            if (_aiLoaded.Count == 0)
            {
                AiLoadedText.Text = _aiServerUp ? "Aucun" : "—";
                AiLoadedInfo.Text = _aiServerUp ? "« Charger ce modèle » ou « Lancer Claude Code »" : "";
            }
            else
            {
                var l = _aiLoaded[0];
                var m = _aiModels.FirstOrDefault(x => LmStudioService.SameModel(x.Key, l.Key));
                AiLoadedText.Text = m?.Display ?? l.Key;
                string ctx = l.Context is int c ? $"{c:N0} tokens" : "contexte ?";
                AiLoadedInfo.Text = string.Join("  ·  ", new[] { m?.Quant, ctx, _aiLoaded.Count > 1 ? $"+{_aiLoaded.Count - 1} autre(s)" : null }
                                                     .Where(x => !string.IsNullOrEmpty(x)));
            }

            var snap = await _monitor.ReadAsync();
            double vramTotal = _hardware?.GpuVramGb ?? 16;
            if (snap.VramUsedGb is double vram)
            {
                AiVramText.Text = $"{vram:0.0} / {vramTotal:0} Go";
                SetAiBar(AiVramBar, vram / vramTotal);
            }
            AiRamText.Text = $"{snap.RamUsedGb:0.0} / {snap.RamTotalGb:0} Go";
            SetAiBar(AiRamBar, snap.RamTotalGb > 0 ? snap.RamUsedGb / snap.RamTotalGb : 0);
            AiGpuText.Text = snap.GpuPercent is double g ? $"GPU {g:0} %" : "GPU —";
            AiCpuText.Text = snap.CpuPercent is double cpu ? $"CPU {cpu:0} %" : "";
            UpdateAiLoadButton();
        }
        catch
        {
            // On réessaie au prochain tour.
        }
        finally
        {
            _aiStatusBusy = false;
        }
    }

    private static void SetAiBar(Grid bar, double ratio)
    {
        ratio = Math.Clamp(double.IsFinite(ratio) ? ratio : 0, 0, 1);
        bar.ColumnDefinitions[0].Width = new GridLength(ratio, GridUnitType.Star);
        bar.ColumnDefinitions[1].Width = new GridLength(1 - ratio, GridUnitType.Star);
    }

    /// <summary>Le modèle du profil est-il déjà chargé avec le bon contexte ?</summary>
    private bool IsAiProfileLoaded(LocalAiProfile p) =>
        _aiLoaded.Count == 1 && LmStudioService.SameModel(_aiLoaded[0].Key, p.Model)
        && (_aiLoaded[0].Context == null || _aiLoaded[0].Context == p.Context);

    private void UpdateAiLoadButton()
    {
        bool loaded = IsAiProfileLoaded(CurrentAiProfile);
        AiLoadButton.IsEnabled = !_aiBusy;
        AiLaunchButton.IsEnabled = !_aiBusy;
        AiUnloadButton.IsEnabled = !_aiBusy && _aiLoaded.Count > 0;
        AiLoadButton.ToolTip = loaded ? "Déjà chargé avec le bon contexte (clique pour recharger)" :
            "Décharge le modèle actuel et charge celui du profil, avec son contexte";
    }

    private async Task RefreshAiModelsAsync()
    {
        _aiModelsLoaded = true;
        if (_lm.LmsPath == null)
        {
            AiModelsToggleText.Text = "Modèles installés (lms.exe introuvable)";
            _aiModels = new();
            _aiModelsReady = true;
            BuildAiModelsPanel();
            _ = RefreshAiDepsAsync();
            return;
        }
        AiModelsToggleText.Text = "Modèles installés (lecture…)";
        _aiModels = await _lm.ListModelsAsync();
        _aiModelsReady = true;
        AiModelsToggleText.Text = $"Modèles installés ({_aiModels.Count})";
        CreateProfilesFromModelsIfNeeded();
        BuildAiModelsPanel();
        _ = RefreshAiDepsAsync();
        UpdateAiProfileInfo();
        if (AiEditor.Visibility == Visibility.Visible) FillAiModelPicker();
    }

    private void AiModelsToggle_Click(object sender, RoutedEventArgs e)
    {
        bool open = AiModelsArea.Visibility != Visibility.Visible;
        AiModelsArea.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        AiModelsToggleIcon.Text = open ? "" : "";
        if (open) _ = RefreshAiModelsAsync();
    }

    /// <summary>Une ligne par modèle : nom, quantification, taille, contexte max, + boutons.</summary>
    private void BuildAiModelsPanel()
    {
        var snap = _monitor.Read();
        AiModelAdvice.Text = LmStudioFiles.Recommendation(_hardware?.GpuVramGb ?? 8, snap.RamTotalGb).Text;
        AiModelsPanel.Children.Clear();
        if (_aiModels.Count == 0)
        {
            AiModelsPanel.Children.Add(new TextBlock
            {
                Text = _lm.LmsPath == null
                    ? "L'outil « lms » de LM Studio est introuvable. Ouvre LM Studio une fois (il s'installe tout seul dans .lmstudio\\bin)."
                    : "Aucun modèle trouvé. Télécharge-en un dans LM Studio (onglet Model Search).",
                Foreground = (Brush)FindResource("SubtleTextBrush"),
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
            });
            return;
        }
        foreach (var m in _aiModels)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var border = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF)),
                Padding = new Thickness(12, 8, 8, 8),
                Child = row,
            };

            var info = new StackPanel();
            info.Children.Add(new TextBlock { Text = m.Display, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            var details = new List<string> { m.Key };
            if (m.Params.Length > 0) details.Add(m.Params);
            if (m.Quant.Length > 0) details.Add(m.Quant);
            if (m.SizeText.Length > 0) details.Add(m.SizeText);
            if (m.MaxContext > 0) details.Add($"contexte max {m.MaxContext:N0}");
            if (m.SizeBytes > 45e9) details.Add("⚠ lourd pour 16 Go de VRAM + 64 Go de RAM");
            info.Children.Add(new TextBlock
            {
                Text = string.Join("  ·  ", details),
                FontSize = 11,
                Foreground = (Brush)FindResource("SubtleTextBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 2, 0, 0),
            });
            row.Children.Add(info);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var load = new Button { Content = "Charger", Padding = new Thickness(10, 4, 10, 4), FontSize = 12, Margin = new Thickness(8, 0, 0, 0),
                                    ToolTip = $"Charger avec le contexte du profil actuel ({CurrentAiProfile.Context:N0} tokens)" };
            load.Click += async (_, _) => await SwitchAiModelAsync(m.Key, CurrentAiProfile.Context);
            var make = new Button { Content = "Créer un profil", Padding = new Thickness(10, 4, 10, 4), FontSize = 12, Margin = new Thickness(6, 0, 0, 0) };
            make.Click += (_, _) =>
            {
                OpenAiEditor(null);
                AiEditName.Text = UniqueAiName(m.Display);
                AiEditModel.Text = m.Key;
            };
            var delete = new Button { Content = "\uE74D", Style = (Style)FindResource("IconButton"), Width = 32, Margin = new Thickness(6, 0, 0, 0),
                                      ToolTip = "Supprimer ce modèle du disque (va dans la corbeille)" };
            delete.Click += async (_, _) => await DeleteAiModelAsync(m);
            buttons.Children.Add(load);
            buttons.Children.Add(make);
            buttons.Children.Add(delete);
            Grid.SetColumn(buttons, 1);
            row.Children.Add(buttons);
            AiModelsPanel.Children.Add(border);
        }
    }

    // =====================================================================
    //  Actions LM Studio
    // =====================================================================

    private void ShowAiStatus(string text)
    {
        AiStatusText.Text = text;
        AiStatusText.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    private async Task<bool> SwitchAiModelAsync(string key, int context)
    {
        if (_aiBusy) return false;
        if (_lm.LmsPath == null)
        {
            ShowAiStatus("lms.exe introuvable : charge le modèle à la main dans LM Studio (Context Length = " + context + ").");
            return false;
        }
        _aiBusy = true;
        UpdateAiLoadButton();
        try
        {
            bool done = false; // un message de progression en retard ne doit pas écraser le résultat
            var progress = new Progress<string>(t => { if (!done) ShowAiStatus(t); });
            var r = await _lm.SwitchModelAsync(key, context, ((IProgress<string>)progress).Report, CancellationToken.None);
            done = true;
            if (r.Ok)
            {
                ShowAiStatus($"✓ {key} chargé avec {context:N0} tokens de contexte.");
                _lm.InvalidateLoaded();
                await RefreshAiStatusAsync();
                return true;
            }
            string detail = LmStudioService.StripAnsi(r.Output).Trim();
            if (detail.Length > 300) detail = detail[^300..];
            ShowAiStatus("✗ Échec du chargement. " + detail + (detail.Contains("memory", StringComparison.OrdinalIgnoreCase)
                ? "  → Pas assez de mémoire : baisse le contexte ou prends le Q4." : ""));
            return false;
        }
        finally
        {
            _aiBusy = false;
            UpdateAiLoadButton();
        }
    }

    private async void AiLoadModel_Click(object sender, RoutedEventArgs e)
    {
        var p = CurrentAiProfile;
        await SwitchAiModelAsync(p.Model, p.Context);
    }

    private async void AiUnload_Click(object sender, RoutedEventArgs e)
    {
        if (_aiBusy) return;
        _aiBusy = true;
        UpdateAiLoadButton();
        ShowAiStatus("Déchargement…");
        var r = await _lm.UnloadAllAsync();
        ShowAiStatus(r.Ok ? "✓ Modèle déchargé : VRAM et RAM libérées." : "✗ " + LmStudioService.StripAnsi(r.Output).Trim());
        _aiBusy = false;
        _lm.InvalidateLoaded();
        await RefreshAiStatusAsync();
    }

    private async void AiServer_Click(object sender, RoutedEventArgs e)
    {
        if (_aiBusy) return;
        _aiBusy = true;
        AiServerButton.IsEnabled = false;
        ShowAiStatus(_aiServerUp ? "Arrêt du serveur…" : "Démarrage du serveur…");
        var r = _aiServerUp ? await _lm.StopServerAsync() : await _lm.StartServerAsync();
        ShowAiStatus(r.Ok ? "" : "✗ " + LmStudioService.StripAnsi(r.Output).Trim());
        AiServerButton.IsEnabled = true;
        _aiBusy = false;
        await RefreshAiStatusAsync();
    }

    private void AiAutoLoad_Click(object sender, RoutedEventArgs e)
    {
        AiCfg.AutoLoadModel = AiAutoLoadSwitch.IsChecked == true;
        _app.Config.Save();
    }

    // =====================================================================
    //  Lancement : Claude Code / PowerShell / fenêtre séparée
    // =====================================================================

    private async void AiLaunchClaude_Click(object sender, RoutedEventArgs e)
    {
        var p = CurrentAiProfile;
        string? claude = LocalAiLauncher.FindClaude(AiCfg.ClaudePath);
        if (claude == null)
        {
            ShowAiStatus("claude.exe introuvable (attendu dans .local\\bin). Installe Claude Code, puis réessaie.");
            return;
        }
        if (!Directory.Exists(AiCfg.WorkingFolder))
        {
            ShowAiStatus("Le dossier de travail n'existe plus : choisis-en un autre avec « Changer… ».");
            return;
        }

        // Sans le bon modèle déjà chargé, LM Studio le chargerait tout seul… avec un petit contexte → erreurs.
        if (AiCfg.AutoLoadModel)
        {
            await RefreshAiStatusAsync();
            if (!IsAiProfileLoaded(p) && !await SwitchAiModelAsync(p.Model, p.Context)) return;
        }
        StartAiSession(p, claude, startClaude: true);
    }

    private void AiShell_Click(object sender, RoutedEventArgs e)
    {
        StartAiSession(CurrentAiProfile, LocalAiLauncher.FindClaude(AiCfg.ClaudePath), startClaude: false);
    }

    private void AiExternal_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            LocalAiLauncher.StartExternal(CurrentAiProfile, AiCfg.Port, LocalAiLauncher.FindClaude(AiCfg.ClaudePath), AiCfg.WorkingFolder);
            ShowAiStatus("Fenêtre séparée ouverte. (Pense à charger le modèle avant, ou laisse Claude Code attendre.)");
        }
        catch (Exception ex)
        {
            ShowAiStatus("✗ " + ex.Message);
        }
    }

    private void StartAiSession(LocalAiProfile p, string? claude, bool startClaude, string? title = null, string? folder = null)
    {
        folder ??= AiCfg.WorkingFolder;
        string cmd = $"\"{LocalAiLauncher.PowerShellPath}\" {LocalAiLauncher.PowerShellArguments(p, claude, startClaude)}";
        title ??= (startClaude ? p.Name : "PowerShell") + " · " + (Path.GetFileName(folder.TrimEnd('\\')) is { Length: > 0 } f ? f : folder);
        try
        {
            EnsureTerminal();
            var session = TerminalSession.Start(title, startClaude, cmd, folder,
                                                LocalAiLauncher.Environment(p, AiCfg.Port),
                                                TerminalPanel.Cols, TerminalPanel.Rows);
            _terminal?.Attach(session);
            RefreshAiTabs();
            SelectAiTab(session.Id);
            if (startClaude) ShowAiStatus($"Claude Code lancé avec « {p.Name} ». Maj+Entrée = nouvelle ligne, Ctrl+V / clic droit = coller.");
        }
        catch (Exception ex)
        {
            ShowAiStatus("✗ Impossible d'ouvrir le terminal : " + ex.Message);
        }
    }

    // =====================================================================
    //  Terminal et onglets
    // =====================================================================

    private void EnsureTerminal()
    {
        if (_terminal != null) return;
        _terminal = new TerminalPanel(AiCfg.FontSize);
        _terminal.Failed += msg =>
        {
            AiPlaceholderText.Text = msg;
            AiTerminalPlaceholder.Visibility = Visibility.Visible;
            AiTerminalHost.Visibility = Visibility.Collapsed;
        };
        _terminal.FontSizeChanged += size =>
        {
            AiCfg.FontSize = size;
            _app.Config.Save();
        };
        AiTerminalHost.Children.Add(_terminal);
        // Sessions encore ouvertes (fenêtre fermée puis rouverte) : on restaure leur écran.
        foreach (var s in TerminalSession.All) _terminal.Attach(s);
        var first = _aiTabs.FirstOrDefault();
        if (first != null) SelectAiTab(first.Session.Id);
    }

    private void OnTerminalListChanged() => Dispatcher.BeginInvoke(new Action(RefreshAiTabs));

    private void RefreshAiTabs()
    {
        int? selected = (AiTabs.SelectedItem as AiTab)?.Session.Id ?? _terminal?.ActiveId;
        var all = TerminalSession.All;
        _aiUpdatingUi = true;
        _aiTabs.Clear();
        foreach (var s in all) _aiTabs.Add(new AiTab { Session = s });
        AiTabs.SelectedItem = _aiTabs.FirstOrDefault(t => t.Session.Id == selected) ?? _aiTabs.LastOrDefault();
        _aiUpdatingUi = false;

        bool any = _aiTabs.Count > 0;
        AiTerminalPlaceholder.Visibility = any ? Visibility.Collapsed : Visibility.Visible;
        if (any && _terminal != null && AiTabs.SelectedItem is AiTab t && _terminal.ActiveId != t.Session.Id)
            _terminal.Show(t.Session.Id);
    }

    private void SelectAiTab(int id)
    {
        var tab = _aiTabs.FirstOrDefault(t => t.Session.Id == id);
        if (tab == null) return;
        _aiUpdatingUi = true;
        AiTabs.SelectedItem = tab;
        _aiUpdatingUi = false;
        _terminal?.Show(id);
        AiTerminalPlaceholder.Visibility = Visibility.Collapsed;
    }

    private void AiTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_aiUpdatingUi || AiTabs.SelectedItem is not AiTab t) return;
        _terminal?.Show(t.Session.Id);
    }

    private TerminalSession? ActiveAiSession => (AiTabs.SelectedItem as AiTab)?.Session;

    private void AiClearTerminal_Click(object sender, RoutedEventArgs e)
    {
        if (ActiveAiSession is { } s) _terminal?.Clear(s.Id);
    }

    private void AiCloseSession_Click(object sender, RoutedEventArgs e)
    {
        if (ActiveAiSession is not { } s) return;
        if (s.IsClaude && !s.HasExited &&
            MessageBox.Show(this, "Fermer cet onglet arrête Claude Code (la conversation en cours sera perdue). Continuer ?",
                            "IA locale", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        _terminal?.Remove(s.Id);
        s.Dispose();
    }

    /// <summary>Relance l'onglet avec la même commande, le même dossier et les mêmes réglages.</summary>
    private void AiRestartSession_Click(object sender, RoutedEventArgs e)
    {
        if (ActiveAiSession is not { } s) return;
        _terminal?.Remove(s.Id);
        s.Dispose();
        try
        {
            var n = TerminalSession.Start(s.Title, s.IsClaude, s.CommandLine, s.WorkingDirectory, s.Environment,
                                          TerminalPanel.Cols, TerminalPanel.Rows);
            _terminal?.Attach(n);
            RefreshAiTabs();
            SelectAiTab(n.Id);
        }
        catch (Exception ex)
        {
            ShowAiStatus("✗ " + ex.Message);
        }
    }

    // =====================================================================
    //  Mise en page
    // =====================================================================

    private void AiExpand_Click(object sender, RoutedEventArgs e)
    {
        _aiExpanded = !_aiExpanded;
        AiTopScroll.Visibility = _aiExpanded ? Visibility.Collapsed : Visibility.Visible;
        AiSubtitle.Visibility = _aiExpanded ? Visibility.Collapsed : Visibility.Visible;
        AiExpandText.Text = _aiExpanded ? "Afficher les réglages" : "Agrandir le terminal";
        AiExpandIcon.Text = _aiExpanded ? "" : "";
        _terminal?.FocusTerminal();
    }

    /// <summary>Le haut de la page défile s'il est trop grand : le terminal garde toujours au moins 220 px.</summary>
    private void UpdateAiTopHeight()
    {
        // Place réservée en bas : terminal (160 min) + barre + suivi LM Studio (sa hauteur actuelle) + marges.
        double log = _aiLogCollapsed ? 40 : Math.Max(40, AiLogRow.ActualHeight > 0 ? AiLogRow.ActualHeight : AiLogRow.Height.Value);
        double bottom = 160 + 8 + log + 24;
        AiTopScroll.MaxHeight = Math.Max(90, LocalAiPage.ActualHeight - AiHeader.ActualHeight - bottom);
    }

    private void AiLogSplitter_DragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e) => UpdateAiTopHeight();

    // =====================================================================
    //  Optimisation VRAM + test de vitesse
    // =====================================================================

    private void AiTuneToggle_Click(object sender, RoutedEventArgs e)
    {
        bool open = AiTunePanel.Visibility != Visibility.Visible;
        AiTunePanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        AiTuneToggleIcon.Text = open ? "\uE70E" : "\uE70D";
        if (!open) return;
        AiMoeCurrent.Text = AiCfg.MoeCpuLayers.ToString();
        AiMoeMax.Text = AiCfg.MoeMaxLayers.ToString();
        UpdateAiMargin();
        BuildAiBenchList();
    }

    private void AiMargin_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string t } && double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v))
        {
            AiCfg.VramMarginGb = v;
            _app.Config.Save();
            UpdateAiMargin();
        }
    }

    private void UpdateAiMargin() => AiMarginText.Text = $"→ {AiCfg.VramMarginGb:0.0} Go gardés libres";

    private bool ReadAiMoeInputs()
    {
        if (!int.TryParse(AiMoeMax.Text.Trim(), out int max) || max < 1 || max > 200)
        { ShowAiTune("Maximum du curseur invalide (regarde tout à droite du curseur dans LM Studio, ex. 41).", true); return false; }
        if (!int.TryParse(AiMoeCurrent.Text.Trim(), out int cur) || cur < 0 || cur > max)
        { ShowAiTune($"Réglage actuel invalide (entre 0 et {max}).", true); return false; }
        AiCfg.MoeMaxLayers = max;
        AiCfg.MoeCpuLayers = cur;
        _app.Config.Save();
        return true;
    }

    private void ShowAiTune(string text, bool error = false)
    {
        AiTuneResult.Text = text;
        AiTuneResult.Foreground = error ? new SolidColorBrush(Color.FromRgb(0xF0, 0x70, 0x7A)) : (Brush)FindResource("TextBrush");
        AiTuneResult.Visibility = Visibility.Visible;
    }

    /// <summary>VRAM moyenne sur quelques secondes (le modèle doit être chargé et au repos).</summary>
    private async Task<double?> MeasureVramAsync()
    {
        var values = new List<double>();
        for (int i = 0; i < 4; i++)
        {
            if (_monitor.Read().VramUsedGb is double v) values.Add(v);
            await Task.Delay(700);
        }
        return values.Count > 0 ? values.Average() : null;
    }

    private async void AiMeasure_Click(object sender, RoutedEventArgs e)
    {
        if (_aiBusy || !ReadAiMoeInputs()) return;
        var p = CurrentAiProfile;
        AiMeasureButton.IsEnabled = false;
        try
        {
            await RefreshAiStatusAsync();
            if (!IsAiProfileLoaded(p))
            {
                ShowAiTune("Chargement du modèle du profil avant la mesure…");
                if (!await SwitchAiModelAsync(p.Model, p.Context)) { ShowAiTune("Impossible de charger le modèle : mesure annulée.", true); return; }
                await Task.Delay(1500);
            }
            ShowAiTune("Mesure de la VRAM (3 secondes, ne lance rien de lourd)…");
            double? vram = await MeasureVramAsync();
            if (vram == null) { ShowAiTune("Impossible de lire la VRAM sur ce PC.", true); return; }

            var m = _aiModels.FirstOrDefault(x => LmStudioService.SameModel(x.Key, p.Model));
            double size = m != null && m.SizeBytes > 0 ? m.SizeBytes / 1e9 : 40;
            double total = _hardware?.GpuVramGb ?? 16;
            var advice = VramAdvisor.Compute(vram.Value, total, AiCfg.VramMarginGb, AiCfg.MoeCpuLayers, AiCfg.MoeMaxLayers, size);

            string steps = advice.Recommended != AiCfg.MoeCpuLayers
                ? $"\n\nÀ faire : LM Studio → ton modèle → Load → « Number of layers for which to force MoE weights onto CPU » = {advice.Recommended} → « Reload to apply changes ». " +
                  "Puis écris la nouvelle valeur dans « Réglage actuel » et reclique « Mesurer » pour vérifier."
                : "";
            ShowAiTune($"VRAM mesurée : {vram:0.0} / {total:0} Go (modèle chargé).\n{advice.Message}{steps}");
        }
        finally
        {
            AiMeasureButton.IsEnabled = true;
        }
    }

    private async void AiBench_Click(object sender, RoutedEventArgs e)
    {
        if (_aiBusy || !ReadAiMoeInputs()) return;
        var p = CurrentAiProfile;
        _aiBusy = true;
        AiBenchButton.IsEnabled = false;
        UpdateAiLoadButton();
        try
        {
            await RefreshAiStatusAsync();
            if (!IsAiProfileLoaded(p))
            {
                _aiBusy = false;
                ShowAiTune("Chargement du modèle du profil avant le test…");
                bool ok = await SwitchAiModelAsync(p.Model, p.Context);
                _aiBusy = true;
                if (!ok) { ShowAiTune("Impossible de charger le modèle : test annulé.", true); return; }
            }
            string model = _aiLoaded.FirstOrDefault()?.Key ?? p.Model;
            var progress = new Progress<string>(t => ShowAiTune(t));
            var r = await LmBenchmark.RunAsync(AiCfg.Port, model, ((IProgress<string>)progress).Report, CancellationToken.None);
            r.Profile = p.Name;
            r.MoeCpuLayers = AiCfg.MoeCpuLayers;
            r.VramGb = _monitor.Read().VramUsedGb ?? 0;
            AiCfg.Benchmarks.Insert(0, r);
            if (AiCfg.Benchmarks.Count > 10) AiCfg.Benchmarks.RemoveRange(10, AiCfg.Benchmarks.Count - 10);
            _app.Config.Save();
            await Task.Delay(50); // laisse passer le dernier message de progression
            ShowAiTune($"✓ Lecture {r.PromptTps:0} tokens/s ({r.PromptTokens} tokens en {r.FirstTokenSeconds:0.0} s) · écriture {r.GenTps:0.0} tokens/s. " +
                       "La lecture compte le plus pour analyser un dossier, l'écriture pour la vitesse des réponses.");
            BuildAiBenchList();
        }
        catch (Exception ex)
        {
            ShowAiTune("✗ Test impossible : " + ex.Message, true);
        }
        finally
        {
            _aiBusy = false;
            AiBenchButton.IsEnabled = true;
            UpdateAiLoadButton();
        }
    }

    private void BuildAiBenchList()
    {
        AiBenchList.Children.Clear();
        if (AiCfg.Benchmarks.Count == 0)
        {
            AiBenchList.Children.Add(new TextBlock { Text = "Aucun test pour l'instant.", FontSize = 12, Foreground = (Brush)FindResource("SubtleTextBrush"), Margin = new Thickness(2, 0, 0, 0) });
            return;
        }
        double best = AiCfg.Benchmarks.Max(b => b.GenTps);
        foreach (var b in AiCfg.Benchmarks)
            AiBenchList.Children.Add(new TextBlock
            {
                Text = (b.GenTps >= best && best > 0 ? "★ " : "   ") + b.Summary,
                FontSize = 12, Margin = new Thickness(2, 0, 0, 3), TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = b.GenTps >= best ? (Brush)FindResource("TextBrush") : (Brush)FindResource("SubtleTextBrush"),
            });
    }


    // =====================================================================
    //  Dépendances requises
    // =====================================================================

    private bool _aiDepsChecked;
    private bool _aiModelsReady; // la liste des modèles a été lue au moins une fois
    private bool _aiDepsBusy;

    private void AiDepsRefresh_Click(object sender, RoutedEventArgs e)
    {
        _ = RefreshAiDepsAsync();
        _ = RefreshAiModelsAsync();
    }

    private async Task RefreshAiDepsAsync()
    {
        if (_aiDepsBusy) return;
        _aiDepsBusy = true;
        _aiDepsChecked = true;
        try
        {
            int? count = _aiModelsReady ? _aiModels.Count : null;
            string lms = AiCfg.LmsPath, claude = AiCfg.ClaudePath;
            var deps = await Task.Run(() => Dependencies.Check(lms, claude, count));
            BuildAiDeps(deps);
        }
        finally
        {
            _aiDepsBusy = false;
        }
    }

    private void BuildAiDeps(List<DependencyStatus> deps)
    {
        AiDepsPanel.Children.Clear();
        var green = Color.FromRgb(0x4A, 0xDE, 0x80);
        var red = Color.FromRgb(0xF0, 0x50, 0x5A);
        var grey = Color.FromRgb(0x8A, 0x8A, 0xA0);

        foreach (var d in deps)
        {
            var c = d.Found ? green : d.Required ? red : grey;
            var row = new Grid { Width = 330, Margin = new Thickness(0, 0, 12, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            // Pastille ronde verte (✓) ou rouge (✗)
            var badge = new Border
            {
                Width = 26, Height = 26, CornerRadius = new CornerRadius(13), VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.FromArgb(0x33, c.R, c.G, c.B)),
                BorderBrush = new SolidColorBrush(c), BorderThickness = new Thickness(1.5),
                Child = new TextBlock
                {
                    Text = d.Found ? "" : "", FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 12,
                    Foreground = new SolidColorBrush(c), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                },
            };
            row.Children.Add(badge);

            var text = new StackPanel { Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock
            {
                Text = d.Name + (d.Required ? "" : "  (optionnel)"), FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis,
            });
            text.Children.Add(new TextBlock
            {
                Text = d.Found ? d.Detail : (d.Required ? "Manquant · " : "Absent · ") + d.Detail,
                FontSize = 11, Foreground = (Brush)FindResource("SubtleTextBrush"), TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = d.Detail,
            });
            Grid.SetColumn(text, 1);
            row.Children.Add(text);

            Button? action = null;
            if (!d.Found && (d.InstallCommand != null || d.Website != null))
            {
                action = new Button { Content = "Installer…", Padding = new Thickness(10, 3, 10, 3), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
                action.Click += (_, _) => InstallAiDependency(d);
            }
            else if (!d.Found && d.Key == "model")
            {
                action = new Button { Content = "Télécharger…", Padding = new Thickness(10, 3, 10, 3), FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
                action.Click += (_, _) =>
                {
                    if (AiModelsArea.Visibility != Visibility.Visible) AiModelsToggle_Click(AiModelsToggle, new RoutedEventArgs());
                    AiDownloadQuery.Focus();
                };
            }
            else if (d.Found && d.OpenPath != null)
            {
                action = new Button { Content = "", Style = (Style)FindResource("IconButton"), Width = 30, ToolTip = "Ouvrir" };
                action.Click += (_, _) => OpenPath(d.OpenPath);
            }
            if (action != null)
            {
                Grid.SetColumn(action, 2);
                row.Children.Add(action);
            }
            AiDepsPanel.Children.Add(row);
        }

        int missing = deps.Count(d => d.Required && !d.Found);
        var sc = missing == 0 ? green : red;
        AiDepsSummary.Background = new SolidColorBrush(Color.FromArgb(0x30, sc.R, sc.G, sc.B));
        AiDepsSummaryText.Foreground = new SolidColorBrush(sc);
        AiDepsSummaryText.Text = missing == 0 ? "✓ Tout est prêt" : $"✗ {missing} manquante(s)";
    }

    private void OpenPath(string path)
    {
        try
        {
            if (Directory.Exists(path)) System.Diagnostics.Process.Start("explorer.exe", $"\"{path}\"")?.Dispose();
            else if (File.Exists(path)) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex)
        {
            ShowAiStatus("✗ " + ex.Message);
        }
    }

    private static void OpenUrl(string url)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
        catch { }
    }

    /// <summary>Installe une dépendance dans un onglet du terminal (on voit tout ce qui se passe).</summary>
    private void InstallAiDependency(DependencyStatus d)
    {
        bool winget = d.InstallCommand?.StartsWith("winget", StringComparison.Ordinal) == true;
        if (d.InstallCommand == null || (winget && !Dependencies.HasWinget()))
        {
            if (d.Website != null) OpenUrl(d.Website);
            ShowAiStatus($"Installation automatique impossible ici : la page de {d.Name} s'est ouverte dans ton navigateur.");
            return;
        }

        string? folder = null;
        if (d.CanChooseFolder)
        {
            var answer = MessageBox.Show(this,
                $"Installer {d.Name} dans un dossier de ton choix ?\n\nOui : tu choisis le dossier.\nNon : dossier par défaut de Windows.",
                "Installer " + d.Name, MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (answer == MessageBoxResult.Cancel) return;
            if (answer == MessageBoxResult.Yes)
            {
                var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Dossier d'installation de " + d.Name };
                if (dlg.ShowDialog(this) != true) return;
                folder = Path.Combine(dlg.FolderName, d.Name.Replace(" ", ""));
            }
        }
        else if (d.Key == "claude")
        {
            ShowAiStatus("Claude Code s'installe toujours dans ton dossier utilisateur (.local\\bin) : c'est l'installeur officiel qui le veut.");
        }

        string cmd = Dependencies.BuildInstallCommand(d, folder);
        StartAiScript("Installation · " + d.Name, cmd, onExit: () => _ = RefreshAiDepsAsync());
    }

    /// <summary>Lance un script PowerShell dans un nouvel onglet du terminal.</summary>
    private void StartAiScript(string title, string script, Action? onExit = null)
    {
        string cmd = $"\"{LocalAiLauncher.PowerShellPath}\" {LocalAiLauncher.PowerShellScriptArguments(title, script)}";
        string folder = Directory.Exists(AiCfg.WorkingFolder) ? AiCfg.WorkingFolder : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        try
        {
            EnsureTerminal();
            var env = LocalAiLauncher.Environment(CurrentAiProfile, AiCfg.Port);
            var session = TerminalSession.Start(title, false, cmd, folder, env, TerminalPanel.Cols, TerminalPanel.Rows);
            if (onExit != null) session.Exited += _ => Dispatcher.BeginInvoke(onExit);
            _terminal?.Attach(session);
            RefreshAiTabs();
            SelectAiTab(session.Id);
            if (_aiExpanded) AiExpand_Click(this, new RoutedEventArgs());
        }
        catch (Exception ex)
        {
            ShowAiStatus("✗ Impossible d'ouvrir le terminal : " + ex.Message);
        }
    }

    // =====================================================================
    //  Modèles : télécharger, supprimer, profils automatiques
    // =====================================================================

    private void AiDownloadModel_Click(object sender, RoutedEventArgs e)
    {
        string? lms = _lm.LmsPath;
        if (lms == null) { ShowAiStatus("Installe d'abord LM Studio (et ouvre-le une fois) : l'outil lms sert au téléchargement."); return; }
        string query = AiDownloadQuery.Text.Trim().Replace("'", "");
        if (query.Length == 0) { ShowAiStatus("Écris le nom du modèle à chercher (ex. qwen/qwen4-35b-a3b)."); AiDownloadQuery.Focus(); return; }
        // lms get est interactif : il propose les versions (Q4, Q6…) et on choisit au clavier dans le terminal.
        StartAiScript("Téléchargement · " + query, $"& '{lms}' get '{query}'", onExit: () => _ = RefreshAiModelsAsync());
        ShowAiStatus("Choisis la version dans le terminal (flèches + Entrée). Q4_K_M est le meilleur compromis.");
    }

    private void AiOpenModelsFolder_Click(object sender, RoutedEventArgs e)
    {
        string folder = LmStudioFiles.ModelsFolder;
        if (Directory.Exists(folder)) OpenPath(folder);
        else ShowAiStatus("Dossier des modèles introuvable : " + folder);
    }

    private async Task DeleteAiModelAsync(LmModel m)
    {
        string? folder = LmStudioFiles.ModelFolderFor(m.Path.Length > 0 ? m.Path : m.Key);
        if (folder == null)
        {
            ShowAiStatus($"Je ne trouve pas le dossier de {m.Display} avec certitude : supprime-le depuis LM Studio (My Models → … → Delete).");
            return;
        }
        if (MessageBox.Show(this,
                $"Supprimer {m.Display} ({m.SizeText}) ?\n\nLe dossier va dans la corbeille :\n{folder}\n\nLes profils qui l'utilisent devront changer de modèle.",
                "Supprimer un modèle", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        if (_aiLoaded.Any(l => LmStudioService.SameModel(l.Key, m.Key)))
        {
            ShowAiStatus("Déchargement du modèle avant suppression…");
            await _lm.UnloadAllAsync();
            await Task.Delay(1500);
        }
        try
        {
            await Task.Run(() => Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(folder,
                Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin));
            ShowAiStatus($"✓ {m.Display} mis à la corbeille (vide-la pour libérer {m.SizeText}).");
        }
        catch (Exception ex)
        {
            ShowAiStatus("✗ Suppression impossible : " + ex.Message);
        }
        _lm.InvalidateLoaded();
        await RefreshAiModelsAsync();
    }

    /// <summary>
    /// Sur un autre PC (collègue, nouveau PC) : si aucun profil ne correspond à un modèle installé,
    /// on crée un profil par modèle, avec un contexte adapté à la mémoire de la machine.
    /// </summary>
    private void CreateProfilesFromModelsIfNeeded()
    {
        if (_aiModels.Count == 0) return;
        if (AiCfg.Profiles.Any(p => _aiModels.Any(m => LmStudioService.SameModel(m.Key, p.Model)))) return;

        double vram = _hardware?.GpuVramGb ?? 8;
        double ram = _monitor.Read().RamTotalGb;
        double memory = vram + ram;
        int baseCtx = memory < 24 ? 32768 : memory < 48 ? 65536 : 131072;

        var created = new List<string>();
        foreach (var m in _aiModels.OrderBy(m => m.SizeBytes).Take(4))
        {
            int ctx = m.MaxContext > 0 ? Math.Min(baseCtx, m.MaxContext) : baseCtx;
            string name = UniqueAiName($"{m.Display} {m.Quant}".Trim());
            AiCfg.Profiles.Add(new LocalAiProfile { Name = name, Model = m.Key, Context = ctx });
            created.Add(name);
        }
        AiCfg.SelectedProfile = created[0];
        _app.Config.Save();
        RefreshAiProfiles();
        ShowAiStatus($"Nouveau PC détecté : {created.Count} profil(s) créé(s) à partir de tes modèles ({vram:0} Go VRAM, {ram:0} Go RAM → contexte {baseCtx / 1024}k).");
    }

    // =====================================================================
    //  Suivi LM Studio (journal du serveur, sous le terminal)
    // =====================================================================

    private readonly DispatcherTimer _aiLogTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly LmLogTail _aiLog = new();
    private readonly LinkedList<string> _aiLogLines = new();
    private DateTime _aiLogLastActivity = DateTime.MinValue;
    private bool _aiLogCollapsed;
    private GridLength _aiLogHeight = new(150);

    private void PollAiLog()
    {
        var lines = _aiLog.Poll();
        if (_aiLog.CurrentFile == null)
        {
            AiLogState.Text = "  ·  aucun journal (lance le serveur une fois)";
            return;
        }
        if (lines.Count > 0)
        {
            foreach (var l in lines)
            {
                _aiLogLines.AddLast(l);
                if (LmLogTail.Progress(l) is double pct)
                {
                    AiLogProgress.Visibility = Visibility.Visible;
                    AiLogProgress.ColumnDefinitions[0].Width = new GridLength(Math.Clamp(pct / 100, 0, 1), GridUnitType.Star);
                    AiLogProgress.ColumnDefinitions[1].Width = new GridLength(1 - Math.Clamp(pct / 100, 0, 1), GridUnitType.Star);
                    AiLogState.Text = $"  ·  lit le texte… {pct:0} %";
                }
                else if (LmLogTail.Speed(l) is double speed)
                {
                    AiLogState.Text = $"  ·  {speed:0.0} tokens/s";
                }
            }
            while (_aiLogLines.Count > 400) _aiLogLines.RemoveFirst();
            _aiLogLastActivity = DateTime.Now;
            bool atEnd = AiLogBox.VerticalOffset + AiLogBox.ViewportHeight >= AiLogBox.ExtentHeight - 4;
            AiLogBox.Text = string.Join(Environment.NewLine, _aiLogLines);
            if (atEnd) AiLogBox.ScrollToEnd();
        }

        bool active = (DateTime.Now - _aiLogLastActivity).TotalSeconds < 4;
        AiLogDot.Fill = new SolidColorBrush(active ? Color.FromRgb(0xF5, 0x9E, 0x0B) : _aiServerUp ? Color.FromRgb(0x4A, 0xDE, 0x80) : Color.FromRgb(0x6B, 0x6B, 0x80));
        if (!active)
        {
            AiLogProgress.Visibility = Visibility.Collapsed;
            if (lines.Count == 0 && !AiLogState.Text.Contains("tokens/s"))
                AiLogState.Text = _aiServerUp ? "  ·  en attente d'une requête" : "  ·  serveur arrêté";
        }
    }

    private void AiLogClear_Click(object sender, RoutedEventArgs e)
    {
        _aiLogLines.Clear();
        AiLogBox.Text = "";
    }

    private void AiLogOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (Directory.Exists(LmLogTail.LogsFolder)) OpenPath(LmLogTail.LogsFolder);
        else ShowAiStatus("Pas encore de journal : démarre le serveur LM Studio une fois.");
    }

    private void AiLogToggle_Click(object sender, RoutedEventArgs e)
    {
        _aiLogCollapsed = !_aiLogCollapsed;
        if (_aiLogCollapsed)
        {
            _aiLogHeight = AiLogRow.Height.Value > 60 ? AiLogRow.Height : new GridLength(150);
            AiLogRow.Height = GridLength.Auto;
            AiLogBox.Visibility = Visibility.Collapsed;
            AiLogToggle.Content = "";
        }
        else
        {
            AiLogRow.Height = _aiLogHeight;
            AiLogBox.Visibility = Visibility.Visible;
            AiLogToggle.Content = "";
        }
        AiLogSplitter.IsEnabled = !_aiLogCollapsed;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(UpdateAiTopHeight));
    }

}
