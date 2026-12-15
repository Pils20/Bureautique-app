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
            var go = UiButton("Créer mon perso", "", (_, _) => { OpenCharacterEditor(identity: true); InitClassPage(); }, accent: true);
            go.HorizontalAlignment = HorizontalAlignment.Left;
            var stack = new StackPanel();
            stack.Children.Add(UiHint("Choisis un pseudo, le code de ta classe (le même pour tout le monde, ex. ISART-PROG-1) et crée ton perso. " +
                                      "Ensuite, ton temps de travail te rapporte des points (1 par minute) à dépenser dans la boutique.", new Thickness(0, 0, 0, 12)));
            stack.Children.Add(go);
            ClassContent.Child = UiCard(stack, "Rejoins ta classe");
            return;
        }
        SetupTabs(ClassTabs, ClassContent, new[]
        {
            new TabDef("La place", "", BuildPlazaTab),
            new TabDef("Mon travail", "", BuildWorkTab),
            new TabDef("Boutique", "", BuildShopTab),
            new TabDef("Mon profil", "", BuildClassProfileTab),
        });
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
            w.Tag.Text = m.Name + (m.Id == ClassS.UserId ? " (toi)" : "");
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
        var visit = new Button { Content = m.Id == ClassS.UserId ? "Voir ma maison" : "Visiter sa maison", Padding = new Thickness(14, 6, 14, 6) };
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
            var mine = members.FirstOrDefault(m => m.Id == ClassS.UserId);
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
                row.Children.Add(new TextBlock { Text = $"{(i switch { 1 => "🥇", 2 => "🥈", 3 => "🥉", _ => i + "." })}  {m.Name}{(m.Id == ClassS.UserId ? " (toi)" : "")}" });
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
        }

        async void Load()
        {
            points.Text = "Chargement…";
            me = await ClassNet.GetMeAsync();
            items = await ClassNet.ShopAsync();
            if (me == null || items == null) { points.Text = "Boutique injoignable : " + ClassNet.LastError; return; }
            points.Text = $"🪙 {me.Points:N0} points";
            if (!items.Any(i => AvatarShop.SlotOf(i.Item) == _shopCategory)) _shopCategory = "hat";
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
        stack.Children.Add(UiHint(owned ? (house ? "Possédé (Ma maison)" : worn ? "Porté" : "Possédé") : $"🪙 {item.Price:N0}"));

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
        if (StartupSwitch.Parent is not Border startupCard || startupCard.Parent is not Panel settings) return;
        var row = UiRow("Mon perso et ma classe", "Modifier ton perso, ton pseudo ou ton code de classe (page « Ma classe »).",
            UiButton("Modifier", "", (_, _) => { if (OpenCharacterEditor(identity: true) && ClassTabs.Children.Count > 0) InitClassPage(); }));
        var card = new Border { Style = (Style)FindResource("Card"), Margin = new Thickness(0, 6, 0, 0), Padding = new Thickness(18, 10, 18, 10), Child = row };
        settings.Children.Insert(settings.Children.IndexOf(startupCard) + 1, card);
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
            card.Child = stack;
        }
        if (_devCode == null) Locked(); else Unlocked();
        return card;
    }
}
