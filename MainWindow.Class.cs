using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using BureautiqueApp.PcTools;

namespace BureautiqueApp;

/// <summary>
/// Page « Ma classe » (École) : la place où les persos de la classe se baladent, le temps de travail,
/// la boutique de cosmétiques et le profil. Tout passe par le serveur commun (Supabase), filtré par code de classe.
/// </summary>
public partial class MainWindow
{
    private ClassSettings ClassS => _app.Config.Class;

    private void InitClassPage()
    {
        ClassTabs.Children.Clear();
        ClassContent.Child = null;
        if (!Leaderboard.IsConfigured)
        {
            ClassContent.Child = UiCard(UiHint("Le serveur commun n'est pas configuré (projet Supabase)."), "Ma classe");
            return;
        }
        if (!ClassS.SetupDone)
        {
            var go = UiButton("Créer mon perso", "\uE77B", (_, _) => { OpenCharacterEditor(identity: true); InitClassPage(); }, accent: true);
            go.HorizontalAlignment = HorizontalAlignment.Left;
            var stack = new StackPanel();
            stack.Children.Add(UiHint("Choisis un pseudo, le code de ta classe (le même pour tout le monde, ex. ISART-PROG-1) et crée ton perso. " +
                                      "Ensuite, ton temps de travail te rapporte des points (1 par minute) à dépenser dans la boutique.", new Thickness(0, 0, 0, 12)));
            stack.Children.Add(go);
            var both = new StackPanel();
            both.Children.Add(UiCard(stack, "Rejoins ta classe"));
            both.Children.Add(LinkCodeCard(firstTime: true));
            ClassContent.Child = both;
            return;
        }
        SetupTabs(ClassTabs, ClassContent, new[]
        {
            new TabDef("La place", "", BuildPlazaTab),
            new TabDef("Mon travail", "", BuildWorkTab),
            new TabDef("LeaderBoard", "", BuildLeaderboardTab),
        });
    }

    /// <summary>Pages Boutique / Mon profil / Village : seulement une fois le perso créé.</summary>
    private FrameworkElement ClassGate(Func<FrameworkElement> build)
    {
        if (Leaderboard.IsConfigured && ClassS.SetupDone) return build();
        var go = UiButton("Aller dans Ma classe", null, (_, _) => NavClass.IsChecked = true, accent: true);
        go.HorizontalAlignment = HorizontalAlignment.Left;
        var stack = new StackPanel();
        stack.Children.Add(UiHint("Crée d'abord ton perso dans « Ma classe ».", new Thickness(0, 0, 0, 12)));
        stack.Children.Add(go);
        return UiCard(stack, "Pas encore de perso");
    }

    /// <summary>Lier ce PC à un perso existant (créé sur un autre PC) avec un code de liaison.</summary>
    private Border LinkCodeCard(bool firstTime)
    {
        var stack = new StackPanel();
        stack.Children.Add(UiHint(firstTime
            ? "Tu as déjà créé ton perso sur un autre PC ? Là-bas : Mon profil → « Utiliser ce perso sur un autre PC », puis tape le code ici."
            : "Ce PC a un autre perso que celui que tu veux garder ? Sur le PC qui a le bon perso : « Utiliser ce perso sur un autre PC », puis tape le code ici. Le perso de ce PC est fusionné dedans (points, temps et objets récupérés) puis supprimé.",
            new Thickness(0, 0, 0, 10)));
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var box = new TextBox { Width = 160, MaxLength = 8, CharacterCasing = CharacterCasing.Upper, FontSize = 16, FontFamily = new FontFamily("Consolas"), VerticalContentAlignment = VerticalAlignment.Center };
        var status = UiHint("", new Thickness(0, 8, 0, 0));
        row.Children.Add(box);
        var use = UiButton("Lier ce PC", null, async (_, _) =>
        {
            if (box.Text.Trim().Length < 8) { status.Text = "Le code fait 8 caractères."; return; }
            status.Text = "Liaison…";
            var error = await ClassNet.UseLinkCodeAsync(box.Text);
            if (error != null) { status.Text = "Refusé : " + error; return; }
            _app.ScheduleSave();
            WorkTracker.ProfileChanged();
            ToastWindow.Notify($"Ce PC utilise maintenant le perso « {ClassS.Name} ».");
            ClassTabs.Children.Clear();
            HouseTabs.Children.Clear();
            InitClassPage();
            if (ProfilePage.Visibility == Visibility.Visible) ProfileContent.Child = ClassGate(BuildClassProfileTab);
        }, accent: true);
        use.Margin = new Thickness(8, 0, 0, 0);
        row.Children.Add(use);
        stack.Children.Add(row);
        stack.Children.Add(status);
        return UiCard(stack, firstTime ? "J'ai déjà un perso sur un autre PC" : "Récupérer le perso d'un autre PC");
    }

    /// <summary>Éditeur du perso (avec pseudo et code de classe si identity). Renvoie vrai si enregistré.</summary>
    public bool OpenCharacterEditor(bool identity)
    {
        var editor = new CharacterEditorWindow(_app, identity);
        if (IsVisible) editor.Owner = this;
        editor.ShowDialog();
        if (editor.Saved) WorkTracker.ProfileChanged();
        return editor.Saved;
    }

    private static string Duration(TimeSpan t) =>
        t.TotalMinutes < 1 ? "moins d'une minute"
        : t.TotalHours < 1 ? $"{(int)t.TotalMinutes} min"
        : t.TotalDays < 1 ? $"{(int)t.TotalHours} h {t.Minutes:00}"
        : $"{(int)t.TotalDays} j {t.Hours} h";

    private static string Hours(int seconds) => seconds < 3600 ? $"{seconds / 60} min" : $"{seconds / 3600} h {seconds % 3600 / 60:00}";

    private static string StatusText(ClassMember m)
    {
        if (m.LastSeen == null) return "Mode discret";
        if (m.Online)
        {
            string since = m.OnlineSince is { } s ? " depuis " + Duration(DateTime.UtcNow - s.ToUniversalTime()) : "";
            return (m.Working == true ? "💻 En train de travailler" : "🟢 En ligne") + since;
        }
        return "⚪ Hors ligne depuis " + Duration(DateTime.UtcNow - m.LastSeen.Value.ToUniversalTime());
    }

    // =====================================================================
    //  La place
    // =====================================================================

    private sealed class Walker
    {
        public required ClassMember Member;
        public required AvatarView View;
        public required FrameworkElement Root;
        public required TextBlock Tag;
        public double X, Y, Tx, Ty, Pause, Speed, Phase;
        public readonly ScaleTransform Scale = new(1, 1, 55, 150);
        public int Seat;
    }

    private readonly Dictionary<string, Walker> _walkers = new();
    private Canvas? _plaza;
    private Grid? _plazaStats;
    private TextBlock? _plazaInfo;
    private readonly Random _plazaRandom = new();
    private readonly DispatcherTimer _plazaRefresh = new() { Interval = TimeSpan.FromSeconds(30) };
    private bool _plazaHooked;
    private TimeSpan _plazaLast;
    private double _plazaAccum;

