using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using BureautiqueApp.PcTools;

namespace BureautiqueApp;

/// <summary>
/// Page « Ma maison » (sous Ma classe) : au départ la maison est abandonnée (toiles d'araignée, meubles cassés, poussière).
/// On la nettoie coin par coin avec ses points, puis on y pose les meubles et décos achetés dans la boutique.
/// L'inventaire liste tout ce qu'on a acheté et permet de le revendre au prix payé.
/// </summary>
public partial class MainWindow
{
    private void InitHousePage()
    {
        HouseTabs.Children.Clear();
        HouseContent.Child = null;
        if (!Leaderboard.IsConfigured || !ClassS.SetupDone)
        {
            var go = UiButton("Aller dans Ma classe", null, (_, _) => NavClass.IsChecked = true, accent: true);
            go.HorizontalAlignment = HorizontalAlignment.Left;
            var stack = new StackPanel();
            stack.Children.Add(UiHint("Crée d'abord ton perso dans « Ma classe » : ta maison est liée à ton compte de classe.", new Thickness(0, 0, 0, 12)));
            stack.Children.Add(go);
            HouseContent.Child = UiCard(stack, "Ma maison");
            return;
        }
        SetupTabs(HouseTabs, HouseContent, new[]
        {
            new TabDef("Ma maison", "", BuildHouseTab),
            new TabDef("Inventaire", "", BuildInventoryTab),
        });
    }

    // =====================================================================
    //  La maison
    // =====================================================================

    private FrameworkElement BuildHouseTab()
    {
        var stack = new StackPanel();
        var info = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        var host = new Border { CornerRadius = new CornerRadius(16), ClipToBounds = true, MinHeight = 200 };

        // Tout ce que Load() utilise est créé au-dessus : le bouton peut l'appeler.
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        var reload = UiButton("Actualiser", "\uE72C", (_, _) => Load());
        DockPanel.SetDock(reload, Dock.Right);
        head.Children.Add(reload);
        head.Children.Add(info);
        stack.Children.Add(head);
        stack.Children.Add(host);
        stack.Children.Add(UiHint("Clique sur le sol pour te déplacer (ou flèches / ZQSD après un clic dans la pièce). Clique sur un coin sale pour le nettoyer avec tes points. " +
                                  "Glisse tes meubles où tu veux (clic droit : retourner ou ranger). Les meubles se posent au sol, les cadres et posters au mur.", new Thickness(0, 8, 0, 0)));

        async void Load()
        {
            info.Text = "Chargement…";
            var me = await ClassNet.GetMeAsync();
            var spots = await ClassNet.SpotsAsync();
            if (me == null) { info.Text = "Maison injoignable : " + ClassNet.LastError; return; }
            if (spots == null || spots.Count == 0)
            {
                info.Text = "Lance d'abord le script supabase/class_v2.sql dans Supabase (SQL Editor) pour débloquer Ma maison.";
                return;
            }
            var state = HouseState.From(me.House);
            if (state.Placed.Count == 0 && ClassS.House.Placed.Count > 0) state = ClassS.House;   // pas encore envoyée
            state.Placed.RemoveAll(p => !me.Owned.Contains(p.I) || !HouseArt.Items.ContainsKey(p.I));
            ClassS.House = state;

            var cleaned = new HashSet<string>(me.Cleaned);
            int dirty = HouseArt.Spots.Count(s => !cleaned.Contains(s.Spot));
            int left = spots.Where(s => !cleaned.Contains(s.Spot)).Sum(s => s.Cost);
            string houseInfo = dirty == 0
                ? $"🪙 {me.Points:N0} points  ·  ✨ Maison toute propre !"
                : $"🪙 {me.Points:N0} points  ·  Propreté {100 * (HouseArt.Spots.Length - dirty) / HouseArt.Spots.Length} %  ·  encore {dirty} coin{(dirty > 1 ? "s" : "")} à nettoyer ({left:N0} points)";
            CoinText.Set(info, houseInfo);
            var scene = new HouseScene(this, state, cleaned, spots.ToDictionary(s => s.Spot), me.Points, editable: true) { Reload = Load };
            scene.AddPerson(ClassS.Avatar, ClassS.Name, controlled: true, asleep: false);
            host.Child = HostScene(scene);
        }

        stack.IsVisibleChanged += (_, _) => { if (stack.IsVisible) Load(); };
        Load();
        return stack;
    }

