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
using BureautiqueApp.PcTools;

namespace BureautiqueApp;

/// <summary>Page « Jeux » : bibliothèque (Steam, Epic, Riot, ajoutés à la main) et profils par jeu.</summary>
public partial class MainWindow
{
    private void InitGamesPage()
    {
        SetupTabs(GamesTabs, GamesContent, new[]
        {
            new TabDef("Bibliothèque", "", BuildLibraryTab),
            new TabDef("Profils par jeu", "", BuildProfilesTab),
        });
    }

    // =====================================================================
    //  Bibliothèque
    // =====================================================================

    private FrameworkElement BuildLibraryTab()
    {
        var tiles = new WrapPanel();
        var search = new TextBox { Width = 240, ToolTip = "Rechercher un jeu" };
        var status = UiHint("Recherche de tes jeux…");
        List<GameEntry> games = new();

        void Show()
        {
            string q = search.Text.Trim();
            tiles.Children.Clear();
            foreach (var g in games.Where(g => q.Length == 0 || g.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)))
                tiles.Children.Add(BuildGameTile(g));
            status.Text = games.Count == 0 ? "Aucun jeu trouvé. Ajoute-en un avec « Ajouter un jeu »." : $"{games.Count} jeu(x) installé(s)";
        }

        async Task Load()
        {
            status.Text = "Recherche de tes jeux…";
            var custom = _app.Config.CustomGames.ToList();
            games = await Task.Run(() => GameLibrary.Scan(custom));
            Show();
        }

        search.TextChanged += (_, _) => Show();

        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        actions.Children.Add(UiButton("Ajouter un jeu", "", async (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Jeux (*.exe)|*.exe", Title = "Choisis l'exe du jeu" };
            if (dialog.ShowDialog(this) != true) return;
            string name = FileVersionInfo.GetVersionInfo(dialog.FileName).ProductName?.Trim() is { Length: > 0 } product
                ? product : Path.GetFileNameWithoutExtension(dialog.FileName);
            _app.Config.CustomGames.Add(new CustomGame { Name = name, Path = dialog.FileName });
            _app.ScheduleSave();
            await Load();
        }));
        actions.Children.Add(UiButton("Actualiser", "", async (_, _) => await Load()));
        DockPanel.SetDock(actions, Dock.Right);
        head.Children.Add(actions);
        var left = new StackPanel { Orientation = Orientation.Horizontal };
        left.Children.Add(search);
        status.Margin = new Thickness(12, 0, 0, 0);
        status.VerticalAlignment = VerticalAlignment.Center;
        left.Children.Add(status);
        head.Children.Add(left);

