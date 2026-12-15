using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using BureautiqueApp.PcTools;

namespace BureautiqueApp;

/// <summary>Page « Réseau » : stabilité de la connexion (ping, jitter, pertes) et DNS.</summary>
public partial class MainWindow
{
    private readonly PingSession _pingSession = new();

    private void InitNetworkPage()
    {
        SetupTabs(NetworkTabs, NetworkContent, new[]
        {
            new TabDef("Stabilité", "", BuildStabilityTab),
            new TabDef("DNS", "", BuildDnsTab),
        });
        // La mesure s'arrête dès qu'on quitte la page (ou que la fenêtre se ferme).
        NetworkPage.IsVisibleChanged += (_, _) => { if (!NetworkPage.IsVisible) _pingSession.Stop(); };
    }

    // =====================================================================
    //  Stabilité
    // =====================================================================

    private FrameworkElement BuildStabilityTab()
    {
        string gateway = PingSession.Gateway() ?? "192.168.1.1";
        var targets = new (string Name, string Host)[]
        {
            ("Cloudflare", "1.1.1.1"), ("Google", "8.8.8.8"), ("Ta box", gateway),
        };
        string host = targets[0].Host;
        var custom = new TextBox { Width = 200, ToolTip = "Adresse d'un serveur de jeu, ex. 185.40.64.65" };
        var chart = new PingChart { Height = 170, Margin = new Thickness(0, 10, 0, 0) };
        var verdict = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 0), TextWrapping = TextWrapping.Wrap };

        var tiles = new UniformGrid { Rows = 1, Margin = new Thickness(0, 0, 0, 4) };
        TextBlock Tile(string label)
        {
            var value = new TextBlock { Text = "—", FontSize = 22, FontWeight = FontWeights.SemiBold, FontFamily = (FontFamily)FindResource("TitleFont") };
            var stack = new StackPanel();
            stack.Children.Add(UiHint(label));
            stack.Children.Add(value);
            tiles.Children.Add(new Border { Style = (Style)FindResource("Card"), Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 10, 0), Child = stack });
            return value;
        }
        var last = Tile("Ping"); var avg = Tile("Moyenne"); var minmax = Tile("Min / Max"); var jitter = Tile("Jitter"); var loss = Tile("Pertes");

        Button? startStop = null;
        void Refresh()
        {
            var s = _pingSession.Summary();
            string Ms(double? v) => v == null ? "—" : $"{v:0} ms";
            last.Text = s.Count == 0 ? "—" : s.Last == null ? "perdu" : Ms(s.Last);
            avg.Text = Ms(s.Average);
            minmax.Text = s.Min == null ? "—" : $"{s.Min:0} / {s.Max:0}";
            jitter.Text = Ms(s.Jitter);
            loss.Text = s.Count == 0 ? "—" : $"{s.LossPercent:0.#} %";
            loss.Foreground = s.LossPercent >= 2 ? new SolidColorBrush(Color.FromRgb(0xF8, 0x71, 0x71)) : (Brush)FindResource("TextBrush");
            verdict.Text = _pingSession.Running || s.Count > 0 ? PingSession.Verdict(s) : "Lance le test pour mesurer ta connexion.";
            chart.Samples = _pingSession.Samples;
        }
        _pingSession.Updated += () => Dispatcher.BeginInvoke(new Action(Refresh));

        var pills = new WrapPanel();
        foreach (var (name, h) in targets)
        {
            var target = h;
            var pill = new RadioButton
            {
                Style = (Style)FindResource("TabPill"), Content = $"{name}  ·  {h}", GroupName = "pingtarget", IsChecked = h == host,
                Margin = new Thickness(0, 0, 8, 8), FontSize = 12,
            };
            pill.Checked += (_, _) => { host = target; if (_pingSession.Running) _pingSession.Start(host); };
            pills.Children.Add(pill);
        }
        var customRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        customRow.Children.Add(custom);
        customRow.Children.Add(UiButton("Tester cette adresse", null, (_, _) =>
        {
            if (custom.Text.Trim().Length == 0) return;
            host = custom.Text.Trim();
            _pingSession.Start(host);
            if (startStop != null) startStop.Content = "Arrêter";
        }));
        customRow.Children[1].SetValue(MarginProperty, new Thickness(8, 0, 0, 0));
        pills.Children.Add(customRow);

        startStop = UiButton("Lancer le test", null, (_, _) =>
        {
            if (_pingSession.Running) { _pingSession.Stop(); startStop!.Content = "Lancer le test"; }
            else { _pingSession.Start(host); startStop!.Content = "Arrêter"; }
            Refresh();
        }, accent: true);
        NetworkPage.IsVisibleChanged += (_, _) => { if (!NetworkPage.IsVisible && startStop != null) startStop.Content = "Lancer le test"; };

        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        DockPanel.SetDock(startStop, Dock.Right);
        top.Children.Add(startStop);
        top.Children.Add(new TextBlock { Text = "Serveur à tester", FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });

        var testStack = new StackPanel();
        testStack.Children.Add(top);
        testStack.Children.Add(pills);

        var graph = new StackPanel();
        graph.Children.Add(tiles);
        graph.Children.Add(chart);
        graph.Children.Add(verdict);
        graph.Children.Add(UiHint("Un ping toutes les 0,5 s sur les 2 dernières minutes. Jitter = écart entre deux pings (au-delà de 15 ms, ça se sent en jeu). Pertes : au-delà de 1-2 %, attends-toi à des téléportations.",
            new Thickness(0, 8, 0, 0)));

        var root = new StackPanel();
        root.Children.Add(UiCard(testStack));
        root.Children.Add(UiCard(graph, "Résultat"));
        Refresh();
        return root;
    }

    // =====================================================================
    //  DNS
    // =====================================================================

    private FrameworkElement BuildDnsTab()
    {
        var current = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
        void ShowCurrent()
        {
            var servers = DnsTools.Current();
            var known = DnsTools.Providers.FirstOrDefault(p => servers.Contains(p.Primary));
            current.Text = servers.Length == 0 ? "DNS actuel : inconnu"
                : $"DNS actuel : {string.Join(", ", servers)}" + (known != null ? $"  ({known.Name})" : "  (probablement celui de ta box)");
        }
        ShowCurrent();

        var results = new Dictionary<string, TextBlock>();
        var list = new StackPanel();
        var status = UiHint("", new Thickness(0, 8, 0, 0));

        async Task Apply(DnsProvider? provider)
        {
            status.Text = "Windows va te demander une autorisation…";
            bool ok = await DnsTools.ApplyAsync(provider);
            status.Text = ok ? $"DNS changé : {provider?.Name ?? "automatique (box)"}." : "Changement annulé ou refusé.";
            ShowCurrent();
        }

        void AddRow(string name, string detail, string? server, DnsProvider? provider)
        {
            var result = new TextBlock { Text = "", MinWidth = 70, TextAlignment = TextAlignment.Right, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            if (server != null) results[server] = result;
            var right = new StackPanel { Orientation = Orientation.Horizontal };
            right.Children.Add(result);
            right.Children.Add(new Border { Width = 12 });
            right.Children.Add(UiButton("Utiliser", null, async (_, _) => await Apply(provider)));
            list.Children.Add(UiRow(name, detail, right));
            list.Children.Add(UiSeparator());
        }

        foreach (var p in DnsTools.Providers) AddRow(p.Name, $"{p.Primary} · {p.Secondary}  —  {p.Note}", p.Primary, p);
        AddRow("Automatique (box)", "Le DNS donné par ta box / ton opérateur", null, null);
        list.Children.RemoveAt(list.Children.Count - 1);

        Button? testAll = null;
        testAll = UiButton("Tester la rapidité", "", async (_, _) =>
        {
            testAll!.IsEnabled = false;
            var servers = DnsTools.Providers.Select(p => p.Primary).Concat(DnsTools.Current()).Distinct().ToList();
            foreach (var s in servers) if (results.TryGetValue(s, out var r)) r.Text = "…";
            var times = new Dictionary<string, double?>();
            foreach (var s in servers) times[s] = await DnsTools.MeasureAsync(s);
            double? best = times.Values.Where(v => v != null).Min();
            foreach (var (server, t) in times)
            {
                if (!results.TryGetValue(server, out var r)) continue;
                r.Text = t == null ? "pas de réponse" : $"{t:0} ms";
                r.Foreground = t != null && t == best ? new SolidColorBrush(Color.FromRgb(0x4A, 0xDE, 0x80)) : (Brush)FindResource("TextBrush");
            }
            var mine = DnsTools.Current().FirstOrDefault(s => !results.ContainsKey(s));
            status.Text = mine != null && times.TryGetValue(mine, out var m) && m != null ? $"Ton DNS actuel ({mine}) : {m:0} ms." : "";
            testAll.IsEnabled = true;
        }, accent: true);

        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        DockPanel.SetDock(testAll, Dock.Right);
        head.Children.Add(testAll);
        head.Children.Add(current);

        var root = new StackPanel();
        root.Children.Add(head);
        root.Children.Add(UiCard(list, "Serveurs DNS",
            "Le DNS traduit les noms de sites en adresses. Un DNS rapide accélère l'ouverture des sites et des launchers (pas le ping en jeu). Changer demande une autorisation Windows ; « Automatique » remet celui de ta box."));
        root.Children.Add(status);
        return root;
    }
}