    /// <summary>Maison de quelqu'un de la classe : on y entre avec son perso, le propriétaire est là (il dort s'il est hors ligne).</summary>
    private FrameworkElement BuildVisitScene(ClassMember m)
    {
        var scene = new HouseScene(this, m.GetHouse(), new HashSet<string>(m.Cleaned ?? new List<string>()), new Dictionary<string, HouseSpot>(), 0, editable: false);
        bool mine = m.Id == ClassNet.MyId;
        if (!mine) scene.AddPerson(m.AvatarData(), m.Name, controlled: false, asleep: !m.Online);
        scene.AddPerson(ClassS.Avatar, ClassS.Name + (mine ? "" : " (toi)"), controlled: true, asleep: false);
        return HostScene(scene);
    }

    /// <summary>Affiche une scène de maison et l'anime (persos à 30 images/s, objets animés) seulement quand elle est visible.</summary>
    private static FrameworkElement HostScene(HouseScene scene)
    {
        var box = new Viewbox { Stretch = Stretch.Uniform, Child = scene.Canvas };
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        var clock = System.Diagnostics.Stopwatch.StartNew();
        double last = 0;
        int frame = 0;
        timer.Tick += (_, _) =>
        {
            double now = clock.Elapsed.TotalSeconds, dt = Math.Min(0.1, now - last);
            last = now;
            scene.Tick(dt);
            if (++frame % 3 == 0) scene.Animate();
        };
        box.IsVisibleChanged += (_, _) =>
        {
            if (box.IsVisible) { last = clock.Elapsed.TotalSeconds; timer.Start(); scene.FocusRoom(); }
            else timer.Stop();
        };
        box.Unloaded += (_, _) => timer.Stop();
        return box;
    }

    // =====================================================================
    //  Village : les maisons de la classe
    // =====================================================================

    private static readonly string[] FacadeColors = { "#F4A261", "#E9C46A", "#90BE6D", "#43AA8B", "#4D908E", "#577590", "#F28482", "#B5838D", "#9D8189", "#84A59D", "#F6BD60", "#7FB7BE" };