        var root = new StackPanel();
        root.Children.Add(head);
        root.Children.Add(tiles);
        root.Children.Add(UiHint("Clic = lancer le jeu. Clic droit = créer un profil ou retirer un jeu ajouté à la main. Temps de jeu : celui de Steam, sinon celui compté par le launcher (jeux en plein écran).",
            new Thickness(0, 8, 0, 0)));
        _ = Load();
        return root;
    }

    private FrameworkElement BuildGameTile(GameEntry game)
    {
        const double w = 150, h = 210;
        var cover = new Grid { Width = w, Height = h };
        // Sans jaquette : un dégradé de la couleur d'accent avec les initiales du jeu.
        var fallback = new Border { CornerRadius = new CornerRadius(8) };
        fallback.SetResourceReference(Border.BackgroundProperty, "AccentGlowBrush");
        string initials = string.Concat(game.Name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(p => char.ToUpper(p[0])));
        fallback.Child = new TextBlock
        {
            Text = initials, FontSize = 40, FontWeight = FontWeights.Bold, FontFamily = (FontFamily)FindResource("TitleFont"),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.85,
        };
        cover.Children.Add(fallback);
        var image = new Image { Stretch = Stretch.UniformToFill, Width = w, Height = h };
        cover.Children.Add(image);
        cover.Clip = new RectangleGeometry(new Rect(0, 0, w, h), 8, 8);
        if (game.Cover != null) _ = LoadCoverAsync(image, game.Cover);

        long minutes = game.SteamMinutes > 0 ? game.SteamMinutes
            : game.ProcessName != null ? _app.Config.PlayTime.GetValueOrDefault(game.ProcessName.ToLowerInvariant()) / 60 : 0;
        string time = minutes >= 60 ? $"{minutes / 60} h {minutes % 60:00}" : minutes > 0 ? $"{minutes} min" : "";

        var stack = new StackPanel { Width = w };
        stack.Children.Add(cover);
        stack.Children.Add(new TextBlock { Text = game.Name, FontWeight = FontWeights.SemiBold, FontSize = 12.5, Margin = new Thickness(0, 8, 0, 1), TextTrimming = TextTrimming.CharacterEllipsis });
        stack.Children.Add(new TextBlock
        {
            Text = game.Source + (time.Length > 0 ? "  ·  " + time : ""), FontSize = 11,
            Foreground = (Brush)FindResource("SubtleTextBrush"),
        });

        var tile = new ContentControl
        {
            Style = (Style)FindResource("HoverTile"), Content = stack, Padding = new Thickness(10), Margin = new Thickness(0, 0, 12, 12),
            Cursor = Cursors.Hand, ToolTip = $"Lancer {game.Name}",
        };
        tile.MouseLeftButtonUp += (_, _) =>
        {
            try { GameLibrary.Start(game); ToastWindow.Notify($"Lancement de {game.Name}…"); }
            catch (Exception ex) { ToastWindow.Notify($"Impossible de lancer {game.Name} : {ex.Message}"); }
        };

        var menu = new ContextMenu();
        var profile = new MenuItem { Header = "Créer un profil pour ce jeu" };
        profile.Click += (_, _) =>
        {
            _pendingProfile = new GameProfile { Name = game.Name, Process = game.ProcessName ?? "" };
            ((RadioButton)GamesTabs.Children[1]).IsChecked = true;
        };
        menu.Items.Add(profile);
        if (game.Source == "Perso")
        {
            var remove = new MenuItem { Header = "Retirer de la bibliothèque" };
            remove.Click += (_, _) =>
            {
                _app.Config.CustomGames.RemoveAll(c => "custom:" + c.Path == game.Id);
                _app.ScheduleSave();
                if (tile.Parent is Panel p) p.Children.Remove(tile);
            };
            menu.Items.Add(remove);
        }
        tile.ContextMenu = menu;
        return tile;
    }

    /// <summary>Jaquette chargée en arrière-plan, réduite à la taille affichée (peu de mémoire).</summary>
    private static async Task LoadCoverAsync(Image target, string path)
    {
        var bitmap = await Task.Run(() =>
        {
            try
            {
                var b = new BitmapImage();
                b.BeginInit();
                b.UriSource = new Uri(path);
                b.DecodePixelWidth = 300;
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.EndInit();
                b.Freeze();
                return b;
            }
            catch { return null; }
        });
        if (bitmap != null) target.Source = bitmap;
    }

    // =====================================================================
    //  Profils par jeu
    // =====================================================================

    private GameProfile? _pendingProfile;   // créé depuis un clic droit dans la bibliothèque

    private FrameworkElement BuildProfilesTab()
    {
        var root = new StackPanel();
        var list = new StackPanel();
        var editorHost = new Border();

        void ShowList()
        {
            list.Children.Clear();
            var profiles = _app.Config.GameProfiles;
            if (profiles.Count == 0) list.Children.Add(UiHint("Aucun profil pour l'instant. Crée-en un ci-dessous (ou clic droit sur un jeu dans la bibliothèque)."));
            foreach (var p in profiles.ToList())
            {
                var profile = p;
                var right = new StackPanel { Orientation = Orientation.Horizontal };
                right.Children.Add(UiButton("Modifier", null, (_, _) => ShowEditor(profile)));
                right.Children.Add(UiButton("Supprimer", null, (_, _) => { _app.Config.GameProfiles.Remove(profile); _app.ScheduleSave(); ShowList(); }));
                right.Children.Add(UiSwitch(profile.Enabled, on => { profile.Enabled = on; _app.ScheduleSave(); }));
                list.Children.Add(UiRow(profile.Name, $"{profile.Process}  ·  {Describe(profile)}", right));
                list.Children.Add(UiSeparator());
            }
            if (list.Children.Count > 1 && list.Children[^1] is Border) list.Children.RemoveAt(list.Children.Count - 1);
        }

        void ShowEditor(GameProfile? existing)
        {
            var p = existing ?? _pendingProfile ?? new GameProfile();
            bool isNew = existing == null;
            _pendingProfile = null;

            var name = new TextBox { Text = p.Name, Width = 260 };
            var process = new ComboBox { IsEditable = true, Width = 260, Text = p.Process, ToolTip = "Nom du processus du jeu (sans .exe). Lance ton jeu puis choisis-le dans la liste." };
            foreach (var running in Process.GetProcesses().Where(x => x.MainWindowHandle != IntPtr.Zero).Select(x => x.ProcessName).Distinct().OrderBy(x => x))
                process.Items.Add(running);
            process.Text = p.Process;

            var crosshair = new ComboBox { Width = 260 };
            crosshair.Items.Add(new ComboBoxItem { Content = "Ne pas changer", Tag = "" });
            foreach (var c in CrosshairPresets.BuiltIn.Concat(_app.Config.Crosshair.Custom))
                crosshair.Items.Add(new ComboBoxItem { Content = $"{CrosshairPresets.GameLabel(c.Game)} · {c.Name}", Tag = c.Id });
            Select(crosshair, p.CrosshairId);

            var hz = new ComboBox { Width = 260 };
            hz.Items.Add(new ComboBoxItem { Content = "Ne pas changer", Tag = "0" });
            string primary = DisplayManager.GetMonitors().FirstOrDefault(m => m.IsPrimary)?.DeviceName ?? "";
            if (primary.Length > 0 && DisplayManager.GetCurrentMode(primary) is DisplayMode mode)
                foreach (var f in DisplayManager.GetModes(primary).Where(m => m.Width == mode.Width && m.Height == mode.Height).Select(m => m.Frequency).Distinct().OrderByDescending(f => f))
                    hz.Items.Add(new ComboBoxItem { Content = $"{f} Hz", Tag = f.ToString() });
            Select(hz, p.Hz.ToString());
            hz.IsEnabled = !GpuVendor.IsHybrid;
            if (GpuVendor.IsHybrid) hz.ToolTip = "Désactivé sur les PC à deux cartes graphiques (risque de figer l'affichage)";

            var colors = new ComboBox { Width = 260 };
            colors.Items.Add(new ComboBoxItem { Content = "Ne pas changer", Tag = "" });
            foreach (var key in ColorPresets.All.Keys) colors.Items.Add(new ComboBoxItem { Content = ColorPresets.Label(key), Tag = key });
            Select(colors, p.ColorPreset);

            var plan = new ComboBox { Width = 260 };
            plan.Items.Add(new ComboBoxItem { Content = "Ne pas changer", Tag = "" });
            foreach (var pl in PowerPlans.List()) plan.Items.Add(new ComboBoxItem { Content = pl.Name, Tag = pl.Id.ToString() });
            Select(plan, p.PowerPlan);

            var form = new StackPanel();
            form.Children.Add(UiRow("Nom", null, name));
            form.Children.Add(UiRow("Processus du jeu", "Le jeu doit être en plein écran (ou fenêtré sans bordure)", process));
            form.Children.Add(UiRow("Crosshair", null, crosshair));
            form.Children.Add(UiRow("Fréquence de l'écran", "Écran principal ; l'image peut clignoter une fois au changement", hz));
            form.Children.Add(UiRow("Couleurs", "Préréglage de couleurs (saturation…)", colors));
            form.Children.Add(UiRow("Plan d'alimentation", null, plan));
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            buttons.Children.Add(UiButton(isNew ? "Créer le profil" : "Enregistrer", "", (_, _) =>
            {
                p.Name = name.Text.Trim().Length > 0 ? name.Text.Trim() : process.Text.Trim();
                p.Process = process.Text.Trim().Replace(".exe", "", StringComparison.OrdinalIgnoreCase);
                if (p.Process.Length == 0) { ToastWindow.Notify("Indique le processus du jeu."); return; }
                p.CrosshairId = TagOf(crosshair);
                p.Hz = int.TryParse(TagOf(hz), out int f) ? f : 0;
                p.ColorPreset = TagOf(colors);
                p.PowerPlan = TagOf(plan);
                if (isNew) _app.Config.GameProfiles.Add(p);
                _app.ScheduleSave();
                editorHost.Child = null;
                ShowList();
                ToastWindow.Notify($"Profil « {p.Name} » enregistré");
            }, accent: true));
            buttons.Children.Add(UiButton("Annuler", null, (_, _) => editorHost.Child = null));
            form.Children.Add(buttons);
            editorHost.Child = UiCard(form, isNew ? "Nouveau profil" : $"Modifier « {p.Name} »");
        }

        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var add = UiButton("Nouveau profil", "", (_, _) => ShowEditor(null), accent: true);
        DockPanel.SetDock(add, Dock.Right);
        head.Children.Add(add);
        head.Children.Add(UiHint("Quand le jeu passe en plein écran, ses réglages s'appliquent tout seuls. En sortant, tout revient comme avant."));

        root.Children.Add(head);
        root.Children.Add(UiCard(list, "Mes profils"));
        root.Children.Add(editorHost);
        ShowList();
        root.IsVisibleChanged += (_, _) => { if (root.IsVisible && _pendingProfile != null) ShowEditor(null); };
        if (_pendingProfile != null) ShowEditor(null);
        return root;

        static void Select(ComboBox box, string tag) =>
            box.SelectedItem = box.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == tag) ?? box.Items[0];
        static string TagOf(ComboBox box) => (box.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
    }

    private static string Describe(GameProfile p)
    {
        var parts = new List<string>();
        if (p.CrosshairId.Length > 0) parts.Add("crosshair");
        if (p.Hz > 0) parts.Add($"{p.Hz} Hz");
        if (p.ColorPreset.Length > 0) parts.Add(ColorPresets.Label(p.ColorPreset));
        if (p.PowerPlan.Length > 0) parts.Add("plan d'alimentation");
        return parts.Count == 0 ? "aucun réglage" : string.Join(", ", parts);
    }
}