/// <summary>Graphique du ping : une ligne, et un trait rouge pour chaque paquet perdu.</summary>
public sealed class PingChart : FrameworkElement
{
    private double?[] _samples = Array.Empty<double?>();

    public double?[] Samples
    {
        get => _samples;
        set { _samples = value; InvalidateVisual(); }
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0)), null, new Rect(0, 0, w, h), 8, 8);
        var values = _samples;
        if (values.Length < 2 || w < 20) return;

        double max = Math.Max(30, values.Where(v => v != null).Select(v => v!.Value).DefaultIfEmpty(30).Max() * 1.2);
        double step = w / (PingSession.Capacity - 1);
        double x0 = w - (values.Length - 1) * step;
        var accent = (Application.Current.TryFindResource("AccentBrush") as SolidColorBrush)?.Color ?? Colors.Red;

        // Lignes de repère (ms).
        var grid = new Pen(new SolidColorBrush(Color.FromArgb(0x20, 255, 255, 255)), 1);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        foreach (double ms in new[] { max / 3, max * 2 / 3 })
        {
            double y = h - ms / max * h;
            dc.DrawLine(grid, new Point(0, y), new Point(w, y));
            dc.DrawText(new FormattedText($"{ms:0} ms", CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 10,
                new SolidColorBrush(Color.FromArgb(0x90, 255, 255, 255)), dpi), new Point(6, y - 14));
        }

        var lost = new Pen(new SolidColorBrush(Color.FromArgb(0xC0, 0xF8, 0x71, 0x71)), 2);
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            bool open = false;
            for (int i = 0; i < values.Length; i++)
            {
                double x = x0 + i * step;
                if (values[i] is not double v) { dc.DrawLine(lost, new Point(x, 0), new Point(x, h)); open = false; continue; }
                var p = new Point(x, h - Math.Min(v, max) / max * h);
                if (!open) { ctx.BeginFigure(p, false, false); open = true; }
                else ctx.LineTo(p, true, true);
            }
        }
        geometry.Freeze();
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(accent), 2) { LineJoin = PenLineJoin.Round }, geometry);
    }
}