    private FrameworkElement BuildVillage()
    {
        var stack = new StackPanel();
        var info = UiHint("Chargement du village…", new Thickness(0, 0, 0, 10));
        var host = new Border { CornerRadius = new CornerRadius(16), ClipToBounds = true };
        stack.Children.Add(info);
        stack.Children.Add(host);

        async void ShowStreet()
        {
            info.Text = "Chargement du village…";
            var members = await ClassNet.MembersAsync();
            if (members == null) { info.Text = "Village injoignable : " + ClassNet.LastError; return; }
            members = members.OrderByDescending(m => m.Id == ClassNet.MyId).ThenByDescending(m => m.Online).ThenBy(m => m.Name).ToList();
            int online = members.Count(m => m.Online);
            info.Text = $"{members.Count} maison{(members.Count > 1 ? "s" : "")} · {online} en ligne. Clique sur une maison pour entrer.";

            const double slotW = 250, slotH = 300;
            int rows = Math.Max(1, (members.Count + 3) / 4);
            var street = new Canvas { Width = 1000, Height = rows * slotH + 20 };
            street.Children.Add(new Border { Width = 1000, Height = street.Height, Background = new LinearGradientBrush(Color.FromRgb(0x8E, 0xC9, 0x7A), Color.FromRgb(0x5E, 0x9E, 0x4F), 90) });
            for (int r = 0; r < rows; r++)
            {
                var road = new Border { Width = 1000, Height = 36, Background = new SolidColorBrush(Color.FromRgb(0xC9, 0xB0, 0x82)) };
                Canvas.SetTop(road, r * slotH + 252);
                street.Children.Add(road);
            }
            for (int i = 0; i < members.Count; i++)
            {
                var m = members[i];
                double x = i % 4 * slotW, y = i / 4 * slotH;
                int clean = 100 * (m.Cleaned?.Count(c => HouseArt.Spots.Any(s => s.Spot == c)) ?? 0) / HouseArt.Spots.Length;
                string color = FacadeColors[(int)((uint)StableHash(m.Id) % (uint)FacadeColors.Length)];
                var facade = new HouseFacadeView(color, clean / 100.0, m.Online) { Width = 220, Height = 200, Cursor = Cursors.Hand };
                Canvas.SetLeft(facade, x + 15);
                Canvas.SetTop(facade, y + 40);
                bool me = m.Id == ClassNet.MyId;
                var name = new TextBlock
                {
                    Text = m.Name + (me ? " (toi)" : ""), FontSize = 15, FontWeight = FontWeights.Bold, Foreground = Brushes.White, Width = slotW, TextAlignment = TextAlignment.Center,
                    Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 5, ShadowDepth = 0, Opacity = 0.9 },
                };
                Canvas.SetLeft(name, x);
                Canvas.SetTop(name, y + 10);
                // Le propriétaire attend devant sa porte s'il est en ligne ; sinon il dort à l'intérieur (fenêtres éteintes).
                var owner = new AvatarView { Width = 50, Height = 100, Data = m.AvatarData(), Time = 1, IsHitTestVisible = false };
                Canvas.SetLeft(owner, x + 168);
                Canvas.SetTop(owner, y + 150);
                var tip = new TextBlock { FontSize = 12, Foreground = Brushes.White, Width = slotW, TextAlignment = TextAlignment.Center, Text = (m.Online ? "🟢 " : "💤 ") + $"Propreté {clean} %" };
                Canvas.SetLeft(tip, x);
                Canvas.SetTop(tip, y + 262);
                var member = m;
                facade.MouseLeftButtonUp += (_, _) => Enter(member);
                facade.ToolTip = (me ? "Ta maison" : "La maison de " + m.Name) + (m.Online ? " · en ligne" : " · hors ligne (il dort)");
                street.Children.Add(facade);
                if (m.Online) street.Children.Add(owner);
                street.Children.Add(name);
                street.Children.Add(tip);
            }
            host.Child = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = street };
        }

        void Enter(ClassMember m)
        {
            bool me = m.Id == ClassNet.MyId;
            info.Text = me ? "Ta maison (pour la décorer : page Ma maison)." : $"Chez {m.Name} · clique sur le sol ou utilise les flèches / ZQSD pour te balader.";
            var back = UiButton("Retour au village", "\uE72B", (_, _) => ShowStreet());
            back.HorizontalAlignment = HorizontalAlignment.Left;
            back.Margin = new Thickness(0, 0, 0, 10);
            var panel = new StackPanel();
            panel.Children.Add(back);
            panel.Children.Add(new Border { CornerRadius = new CornerRadius(16), ClipToBounds = true, Child = BuildVisitScene(m) });
            host.Child = panel;
        }

        ShowStreet();
        return stack;
    }

    /// <summary>Petit hachage stable (la couleur d'une maison ne change pas d'un lancement à l'autre).</summary>
    private static int StableHash(string text)
    {
        unchecked
        {
            int h = 17;
            foreach (char c in text) h = h * 31 + c;
            return h & 0x7FFFFFFF;
        }
    }

    private DispatcherTimer? _houseSaveTimer;

    /// <summary>Disposition modifiée : enregistrée ici tout de suite, et envoyée au serveur un peu après (pas à chaque pixel).</summary>
    private void ScheduleHouseSave()
    {
        _app.ScheduleSave();
        if (_houseSaveTimer == null)
        {
            _houseSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.2) };
            _houseSaveTimer.Tick += async (_, _) =>
            {
                _houseSaveTimer.Stop();
                var error = await ClassNet.SaveHouseAsync(ClassS.House);
                if (error != null) ToastWindow.Notify("Maison pas enregistrée sur le serveur : " + error);
            };
        }
        _houseSaveTimer.Stop();
        _houseSaveTimer.Start();
    }

    private async void CleanSpot(HouseSpot spot, Action reload)
    {
        var (_, error) = await ClassNet.CleanAsync(spot.Spot);
        if (error != null) { ToastWindow.Notify("Nettoyage impossible : " + error); return; }
        ToastWindow.Notify($"« {spot.Name} » : c'est propre ! (−{spot.Cost} points)");
        reload();
    }

    /// <summary>La pièce avec ses coins sales et ses meubles ; glisser-déposer si editable.</summary>
    private sealed class HouseScene
    {
        private readonly MainWindow _owner;
        private readonly HouseState _state;
        private readonly HashSet<string> _cleaned;
        private readonly Dictionary<string, HouseSpot> _spots;
        private readonly int _points;
        private readonly bool _editable;
        private readonly List<HouseItemView> _animated = new();
        private readonly Rectangle _dark;
        public Canvas Canvas { get; } = new() { Width = HouseArt.RoomW, Height = HouseArt.RoomH, ClipToBounds = true };
        public Action? Reload { get; set; }
        public bool HasAnimated => _animated.Count > 0;

        public HouseScene(MainWindow owner, HouseState state, HashSet<string> cleaned, Dictionary<string, HouseSpot> spots, int points, bool editable)
        {
            _owner = owner;
            _state = state;
            _cleaned = cleaned;
            _spots = spots;
            _points = points;
            _editable = editable;

            var room = new HouseRoomView { CacheMode = new BitmapCache() };
            Panel.SetZIndex(room, -100000);
            Canvas.Children.Add(room);

            // Plus la maison est sale, plus elle est sombre.
            int dirty = HouseArt.Spots.Count(s => !cleaned.Contains(s.Spot));
            _dark = new Rectangle { Width = HouseArt.RoomW, Height = HouseArt.RoomH, Fill = Brushes.Black, IsHitTestVisible = false, Opacity = 0.42 * dirty / HouseArt.Spots.Length };
            Panel.SetZIndex(_dark, 100000);
            Canvas.Children.Add(_dark);

            foreach (var (spot, area) in HouseArt.Spots)
                if (!cleaned.Contains(spot)) AddSpot(spot, area);
            foreach (var placed in state.Placed) AddItem(placed);
        }

        private void AddSpot(string spot, Rect area)
        {
            var view = new HouseSpotView(spot) { Width = area.Width, Height = area.Height };
            Canvas.SetLeft(view, area.X);
            Canvas.SetTop(view, area.Y);
            Panel.SetZIndex(view, area.Bottom <= HouseArt.FloorY ? 50 : 20000 + (int)area.Bottom);
            if (_editable && _spots.TryGetValue(spot, out var info))
            {
                view.Cursor = Cursors.Hand;
                view.ToolTip = $"{info.Name}\nNettoyer : {info.Cost} points" + (_points < info.Cost ? $" (il t'en manque {info.Cost - _points})" : "");
                view.MouseLeftButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    if (_points < info.Cost) { ToastWindow.Notify($"Il te manque {info.Cost - _points} points pour nettoyer « {info.Name} »."); return; }
                    _owner.CleanSpot(info, () => Reload?.Invoke());
                };
            }
            Canvas.Children.Add(view);
        }

        private static int ZFor(HouseArt.ItemInfo info, double bottom) => info.Layer switch
        {
            "wall" => 100 + (int)bottom,
            "rug" => 10000 + (int)bottom,
            _ => 20000 + (int)bottom,
        };

        private void AddItem(PlacedItem placed)
        {
            if (!HouseArt.Items.TryGetValue(placed.I, out var info)) return;
            var view = new HouseItemView(placed.I) { Width = info.W, Height = info.H, Mirror = placed.F, Time = 1 };
            Canvas.SetLeft(view, placed.X);
            Canvas.SetTop(view, placed.Y);
            Panel.SetZIndex(view, ZFor(info, placed.Y + info.H));
            if (HouseArt.Animated(placed.I)) _animated.Add(view);
            Canvas.Children.Add(view);
            if (!_editable) return;

            view.Cursor = Cursors.SizeAll;
            view.ToolTip = (CharacterEditorWindow.ShopNames.TryGetValue(placed.I, out var name) ? name : placed.I) + "\nGlisse pour déplacer · clic droit : retourner / ranger";
            Point start = default;
            double ox = 0, oy = 0;
            bool dragging = false;
            view.MouseLeftButtonDown += (_, e) =>
            {
                start = e.GetPosition(Canvas);
                ox = placed.X; oy = placed.Y;
                dragging = view.CaptureMouse();
                Panel.SetZIndex(view, 90000);
                e.Handled = true;
            };
            view.MouseMove += (_, e) =>
            {
                if (!dragging) return;
                var p = e.GetPosition(Canvas);
                double x = Math.Clamp(ox + p.X - start.X, 0, HouseArt.RoomW - info.W);
                double y = Math.Clamp(oy + p.Y - start.Y, 0, HouseArt.RoomH - info.H);
                Canvas.SetLeft(view, x);
                Canvas.SetTop(view, y);
                bool invalid = Problem(placed.I, new Rect(x, y, info.W, info.H)) != null;
                if (invalid != view.Invalid) { view.Invalid = invalid; view.InvalidateVisual(); }
            };
            view.MouseLeftButtonUp += (_, e) =>
            {
                if (!dragging) return;
                dragging = false;
                view.ReleaseMouseCapture();
                e.Handled = true;
                double x = Canvas.GetLeft(view), y = Canvas.GetTop(view);
                string? problem = Problem(placed.I, new Rect(x, y, info.W, info.H));
                view.Invalid = false;
                view.InvalidateVisual();
                if (problem != null)
                {
                    Canvas.SetLeft(view, ox);
                    Canvas.SetTop(view, oy);
                    Panel.SetZIndex(view, ZFor(info, oy + info.H));
                    ToastWindow.Notify(problem);
                    return;
                }
                placed.X = Math.Round(x);
                placed.Y = Math.Round(y);
                Panel.SetZIndex(view, ZFor(info, placed.Y + info.H));
                if (Math.Abs(x - ox) > 0.5 || Math.Abs(y - oy) > 0.5) _owner.ScheduleHouseSave();
            };

            var menu = new ContextMenu();
            var flip = new MenuItem { Header = "Retourner" };
            flip.Click += (_, _) => { placed.F = !placed.F; view.Mirror = placed.F; view.InvalidateVisual(); _owner.ScheduleHouseSave(); };
            var store = new MenuItem { Header = "Ranger dans l'inventaire" };
            store.Click += (_, _) =>
            {
                _state.Placed.Remove(placed);
                Canvas.Children.Remove(view);
                _animated.Remove(view);
                _owner.ScheduleHouseSave();
            };
            menu.Items.Add(flip);
            menu.Items.Add(store);
            view.ContextMenu = menu;
        }

        /// <summary>Pourquoi on ne peut pas poser l'objet ici (null = c'est bon).</summary>
        public string? Problem(string item, Rect r) => HouseProblem(item, r, _cleaned);

        // ----- Les persos qui se baladent dans la pièce -----

        private sealed class Person
        {
            public required AvatarView View;
            public required FrameworkElement Root;
            public bool Controlled, Asleep;
            public double X, Y, Tx, Ty, Pause, Speed = 170;
            public readonly ScaleTransform Scale = new(1, 1, 60, 180);
        }

        private readonly List<Person> _people = new();
        private readonly HashSet<Key> _keys = new();
        private readonly Random _random = new();
        private bool _inputHooked;

        private const double MinX = 50, MaxX = HouseArt.RoomW - 50, MinY = HouseArt.FloorY + 34, MaxY = HouseArt.RoomH - 6;

        /// <summary>Ajoute un perso : controlled = le tien (clic sur le sol, flèches / ZQSD) ; sinon il se balade tout seul (ou dort).</summary>
        public void AddPerson(AvatarData data, string name, bool controlled, bool asleep)
        {
            var view = new AvatarView { Width = 80, Height = 160, Data = data, Asleep = asleep, IsHitTestVisible = false };
            var tag = new TextBlock
            {
                Text = name, FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 4, ShadowDepth = 0, Opacity = 0.9 },
            };
            var root = new StackPanel { Width = 120, IsHitTestVisible = false };
            root.Children.Add(tag);
            root.Children.Add(view);
            var p = new Person { View = view, Root = root, Controlled = controlled, Asleep = asleep };
            if (controlled) { p.X = 105; p.Y = HouseArt.FloorY + 40; }   // devant la porte
            else if (asleep) { p.X = 860; p.Y = HouseArt.RoomH - 30; }
            else { p.X = 300 + _random.NextDouble() * 400; p.Y = MinY + _random.NextDouble() * (MaxY - MinY); p.Speed = 90; }
            p.Tx = p.X; p.Ty = p.Y;
            root.RenderTransform = p.Scale;
            _people.Add(p);
            Canvas.Children.Add(root);
            Place(p);
            if (controlled) HookInput();
        }

        private void HookInput()
        {
            if (_inputHooked) return;
            _inputHooked = true;
            Canvas.Focusable = true;
            Canvas.FocusVisualStyle = null;
            Canvas.Background = Brushes.Transparent;
            Canvas.MouseLeftButtonDown += (_, _) => Canvas.Focus();
            // Clic sur le sol (pas sur un meuble ni un coin sale : ils gardent leur clic) = y aller.
            Canvas.MouseLeftButtonUp += (_, e) =>
            {
                if (e.Handled) return;
                var pos = e.GetPosition(Canvas);
                foreach (var p in _people.Where(p => p.Controlled))
                {
                    p.Tx = Math.Clamp(pos.X, MinX, MaxX);
                    p.Ty = Math.Clamp(pos.Y, MinY, MaxY);
                }
            };
            Canvas.KeyDown += (_, e) => { if (IsMoveKey(e.Key)) { _keys.Add(e.Key); e.Handled = true; } };
            Canvas.KeyUp += (_, e) => { if (_keys.Remove(e.Key)) e.Handled = true; };
            Canvas.LostKeyboardFocus += (_, _) => _keys.Clear();
        }

        private static bool IsMoveKey(Key k) => k is Key.Left or Key.Right or Key.Up or Key.Down or Key.Z or Key.Q or Key.S or Key.D or Key.W or Key.A;

        public void FocusRoom() { if (_inputHooked) Canvas.Focus(); }

        /// <summary>Fait avancer les persos (appelé ~30 fois par seconde).</summary>
        public void Tick(double dt)
        {
            foreach (var p in _people)
            {
                var v = p.View;
                v.Time += dt;
                double dx = 0, dy = 0;
                if (p.Asleep) { v.Walking = false; v.Refresh(); continue; }
                if (p.Controlled && _keys.Count > 0)
                {
                    if (_keys.Contains(Key.Left) || _keys.Contains(Key.Q) || _keys.Contains(Key.A)) dx -= 1;
                    if (_keys.Contains(Key.Right) || _keys.Contains(Key.D)) dx += 1;
                    if (_keys.Contains(Key.Up) || _keys.Contains(Key.Z) || _keys.Contains(Key.W)) dy -= 1;
                    if (_keys.Contains(Key.Down) || _keys.Contains(Key.S)) dy += 1;
                    double len = Math.Sqrt(dx * dx + dy * dy);
                    if (len > 0) { dx /= len; dy /= len; }
                    p.Tx = p.X; p.Ty = p.Y;   // le clavier annule la destination cliquée
                    p.X = Math.Clamp(p.X + dx * p.Speed * dt, MinX, MaxX);
                    p.Y = Math.Clamp(p.Y + dy * p.Speed * 0.7 * dt, MinY, MaxY);
                }
                else
                {
                    if (!p.Controlled && Math.Abs(p.Tx - p.X) < 3 && Math.Abs(p.Ty - p.Y) < 3)
                    {
                        if ((p.Pause -= dt) <= 0)
                        {
                            p.Pause = 1.5 + _random.NextDouble() * 4;
                            p.Tx = MinX + _random.NextDouble() * (MaxX - MinX);
                            p.Ty = MinY + _random.NextDouble() * (MaxY - MinY);
                        }
                    }
                    double tx = p.Tx - p.X, ty = p.Ty - p.Y, dist = Math.Sqrt(tx * tx + ty * ty);
                    if (dist > 2)
                    {
                        double step = Math.Min(dist, p.Speed * dt);
                        dx = tx / dist; dy = ty / dist;
                        p.X += dx * step;
                        p.Y += dy * step;
                    }
                }
                bool moving = Math.Abs(dx) + Math.Abs(dy) > 0.01;
                v.Walking = moving;
                if (moving) { v.Walk += dt * 10; if (Math.Abs(dx) > 0.2) v.Facing = dx < 0 ? -1 : 1; }
                Place(p);
                v.Refresh();
            }
        }

        private static void Place(Person p)
        {
            // Plus bas dans la pièce = plus près = un peu plus grand, et devant les meubles posés plus haut.
            double k = 0.92 + (p.Y - HouseArt.FloorY) / (HouseArt.RoomH - HouseArt.FloorY) * 0.16;
            p.Scale.ScaleX = p.Scale.ScaleY = k;
            System.Windows.Controls.Canvas.SetLeft(p.Root, p.X - 60);
            System.Windows.Controls.Canvas.SetTop(p.Root, p.Y - 180);
            Panel.SetZIndex(p.Root, 20000 + (int)p.Y);
        }

        public void Animate()
        {
            double t = DateTime.Now.TimeOfDay.TotalSeconds;
            foreach (var v in _animated) { v.Time = t; v.InvalidateVisual(); }
        }
    }

    /// <summary>Règles de pose : dans la pièce, au mur ou au sol selon l'objet, et pas sur un coin encore sale.</summary>
    private static string? HouseProblem(string item, Rect r, ICollection<string> cleaned)
    {
        if (!HouseArt.Items.TryGetValue(item, out var info)) return "objet inconnu";
        if (r.X < 0 || r.Y < 0 || r.Right > HouseArt.RoomW || r.Bottom > HouseArt.RoomH) return "Ça dépasse de la pièce.";
        if (info.Layer == "wall" && (r.Bottom > HouseArt.FloorY - 12 || r.Y < 12)) return "Ça s'accroche au mur, pas au sol.";
        if (info.Layer is "floor" or "rug" && r.Bottom < HouseArt.FloorY + 12) return "Ça se pose au sol.";
        foreach (var (spot, area) in HouseArt.Spots)
        {
            if (cleaned.Contains(spot)) continue;
            var inner = new Rect(area.X + 12, area.Y + 12, Math.Max(1, area.Width - 24), Math.Max(1, area.Height - 24));
            if (inner.IntersectsWith(r)) return "Cet endroit est encore sale : nettoie-le d'abord (clique dessus).";
        }
        return null;
    }

    /// <summary>Trouve une place libre pour un objet sorti de l'inventaire (sur le sol propre, ou au mur).</summary>
    private static Point? FindHouseSpot(string item, HouseState state, ICollection<string> cleaned)
    {
        if (!HouseArt.Items.TryGetValue(item, out var info)) return null;
        var taken = state.Placed.Where(p => HouseArt.Items.ContainsKey(p.I))
            .Select(p => new Rect(p.X, p.Y, HouseArt.Items[p.I].W, HouseArt.Items[p.I].H)).ToList();
        Point? fallback = null;
        double yFrom = info.Layer == "wall" ? 30 : HouseArt.RoomH - info.H - 8;
        double yTo = info.Layer == "wall" ? HouseArt.FloorY - 12 - info.H : HouseArt.FloorY + 12 - info.H;
        for (double y = yFrom; info.Layer == "wall" ? y <= yTo : y >= yTo; y += info.Layer == "wall" ? 20 : -20)
            for (double x = 20; x + info.W <= HouseArt.RoomW - 10; x += 20)
            {
                var r = new Rect(x, y, info.W, info.H);
                if (HouseProblem(item, r, cleaned) != null) continue;
                if (!taken.Any(t => t.IntersectsWith(r))) return new Point(x, y);
                fallback ??= new Point(x, y);
            }
        return fallback;
    }

    // =====================================================================
    //  Inventaire (tout ce qui a été acheté) + revente
    // =====================================================================

    private FrameworkElement BuildInventoryTab()
    {
        var stack = new StackPanel();
        var points = new TextBlock { FontSize = 18, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 4) };
        stack.Children.Add(points);
        stack.Children.Add(UiHint("Tout ce que tu as acheté. Tu peux le revendre au prix que tu l'as payé (clique deux fois sur « Vendre » pour confirmer).", new Thickness(0, 0, 0, 12)));
        var list = new StackPanel();
        stack.Children.Add(list);

        async void Load()
        {
            points.Text = "Chargement…";
            var me = await ClassNet.GetMeAsync();
            var shop = await ClassNet.ShopAsync();
            if (me == null || shop == null) { points.Text = "Inventaire injoignable : " + ClassNet.LastError; return; }
            var paid = await ClassNet.PurchasesAsync() ?? new Dictionary<string, int>();
            var prices = shop.ToDictionary(i => i.Item, i => i);
            CoinText.Set(points, $"🪙 {me.Points:N0} points  ·  {me.Owned.Count} objet{(me.Owned.Count > 1 ? "s" : "")}");
            var state = HouseState.From(me.House);
            if (state.Placed.Count == 0 && ClassS.House.Placed.Count > 0) state = ClassS.House;
            ClassS.House = state;
            var cleaned = new HashSet<string>(me.Cleaned);

            list.Children.Clear();
            if (me.Owned.Count == 0) { list.Children.Add(UiCard(UiHint("Rien pour l'instant : va faire un tour dans Ma classe → Boutique."), "Inventaire")); return; }
            foreach (var (slot, label, _) in AvatarShop.Categories)
            {
                var mine = me.Owned.Where(i => AvatarShop.SlotOf(i) == slot).ToList();
                if (mine.Count == 0) continue;
                var wrap = new WrapPanel();
                foreach (var item in mine)
                {
                    int price = paid.TryGetValue(item, out int p) ? p : prices.TryGetValue(item, out var si) ? si.Price : 0;
                    wrap.Children.Add(InventoryCard(item, price, state, cleaned, Load));
                }
                list.Children.Add(UiCard(wrap, label));
            }
        }

        stack.IsVisibleChanged += (_, _) => { if (stack.IsVisible) Load(); };
        Load();
        return stack;
    }

    private FrameworkElement InventoryCard(string item, int price, HouseState state, HashSet<string> cleaned, Action reload)
    {
        string slot = AvatarShop.SlotOf(item);
        bool house = AvatarShop.IsHouseItem(item);
        string name = CharacterEditorWindow.ShopNames.TryGetValue(item, out var n) ? n : item;
        FrameworkElement preview;
        if (house) preview = new HouseItemView(item) { Width = 120, Height = 110, Time = 1, HorizontalAlignment = HorizontalAlignment.Center };
        else
        {
            var data = ClassS.Avatar.Clone();
            AvatarShop.Set(data, slot, item);
            preview = new AvatarView { Width = 70, Height = 110, Data = data, Time = 1, HorizontalAlignment = HorizontalAlignment.Center };
        }

        var placed = state.Placed.FirstOrDefault(p => p.I == item);
        bool worn = !house && AvatarShop.Get(ClassS.Avatar, slot) == item;
        var stack = new StackPanel { Width = 160 };
        stack.Children.Add(preview);
        stack.Children.Add(new TextBlock { Text = name, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
        stack.Children.Add(UiHint((house ? (placed != null ? "Posé dans la maison" : "Rangé") : (worn ? "Porté" : "Pas porté")) + $"  ·  payé {price:N0}"));

        var buttons = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        if (house)
        {
            buttons.Children.Add(UiButton(placed != null ? "Ranger" : "Poser", null, (_, _) =>
            {
                if (placed != null) state.Placed.Remove(placed);
                else
                {
                    var spot = FindHouseSpot(item, state, cleaned);
                    if (spot == null) { ToastWindow.Notify("Pas de place libre pour ça : nettoie d'abord un coin de la maison."); return; }
                    state.Placed.Add(new PlacedItem { I = item, X = spot.Value.X, Y = spot.Value.Y });
                    ToastWindow.Notify($"« {name} » posé dans ta maison : va le placer où tu veux.");
                }
                ClassS.House = state;
                ScheduleHouseSave();
                reload();
            }));
        }
        else
        {
            buttons.Children.Add(UiButton(worn ? "Retirer" : "Porter", null, (_, _) =>
            {
                AvatarShop.Set(ClassS.Avatar, slot, worn ? "" : item);
                _app.ScheduleSave();
                WorkTracker.ProfileChanged();
                _ = ClassNet.SaveProfileAsync(ClassStats.Build());
                reload();
            }));
        }

        Button? sell = null;
        bool armed = false;
        var disarm = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        disarm.Tick += (_, _) => { disarm.Stop(); armed = false; if (sell != null) sell.Content = $"Vendre (+{price:N0})"; };
        sell = UiButton($"Vendre (+{price:N0})", null, async (_, _) =>
        {
            if (!armed) { armed = true; sell!.Content = "Sûr ? Re-clique"; disarm.Start(); return; }
            disarm.Stop();
            var (_, error) = await ClassNet.SellAsync(item);
            if (error != null) { ToastWindow.Notify("Vente impossible : " + error); return; }
            if (!house && AvatarShop.Get(ClassS.Avatar, slot) == item)
            {
                AvatarShop.Set(ClassS.Avatar, slot, "");
                WorkTracker.ProfileChanged();
                _ = ClassNet.SaveProfileAsync(ClassStats.Build());
            }
            state.Placed.RemoveAll(p => p.I == item);
            ClassS.House = state;
            _app.ScheduleSave();
            ToastWindow.Notify($"« {name} » vendu : +{price:N0} points");
            reload();
        });
        sell.Margin = new Thickness(6, 0, 0, 0);
        buttons.Children.Add(sell);
        stack.Children.Add(buttons);
        return new Border { Style = (Style)FindResource("Card"), Child = stack, Margin = new Thickness(0, 0, 12, 12) };
    }
}
