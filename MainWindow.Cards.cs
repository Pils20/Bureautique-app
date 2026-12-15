using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using BureautiqueApp.PcTools;

namespace BureautiqueApp;

/// <summary>
/// Cartes à collectionner (Boutique → rayon « Cartes ») : 20 classiques + 20 dorées, en boosters de 3.
/// Le tirage est fait par le serveur : 2 classiques puis 1 dorée, toujours en dernier.
/// Ouverture : le booster tremble de plus en plus fort, s'illumine, explose dans un flash, puis on retourne les cartes une par une.
/// </summary>
public partial class MainWindow
{
    private FrameworkElement BuildCardsPanel(Action reloadShop)
    {
        var stack = new StackPanel { MinWidth = 700 };
        var head = new TextBlock { FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10), Text = "Chargement de ta collection…" };
        stack.Children.Add(head);
        var open = UiButton("Ouvrir un booster", null, (_, _) => { }, accent: true);
        open.HorizontalAlignment = HorizontalAlignment.Left;
        open.Margin = new Thickness(0, 0, 0, 14);
        stack.Children.Add(open);
        stack.Children.Add(UiHint("3 cartes par booster : 2 classiques, puis une carte dorée (rare), toujours en dernier.", new Thickness(0, 0, 0, 12)));
        var classic = new WrapPanel();
        var gold = new WrapPanel();
        stack.Children.Add(new TextBlock { Text = "Classiques", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 8) });
        stack.Children.Add(classic);
        stack.Children.Add(new TextBlock { Text = "Dorées (rares)", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 8) });
        stack.Children.Add(gold);

        async void Load()
        {
            var cards = await ClassNet.CardsAsync();
            int price = await ClassNet.BoosterPriceAsync();
            if (cards == null) { head.Text = "Collection injoignable (as-tu lancé supabase/class_v4.sql ?) : " + ClassNet.LastError; return; }
            int found = cards.Count(c => c.Value > 0);
            head.Text = $"🃏 Ma collection : {found} / 40";
            open.Content = CoinText.Make($"Ouvrir un booster ({CoinText.Coin} {price})");
            classic.Children.Clear();
            gold.Children.Clear();
            for (int i = 1; i <= 20; i++)
                foreach (var (prefix, panel) in new[] { ("c", classic), ("g", gold) })
                {
                    string id = $"{prefix}{i:00}";
                    int count = cards.TryGetValue(id, out int n) ? n : 0;
                    var view = new CardView(id) { Width = 96, Height = 138, Locked = count == 0, Count = count, Margin = new Thickness(0, 0, 10, 10) };
                    if (count > 0 && prefix == "g") view.Effect = new DropShadowEffect { Color = Color.FromRgb(0xFA, 0xCC, 0x15), BlurRadius = 14, ShadowDepth = 0, Opacity = 0.7 };
                    view.ToolTip = count == 0 ? $"N° {i} — pas encore trouvée" : $"Élève {i}{(prefix == "g" ? " (dorée)" : "")} · ×{count}";
                    panel.Children.Add(view);
                }
        }

        open.Click += (_, _) => StartBooster(() => { Load(); reloadShop(); });
        Load();
        return stack;
    }

    // =====================================================================
    //  Ouverture d'un booster
    // =====================================================================

    private Grid? _boosterOverlay;

    private void StartBooster(Action done)
    {
        if (_boosterOverlay != null) return;
        var overlay = new Grid { Background = new SolidColorBrush(Color.FromArgb(0xE8, 0x08, 0x08, 0x0C)) };
        Grid.SetRowSpan(overlay, 3);
        Panel.SetZIndex(overlay, 1000);
        _boosterOverlay = overlay;
        ShopPage.Children.Add(overlay);

        const double W = 900, H = 560;
        var stage = new Canvas { Width = W, Height = H, ClipToBounds = false };
        var stageShake = new TranslateTransform();
        stage.RenderTransform = stageShake;
        overlay.Children.Add(new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = stage, Margin = new Thickness(20) });

        var hint = new TextBlock { Width = W, TextAlignment = TextAlignment.Center, FontSize = 18, Foreground = Brushes.White, Text = "Clique sur le booster pour l'ouvrir !" };
        Canvas.SetTop(hint, H - 50);
        stage.Children.Add(hint);

        void Close()
        {
            ShopPage.Children.Remove(overlay);
            _boosterOverlay = null;
            done();
        }

        var closeButton = UiButton("Fermer", null, (_, _) => Close());
        closeButton.HorizontalAlignment = HorizontalAlignment.Right;
        closeButton.VerticalAlignment = VerticalAlignment.Top;
        closeButton.Margin = new Thickness(0, 16, 16, 0);
        overlay.Children.Add(closeButton);

        // ----- Le booster -----
        var pack = BuildPack();
        double packX = (W - 220) / 2, packY = 90;
        Canvas.SetLeft(pack, packX);
        Canvas.SetTop(pack, packY);
        var packRotate = new RotateTransform();
        var packScale = new ScaleTransform(1, 1);
        var packFloat = new TranslateTransform();
        pack.RenderTransformOrigin = new Point(0.5, 0.5);
        pack.RenderTransform = new TransformGroup { Children = { packScale, packRotate, packFloat } };
        var glow = new DropShadowEffect { Color = Color.FromRgb(0xFA, 0xCC, 0x15), BlurRadius = 10, ShadowDepth = 0, Opacity = 0.8 };
        pack.Effect = glow;
        stage.Children.Add(pack);
        packFloat.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-6, 6, TimeSpan.FromSeconds(1.4)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase() });

        bool opening = false;
        pack.Cursor = Cursors.Hand;
        pack.MouseLeftButtonUp += async (_, _) =>
        {
            if (opening) return;
            opening = true;
            pack.Cursor = null;
            hint.Text = "…";
            var request = ClassNet.OpenBoosterAsync();

            // 1. Il tremble de plus en plus fort, grossit et s'illumine.
            var shake = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(1.5) };
            double t = 0;
            for (int i = 0; i < 22; i++)
            {
                t += 1.5 / 22;
                double amp = 2 + i * 0.65;
                shake.KeyFrames.Add(new LinearDoubleKeyFrame(i % 2 == 0 ? amp : -amp, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(t))));
            }
            packFloat.BeginAnimation(TranslateTransform.YProperty, null);
            packRotate.BeginAnimation(RotateTransform.AngleProperty, shake);
            packScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, 1.15, TimeSpan.FromSeconds(1.5)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } });
            packScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, 1.15, TimeSpan.FromSeconds(1.5)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } });
            glow.BeginAnimation(DropShadowEffect.BlurRadiusProperty, new DoubleAnimation(10, 70, TimeSpan.FromSeconds(1.5)));
            // Toute la scène vibre sur la fin.
            var rumble = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromSeconds(0.9), Duration = TimeSpan.FromSeconds(0.6) };
            for (int i = 1; i <= 12; i++) rumble.KeyFrames.Add(new LinearDoubleKeyFrame(i % 2 == 0 ? 4 : -4, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(i * 0.05))));
            rumble.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.6))));
            stageShake.BeginAnimation(TranslateTransform.XProperty, rumble);

            await System.Threading.Tasks.Task.Delay(1500);
            var (cards, points, error) = await request;
            if (cards == null || cards.Count != 3)
            {
                packRotate.BeginAnimation(RotateTransform.AngleProperty, null);
                packScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                packScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                glow.BeginAnimation(DropShadowEffect.BlurRadiusProperty, null);
                hint.Text = "Booster impossible : " + (error ?? "erreur inconnue");
                return;
            }

            // 2. Flash blanc, le booster disparaît, éclats d'étoiles.
            var flash = new Rectangle { Width = W + 400, Height = H + 400, Fill = Brushes.White, Opacity = 0, IsHitTestVisible = false };
            Canvas.SetLeft(flash, -200);
            Canvas.SetTop(flash, -200);
            stage.Children.Add(flash);
            var flashAnim = new DoubleAnimationUsingKeyFrames();
            flashAnim.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.1))));
            flashAnim.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.7))));
            flash.BeginAnimation(OpacityProperty, flashAnim);
            await System.Threading.Tasks.Task.Delay(110);
            stage.Children.Remove(pack);
            Burst(stage, new Point(W / 2, 250), "#FDE68A", 18);

            // 3. Les 3 cartes, face cachée, en pile au centre. La dorée est tout en dessous : elle sort en dernier.
            hint.Text = "Clique sur la carte pour la retourner";
            var slots = new[] { 150.0, 370.0, 590.0 };
            var views = new List<(CardView View, TranslateTransform Move, ScaleTransform Flip)>();
            for (int i = 2; i >= 0; i--)
            {
                var view = new CardView(cards[i]) { Width = 160, Height = 230, FaceUp = false, Cursor = Cursors.Hand };
                var flip = new ScaleTransform(1, 1);
                var move = new TranslateTransform(i * 4, -i * 4);
                view.RenderTransformOrigin = new Point(0.5, 0.5);
                view.RenderTransform = new TransformGroup { Children = { flip, new RotateTransform((i - 1) * 4), move } };
                Canvas.SetLeft(view, 370);
                Canvas.SetTop(view, 140);
                view.Opacity = 0;
                view.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.3)) { BeginTime = TimeSpan.FromSeconds(0.15 * (2 - i)) });
                stage.Children.Add(view);
                views.Insert(0, (view, move, flip));
            }

            int next = 0;
            bool busy = false;
            async void RevealNext()
            {
                if (busy || next >= views.Count) return;
                busy = true;
                var (view, move, flip) = views[next];
                bool rare = view.Gold;
                if (rare)
                {
                    // La rare se fait désirer : elle tremble et brille avant de se retourner.
                    hint.Text = "✨ Carte rare…";
                    var tremble = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(0.8) };
                    for (int i = 1; i <= 16; i++) tremble.KeyFrames.Add(new LinearDoubleKeyFrame(i % 2 == 0 ? 3 + i * 0.3 : -3 - i * 0.3, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(i * 0.05))));
                    move.BeginAnimation(TranslateTransform.XProperty, tremble);
                    var aura = new DropShadowEffect { Color = Color.FromRgb(0xFA, 0xCC, 0x15), BlurRadius = 0, ShadowDepth = 0, Opacity = 1 };
                    view.Effect = aura;
                    aura.BeginAnimation(DropShadowEffect.BlurRadiusProperty, new DoubleAnimation(0, 60, TimeSpan.FromSeconds(0.8)));
                    await System.Threading.Tasks.Task.Delay(800);
                }
                // Retournement : la carte s'aplatit, change de face, et revient.
                flip.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, 0, TimeSpan.FromSeconds(0.14)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } });
                await System.Threading.Tasks.Task.Delay(140);
                view.FaceUp = true;
                view.InvalidateVisual();
                flip.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.28)) { EasingFunction = new BackEase { Amplitude = 0.5, EasingMode = EasingMode.EaseOut } });
                flip.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.15, 1, TimeSpan.FromSeconds(0.28)));
                if (rare)
                {
                    Burst(stage, new Point(450, 255), "#FACC15", 26);
                    stageShake.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-6, 0, TimeSpan.FromSeconds(0.35)) { EasingFunction = new ElasticEase { Oscillations = 3 } });
                }
                await System.Threading.Tasks.Task.Delay(rare ? 900 : 550);
                // Elle part à sa place.
                Panel.SetZIndex(view, 10 + next);
                view.Cursor = null;
                move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(slots[next] - 370, TimeSpan.FromSeconds(0.35)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromSeconds(0.35)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                next++;
                busy = false;
                if (next < views.Count) { hint.Text = next == 2 ? "Dernière carte : la rare !" : "Clique pour la suivante"; return; }

                CoinText.Set(hint, $"Ajoutées à ta collection ! Il te reste 🪙 {points:N0} points.");
                var again = UiButton("Ouvrir un autre booster", null, (_, _) => { Close(); StartBooster(done); }, accent: true);
                var finish = UiButton("Voir ma collection", null, (_, _) => Close());
                var center = new Border { Width = W, Child = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { again, finish } } };
                Canvas.SetTop(center, H - 100);
                stage.Children.Add(center);
            }

            foreach (var (view, _, _) in views) view.MouseLeftButtonUp += (_, _) => RevealNext();
            overlay.MouseLeftButtonUp += (_, e) => { if (e.OriginalSource == overlay) RevealNext(); };
        };
    }

    /// <summary>Le paquet du booster : papier métallisé, logo, bandes dentelées.</summary>
    private static Border BuildPack()
    {
        var foil = new LinearGradientBrush(new GradientStopCollection
        {
            new(Color.FromRgb(0x7C, 0x3A, 0xED), 0), new(Color.FromRgb(0xEC, 0x48, 0x99), 0.45), new(Color.FromRgb(0xF9, 0x73, 0x16), 0.75), new(Color.FromRgb(0xFA, 0xCC, 0x15), 1),
        }, 55);
        var content = new Grid();
        content.Children.Add(new Border
        {
            Margin = new Thickness(0, 16, 0, 16),
            Background = new LinearGradientBrush(new GradientStopCollection
            {
                new(Color.FromArgb(0, 255, 255, 255), 0.3), new(Color.FromArgb(90, 255, 255, 255), 0.5), new(Color.FromArgb(0, 255, 255, 255), 0.7),
            }, 30),
        });
        var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        label.Children.Add(new Border
        {
            Width = 84, Height = 84, CornerRadius = new CornerRadius(42), Background = new SolidColorBrush(Color.FromRgb(0xE5, 0x48, 0x4D)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xFD, 0xE6, 0x8A)), BorderThickness = new Thickness(4), HorizontalAlignment = HorizontalAlignment.Center,
            Child = new TextBlock { Text = "B", FontSize = 46, FontWeight = FontWeights.Black, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        });
        label.Children.Add(new TextBlock { Text = "BLOPB", FontSize = 30, FontWeight = FontWeights.Black, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) });
        label.Children.Add(new TextBlock { Text = "BOOSTER · 3 CARTES", FontSize = 13, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, Opacity = 0.9 });
        content.Children.Add(label);
        // Bandes dentelées en haut et en bas (le « scellé » du paquet).
        foreach (var top in new[] { true, false })
        {
            var band = new Border { Height = 16, VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Bottom, Background = new SolidColorBrush(Color.FromArgb(0x88, 0x1E, 0x1B, 0x4B)) };
            content.Children.Add(band);
        }
        return new Border { Width = 220, Height = 320, CornerRadius = new CornerRadius(12), Background = foil, BorderBrush = Brushes.White, BorderThickness = new Thickness(2), Child = content, ClipToBounds = true };
    }

    /// <summary>Éclats d'étoiles qui partent du centre et s'effacent.</summary>
    private static void Burst(Canvas stage, Point center, string color, int count)
    {
        var random = new Random();
        var brush = AvatarView.B(color);
        for (int i = 0; i < count; i++)
        {
            double angle = i * 2 * Math.PI / count + random.NextDouble() * 0.3, dist = 140 + random.NextDouble() * 160, size = 6 + random.NextDouble() * 8;
            var dot = new Ellipse { Width = size, Height = size, Fill = brush, IsHitTestVisible = false };
            var move = new TranslateTransform();
            dot.RenderTransform = move;
            Canvas.SetLeft(dot, center.X - size / 2);
            Canvas.SetTop(dot, center.Y - size / 2);
            stage.Children.Add(dot);
            var duration = TimeSpan.FromSeconds(0.7 + random.NextDouble() * 0.3);
            move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, Math.Cos(angle) * dist, duration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, Math.Sin(angle) * dist, duration) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            var fade = new DoubleAnimation(1, 0, duration);
            fade.Completed += (_, _) => stage.Children.Remove(dot);
            dot.BeginAnimation(OpacityProperty, fade);
        }
    }
}