    private const double PlazaW = 1000, PlazaH = 460;

    private FrameworkElement BuildPlazaTab()
    {
        _walkers.Clear();
        var stack = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var refresh = UiButton("Actualiser", "", (_, _) => RefreshPlaza());
        var me = UiButton("Mon perso", "", (_, _) => { if (OpenCharacterEditor(identity: false)) RefreshPlaza(); });
        DockPanel.SetDock(refresh, Dock.Right);
        DockPanel.SetDock(me, Dock.Right);
        head.Children.Add(refresh);
        head.Children.Add(me);
        _plazaInfo = new TextBlock { FontSize = 13, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        head.Children.Add(_plazaInfo);
        stack.Children.Add(head);

        // Décor (ciel, pelouse, arbres, bancs : dessiné une fois, mis en cache) et persos dans la même zone,
        // agrandie ou réduite d'un bloc pour suivre la largeur de la page.
        var scene = new Grid { ClipToBounds = true };
        _plaza = new Canvas { Width = PlazaW, Height = PlazaH, ClipToBounds = true };
        var decor = BuildPlazaDecor();
        Panel.SetZIndex(decor, -100000);
        _plaza.Children.Add(decor);
        scene.Children.Add(new Viewbox { Stretch = Stretch.Uniform, Child = _plaza });
        _plazaStats = new Grid { Visibility = Visibility.Collapsed, Background = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0)) };
        _plazaStats.MouseLeftButtonUp += (_, e) => { if (e.OriginalSource == _plazaStats) _plazaStats.Visibility = Visibility.Collapsed; };
        scene.Children.Add(_plazaStats);
        stack.Children.Add(new Border { CornerRadius = new CornerRadius(16), ClipToBounds = true, Child = scene });
        stack.Children.Add(UiHint("Passe la souris sur quelqu'un pour voir s'il est connecté, clique pour voir ses stats. Ceux qui sont hors ligne font la sieste sur les bancs.", new Thickness(0, 8, 0, 0)));

