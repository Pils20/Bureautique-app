using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using BureautiqueApp.PcTools;

namespace BureautiqueApp;

/// <summary>
/// Création / modification du perso « Ma classe » : aperçu animé à gauche, choix à droite.
/// Au premier lancement (et depuis les Paramètres), on y règle aussi son pseudo et son code de classe.
/// </summary>
public sealed class CharacterEditorWindow : Window
{
    private readonly AppController _app;
    private readonly bool _identity;
    private readonly AvatarData _edit;
    private readonly AvatarView _preview = new() { Width = 220, Height = 400 };
    private readonly StackPanel _options = new();
    private readonly TextBox _name = new() { MaxLength = 20, Width = 220 };
    private readonly TextBox _code = new() { MaxLength = 24, Width = 220, CharacterCasing = CharacterCasing.Upper };
    private readonly TextBlock _error = new() { Foreground = new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    private List<string> _owned = new();
    private bool _walk;
    private readonly Random _random = new();

    public bool Saved { get; private set; }

    private ClassSettings S => _app.Config.Class;

    public CharacterEditorWindow(AppController app, bool identity)
    {
        _app = app;
        _identity = identity;
        _edit = S.Avatar.Clone();
        Title = "Mon perso";
        Width = 940;
        Height = 680;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowStyle = WindowStyle.None;
        // Fenêtre opaque (pas de AllowsTransparency) : une fenêtre transparente redessinée en continu oblige
        // la carte graphique à recopier l'image à chaque frame, ce qui faisait planter l'affichage de Chrome
        // et des autres applis sur le PC portable (double carte graphique). Coins arrondis via Windows 11.
        Background = new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x18));
        SourceInitialized += (_, _) => RoundCorners();
        ResizeMode = ResizeMode.NoResize;
        Foreground = (Brush)FindResource("TextBrush");
        FontFamily = (FontFamily)FindResource("TitleFont");

