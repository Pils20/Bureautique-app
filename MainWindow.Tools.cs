using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using BureautiqueApp.PcTools;

namespace BureautiqueApp;

/// <summary>Page « Outils » : Captures, Presse-papiers, Notes et tâches, Périphériques.</summary>
public partial class MainWindow
{
    private void InitToolsPage()
    {
        SetupTabs(ToolsTabs, ToolsContent, new[]
        {
            new TabDef("Captures", "", BuildCapturesTab),
            new TabDef("Presse-papiers", "", BuildClipboardTab),
            new TabDef("Notes et tâches", "", BuildNotesTab),
            new TabDef("Périphériques", "", BuildDevicesTab),
        });
    }

    // =====================================================================
    //  Captures
    // =====================================================================

    private FrameworkElement BuildCapturesTab()
    {
        var recent = new WrapPanel();
        void ShowRecent()
        {
            recent.Children.Clear();
            foreach (var file in ScreenCapture.Recent(12))
            {
                var f = file;
                bool video = f.Extension.Equals(".mp4", StringComparison.OrdinalIgnoreCase);
                var thumb = new Grid { Width = 176, Height = 99 };
                thumb.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0x40, 0, 0, 0)), CornerRadius = new CornerRadius(6) });
                if (video)
                    thumb.Children.Add(new TextBlock { Text = "", FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 26, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                else
                {
                    var image = new Image { Stretch = Stretch.UniformToFill };
                    thumb.Children.Add(image);
                    _ = LoadCoverAsync(image, f.FullName);
                }
                thumb.Clip = new RectangleGeometry(new Rect(0, 0, 176, 99), 6, 6);
                var stack = new StackPanel();
                stack.Children.Add(thumb);
                stack.Children.Add(new TextBlock { Text = f.LastWriteTime.ToString("dd/MM HH:mm"), FontSize = 11, Margin = new Thickness(0, 6, 0, 0), Foreground = (Brush)FindResource("SubtleTextBrush") });
                var tile = new ContentControl { Style = (Style)FindResource("HoverTile"), Content = stack, Padding = new Thickness(8), Margin = new Thickness(0, 0, 10, 10), Cursor = Cursors.Hand, ToolTip = f.Name };
                tile.MouseLeftButtonUp += (_, _) => OpenPath(f.FullName);
                recent.Children.Add(tile);
            }
            if (recent.Children.Count == 0) recent.Children.Add(UiHint("Aucune capture pour l'instant."));
        }

        var shots = new WrapPanel();
        shots.Children.Add(UiButton("Capturer l'écran", "", async (_, _) =>
        {
            WindowState = WindowState.Minimized;      // la fenêtre se cache pour ne pas être sur la capture
            await Task.Delay(400);
            string? path = ScreenCapture.CapturePrimary();
            WindowState = WindowState.Normal;
            ToastWindow.Notify(path != null ? "Capture enregistrée et copiée" : "Capture impossible");
            ShowRecent();
        }, accent: true));
        shots.Children.Add(UiButton("Capturer une zone", "", (_, _) => ScreenCapture.CaptureRegion()));
        shots.Children.Add(UiButton("Ouvrir le dossier", "", (_, _) => { Directory.CreateDirectory(ScreenCapture.Folder); OpenPath(ScreenCapture.Folder); }));

        var clips = new WrapPanel();
        clips.Children.Add(UiButton("Enregistrer les 30 dernières secondes", "", (_, _) => ScreenCapture.SaveReplay(), accent: true));
        clips.Children.Add(UiButton("Démarrer / arrêter un enregistrement", "", (_, _) => ScreenCapture.ToggleRecording()));
        clips.Children.Add(UiButton("Réglages (activer, durée, qualité)", "", (_, _) => ScreenCapture.OpenCaptureSettings()));
        clips.Children.Add(UiButton("Dossier des clips", "", (_, _) => { if (Directory.Exists(ScreenCapture.ClipsFolder)) OpenPath(ScreenCapture.ClipsFolder); }));

        var root = new StackPanel();
        root.Children.Add(UiCard(shots, "Captures d'écran",
            "Écran principal en PNG dans Images\\BlopbLauncher, et copiée : un Ctrl+V suffit pour la coller. Astuce : mets un raccourci « Capture d'écran » dans Paramètres → Raccourcis."));
        root.Children.Add(UiCard(clips, "Clips (Xbox Game Bar)",
            "Windows enregistre en continu avec l'encodeur de ta carte graphique, quasiment sans impact en jeu. Active d'abord « Enregistrer ce qui s'est passé » dans Réglages. Raccourci de Windows : Win+Alt+G."));
        root.Children.Add(UiCard(recent, "Récentes"));
        ShowRecent();
        return root;
    }

    // =====================================================================
    //  Presse-papiers
    // =====================================================================

    private FrameworkElement BuildClipboardTab()
    {
        var pinned = new StackPanel();
        var history = new StackPanel();
        var search = new TextBox { Width = 260, ToolTip = "Rechercher dans l'historique" };

        FrameworkElement Item(string text, bool isPinned)
        {
            var right = new StackPanel { Orientation = Orientation.Horizontal };
            right.Children.Add(UiButton(isPinned ? "Désépingler" : "Épingler", null, (_, _) =>
            {
                if (isPinned) _app.Config.ClipPins.Remove(text);
                else if (!_app.Config.ClipPins.Contains(text)) _app.Config.ClipPins.Insert(0, text);
                _app.ScheduleSave();
                Show();
            }));
            right.Children.Add(UiButton("Copier", "", (_, _) => { ClipboardWatcher.Copy(text); ToastWindow.Notify("Copié"); }, accent: true));
            string preview = text.Replace("\r", "").Replace('\n', ' ');
            if (preview.Length > 140) preview = preview[..140] + "…";
            var row = UiRow(preview, null, right, text.Length > 400 ? text[..400] + "…" : text);
            row.Cursor = Cursors.Hand;
            row.MouseLeftButtonUp += (_, e) => { if (e.OriginalSource is not Button) { ClipboardWatcher.Copy(text); ToastWindow.Notify("Copié"); } };
            return row;
        }

        void Show()
        {
            string q = search.Text.Trim();
            bool Match(string t) => q.Length == 0 || t.Contains(q, StringComparison.CurrentCultureIgnoreCase);
            pinned.Children.Clear();
            foreach (var t in _app.Config.ClipPins.Where(Match)) pinned.Children.Add(Item(t, true));
            if (pinned.Children.Count == 0) pinned.Children.Add(UiHint("Épingle les textes que tu recopies souvent (adresse, pseudo, commande…)."));
            history.Children.Clear();
            if (!ClipboardWatcher.Running) { history.Children.Add(UiHint("Historique désactivé.")); return; }
            foreach (var e in ClipboardWatcher.History.Where(e => Match(e.Text))) history.Children.Add(Item(e.Text, false));
            if (history.Children.Count == 0) history.Children.Add(UiHint("Rien pour l'instant : copie un texte (Ctrl+C) et il apparaît ici."));
        }

        // Événement global : on se désabonne quand la fenêtre se ferme (sinon elle resterait en mémoire).
        Action onChange = () => Dispatcher.BeginInvoke(new Action(Show));
        ClipboardWatcher.Changed += onChange;
        Closed += (_, _) => ClipboardWatcher.Changed -= onChange;
        search.TextChanged += (_, _) => Show();

        var head = new StackPanel();
        head.Children.Add(UiRow("Garder l'historique du presse-papiers",
            "Les 50 derniers textes, en mémoire seulement (effacés en quittant). Les mots de passe copiés depuis un gestionnaire sont ignorés.",
            UiSwitch(_app.Config.ClipboardHistoryOn, on =>
            {
                _app.Config.ClipboardHistoryOn = on;
                _app.ScheduleSave();
                if (on) ClipboardWatcher.Start(); else ClipboardWatcher.Stop();
                Show();
            })));
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        tools.Children.Add(search);
        tools.Children.Add(UiButton("Vider l'historique", null, (_, _) => { ClipboardWatcher.History.Clear(); Show(); }));
        ((FrameworkElement)tools.Children[1]).Margin = new Thickness(8, 0, 0, 0);
        head.Children.Add(tools);

        var root = new StackPanel();
        root.Children.Add(UiCard(head));
        root.Children.Add(UiCard(pinned, "Épinglés"));
        root.Children.Add(UiCard(history, "Historique"));
        Show();
        return root;
    }

    // =====================================================================
    //  Notes et tâches
    // =====================================================================

    private FrameworkElement BuildNotesTab()
    {
        // ----- Notes (enregistrées 1 s après la dernière frappe) -----
        var notes = new TextBox
        {
            Text = _app.Config.Notes, AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.Wrap, Height = 220,
            VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(10, 8, 10, 8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 13,
        };
        var saveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        saveTimer.Tick += (_, _) => { saveTimer.Stop(); _app.Config.Notes = notes.Text; _app.ScheduleSave(); };
        notes.TextChanged += (_, _) => { saveTimer.Stop(); saveTimer.Start(); };

        // ----- Tâches -----
        var list = new StackPanel();
        var input = new TextBox { Width = 320, ToolTip = "Nouvelle tâche (Entrée pour ajouter)" };
        var due = new DatePicker { Width = 140, Margin = new Thickness(8, 0, 0, 0), ToolTip = "Pour quand ? (facultatif)" };

        void ShowTodos()
        {
            list.Children.Clear();
            var todos = _app.Config.Todos.OrderBy(t => t.Done).ThenBy(t => t.Due ?? DateTime.MaxValue).ToList();
            foreach (var t in todos)
            {
                var todo = t;
                var check = new CheckBox { IsChecked = t.Done, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
                check.Click += (_, _) => { todo.Done = check.IsChecked == true; _app.ScheduleSave(); ShowTodos(); };
                var text = new TextBlock
                {
                    Text = t.Text, VerticalAlignment = VerticalAlignment.Center, FontSize = 13, TextWrapping = TextWrapping.Wrap,
                    TextDecorations = t.Done ? TextDecorations.Strikethrough : null, Opacity = t.Done ? 0.5 : 1,
                };
                string when = t.Due is DateTime d ? Deadline.Remaining(d.Date.AddHours(23).AddMinutes(59), DateTime.Now) : "";
                var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
                var delete = new Button { Content = "", Style = (Style)FindResource("IconButton"), Width = 32, ToolTip = "Supprimer" };
                delete.Click += (_, _) => { _app.Config.Todos.Remove(todo); _app.ScheduleSave(); ShowTodos(); };
                DockPanel.SetDock(delete, Dock.Right);
                row.Children.Add(delete);
                if (when.Length > 0)
                {
                    var whenText = UiHint(when);
                    whenText.Margin = new Thickness(10, 0, 10, 0);
                    whenText.VerticalAlignment = VerticalAlignment.Center;
                    DockPanel.SetDock(whenText, Dock.Right);
                    row.Children.Add(whenText);
                }
                DockPanel.SetDock(check, Dock.Left);
                row.Children.Add(check);
                row.Children.Add(text);
                list.Children.Add(row);
            }
            if (todos.Count == 0) list.Children.Add(UiHint("Aucune tâche. Ajoute-en une ci-dessus."));
        }

        void Add()
        {
            string text = input.Text.Trim();
            if (text.Length == 0) return;
            _app.Config.Todos.Add(new TodoItem { Text = text, Due = due.SelectedDate });
            _app.ScheduleSave();
            input.Clear();
            due.SelectedDate = null;
            ShowTodos();
        }
        input.KeyDown += (_, e) => { if (e.Key == Key.Enter) Add(); };

        var addRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        addRow.Children.Add(input);
        addRow.Children.Add(due);
        var addButton = UiButton("Ajouter", "", (_, _) => Add(), accent: true);
        addButton.Margin = new Thickness(8, 0, 0, 0);
        addRow.Children.Add(addButton);
        var todoStack = new StackPanel();
        todoStack.Children.Add(addRow);
        todoStack.Children.Add(list);

        // ----- Prochains rendus ISART (rappel, gérés dans leur page) -----
        var deadlines = new StackPanel();
        foreach (var d in _app.Config.Deadlines.Where(d => !d.Done && d.Due > DateTime.Now).OrderBy(d => d.Due).Take(4))
            deadlines.Children.Add(UiRow(d.Title, $"{d.Subject}  ·  {d.Due:dd/MM HH:mm}", UiHint(Deadline.Remaining(d.Due, DateTime.Now))));
        if (deadlines.Children.Count == 0) deadlines.Children.Add(UiHint("Aucun rendu à venir."));

        var root = new StackPanel();
        root.Children.Add(UiCard(todoStack, "Tâches"));
        root.Children.Add(UiCard(notes, "Notes", "Enregistrées automatiquement."));
        root.Children.Add(UiCard(deadlines, "Prochains rendus ISART"));
        ShowTodos();
        return root;
    }

    // =====================================================================
    //  Périphériques
    // =====================================================================

    private FrameworkElement BuildDevicesTab()
    {
        // ----- Audio : sortie et micro -----
        var outputs = new ComboBox { Width = 320, DisplayMemberPath = "Name" };
        var inputs = new ComboBox { Width = 320, DisplayMemberPath = "Name" };
        bool loading = true;
        void LoadAudio()
        {
            loading = true;
            var outs = AudioManager.GetOutputDevices();
            outputs.ItemsSource = outs;
            outputs.SelectedItem = outs.FirstOrDefault(d => d.IsDefault);
            var ins = AudioManager.GetInputDevices();
            inputs.ItemsSource = ins;
            inputs.SelectedItem = ins.FirstOrDefault(d => d.IsDefault);
            loading = false;
        }
        LoadAudio();
        outputs.SelectionChanged += (_, _) => { if (!loading && outputs.SelectedItem is AudioDevice d) AudioManager.SetDefaultDevice(d.Id); };
        inputs.SelectionChanged += (_, _) => { if (!loading && inputs.SelectedItem is AudioDevice d) AudioManager.SetDefaultDevice(d.Id); };

        var mic = AudioManager.GetMic();
        var micSlider = new Slider { Width = 220, Minimum = 0, Maximum = 100, Value = (mic?.Volume ?? 0) * 100 };
        var micValue = new TextBlock { Width = 44, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold, Text = $"{micSlider.Value:0} %" };
        micSlider.ValueChanged += (_, _) => { AudioManager.SetMicVolume((float)(micSlider.Value / 100)); micValue.Text = $"{micSlider.Value:0} %"; };
        var micRight = new StackPanel { Orientation = Orientation.Horizontal };
        micRight.Children.Add(micSlider);
        micRight.Children.Add(micValue);

        var audio = new StackPanel();
        audio.Children.Add(UiRow("Sortie (casque, enceintes…)", null, outputs));
        audio.Children.Add(UiRow("Micro", null, inputs));
        audio.Children.Add(UiRow("Volume du micro", null, micRight));
        audio.Children.Add(UiRow("Couper le micro", "Pour tout Windows (Discord, jeux…)", UiSwitch(mic?.Muted ?? false, on => AudioManager.SetMicMute(on))));
        var audioButtons = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        audioButtons.Children.Add(UiButton("Actualiser", "", (_, _) => LoadAudio()));
        audioButtons.Children.Add(UiButton("Réglages du son de Windows", "", (_, _) => OpenUrl("ms-settings:sound")));
        audio.Children.Add(audioButtons);

        // ----- Éclairage RGB et logiciels des marques -----
        var rgb = new StackPanel();
        string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var vendors = new (string Name, string Path)[]
        {
            ("OpenRGB", Path.Combine(programs, @"OpenRGB\OpenRGB.exe")),
            ("Corsair iCUE", Path.Combine(programs, @"Corsair\Corsair iCUE5 Software\iCUE.exe")),
            ("Logitech G HUB", Path.Combine(programs, @"LGHUB\lghub.exe")),
            ("SteelSeries GG", Path.Combine(programs, @"SteelSeries\GG\SteelSeriesGGClient.exe")),
        };
        foreach (var (name, path) in vendors)
        {
            bool installed = File.Exists(path);
            UIElement right = installed
                ? UiButton("Ouvrir", "", (_, _) => OpenPath(path))
                : name == "OpenRGB"
                    ? UiButton("Installer (winget)", "", (_, _) =>
                        Process.Start(new ProcessStartInfo("winget", "install -e --id CalcProgrammer1.OpenRGB --accept-source-agreements --accept-package-agreements") { UseShellExecute = true })?.Dispose())
                    : UiHint("non installé");
            rgb.Children.Add(UiRow(name, installed ? "Installé" : null, right));
        }

        // Profils OpenRGB : un clic applique l'éclairage enregistré.
        string orpFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OpenRGB");
        string openRgb = vendors[0].Path;
        if (File.Exists(openRgb) && Directory.Exists(orpFolder))
        {
            var profiles = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            foreach (var orp in Directory.GetFiles(orpFolder, "*.orp"))
            {
                string profile = Path.GetFileNameWithoutExtension(orp);
                profiles.Children.Add(UiButton(profile, "", (_, _) =>
                    Process.Start(new ProcessStartInfo(openRgb, $"--noautoconnect --profile \"{profile}\"") { UseShellExecute = false, CreateNoWindow = true })?.Dispose()));
            }
            if (profiles.Children.Count > 0)
            {
                rgb.Children.Add(UiHint("Profils OpenRGB :", new Thickness(0, 10, 0, 0)));
                rgb.Children.Add(profiles);
            }
        }

        var root = new StackPanel();
        root.Children.Add(UiCard(audio, "Audio"));
        root.Children.Add(UiCard(rgb, "Éclairage RGB",
            "OpenRGB pilote le RGB de presque toutes les marques (clavier, souris, carte mère, RAM…) depuis un seul logiciel. Enregistre tes éclairages en profils dans OpenRGB : ils apparaîtront ici."));
        return root;
    }
}