        scene.IsVisibleChanged += (_, _) => UpdatePlazaHook(scene.IsVisible);
        _plazaRefresh.Tick -= OnPlazaRefreshTick;
        _plazaRefresh.Tick += OnPlazaRefreshTick;
        RefreshPlaza();
        return stack;
    }

    private void OnPlazaRefreshTick(object? sender, EventArgs e) => RefreshPlaza();

    private Canvas BuildPlazaDecor()
    {
        var canvas = new Canvas { Width = PlazaW, Height = PlazaH };
        canvas.Children.Add(new Border { Width = PlazaW, Height = PlazaH, Background = new LinearGradientBrush(Color.FromRgb(0x1E, 0x3A, 0x5F), Color.FromRgb(0x3B, 0x6E, 0x9E), 90) });
        var grass = new Border { Width = PlazaW, Height = PlazaH - 150, Background = new LinearGradientBrush(Color.FromRgb(0x3F, 0x8F, 0x4A), Color.FromRgb(0x2D, 0x6A, 0x37), 90) };
        Canvas.SetTop(grass, 150);
        canvas.Children.Add(grass);
        var path = new Border { Width = PlazaW, Height = 70, Background = new SolidColorBrush(Color.FromRgb(0xC9, 0xB0, 0x82)), Opacity = 0.6 };
        Canvas.SetTop(path, 300);
        canvas.Children.Add(path);
        // Arbres au fond.
        foreach (double x in new[] { 60.0, 230.0, 470.0, 690.0, 920.0 })
        {
            var trunk = new Border { Width = 14, Height = 40, Background = new SolidColorBrush(Color.FromRgb(0x6B, 0x45, 0x26)) };
            Canvas.SetLeft(trunk, x - 7); Canvas.SetTop(trunk, 118);
            var leaves = new System.Windows.Shapes.Ellipse { Width = 80, Height = 70, Fill = new SolidColorBrush(Color.FromRgb(0x2F, 0x7D, 0x3B)) };
            Canvas.SetLeft(leaves, x - 40); Canvas.SetTop(leaves, 62);
            canvas.Children.Add(trunk);
            canvas.Children.Add(leaves);
        }
        // Bancs (coin sieste) à droite.
        for (int i = 0; i < 3; i++)
        {
            var bench = new Border { Width = 150, Height = 16, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.FromRgb(0x8B, 0x5A, 0x2B)) };
            Canvas.SetLeft(bench, 820 - i * 10); Canvas.SetTop(bench, 205 + i * 85);
            canvas.Children.Add(bench);
        }
        canvas.CacheMode = new BitmapCache();
        return canvas;
    }

    private async void RefreshPlaza()
    {
        if (_plaza == null || _plazaInfo == null) return;
        var members = await ClassNet.MembersAsync();
        if (members == null) { _plazaInfo.Text = "Place injoignable : " + ClassNet.LastError; return; }
        int online = members.Count(m => m.Online);
        _plazaInfo.Text = $"Classe {ClassS.ClassCode}  ·  {members.Count} membre{(members.Count > 1 ? "s" : "")}  ·  {online} en ligne";

        var seen = new HashSet<string>();
        int seat = 0;
        foreach (var m in members)
        {
            seen.Add(m.Id);
            if (!_walkers.TryGetValue(m.Id, out var w))
            {
                w = CreateWalker(m);
                _walkers[m.Id] = w;
                _plaza.Children.Add(w.Root);
            }
            w.Member = m;
            w.View.Data = m.AvatarData();
            w.Tag.Text = m.Name + (m.Id == ClassNet.MyId ? " (toi)" : "");
            w.View.Asleep = !m.Online && m.LastSeen != null;
            w.Seat = w.View.Asleep ? seat++ : -1;
        }
        foreach (var gone in _walkers.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            _plaza.Children.Remove(_walkers[gone].Root);
            _walkers.Remove(gone);
        }
        PlaceAll(0);
    }

    private Walker CreateWalker(ClassMember m)
    {
        var view = new AvatarView { Width = 70, Height = 140, Cursor = Cursors.Hand };
        var tag = new TextBlock
        {
            FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 4, ShadowDepth = 0, Opacity = 0.9 },
        };
        var root = new StackPanel { Width = 110 };
        root.Children.Add(tag);
        root.Children.Add(view);
        var w = new Walker
        {
            Member = m, View = view, Root = root, Tag = tag,
            X = 80 + _plazaRandom.NextDouble() * 650, Y = 220 + _plazaRandom.NextDouble() * 200,
            Speed = 45 + _plazaRandom.NextDouble() * 25, Phase = _plazaRandom.NextDouble() * 10,
        };
        w.Tx = w.X; w.Ty = w.Y;
        root.ToolTip = " ";
        root.ToolTipOpening += (_, _) => root.ToolTip = $"{w.Member.Name}\n{StatusText(w.Member)}";
        root.MouseLeftButtonUp += (_, _) => ShowMemberStats(w.Member);
        return w;
    }

    private void UpdatePlazaHook(bool visible)
    {
        if (visible && !_plazaHooked)
        {
            _plazaHooked = true;
            _plazaLast = TimeSpan.Zero;
            CompositionTarget.Rendering += OnPlazaFrame;
            _plazaRefresh.Start();
        }
        else if (!visible && _plazaHooked)
        {
            _plazaHooked = false;
            CompositionTarget.Rendering -= OnPlazaFrame;
            _plazaRefresh.Stop();
        }
    }

    /// <summary>Animation de la place, limitée à 30 images/s (largement assez pour des persos qui marchent).</summary>
    private void OnPlazaFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (_plazaLast == TimeSpan.Zero) { _plazaLast = now; return; }
        double dt = Math.Min((now - _plazaLast).TotalSeconds, 0.1);
        _plazaLast = now;
        _plazaAccum += dt;
        if (_plazaAccum < 1 / 30.0) return;
        PlaceAll(_plazaAccum);
        _plazaAccum = 0;
    }

    private void PlaceAll(double dt)
    {
        foreach (var w in _walkers.Values)
        {
            var v = w.View;
            v.Time += dt;
            if (v.Asleep)
            {
                // Sieste sur les bancs à droite.
                int bench = Math.Max(0, w.Seat) % 3, place = Math.Max(0, w.Seat) / 3;
                w.X = 850 - bench * 10 + (place % 4) * 34;
                w.Y = 215 + bench * 85;
                v.Walking = false;
            }
            else if (w.Pause > 0) { w.Pause -= dt; v.Walking = false; }
            else
            {
                double dx = w.Tx - w.X, dy = w.Ty - w.Y, dist = Math.Sqrt(dx * dx + dy * dy);
                if (dist < 4)
                {
                    w.Pause = 1 + _plazaRandom.NextDouble() * 4;
                    w.Tx = 60 + _plazaRandom.NextDouble() * 680;   // la droite est le coin sieste
                    w.Ty = 200 + _plazaRandom.NextDouble() * 230;
                    v.Walking = false;
                }
                else
                {
                    double step = Math.Min(dist, w.Speed * dt);
                    w.X += dx / dist * step;
                    w.Y += dy / dist * step;
                    v.Walking = true;
                    v.Facing = dx < 0 ? -1 : 1;
                    v.Walk += dt * 9;
                }
            }
            // Plus bas = plus près = un peu plus grand, et devant les autres.
            double scale = 0.8 + (w.Y - 200) / 260 * 0.3;
            w.Scale.ScaleX = w.Scale.ScaleY = scale;
            w.Root.RenderTransform = w.Scale;
            Canvas.SetLeft(w.Root, w.X - 55);
            Canvas.SetTop(w.Root, w.Y - 150);
            Panel.SetZIndex(w.Root, (int)w.Y);
            v.Refresh();
        }
    }

    private void ShowMemberStats(ClassMember m)
    {
        if (_plazaStats == null) return;
        _plazaStats.Children.Clear();
        var avatar = new AvatarView { Width = 110, Height = 220, Data = m.AvatarData(), Margin = new Thickness(0, 0, 20, 0) };
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MinWidth = 260 };
        info.Children.Add(new TextBlock { Text = m.Name, FontSize = 22, FontWeight = FontWeights.Bold });
        info.Children.Add(new TextBlock { Text = StatusText(m), FontSize = 13, Opacity = 0.8, Margin = new Thickness(0, 2, 0, 10) });
        void Line(string label, string value)
        {
            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
            var v = new TextBlock { Text = value, FontWeight = FontWeights.SemiBold };
            DockPanel.SetDock(v, Dock.Right);
            row.Children.Add(v);
            row.Children.Add(new TextBlock { Text = label, Opacity = 0.7 });
            info.Children.Add(row);
        }
        Line("Points", m.Points.ToString("N0"));
        Line("Travail aujourd'hui", Hours(m.TodaySeconds));
        Line("Travail sur 7 jours", Hours(m.WeekSeconds));
        Line("Travail au total", Hours(m.TotalSeconds));
        Line("Dans la classe depuis", m.CreatedAt.ToLocalTime().ToString("d MMMM yyyy"));
        // Records de l'Aim trainer.
        if (m.Stats.ValueKind == JsonValueKind.Object && m.Stats.TryGetProperty("aim", out var aim) && aim.ValueKind == JsonValueKind.Object)
        {
            var records = aim.EnumerateObject().OrderByDescending(p => p.Value.GetDouble()).Take(4).ToList();
            if (records.Count > 0)
            {
                info.Children.Add(new TextBlock { Text = "Records Aim trainer", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 10, 0, 2) });
                foreach (var r in records) Line(r.Name.Replace("-", " · "), r.Value.GetDouble().ToString("0.#"));
            }
        }
        var close = new Button { Content = "Fermer", Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(0, 0, 8, 0) };
        close.Click += (_, _) => _plazaStats.Visibility = Visibility.Collapsed;
        var visit = new Button { Content = m.Id == ClassNet.MyId ? "Voir ma maison" : "Visiter sa maison", Padding = new Thickness(14, 6, 14, 6) };
        visit.Click += (_, _) => ShowMemberHouse(m);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        actions.Children.Add(close);
        actions.Children.Add(visit);
        info.Children.Add(actions);

        var row2 = new StackPanel { Orientation = Orientation.Horizontal };
        row2.Children.Add(avatar);
        row2.Children.Add(info);
        var card = new Border
        {
            Child = row2, Padding = new Thickness(22), CornerRadius = new CornerRadius(16), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x18, 0x18, 0x1E)), BorderThickness = new Thickness(1),
        };
        card.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
        _plazaStats.Children.Add(card);
        _plazaStats.Visibility = Visibility.Visible;
    }

    /// <summary>Visite (en lecture seule) de la maison d'un membre de la classe.</summary>
    private void ShowMemberHouse(ClassMember m)
    {
        if (_plazaStats == null) return;
        _plazaStats.Children.Clear();
        var stack = new DockPanel { Margin = new Thickness(18) };
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var back = new Button { Content = "Retour", Padding = new Thickness(14, 6, 14, 6) };
        back.Click += (_, _) => ShowMemberStats(m);
        DockPanel.SetDock(back, Dock.Right);
        top.Children.Add(back);
        top.Children.Add(new TextBlock { Text = "🏠 La maison de " + m.Name, FontSize = 18, FontWeight = FontWeights.Bold, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(top, Dock.Top);
        stack.Children.Add(top);
        stack.Children.Add(new Border { CornerRadius = new CornerRadius(12), ClipToBounds = true, Child = BuildVisitScene(m) });
        _plazaStats.Children.Add(stack);
        _plazaStats.Visibility = Visibility.Visible;
    }

    // =====================================================================
    //  Mon travail
    // =====================================================================

    private FrameworkElement BuildWorkTab()
    {
        var stack = new StackPanel();
        var status = new TextBlock { FontSize = 16, FontWeight = FontWeights.SemiBold };
        var session = UiHint("");
        var server = UiHint("", new Thickness(0, 6, 0, 0));
        var live = new StackPanel();
        live.Children.Add(status);
        live.Children.Add(session);
        live.Children.Add(server);
        stack.Children.Add(UiCard(live, "En ce moment"));

        // Minuteur Pomodoro.
        var pomoText = new TextBlock { FontSize = 30, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 10) };
        var pomoButtons = new WrapPanel();
        pomoButtons.Children.Add(UiButton("25 min + 5 min de pause", "", (_, _) => WorkTracker.StartPomodoro(25, 5)));
        pomoButtons.Children.Add(UiButton("50 min + 10 min", "", (_, _) => WorkTracker.StartPomodoro(50, 10)));
        pomoButtons.Children.Add(UiButton("Arrêter", "", (_, _) => WorkTracker.StopPomodoro()));
        var pomo = new StackPanel();
        pomo.Children.Add(pomoText);
        pomo.Children.Add(pomoButtons);
        stack.Children.Add(UiCard(pomo, "Minuteur", "Tout le temps du minuteur compte comme du travail (sauf la pause, et sauf si tu quittes le PC plus de 10 min)."));

        // Détection automatique : la liste des applis est commune à toute la classe et gérée par le dev.
        var auto = new StackPanel();
        auto.Children.Add(UiRow("Compter tout seul", "Quand une de ces applis est au premier plan et que tu n'es pas inactif depuis 2 min.",
            UiSwitch(ClassS.AutoWork, v => { ClassS.AutoWork = v; _app.ScheduleSave(); })));
        var appList = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        void ShowApps()
        {
            appList.Children.Clear();
            foreach (var app in ClassS.WorkApps)
                appList.Children.Add(new Border
                {
                    Child = new TextBlock { Text = WorkTracker.Pretty(app), FontSize = 12 }, Padding = new Thickness(9, 3, 9, 3), Margin = new Thickness(0, 0, 6, 6),
                    CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF)),
                });
        }
        ShowApps();
        auto.Children.Add(appList);
        auto.Children.Add(UiHint("Liste commune à toute la classe, choisie par le dev (pour que personne ne rajoute un jeu qui « compte » comme du travail).", new Thickness(0, 4, 0, 0)));
        stack.Children.Add(UiCard(auto, "Applis qui comptent"));

        // Bonus lignes de code.
        var code = new StackPanel();
        code.Children.Add(UiRow("Points bonus pour ton code", "+5 points toutes les 10 lignes de C# ajoutées sans erreur de syntaxe (vérifié par l'analyseur C#), pendant que tu travailles. Max 100 points bonus par jour.",
            UiSwitch(ClassS.CodeBonus, v => { ClassS.CodeBonus = v; _app.ScheduleSave(); CodeTracker.Restart(); })));
        var codeStatus = UiHint("", new Thickness(0, 6, 0, 0));
        var folders = UiHint("", new Thickness(0, 6, 0, 0));
        void ShowCode()
        {
            codeStatus.Text = $"En attente : {CodeTracker.PendingLines} ligne{(CodeTracker.PendingLines > 1 ? "s" : "")}  ·  Bonus gagné depuis le lancement : {CodeTracker.SessionBonus} points" +
                              (CodeTracker.LastStatus.Length > 0 ? "\n" + CodeTracker.LastStatus : "");
            folders.Text = "Dossiers surveillés : " + string.Join("  ·  ", CodeTracker.Folders);
        }
        ShowCode();
        code.Children.Add(codeStatus);
        code.Children.Add(folders);
        var folderButtons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        folderButtons.Children.Add(UiButton("Ajouter un dossier de projets", null, (_, _) =>
        {
            using var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = "Dossier où sont tes projets (Godot, Visual Studio…)", UseDescriptionForTitle = true };
            if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            if (ClassS.CodeFolders.Count == 0) ClassS.CodeFolders.AddRange(CodeTracker.Folders);
            if (!ClassS.CodeFolders.Contains(dialog.SelectedPath, StringComparer.OrdinalIgnoreCase)) ClassS.CodeFolders.Add(dialog.SelectedPath);
            _app.ScheduleSave();
            CodeTracker.Restart();
            ShowCode();
        }));
        folderButtons.Children.Add(UiButton("Dossiers par défaut", null, (_, _) => { ClassS.CodeFolders.Clear(); _app.ScheduleSave(); CodeTracker.Restart(); ShowCode(); }));
        code.Children.Add(folderButtons);
        code.Children.Add(UiHint("Seuls les fichiers .cs comptent. La 1re fois que tu enregistres un fichier après le lancement du launcher, il sert de point de départ. Un gros copier-coller ne compte que pour 30 lignes.", new Thickness(0, 6, 0, 0)));
        stack.Children.Add(UiCard(code, "Bonus code"));
        CodeTracker.Changed += () => Dispatcher.BeginInvoke(new Action(ShowCode));

        // Rappel de pause.
        var pause = new StackPanel();
        pause.Children.Add(UiRow("Rappel de pause", $"Toutes les {ClassS.BreakEvery} min passées sur le PC, une petite fenêtre te propose {ClassS.BreakMinutes} min de pause. Tu peux l'esquiver.",
            UiSwitch(ClassS.BreakReminder, v => { ClassS.BreakReminder = v; _app.ScheduleSave(); BreakReminder.Reset(); })));
        var test = UiButton("Tester le rappel", null, (_, _) => BreakReminder.ShowNow());
        test.HorizontalAlignment = HorizontalAlignment.Left;
        test.Margin = new Thickness(0, 6, 0, 0);
        pause.Children.Add(test);
        stack.Children.Add(UiCard(pause, "Pauses", "Si tu t'es déjà absenté 5 min, le compteur repart de zéro. Pendant un jeu, le rappel attend la fin de la partie."));

        // Classement de la semaine.
        var ranking = new StackPanel();
        stack.Children.Add(UiCard(ranking, "Classement de la semaine", "Temps de travail sur les 7 derniers jours."));

        async void LoadServer()
        {
            if (await ClassNet.WorkAppsAsync() is { } shared) { ClassS.WorkApps = shared; ShowApps(); }
            var members = await ClassNet.MembersAsync();
            if (members == null) { server.Text = "Serveur injoignable : " + ClassNet.LastError; return; }
            var mine = members.FirstOrDefault(m => m.Id == ClassNet.MyId);
            server.Text = mine == null ? "Profil pas encore envoyé au serveur (ça se fera tout seul)."
                : $"Aujourd'hui : {Hours(mine.TodaySeconds)}  ·  7 jours : {Hours(mine.WeekSeconds)}  ·  Total : {Hours(mine.TotalSeconds)}  ·  {mine.Points:N0} points";
            ranking.Children.Clear();
            int i = 0;
            foreach (var m in members.OrderByDescending(m => m.WeekSeconds).Take(15))
            {
                i++;
                var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                var t = new TextBlock { Text = Hours(m.WeekSeconds), FontWeight = FontWeights.SemiBold };
                DockPanel.SetDock(t, Dock.Right);
                row.Children.Add(t);
                row.Children.Add(new TextBlock { Text = $"{(i switch { 1 => "🥇", 2 => "🥈", 3 => "🥉", _ => i + "." })}  {m.Name}{(m.Id == ClassNet.MyId ? " (toi)" : "")}" });
                ranking.Children.Add(row);
            }
        }

        void Update()
        {
            status.Text = WorkTracker.CurrentActivity is { } a ? $"💻 Ça compte : {a}" : "Pas de travail détecté en ce moment";
            session.Text = $"Depuis le lancement du launcher : {Hours(WorkTracker.SessionSeconds)}";
            pomoText.Text = WorkTracker.PomodoroEnd is { } end
                ? (WorkTracker.PomodoroBreak ? "Pause  " : "Travail  ") + (end - DateTime.Now).ToString(@"mm\:ss")
                : "—";
        }
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => Update();
        stack.IsVisibleChanged += (_, _) =>
        {
            if (stack.IsVisible) { Update(); LoadServer(); timer.Start(); } else timer.Stop();
        };
        Update();
        LoadServer();
        return stack;
    }

    // =====================================================================
    //  LeaderBoard (temps de travail, pièces, Aim trainer) — entre les membres de la classe
    // =====================================================================

    private string _boardKind = "time";
    private string _boardPeriod = "week";
    private string _boardAim = "";

    private FrameworkElement BuildLeaderboardTab()
    {
        var stack = new StackPanel();
        var kinds = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        var options = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        var list = new StackPanel();
        var status = UiHint("Chargement…");
        stack.Children.Add(kinds);
        stack.Children.Add(options);
        stack.Children.Add(status);
        stack.Children.Add(list);
        List<ClassMember>? members = null;

        RadioButton Pill(string text, string group, bool selected, Action pick)
        {
            var pill = new RadioButton { Style = (Style)FindResource("TabPill"), Content = text.Contains(CoinText.Coin) ? CoinText.Make(text) : text, GroupName = group, IsChecked = selected, Margin = new Thickness(0, 0, 6, 6) };
            pill.Checked += (_, _) => pick();
            return pill;
        }

        void Show()
        {
            list.Children.Clear();
            options.Children.Clear();
            if (members == null) return;
            string group = "lbopt" + Guid.NewGuid().ToString("N");
            List<(ClassMember M, double Value, string Text)> rows;
            if (_boardKind == "time")
            {
                options.Children.Add(Pill("Aujourd'hui", group, _boardPeriod == "today", () => { _boardPeriod = "today"; Show(); }));
                options.Children.Add(Pill("7 derniers jours", group, _boardPeriod == "week", () => { _boardPeriod = "week"; Show(); }));
                options.Children.Add(Pill("Depuis le début", group, _boardPeriod == "total", () => { _boardPeriod = "total"; Show(); }));
                rows = members.Select(m =>
                {
                    int sec = _boardPeriod switch { "today" => m.TodaySeconds, "total" => m.TotalSeconds, _ => m.WeekSeconds };
                    return (m, (double)sec, Hours(sec));
                }).ToList();
            }
            else if (_boardKind == "coins")
            {
                rows = members.Select(m => (m, (double)m.Points, $"🪙 {m.Points:N0}")).ToList();
            }
            else
            {
                // Records de l'Aim trainer envoyés avec chaque profil.
                var scores = new Dictionary<string, List<(ClassMember, double)>>();
                foreach (var m in members)
                    if (m.Stats.ValueKind == JsonValueKind.Object && m.Stats.TryGetProperty("aim", out var aim) && aim.ValueKind == JsonValueKind.Object)
                        foreach (var r in aim.EnumerateObject())
                            if (r.Value.ValueKind == JsonValueKind.Number)
                            {
                                if (!scores.TryGetValue(r.Name, out var l)) scores[r.Name] = l = new();
                                l.Add((m, r.Value.GetDouble()));
                            }
                if (scores.Count == 0) { status.Text = "Personne n'a encore de record à l'Aim trainer dans ta classe."; return; }
                if (!scores.ContainsKey(_boardAim)) _boardAim = scores.OrderByDescending(k => k.Value.Count).First().Key;
                foreach (var board in scores.Keys.OrderBy(k => k))
                {
                    string b = board;
                    options.Children.Add(Pill(AimBoardLabel(board), group, board == _boardAim, () => { _boardAim = b; Show(); }));
                }
                bool tracking = _boardAim.StartsWith(nameof(AimMode.Tracking), StringComparison.OrdinalIgnoreCase);
                rows = scores[_boardAim].Select(x => (x.Item1, x.Item2, tracking ? $"{x.Item2:0.#} %" : $"{x.Item2:0}")).ToList();
            }
            status.Text = "";
            int rank = 0;
            foreach (var (m, value, text) in rows.OrderByDescending(r => r.Value).Take(30))
            {
                rank++;
                bool me = m.Id == ClassNet.MyId;
                var row = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                var right = new TextBlock { FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, FontSize = 15 };
                CoinText.Set(right, text);
                DockPanel.SetDock(right, Dock.Right);
                row.Children.Add(right);
                var medal = new TextBlock { Text = rank switch { 1 => "🥇", 2 => "🥈", 3 => "🥉", _ => rank + "." }, Width = 36, FontSize = 16, VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(medal);
                var face = new AvatarView { Width = 30, Height = 46, Data = m.AvatarData(), Time = 1, Margin = new Thickness(0, 0, 10, 0) };
                row.Children.Add(face);
                row.Children.Add(new TextBlock { Text = m.Name + (me ? " (toi)" : ""), FontSize = 15, FontWeight = me ? FontWeights.Bold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center });
                var card = new Border { Child = row, Padding = new Thickness(12, 6, 12, 6), Margin = new Thickness(0, 0, 0, 6), CornerRadius = new CornerRadius(12),
                    Background = new SolidColorBrush(me ? Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF)) };
                list.Children.Add(card);
            }
        }

        string kindGroup = "lbkind" + Guid.NewGuid().ToString("N");
        kinds.Children.Add(Pill("⏱ Temps de travail", kindGroup, _boardKind == "time", () => { _boardKind = "time"; Show(); }));
        kinds.Children.Add(Pill("🪙 Pièces", kindGroup, _boardKind == "coins", () => { _boardKind = "coins"; Show(); }));
        kinds.Children.Add(Pill("🎯 Aim trainer", kindGroup, _boardKind == "aim", () => { _boardKind = "aim"; Show(); }));

        async void Load()
        {
            members = await ClassNet.MembersAsync();
            if (members == null) { status.Text = "Classement injoignable : " + ClassNet.LastError; return; }
            Show();
        }
        stack.IsVisibleChanged += (_, _) => { if (stack.IsVisible) Load(); };
        Load();
        return stack;
    }

    /// <summary>« Gridshot-Normal-30s » → « Gridshot · Normal · 30 s ».</summary>
    private static string AimBoardLabel(string board)
    {
        var parts = board.Split('-');
        if (parts.Length != 3) return board;
        string mode = Enum.TryParse<AimMode>(parts[0], out var m) ? AimModeLabel(m) : parts[0];
        string diff = Enum.TryParse<AimDifficulty>(parts[1], out var d) ? DifficultyLabel(d) : parts[1];
        return $"{mode} · {diff} · {parts[2].TrimEnd('s')} s";
    }

    // =====================================================================
    //  Boutique
    // =====================================================================

    private string _shopCategory = "hat";

    private FrameworkElement BuildShopTab()
    {
        var stack = new StackPanel();
        var points = new TextBlock { FontSize = 18, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 4) };
        var hint = UiHint("1 point par minute de travail. Ce que tu achètes est à toi (revendable au même prix dans Ma maison → Inventaire).", new Thickness(0, 0, 0, 10));
        var cats = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        var grid = new WrapPanel();
        stack.Children.Add(points);
        stack.Children.Add(hint);
        stack.Children.Add(cats);
        stack.Children.Add(grid);

        List<ShopItem>? items = null;
        MyProfile? me = null;

        void Show()
        {
            grid.Children.Clear();
            if (_shopCategory == "cards") { grid.Children.Add(BuildCardsPanel(Load)); return; }
            if (items == null || me == null) return;
            foreach (var item in items.Where(i => AvatarShop.SlotOf(i.Item) == _shopCategory))
                grid.Children.Add(ShopCard(item, me, Load));
        }

        void BuildCats()
        {
            cats.Children.Clear();
            string group = "shopcat" + Guid.NewGuid().ToString("N");
            foreach (var (slot, label, _) in AvatarShop.Categories)
            {
                int count = items?.Count(i => AvatarShop.SlotOf(i.Item) == slot) ?? 0;
                if (items != null && count == 0) continue;
                var pill = new RadioButton { Style = (Style)FindResource("TabPill"), Content = label, GroupName = group, IsChecked = slot == _shopCategory, Margin = new Thickness(0, 0, 6, 6) };
                string value = slot;
                pill.Checked += (_, _) => { _shopCategory = value; Show(); };
                cats.Children.Add(pill);
            }
            var cardsPill = new RadioButton { Style = (Style)FindResource("TabPill"), Content = "🃏 Cartes", GroupName = group, IsChecked = _shopCategory == "cards", Margin = new Thickness(0, 0, 6, 6) };
            cardsPill.Checked += (_, _) => { _shopCategory = "cards"; Show(); };
            cats.Children.Add(cardsPill);
        }

        async void Load()
        {
            points.Text = "Chargement…";
            me = await ClassNet.GetMeAsync();
            items = await ClassNet.ShopAsync();
            if (me == null || items == null) { points.Text = "Boutique injoignable : " + ClassNet.LastError; return; }
            CoinText.Set(points, $"🪙 {me.Points:N0} points");
            if (_shopCategory != "cards" && !items.Any(i => AvatarShop.SlotOf(i.Item) == _shopCategory)) _shopCategory = "hat";
            BuildCats();
            Show();
        }
        BuildCats();
        Load();
        return stack;
    }

    private FrameworkElement ShopCard(ShopItem item, MyProfile me, Action reload)
    {
        bool owned = me.Owned.Contains(item.Item);
        string slot = AvatarShop.SlotOf(item.Item);
        bool house = AvatarShop.IsHouseItem(item.Item);
        bool worn = !house && AvatarShop.Get(ClassS.Avatar, slot) == item.Item;

        FrameworkElement view;
        if (house) view = new HouseItemView(item.Item) { Width = 130, Height = 150, Time = 1, HorizontalAlignment = HorizontalAlignment.Center };
        else
        {
            var preview = ClassS.Avatar.Clone();
            AvatarShop.Set(preview, slot, item.Item);
            view = new AvatarView { Width = 90, Height = 150, Data = preview, Time = 1, HorizontalAlignment = HorizontalAlignment.Center };
        }

        var stack = new StackPanel { Width = 170 };
        stack.Children.Add(view);
        stack.Children.Add(new TextBlock { Text = item.Name, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
        var priceHint = UiHint(owned ? (house ? "Possédé (Ma maison)" : worn ? "Porté" : "Possédé") : $"🪙 {item.Price:N0}");
        CoinText.Set(priceHint, priceHint.Text);
        stack.Children.Add(priceHint);

        Button action;
        if (!owned)
        {
            action = UiButton("Acheter", null, async (_, _) =>
            {
                var (_, error) = await ClassNet.BuyAsync(item.Item);
                if (error != null) { ToastWindow.Notify("Achat impossible : " + error); return; }
                if (house)
                {
                    ToastWindow.Notify($"« {item.Name} » acheté ! Pose-le dans Ma maison → Inventaire.");
                }
                else
                {
                    AvatarShop.Set(ClassS.Avatar, slot, item.Item);   // porté tout de suite
                    _app.ScheduleSave();
                    WorkTracker.ProfileChanged();
                    _ = ClassNet.SaveProfileAsync(ClassStats.Build());
                    ToastWindow.Notify($"« {item.Name} » acheté et porté !");
                }
                reload();
            }, accent: me.Points >= item.Price);
            action.IsEnabled = me.Points >= item.Price;
        }
        else if (house)
        {
            action = UiButton("Ma maison", null, (_, _) => NavHouse.IsChecked = true);
        }
        else
        {
            action = UiButton(worn ? "Retirer" : "Porter", null, (_, _) =>
            {
                AvatarShop.Set(ClassS.Avatar, slot, worn ? "" : item.Item);
                _app.ScheduleSave();
                WorkTracker.ProfileChanged();
                _ = ClassNet.SaveProfileAsync(ClassStats.Build());
                reload();
            });
        }
        action.Margin = new Thickness(0, 8, 0, 0);
        action.HorizontalAlignment = HorizontalAlignment.Left;
        stack.Children.Add(action);
        return new Border { Style = (Style)FindResource("Card"), Child = stack, Margin = new Thickness(0, 0, 12, 12) };
    }

    // =====================================================================
    //  Mon profil
    // =====================================================================

    private FrameworkElement BuildClassProfileTab()
    {
        var stack = new StackPanel();
        var avatar = new AvatarView { Width = 100, Height = 200, Data = ClassS.Avatar, Time = 1 };
        var who = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(20, 0, 0, 0) };
        who.Children.Add(new TextBlock { Text = ClassS.Name, FontSize = 22, FontWeight = FontWeights.Bold });
        who.Children.Add(UiHint("Classe " + ClassS.ClassCode));
        var edit = UiButton("Modifier mon perso, pseudo ou classe", "", (_, _) => { if (OpenCharacterEditor(identity: true)) InitClassPage(); });
        edit.HorizontalAlignment = HorizontalAlignment.Left;
        edit.Margin = new Thickness(0, 12, 0, 0);
        who.Children.Add(edit);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(avatar);
        row.Children.Add(who);
        stack.Children.Add(UiCard(row, "Moi"));

        stack.Children.Add(UiCard(UiRow("Mode discret", "Les autres ne voient plus si tu es connecté, ni depuis quand. Ton perso, ton pseudo et tes points restent visibles.",
            UiSwitch(ClassS.Discreet, v =>
            {
                ClassS.Discreet = v;
                _app.ScheduleSave();
                _ = ClassNet.SaveProfileAsync(ClassStats.Build());
            })), "Vie privée"));

        // Plusieurs PC.
        var pcs = new StackPanel();
        pcs.Children.Add(UiHint("Pour avoir ce même perso (points, objets, maison) sur ton autre PC : crée un code ici et tape-le là-bas (Ma classe ou Mon profil). Il est valable 15 minutes.", new Thickness(0, 0, 0, 10)));
        var codeText = new TextBlock { FontSize = 26, FontWeight = FontWeights.Bold, FontFamily = new FontFamily("Consolas"), Margin = new Thickness(0, 0, 0, 6) };
        var codeHint = UiHint("");
        var create = UiButton("Utiliser ce perso sur un autre PC", null, async (_, _) =>
        {
            codeHint.Text = "Création du code…";
            var (code, error) = await ClassNet.CreateLinkCodeAsync();
            if (code == null) { codeHint.Text = "Impossible : " + error; return; }
            codeText.Text = code;
            codeHint.Text = $"À taper sur l'autre PC avant {DateTime.Now.AddMinutes(15):HH:mm}. Ne le donne à personne d'autre : il donne accès à ton perso.";
        }, accent: true);
        create.HorizontalAlignment = HorizontalAlignment.Left;
        create.Margin = new Thickness(0, 0, 0, 10);
        pcs.Children.Add(create);
        pcs.Children.Add(codeText);
        pcs.Children.Add(codeHint);
        stack.Children.Add(UiCard(pcs, "Mon perso sur plusieurs PC"));
        stack.Children.Add(LinkCodeCard(firstTime: false));

        // Supprimer mon perso (deux clics pour confirmer).
        var del = new StackPanel();
        del.Children.Add(UiHint(ClassS.ProfileId.Length > 0 && ClassS.ProfileId != ClassS.UserId
            ? "Ce PC est lié au perso d'un autre PC : supprimer ici délie seulement ce PC (le perso reste sur l'autre)."
            : "Supprime ton perso, tes points, tes objets et ta maison du serveur. Impossible à annuler.", new Thickness(0, 0, 0, 10)));
        bool armed = false;
        Button? delete = null;
        delete = UiButton("Supprimer mon perso", null, async (_, _) =>
        {
            if (!armed) { armed = true; delete!.Content = "Vraiment ? Re-clique pour supprimer"; return; }
            var error = await ClassNet.DeleteMyProfileAsync();
            if (error != null) { ToastWindow.Notify("Suppression impossible : " + error); return; }
            _app.ScheduleSave();
            ToastWindow.Notify("Perso supprimé de ce PC.");
            ClassTabs.Children.Clear();
            HouseTabs.Children.Clear();
            NavClass.IsChecked = true;
            InitClassPage();
        });
        delete.HorizontalAlignment = HorizontalAlignment.Left;
        del.Children.Add(delete);
        stack.Children.Add(UiCard(del, "Supprimer mon perso"));

        stack.Children.Add(UiCard(UiHint(
            "• Seuls ceux qui ont le même code de classe te voient.\n" +
            "• Ton compte est anonyme : pas d'e-mail ni de mot de passe, il est lié à ce PC.\n" +
            "• Ce qui est partagé : pseudo, perso, points, temps de travail, records de l'Aim trainer et (hors mode discret) ton statut en ligne.\n" +
            "• Le temps de travail : le launcher envoie un signe de vie par minute ; c'est le serveur qui compte (14 h par jour au maximum)."),
            "Ce que voit ta classe"));
        return stack;
    }

    // =====================================================================
    //  Paramètres : « Mon perso et ma classe »
    // =====================================================================

    private void InitClassSettingsCard()
    {
        var settings = SettingsStack;
        settings.Children.Add(new TextBlock { Text = "Ma classe", Style = (Style)FindResource("SectionTitle"), Margin = new Thickness(0, 22, 0, 10) });
        var row = UiRow("Mon perso et ma classe", "Modifier ton perso, ton pseudo ou ton code de classe.",
            UiButton("Modifier", null, (_, _) => { if (OpenCharacterEditor(identity: true) && ClassTabs.Children.Count > 0) InitClassPage(); }));
        settings.Children.Add(new Border { Style = (Style)FindResource("Card"), Padding = new Thickness(18, 10, 18, 10), Child = row });
        settings.Children.Add(BuildDevCard());
    }

    // =====================================================================
    //  Paramètres : menu dev (tout en bas)
    // =====================================================================

    /// <summary>Code dev tapé pendant cette session (jamais enregistré : le serveur seul le connaît).</summary>
    private string? _devCode;

    private Border BuildDevCard()
    {
        var card = new Border { Style = (Style)FindResource("Card"), Margin = new Thickness(0, 24, 0, 0), Padding = new Thickness(18, 12, 18, 12), Opacity = 0.85 };
        void Locked()
        {
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = "Développeur", FontWeight = FontWeights.SemiBold });
            stack.Children.Add(UiHint("Réservé au dev du launcher.", new Thickness(0, 2, 0, 8)));
            var code = new PasswordBox { Width = 220, HorizontalAlignment = HorizontalAlignment.Left };
            var status = UiHint("", new Thickness(0, 6, 0, 0));
            async void Unlock()
            {
                if (!ClassNet.Ready) { status.Text = "Crée d'abord ton perso dans Ma classe (le menu dev passe par le serveur commun)."; return; }
                status.Text = "Vérification…";
                var (ok, error) = await ClassNet.DevCheckAsync(code.Password);
                if (!ok) { status.Text = "Refusé : " + error; code.Clear(); return; }
                _devCode = code.Password;
                Unlocked();
            }
            code.KeyDown += (_, e) => { if (e.Key == Key.Enter) Unlock(); };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(code);
            var go = UiButton("Déverrouiller", null, (_, _) => Unlock());
            go.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(go);
            stack.Children.Add(row);
            stack.Children.Add(status);
            card.Child = stack;
        }
        void Unlocked()
        {
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = "🛠 Mode dev", FontWeight = FontWeights.SemiBold, FontSize = 15 });
            stack.Children.Add(UiHint("Applis qui comptent comme du travail, pour toute la classe : noms des programmes (comme dans le Gestionnaire des tâches, sans .exe), séparés par des virgules. « Godot » couvre toutes les versions.", new Thickness(0, 4, 0, 8)));
            var apps = new TextBox { Text = string.Join(", ", ClassS.WorkApps), TextWrapping = TextWrapping.Wrap, MinHeight = 60, AcceptsReturn = false };
            stack.Children.Add(apps);
            var status = UiHint("", new Thickness(0, 6, 0, 0));
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            buttons.Children.Add(UiButton("Publier pour tout le monde", null, async (_, _) =>
            {
                var list = apps.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(a => a.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? a[..^4] : a)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (list.Count == 0) { status.Text = "La liste est vide."; return; }
                status.Text = "Envoi…";
                var error = await ClassNet.DevSetWorkAppsAsync(_devCode ?? "", list);
                if (error != null) { status.Text = "Refusé : " + error; return; }
                ClassS.WorkApps = list;
                _app.ScheduleSave();
                status.Text = $"Publié : {list.Count} applis. Chaque launcher la récupère au prochain passage dans Mon travail (ou dans les 30 min).";
            }, accent: true));
            buttons.Children.Add(UiButton("Recharger", null, async (_, _) =>
            {
                if (await ClassNet.WorkAppsAsync() is { } shared) { ClassS.WorkApps = shared; apps.Text = string.Join(", ", shared); status.Text = "Liste du serveur rechargée."; }
                else status.Text = "Serveur injoignable : " + ClassNet.LastError;
            }));
            buttons.Children.Add(UiButton("Verrouiller", null, (_, _) => { _devCode = null; Locked(); }));
            stack.Children.Add(buttons);
            stack.Children.Add(status);
            stack.Children.Add(new TextBlock { Text = "Supervision de la classe", FontWeight = FontWeights.SemiBold, FontSize = 15, Margin = new Thickness(0, 22, 0, 6) });
            stack.Children.Add(BuildDevSupervision());
            card.Child = stack;
        }
        if (_devCode == null) Locked(); else Unlocked();
        return card;
    }

    /// <summary>Tableau du dev : tous les persos de toutes les classes, avec points, temps, PC liés ; renommer, changer de classe,
    /// donner / retirer des points, supprimer un compte en trop. Chaque action est revérifiée par le serveur avec le code dev.</summary>
    private FrameworkElement BuildDevSupervision()
    {
        var stack = new StackPanel();
        var filterRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        var search = new TextBox { Width = 220, ToolTip = "Filtrer par pseudo ou code de classe" };
        filterRow.Children.Add(new TextBlock { Text = "Filtrer : ", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        filterRow.Children.Add(search);
        var reload = UiButton("Actualiser", null, (_, _) => { });
        reload.Margin = new Thickness(8, 0, 0, 0);
        filterRow.Children.Add(reload);
        stack.Children.Add(filterRow);
        var summary = UiHint("Chargement…", new Thickness(0, 0, 0, 8));
        stack.Children.Add(summary);
        var list = new StackPanel();
        stack.Children.Add(list);
        List<DevProfile>? all = null;

        void Show()
        {
            list.Children.Clear();
            if (all == null) return;
            string f = search.Text.Trim();
            var shown = all.Where(p => f.Length == 0 || p.Name.Contains(f, StringComparison.OrdinalIgnoreCase) || p.ClassCode.Contains(f, StringComparison.OrdinalIgnoreCase)).ToList();
            summary.Text = $"{all.Count} perso{(all.Count > 1 ? "s" : "")} · {all.Select(p => p.ClassCode).Distinct().Count()} classe(s) · {all.Count(p => p.Online)} en ligne" +
                           (shown.Count != all.Count ? $" · {shown.Count} affiché(s)" : "");
            foreach (var group in shown.GroupBy(p => p.ClassCode))
            {
                list.Children.Add(new TextBlock { Text = "Classe " + group.Key, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 10, 0, 4) });
                foreach (var p in group) list.Children.Add(DevRow(p, Load));
            }
        }

        async void Load()
        {
            summary.Text = "Chargement…";
            all = await ClassNet.DevProfilesAsync(_devCode ?? "");
            if (all == null) { summary.Text = "Impossible : " + ClassNet.LastError; return; }
            Show();
        }

        search.TextChanged += (_, _) => Show();
        reload.Click += (_, _) => Load();
        Load();
        return stack;
    }

    private FrameworkElement DevRow(DevProfile p, Action reload)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var face = new AvatarView { Width = 34, Height = 58, Data = p.AvatarData(), Time = 1, Margin = new Thickness(0, 0, 10, 0), Asleep = !p.Online };
        grid.Children.Add(face);

        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(new TextBlock { Text = p.Name + (p.Id == ClassNet.MyId ? " (toi)" : ""), FontWeight = FontWeights.SemiBold, FontSize = 14 });
        string seen = p.Online ? "🟢 en ligne" : p.LastSeen is { } last ? "vu le " + last.ToLocalTime().ToString("dd/MM HH:mm") : "jamais vu";
        var details = UiHint($"🪙 {p.Points:N0}  ·  aujourd'hui {Hours(p.TodaySeconds)}  ·  total {Hours(p.TotalSeconds)}  ·  {p.Owned} objet(s)  ·  {p.Devices} PC  ·  {seen}  ·  créé le {p.CreatedAt.ToLocalTime():dd/MM}");
        CoinText.Set(details, details.Text);
        info.Children.Add(details);
        Grid.SetColumn(info, 1);
        grid.Children.Add(info);

        var actions = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, MaxWidth = 430 };
        var delta = new TextBox { Width = 64, Text = "100", ToolTip = "Points à donner (ou à retirer avec un -)", VerticalContentAlignment = VerticalAlignment.Center };
        actions.Children.Add(delta);
        actions.Children.Add(UiButton("± points", null, async (_, _) =>
        {
            if (!int.TryParse(delta.Text.Trim(), out int d) || d == 0) { ToastWindow.Notify("Tape un nombre de points (ex. 100 ou -50)."); return; }
            var (points, error) = await ClassNet.DevAddPointsAsync(_devCode ?? "", p.Id, d);
            if (error != null) { ToastWindow.Notify("Refusé : " + error); return; }
            ToastWindow.Notify($"{p.Name} : {points:N0} points");
            reload();
        }));
        actions.Children.Add(UiButton("Renommer / classe", null, (_, _) =>
        {
            var name = new TextBox { Text = p.Name, Width = 160, Margin = new Thickness(0, 0, 0, 6) };
            var cls = new TextBox { Text = p.ClassCode, Width = 160, CharacterCasing = CharacterCasing.Upper, Margin = new Thickness(0, 0, 0, 6) };
            var save = UiButton("Enregistrer", null, async (_, _) =>
            {
                string? newName = name.Text.Trim() == p.Name ? null : name.Text.Trim();
                string? newClass = cls.Text.Trim() == p.ClassCode ? null : cls.Text.Trim();
                if (newName == null && newClass == null) { reload(); return; }
                var error = await ClassNet.DevUpdateAsync(_devCode ?? "", p.Id, newName, newClass);
                if (error != null) { ToastWindow.Notify("Refusé : " + error); return; }
                ToastWindow.Notify("Perso modifié.");
                reload();
            }, accent: true);
            var edit = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
            edit.Children.Add(new TextBlock { Text = "Pseudo" });
            edit.Children.Add(name);
            edit.Children.Add(new TextBlock { Text = "Code de classe" });
            edit.Children.Add(cls);
            edit.Children.Add(save);
            actions.Children.Add(edit);
        }));
        bool armed = false;
        Button? del = null;
        del = UiButton("Supprimer", null, async (_, _) =>
        {
            if (!armed) { armed = true; del!.Content = "Sûr ? Re-clique"; return; }
            var error = await ClassNet.DevDeleteAsync(_devCode ?? "", p.Id);
            if (error != null) { ToastWindow.Notify("Refusé : " + error); return; }
            ToastWindow.Notify($"Perso « {p.Name} » supprimé.");
            reload();
        });
        actions.Children.Add(del);
        Grid.SetColumn(actions, 2);
        grid.Children.Add(actions);

        return new Border
        {
            Child = grid, Padding = new Thickness(10, 6, 10, 6), CornerRadius = new CornerRadius(10),
            Background = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)),
        };
    }
}