        // Gauche : aperçu.
        var stage = new Grid { Width = 300 };
        var floor = new Border
        {
            CornerRadius = new CornerRadius(16), Margin = new Thickness(0, 0, 18, 0),
            Background = new LinearGradientBrush(Color.FromRgb(0x24, 0x22, 0x2E), Color.FromRgb(0x12, 0x11, 0x17), 90),
        };
        stage.Children.Add(floor);
        _preview.VerticalAlignment = VerticalAlignment.Bottom;
        _preview.Margin = new Thickness(0, 0, 18, 30);
        stage.Children.Add(_preview);
        var walk = new Button { Content = "Le faire marcher", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 14, 18, 0), Padding = new Thickness(12, 5, 12, 5) };
        walk.Click += (_, _) => { _walk = !_walk; walk.Content = _walk ? "L'arrêter" : "Le faire marcher"; };
        stage.Children.Add(walk);

        // Droite : identité + options.
        var right = new DockPanel();
        var title = new TextBlock { Text = identity && !S.SetupDone ? "Bienvenue ! Crée ton perso" : "Mon perso", FontSize = 24, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 4) };
        DockPanel.SetDock(title, Dock.Top);
        right.Children.Add(title);
        var subtitle = new TextBlock
        {
            Text = identity ? "Il se balade sur la place de ta classe. Tu pourras le changer quand tu veux dans les Paramètres." : "Les objets de la boutique que tu possèdes apparaissent ici.",
            FontSize = 13, Opacity = 0.65, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12),
        };
        DockPanel.SetDock(subtitle, Dock.Top);
        right.Children.Add(subtitle);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var random = new Button { Content = "Aléatoire", Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 8, 0) };
        random.Click += (_, _) =>
        {
            var r = AvatarData.Random(_random);
            r.Top = _edit.Top; r.Hat = _edit.Hat; r.Face = _edit.Face; r.Effect = _edit.Effect; r.Pet = _edit.Pet;
            Copy(r, _edit);
            BuildOptions();
        };
        var cancel = new Button { Content = identity && !S.SetupDone ? "Plus tard" : "Annuler", Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(0, 0, 8, 0) };
        cancel.Click += (_, _) =>
        {
            if (identity && !S.SetupDone) { S.SetupDismissed = true; _app.ScheduleSave(); }
            Close();
        };
        var save = new Button { Content = "Enregistrer", Padding = new Thickness(18, 7, 18, 7), Style = (Style)FindResource("AccentButton") };
        save.Click += (_, _) => Save();
        buttons.Children.Add(random);
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);
        DockPanel.SetDock(buttons, Dock.Bottom);
        right.Children.Add(buttons);
        DockPanel.SetDock(_error, Dock.Bottom);
        right.Children.Add(_error);

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _options };
        right.Children.Add(scroll);

        var layout = new DockPanel();
        DockPanel.SetDock(stage, Dock.Left);
        layout.Children.Add(stage);
        layout.Children.Add(right);

        var frame = new Border
        {
            CornerRadius = new CornerRadius(18), Padding = new Thickness(22), Child = layout, BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(Color.FromArgb(0xF7, 0x14, 0x14, 0x18)),
        };
        frame.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
        frame.MouseLeftButtonDown += (_, e) => { if (e.OriginalSource == frame || e.OriginalSource is Grid) DragMove(); };
        Content = frame;

        _name.Text = S.Name;
        _code.Text = S.ClassCode;
        BuildOptions();

        // Animation de l'aperçu (respiration, marche), limitée à 30 images/s : largement assez,
        // et ça évite de redessiner 165 fois par seconde sur un écran 165 Hz.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        double lastFrame = -1;
        EventHandler frameTick = (_, _) =>
        {
            double t = clock.Elapsed.TotalSeconds;
            if (t - lastFrame < 1 / 30.0 || WindowState == WindowState.Minimized) return;
            lastFrame = t;
            _preview.Time = t;
            _preview.Walking = _walk;
            _preview.Walk = _walk ? t * 7 : 0;
            _preview.Refresh();
        };
        Loaded += (_, _) => CompositionTarget.Rendering += frameTick;
        Closed += (_, _) => CompositionTarget.Rendering -= frameTick;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };

        LoadOwnedAsync();
    }

    private async void LoadOwnedAsync()
    {
        var me = await ClassNet.GetMeAsync();
        if (me == null) return;
        _owned = me.Owned;
        BuildOptions();
    }

    private static void Copy(AvatarData from, AvatarData to)
    {
        foreach (var p in typeof(AvatarData).GetProperties()) p.SetValue(to, p.GetValue(from));
    }

    // =====================================================================
    //  Choix
    // =====================================================================

    private void BuildOptions()
    {
        _options.Children.Clear();
        _preview.Data = _edit;

        if (_identity && !S.SetupDone)
        {
            // Déjà un perso sur un autre PC ? On le récupère avec le code de liaison au lieu d'en créer un nouveau.
            var link = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
            link.Children.Add(new TextBlock
            {
                Text = "Tu as déjà un perso sur un autre PC ? Là-bas : Mon profil → « Utiliser ce perso sur un autre PC », puis tape le code ici :",
                TextWrapping = TextWrapping.Wrap, FontSize = 12.5, Foreground = (Brush)FindResource("SubtleTextBrush"), Margin = new Thickness(0, 0, 0, 6),
            });
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            var box = new TextBox { Width = 150, MaxLength = 8, CharacterCasing = CharacterCasing.Upper, FontFamily = new FontFamily("Consolas"), FontSize = 15 };
            var go = new Button { Content = "Récupérer mon perso", Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(12, 4, 12, 4) };
            go.Click += async (_, _) =>
            {
                if (box.Text.Trim().Length < 8) { _error.Text = "Le code de liaison fait 8 caractères."; return; }
                _error.Text = "Liaison…";
                var error = await ClassNet.UseLinkCodeAsync(box.Text);
                if (error != null) { _error.Text = "Liaison refusée : " + error; return; }
                _app.ScheduleSave();
                Saved = true;
                Close();
            };
            row.Children.Add(box);
            row.Children.Add(go);
            link.Children.Add(row);
            _options.Children.Add(new Border
            {
                Child = link, Padding = new Thickness(12), CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 0, 4),
                Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
            });
        }

        if (_identity)
        {
            _options.Children.Add(Label("Pseudo (visible par ta classe)"));
            _options.Children.Add(_name);
            _options.Children.Add(Label("Code de classe (le même pour toute la classe, ex. ISART-PROG-1)"));
            _options.Children.Add(_code);
        }

        _options.Children.Add(Label("Peau"));
        _options.Children.Add(Swatches(AvatarData.Skins, () => _edit.Skin, v => _edit.Skin = v));
        _options.Children.Add(Label("Coiffure"));
        _options.Children.Add(Pills(AvatarData.HairStyles, () => _edit.Hair, v => _edit.Hair = v));
        _options.Children.Add(Label("Couleur des cheveux"));
        _options.Children.Add(Swatches(AvatarData.HairColors, () => _edit.HairColor, v => _edit.HairColor = v));
        _options.Children.Add(Label("Yeux"));
        _options.Children.Add(Pills(AvatarData.EyeStyles, () => _edit.Eyes, v => _edit.Eyes = v));
        _options.Children.Add(Label("Couleur des yeux"));
        _options.Children.Add(Swatches(AvatarData.EyeColors, () => _edit.EyeColor, v => _edit.EyeColor = v));
        _options.Children.Add(Label("Bouche"));
        _options.Children.Add(Pills(AvatarData.Mouths, () => _edit.Mouth, v => _edit.Mouth = v));
        _options.Children.Add(Label("Sourcils"));
        _options.Children.Add(Pills(AvatarData.BrowStyles, () => _edit.Brows, v => _edit.Brows = v));
        _options.Children.Add(Label("Nez"));
        _options.Children.Add(Pills(AvatarData.NoseStyles, () => _edit.Nose, v => _edit.Nose = v));
        _options.Children.Add(Label("Barbe"));
        _options.Children.Add(Pills(AvatarData.Beards, () => _edit.Beard, v => _edit.Beard = v));
        var yesNo = new[] { ("on", "Oui"), ("off", "Non") };
        _options.Children.Add(Label("Joues roses"));
        _options.Children.Add(Pills(yesNo, () => _edit.Blush ? "on" : "off", v => _edit.Blush = v == "on"));
        _options.Children.Add(Label("Cils"));
        _options.Children.Add(Pills(yesNo, () => _edit.Lashes ? "on" : "off", v => _edit.Lashes = v == "on"));
        _options.Children.Add(Label("Corpulence"));
        _options.Children.Add(Pills(AvatarData.Bodies, () => _edit.Body, v => _edit.Body = v));
        _options.Children.Add(Label("Haut (couleur)"));
        _options.Children.Add(Swatches(AvatarData.Clothes, () => _edit.TopColor, v => _edit.TopColor = v));
        _options.Children.Add(Label("Pantalon"));
        _options.Children.Add(Swatches(AvatarData.Clothes, () => _edit.PantsColor, v => _edit.PantsColor = v));
        _options.Children.Add(Label("Chaussures"));
        _options.Children.Add(Swatches(AvatarData.Clothes, () => _edit.ShoesColor, v => _edit.ShoesColor = v));

        // Objets achetés, par emplacement.
        foreach (var (slot, label) in AvatarShop.Slots)
        {
            var mine = _owned.Where(i => AvatarShop.SlotOf(i) == slot).ToList();
            _options.Children.Add(Label(label + (mine.Count == 0 ? "  ·  rien pour l'instant (boutique)" : "")));
            var options = new List<(string Key, string Name)> { ("", slot == "top" ? "T-shirt" : "Aucun") };
            options.AddRange(mine.Select(i => (i, ShopNames.TryGetValue(i, out var n) ? n : i)));
            string s = slot;
            _options.Children.Add(Pills(options.ToArray(), () => AvatarShop.Get(_edit, s), v => AvatarShop.Set(_edit, s, v)));
        }
    }

    /// <summary>Noms affichés des objets (le serveur a les mêmes, avec les prix).</summary>
    public static readonly Dictionary<string, string> ShopNames = new()
    {
        ["hat_cap"] = "Casquette", ["hat_bucket"] = "Bob", ["hat_beanie"] = "Bonnet", ["hat_beret"] = "Béret",
        ["hat_headphones"] = "Casque audio", ["hat_catears"] = "Oreilles de chat", ["hat_cowboy"] = "Chapeau de cowboy", ["hat_wizard"] = "Chapeau de sorcier",
        ["hat_halo"] = "Auréole", ["hat_crown"] = "Couronne", ["face_freckles"] = "Taches de rousseur", ["face_bandage"] = "Pansement",
        ["face_glasses"] = "Lunettes", ["face_mustache"] = "Moustache", ["face_stars"] = "Paillettes étoiles", ["face_sunglasses"] = "Lunettes de soleil",
        ["face_patch"] = "Bandeau de pirate", ["face_monocle"] = "Monocle", ["face_hearts"] = "Lunettes cœurs", ["face_visor"] = "Visière néon",
        ["top_stripes"] = "Marinière", ["top_hoodie"] = "Sweat à capuche", ["top_dev"] = "T-shirt </>", ["top_overalls"] = "Salopette",
        ["top_jersey"] = "Maillot", ["top_jacket"] = "Veste", ["top_lab"] = "Blouse de labo", ["top_puffer"] = "Doudoune",
        ["top_kimono"] = "Kimono", ["top_suit"] = "Costume", ["fx_bubbles"] = "Bulles", ["fx_sparkles"] = "Étincelles",
        ["fx_leaves"] = "Feuilles d'automne", ["fx_snow"] = "Flocons", ["fx_notes"] = "Notes de musique", ["fx_hearts"] = "Cœurs",
        ["fx_code"] = "Pluie de code", ["fx_aura"] = "Aura", ["fx_fire"] = "Flammes", ["fx_rainbow"] = "Arc-en-ciel",
        ["pet_duck"] = "Canard", ["pet_slime"] = "Slime", ["pet_blob"] = "Petit Blopb", ["pet_bunny"] = "Lapin",
        ["pet_cat"] = "Chat", ["pet_dog"] = "Chien", ["pet_fox"] = "Renard", ["pet_owl"] = "Chouette",
        ["pet_ghost"] = "Fantôme", ["pet_robot"] = "Robot", ["fur_table"] = "Table basse", ["fur_armchair"] = "Fauteuil",
        ["fur_bookshelf"] = "Bibliothèque", ["fur_desk"] = "Bureau", ["fur_wardrobe"] = "Armoire", ["fur_chair"] = "Chaise gamer",
        ["fur_bed"] = "Lit", ["fur_tv"] = "Meuble télé", ["fur_sofa"] = "Canapé", ["fur_setup"] = "PC gamer",
        ["dec_plant"] = "Plante verte", ["dec_poster"] = "Poster", ["dec_clock"] = "Horloge", ["dec_lights"] = "Guirlande lumineuse",
        ["dec_lavalamp"] = "Lampe à lave", ["dec_rug"] = "Tapis", ["dec_plush"] = "Peluche Blopb", ["dec_painting"] = "Tableau",
        ["dec_guitar"] = "Guitare", ["dec_aquarium"] = "Aquarium",
    };

    private TextBlock Label(string text) => new()
    {
        Text = text, FontSize = 12.5, Margin = new Thickness(0, 14, 0, 6), Foreground = (Brush)FindResource("SubtleTextBrush"),
    };

    private WrapPanel Swatches(string[] colors, Func<string> get, Action<string> set)
    {
        var panel = new WrapPanel();
        foreach (var hex in colors)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            bool selected = string.Equals(get(), hex, StringComparison.OrdinalIgnoreCase);
            var dot = new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Margin = new Thickness(0, 0, 8, 8), Cursor = Cursors.Hand,
                Background = new SolidColorBrush(color), BorderThickness = new Thickness(selected ? 3 : 1),
                BorderBrush = selected ? (Brush)FindResource("AccentBrush") : new SolidColorBrush(Color.FromArgb(0x55, 255, 255, 255)),
            };
            string value = hex;
            dot.MouseLeftButtonUp += (_, _) => { set(value); BuildOptions(); };
            panel.Children.Add(dot);
        }
        return panel;
    }

    private WrapPanel Pills((string Key, string Name)[] options, Func<string> get, Action<string> set)
    {
        var panel = new WrapPanel();
        string group = Guid.NewGuid().ToString("N");
        foreach (var (key, name) in options)
        {
            var pill = new RadioButton { Style = (Style)FindResource("TabPill"), Content = name, GroupName = group, IsChecked = get() == key, Margin = new Thickness(0, 0, 6, 6), FontSize = 12 };
            string value = key;
            pill.Checked += (_, _) => { set(value); _preview.Data = _edit; };
            panel.Children.Add(pill);
        }
        return panel;
    }

    // =====================================================================
    //  Enregistrement
    // =====================================================================

    private async void Save()
    {
        if (_identity)
        {
            string name = _name.Text.Trim();
            string code = _code.Text.Trim().ToUpperInvariant();
            if (name.Length is < 2 or > 20) { _error.Text = "Ton pseudo doit faire entre 2 et 20 caractères."; return; }
            if (!Regex.IsMatch(code, "^[A-Z0-9-]{3,24}$")) { _error.Text = "Code de classe : 3 à 24 caractères, lettres, chiffres et tirets (ex. ISART-PROG-1)."; return; }
            S.Name = name;
            S.ClassCode = code;
        }
        S.Avatar = _edit.Clone();
        S.SetupDone = S.Name.Length >= 2 && S.ClassCode.Length >= 3;
        _app.ScheduleSave();

        _error.Text = "Enregistrement…";
        string? error = await ClassNet.SaveProfileAsync();
        if (error != null && Leaderboard.IsConfigured)
        {
            _error.Text = "Enregistré sur ce PC, mais pas encore sur le serveur : " + error + ". Ça réessaiera tout seul.";
            Saved = true;
            return;
        }
        Saved = true;
        Close();
    }

    // Coins arrondis de Windows 11 (sans effet sur Windows 10, où la fenêtre reste carrée).
    private void RoundCorners()
    {
        try
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            int round = 2;   // DWMWCP_ROUND
            DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));   // DWMWA_WINDOW_CORNER_PREFERENCE
        }
        catch { }
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
