using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace BureautiqueApp;

/// <summary>Onglet « Wi-Fi & réseau ».</summary>
public partial class MainWindow
{
    private sealed class StatTile
    {
        public required RingGauge Ring { get; init; }
        public required TextBlock Label { get; init; }
        public required TextBlock Sub { get; init; }
    }

    private readonly DispatcherTimer _wifiTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Dictionary<string, StatTile> _wifiTiles = new();
    private readonly Dictionary<string, TextBlock> _wifiFacts = new();
    private NetUsageMonitor? _netUsage;
    private bool _wifiActive, _wifiInit, _wifiBusy;
    private int _wifiTick;
    private long _lastRx = -1, _lastTx = -1;
    private DateTime _lastBytesTime;
    private AdapterInfo? _adapter;
    private WifiLink? _link;
    private string? _publicIp;
    private string _band = "2,4 GHz";
    private CancellationTokenSource? _speedTest;

    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>Appelé à chaque changement de page : la page Wi-Fi ne mesure que quand elle est affichée.</summary>
    private void UpdateWifiPage(bool visible)
    {
        if (visible && !_wifiInit) InitWifiPage();
        if (visible == _wifiActive) return;
        _wifiActive = visible;
        if (visible)
        {
            PingMonitor.Acquire();
            _netUsage ??= new NetUsageMonitor();
            _netUsage.Start();
            WifiService.RequestScan();
            _wifiTick = 0;
            _wifiTimer.Start();
            _ = RefreshWifi();
        }
        else
        {
            _wifiTimer.Stop();
            PingMonitor.Release();
            _netUsage?.Stop();
        }
    }

    private void InitWifiPage()
    {
        _wifiInit = true;
        _wifiTimer.Tick += async (_, _) => await RefreshWifi();

        Tile("score", "Qualité globale");
        Tile("signal", "Signal Wi-Fi");
        Tile("ping", "Ping Internet");
        Tile("box", "Ping box");
        Tile("jitter", "Gigue");
        Tile("loss", "Paquets perdus");

        BandChips.ItemsSource = new[] { "2,4 GHz", "5 GHz", "6 GHz" };
        BandChips.SelectedIndex = 0;
        _ = LoadPublicIpAsync();
    }

    private void Tile(string key, string label)
    {
        var ring = new RingGauge { Width = 74, Height = 74 };
        var title = new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
        var sub = new TextBlock { FontSize = 11, Foreground = (Brush)FindResource("SubtleTextBrush"), HorizontalAlignment = HorizontalAlignment.Center, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
        var panel = new StackPanel();
        panel.Children.Add(ring);
        panel.Children.Add(title);
        panel.Children.Add(sub);
        WifiTilesPanel.Children.Add(new Border
        {
            Style = (Style)FindResource("Card"), Width = 140, Margin = new Thickness(0, 0, 12, 12), Padding = new Thickness(10, 14, 10, 12), Child = panel
        });
        _wifiTiles[key] = new StatTile { Ring = ring, Label = title, Sub = sub };
    }

    private void Fact(string key, string label, string value)
    {
        if (!_wifiFacts.TryGetValue(key, out var text))
        {
            text = new TextBlock { FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
            var box = new StackPanel { Width = 220, Margin = new Thickness(0, 0, 14, 12) };
            box.Children.Add(new TextBlock { Text = label, FontSize = 11, Foreground = (Brush)FindResource("SubtleTextBrush") });
            box.Children.Add(text);
            WifiFactsPanel.Children.Add(box);
            _wifiFacts[key] = text;
        }
        text.Text = value;
    }

    private async Task LoadPublicIpAsync()
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            _publicIp = (await http.GetStringAsync("https://api.ipify.org")).Trim();
        }
        catch
        {
            _publicIp = null;
        }
    }

    // ---------------------------------------------------------------------
    //  Mise à jour chaque seconde
    // ---------------------------------------------------------------------

    private async Task RefreshWifi()
    {
        if (_wifiBusy) return;
        _wifiBusy = true;
        try
        {
            int tick = _wifiTick++;
            // Infos de la carte + Wi-Fi en arrière-plan (les appels Windows peuvent prendre quelques ms).
            bool slow = tick % 3 == 0;
            bool scan = tick % 10 == 2;
            var (adapter, link, neighbors) = await Task.Run(() =>
            {
                var a = WifiService.GetActiveAdapter();
                WifiLink? l = slow || _link == null ? WifiService.GetLink() : _link;
                IReadOnlyList<WifiNeighbor>? n = scan ? WifiService.GetNeighbors() : null;
                if (tick % 30 == 29) WifiService.RequestScan();
                return (a, l, n);
            });
            _adapter = adapter;
            if (slow) _link = link;

            // Débit : différence d'octets depuis la dernière seconde.
            double down = 0, up = 0;
            if (adapter != null)
            {
                var now = DateTime.Now;
                if (_lastRx >= 0)
                {
                    double seconds = Math.Max(0.2, (now - _lastBytesTime).TotalSeconds);
                    down = Math.Max(0, adapter.BytesReceived - _lastRx) * 8 / seconds / 1e6;
                    up = Math.Max(0, adapter.BytesSent - _lastTx) * 8 / seconds / 1e6;
                }
                _lastRx = adapter.BytesReceived;
                _lastTx = adapter.BytesSent;
                _lastBytesTime = now;
            }
            var internet = PingMonitor.InternetStats;
            var box = PingMonitor.BoxStats;
            NetChart.Add(down, up, internet.LastMs);

            UpdateWifiTiles(internet, box);
            if (slow) UpdateWifiFacts();
            if (neighbors != null) UpdateChannels(neighbors);
            if (slow) UpdateAdvice(internet, box);
            if (tick % 2 == 0) UpdateUsage();

            WifiLocationCard.Visibility = WifiService.LocationBlocked && (adapter?.IsWifi ?? true) ? Visibility.Visible : Visibility.Collapsed;
        }
        finally
        {
            _wifiBusy = false;
        }
    }

    private static Color? Bad(double? value, double warn, double bad) =>
        value >= bad ? Color.FromRgb(0xEF, 0x44, 0x44) : value >= warn ? Color.FromRgb(0xF5, 0x9E, 0x0B) : null;

    private int Score(PingStats internet, PingStats box)
    {
        double signal = _adapter?.IsWifi == false ? 1 : (_link?.SignalPercent ?? 50) / 100.0;
        double ping = internet.AverageMs is { } p ? Math.Clamp(1 - (p - 15) / 135, 0, 1) : 0.3;
        double jitter = internet.JitterMs is { } j ? Math.Clamp(1 - (j - 2) / 28, 0, 1) : 0.5;
        double loss = Math.Clamp(1 - internet.LossPercent / 8, 0, 1);
        return (int)Math.Round(100 * (signal * 0.35 + ping * 0.3 + jitter * 0.15 + loss * 0.2));
    }

    private void UpdateWifiTiles(PingStats internet, PingStats box)
    {
        int score = Score(internet, box);
        var t = _wifiTiles;
        t["score"].Ring.Set(score / 100.0, score.ToString(), "/ 100", score < 50 ? Color.FromRgb(0xEF, 0x44, 0x44) : score < 75 ? Color.FromRgb(0xF5, 0x9E, 0x0B) : null);
        t["score"].Sub.Text = score >= 85 ? "Excellente" : score >= 70 ? "Bonne" : score >= 50 ? "Moyenne" : "Mauvaise";

        if (_adapter?.IsWifi == false)
        {
            t["signal"].Ring.Set(1, "✓", "câble");
            t["signal"].Label.Text = "Connexion";
            t["signal"].Sub.Text = "Ethernet (filaire)";
        }
        else if (_link != null)
        {
            t["signal"].Ring.Set(_link.SignalPercent / 100.0, _link.SignalPercent.ToString(), "%", _link.SignalPercent < 40 ? Color.FromRgb(0xEF, 0x44, 0x44) : _link.SignalPercent < 60 ? Color.FromRgb(0xF5, 0x9E, 0x0B) : null);
            t["signal"].Sub.Text = _link.RssiDbm is { } dbm ? $"{dbm} dBm" : "";
        }
        else
        {
            t["signal"].Ring.Set(0, "--", "%");
            t["signal"].Sub.Text = WifiService.LocationBlocked ? "bloqué par Windows" : "";
        }

        t["ping"].Ring.Set(Math.Min(1, (internet.LastMs ?? 0) / 150), internet.LastMs is { } pi ? $"{pi:0}" : "--", "ms", Bad(internet.LastMs, 60, 120));
        t["ping"].Sub.Text = internet.AverageMs is { } avg ? string.Format(Fr, "moyenne {0:0} ms", avg) : "";
        t["box"].Ring.Set(Math.Min(1, (box.LastMs ?? 0) / 60), box.LastMs is { } pb ? $"{pb:0}" : "--", "ms", Bad(box.LastMs, 15, 40));
        t["box"].Sub.Text = _adapter?.Gateway ?? "";
        t["jitter"].Ring.Set(Math.Min(1, (internet.JitterMs ?? 0) / 40), internet.JitterMs is { } j ? j.ToString("0.0", Fr) : "--", "ms", Bad(internet.JitterMs, 10, 25));
        t["jitter"].Sub.Text = "variation du ping";
        t["loss"].Ring.Set(Math.Min(1, internet.LossPercent / 10), $"{internet.LossPercent:0}", "%", Bad(internet.LossPercent, 1, 5));
        t["loss"].Sub.Text = $"sur {internet.Samples} s";
    }

    private void UpdateWifiFacts()
    {
        var a = _adapter;
        var l = _link;
        WifiSubtitle.Text = a == null ? "Pas de connexion réseau détectée."
            : a.IsWifi ? $"Connecté en Wi-Fi{(l != null ? " à « " + l.Ssid + " »" : "")}."
            : "Connecté en Ethernet (câble).";
        if (l != null)
        {
            Fact("ssid", "Réseau", l.Ssid);
            Fact("band", "Bande / canal", $"{l.Band} · canal {l.Channel}");
            Fact("std", "Norme", l.Standard);
            Fact("sec", "Sécurité", l.Security);
            Fact("rate", "Débit du lien (réception / envoi)", string.Format(Fr, "{0:0} / {1:0} Mb/s", l.RxMbps, l.TxMbps));
            Fact("bssid", "Borne (BSSID)", l.Bssid);
        }
        if (a != null)
        {
            Fact("ip", "Adresse IP locale", $"{a.Ipv4}/{a.PrefixLength}");
            Fact("pub", "Adresse IP publique", _publicIp ?? "…");
            Fact("gw", "Box (passerelle)", a.Gateway ?? "--");
            Fact("dns", "Serveurs DNS", a.Dns.Length > 0 ? string.Join(", ", a.Dns) : "--");
            Fact("nic", "Carte réseau", a.Description);
            Fact("mac", "Adresse MAC", a.Mac);
            if (!a.IsWifi || l == null) Fact("speed", "Vitesse de la carte", a.LinkSpeedBps > 0 ? $"{a.LinkSpeedBps / 1e6:0} Mb/s" : "--");
            Fact("total", "Échangé depuis le démarrage", $"↓ {Size(a.BytesReceived)}  ·  ↑ {Size(a.BytesSent)}");
        }
    }

    private static string Size(long bytes) => bytes >= 1L << 30
        ? string.Format(Fr, "{0:0.0} Go", bytes / (double)(1L << 30))
        : string.Format(Fr, "{0:0} Mo", bytes / (double)(1L << 20));

    // ---------------------------------------------------------------------
    //  Conseils
    // ---------------------------------------------------------------------

    private void UpdateAdvice(PingStats internet, PingStats box)
    {
        var advice = new List<(string Icon, string Text, bool Warning)>();
        var l = _link;
        if (_adapter == null) advice.Add(("", "Aucune connexion réseau active.", true));
        else if (!_adapter.IsWifi) advice.Add(("", "Tu es en câble Ethernet : c'est la meilleure connexion pour jouer.", false));

        if (l != null)
        {
            if (l.SignalPercent < 40) advice.Add(("", "Signal faible : rapproche le PC de la box, enlève les obstacles (meubles en métal, murs) ou passe par un répéteur / un câble.", true));
            else if (l.SignalPercent < 60) advice.Add(("", "Signal moyen : ça marche, mais la latence peut varier en jeu.", true));

            if (l.Band == "2,4 GHz" && WifiService.LastScan.Any(n => n.Ssid == l.Ssid && n.Band != "2,4 GHz"))
                advice.Add(("", "Ta box émet aussi en 5 GHz (même nom) : connecte-toi en 5 GHz, c'est plus rapide et beaucoup moins encombré.", true));

            var load = WifiService.ChannelLoad(WifiService.LastScan.Where(n => n.Bssid != l.Bssid), l.Band);
            double mine = load.TryGetValue(l.Channel, out var v) ? v : 0;
            int? best = WifiService.BestChannel(WifiService.LastScan, l.Band, l.Bssid);
            int sharing = WifiService.LastScan.Count(n => n.Bssid != l.Bssid && n.Band == l.Band && Math.Abs(n.Channel - l.Channel) < (l.Band == "2,4 GHz" ? 5 : 1));
            if (sharing >= 3 && best != null && best != l.Channel)
                advice.Add(("", $"Ton canal {l.Channel} est partagé avec {sharing} réseaux voisins : dans la page de ta box, règle le Wi-Fi {l.Band} sur le canal {best}.", true));

            if (l.Security.StartsWith("Ouvert") || l.Security.StartsWith("WEP"))
                advice.Add(("", "Ton Wi-Fi n'est pas (bien) protégé : active WPA2 ou WPA3 dans ta box.", true));
        }

        if (box.AverageMs > 20) advice.Add(("", $"Le ping vers ta box est élevé ({box.AverageMs:0} ms) : le Wi-Fi lui-même est chargé ou brouillé (un autre appareil télécharge ? canal encombré ?).", true));
        if (internet.LossPercent >= 2) advice.Add(("", $"{internet.LossPercent:0} % de paquets perdus : en jeu ça donne des « téléportations ». Essaie le bouton « Nettoyer et optimiser » puis rapproche-toi de la box.", true));
        if (internet.JitterMs > 15) advice.Add(("", $"Ping instable (gigue {internet.JitterMs:0} ms) : souvent un téléchargement en cours, ici ou sur un autre appareil.", true));
        if (internet.AverageMs > 80 && box.AverageMs < 10) advice.Add(("", "Le Wi-Fi est bon mais Internet est lent après la box : ça vient de ton opérateur ou d'un gros téléchargement sur le réseau.", true));

        if (!advice.Any(a => a.Warning)) advice.Add(("", "Tout est bon : connexion stable et rapide.", false));

        WifiAdvicePanel.Children.Clear();
        foreach (var (icon, text, warning) in advice)
        {
            var row = new Grid { Margin = new Thickness(0, 3, 0, 5) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(new TextBlock
            {
                Text = icon, FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 15, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 0, 0),
                Foreground = warning ? new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24)) : new SolidColorBrush(Color.FromRgb(0x4A, 0xDE, 0x80))
            });
            var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(t, 1);
            row.Children.Add(t);
            WifiAdvicePanel.Children.Add(row);
        }
    }

    // ---------------------------------------------------------------------
    //  Réseaux voisins
    // ---------------------------------------------------------------------

    private void UpdateChannels(IReadOnlyList<WifiNeighbor> networks)
    {
        if (_link != null && _wifiTick < 15 && BandChips.SelectedItem as string != _link.Band)
            BandChips.SelectedItem = _link.Band; // au début : on montre la bande du réseau actuel
        int? best = WifiService.BestChannel(networks, _band, _link?.Bssid);
        ChannelGraph.Set(networks, _band, _link?.Bssid, best);
        int count = networks.Count(n => n.Band == _band);
        ChannelAdvice.Text = WifiService.LocationBlocked
            ? "Liste indisponible : autorise la localisation (encadré en haut de la page)."
            : count == 0 ? $"Aucun réseau en {_band}."
            : $"{count} réseau{(count > 1 ? "x" : "")} en {_band}." + (best != null ? $" Canal le plus libre : {best} (en vert)." : "");
    }

    private void BandChips_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (BandChips.SelectedItem is not string band) return;
        _band = band;
        UpdateChannels(WifiService.LastScan);
    }

    private void WifiRescan_Click(object sender, RoutedEventArgs e)
    {
        WifiService.RequestScan();
        ChannelAdvice.Text = "Scan en cours…";
        var once = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        once.Tick += async (_, _) =>
        {
            once.Stop();
            UpdateChannels(await Task.Run(WifiService.GetNeighbors));
        };
        once.Start();
    }

    private void WifiLocation_Click(object sender, RoutedEventArgs e) => WifiService.OpenLocationSettings();

    // ---------------------------------------------------------------------
    //  Qui consomme
    // ---------------------------------------------------------------------

    private void UpdateUsage()
    {
        if (_netUsage == null) return;
        if (!_netUsage.Running)
        {
            UsageStatusText.Text = "Indisponible : " + (_netUsage.Error ?? "") +
                " C'est le même réglage Windows que pour les FPS (page Overlay FPS → « Autoriser une fois pour toutes »).";
            return;
        }
        var since = DateTime.Now - _netUsage.Since;
        UsageStatusText.Text = $"Depuis {(since.TotalMinutes >= 1 ? $"{since.TotalMinutes:0} min" : $"{since.TotalSeconds:0} s")} (seulement quand cet onglet est ouvert). ↓ reçu · ↑ envoyé.";

        var apps = _netUsage.TopProcesses(8);
        var remotes = _netUsage.TopRemotes(8);
        long max = Math.Max(1, apps.Concat(remotes).Select(u => u.Total).DefaultIfEmpty(1).Max());
        FillUsage(UsageAppsPanel, apps, max, canClose: true);
        FillUsage(UsageRemotesPanel, remotes, max, canClose: false);
    }

    private void FillUsage(Panel panel, List<NetUsage> items, long max, bool canClose)
    {
        panel.Children.Clear();
        if (items.Count == 0)
        {
            panel.Children.Add(new TextBlock { Text = "Rien pour l'instant…", Foreground = (Brush)FindResource("SubtleTextBrush"), FontSize = 12 });
            return;
        }
        foreach (var item in items)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = new StackPanel();
            left.Children.Add(new TextBlock { Text = item.Label, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = item.Label });
            var bar = new Border { Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 3, 0, 2) };
            bar.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            bar.Width = Math.Max(3, 220.0 * item.Total / max);
            left.Children.Add(bar);
            left.Children.Add(new TextBlock { Text = $"↓ {Size(item.Down)}  ·  ↑ {Size(item.Up)}", FontSize = 11, Foreground = (Brush)FindResource("SubtleTextBrush") });
            grid.Children.Add(left);

            if (canClose && int.TryParse(item.Key, out int pid) && pid > 4 && pid != Environment.ProcessId)
            {
                var close = new Button
                {
                    Content = "", Style = (Style)FindResource("IconButton"), Width = 30, Height = 28, VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = $"Fermer {item.Label} (sur ce PC uniquement)"
                };
                close.Click += (_, _) => CloseProcess(pid, item.Label);
                Grid.SetColumn(close, 1);
                grid.Children.Add(close);
            }
            panel.Children.Add(grid);
        }
    }

    private void CloseProcess(int pid, string name)
    {
        if (MessageBox.Show(this, $"Fermer « {name} » ?\n\nS'il a des fichiers non enregistrés, ils seront perdus.",
                "BlopbLauncher", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try
        {
            using var p = Process.GetProcessById(pid);
            if (!p.CloseMainWindow() || !p.WaitForExit(3000)) p.Kill();
            ToastWindow.Notify($"{name} fermé");
        }
        catch
        {
            MessageBox.Show(this, $"Impossible de fermer « {name} » (protégé par Windows ?).", "BlopbLauncher", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void UsageReset_Click(object sender, RoutedEventArgs e)
    {
        _netUsage?.Reset();
        UpdateUsage();
    }

    // ---------------------------------------------------------------------
    //  Test de débit
    // ---------------------------------------------------------------------

    private async void SpeedTest_Click(object sender, RoutedEventArgs e)
    {
        if (_speedTest != null)
        {
            _speedTest.Cancel();
            return;
        }
        _speedTest = new CancellationTokenSource();
        SpeedTestButton.Content = "Arrêter";
        SpeedDownText.Text = SpeedUpText.Text = "--";
        SpeedPingText.Text = PingMonitor.InternetStats.AverageMs is { } p ? $"{p:0} ms" : "--";
        var progress = new Progress<(string Step, double Mbps)>(x =>
        {
            SpeedTestStatus.Text = $"{x.Step} en cours…";
            if (x.Step == "Réception") SpeedDownText.Text = LiveChart.FormatRate(x.Mbps);
            else SpeedUpText.Text = LiveChart.FormatRate(x.Mbps);
        });
        try
        {
            var (down, up) = await SpeedTest.RunAsync(progress, _speedTest.Token);
            SpeedDownText.Text = LiveChart.FormatRate(down);
            SpeedUpText.Text = LiveChart.FormatRate(up);
            SpeedTestStatus.Text = $"Terminé à {DateTime.Now:HH:mm}.";
        }
        catch (OperationCanceledException)
        {
            SpeedTestStatus.Text = "Test arrêté.";
        }
        catch
        {
            SpeedTestStatus.Text = "Test impossible (pas d'Internet ?).";
        }
        finally
        {
            _speedTest?.Dispose();
            _speedTest = null;
            SpeedTestButton.Content = "Lancer le test (≈ 15 s)";
        }
    }

    // ---------------------------------------------------------------------
    //  Nettoyage / optimisation
    // ---------------------------------------------------------------------

    private async void Optimize_Click(object sender, RoutedEventArgs e)
    {
        bool dns = OptDns.IsChecked == true, power = OptPower.IsChecked == true, arp = OptArp.IsChecked == true,
             delivery = OptDelivery.IsChecked == true, renew = OptRenew.IsChecked == true;
        string? adapterName = _adapter?.Name;
        OptimizeButton.IsEnabled = false;
        OptimizeResult.Text = "En cours…";
        var lines = await Task.Run(() =>
        {
            var result = new List<string>();
            if (dns) result.Add((WifiService.FlushDns() ? "✅" : "❌") + " Cache DNS vidé");
            if (power) result.Add((WifiService.WifiMaxPerformance() ? "✅" : "❌") + " Carte Wi-Fi en performances max");
            if (arp || delivery)
            {
                bool ok = WifiService.RunAdminCleanup(arp, delivery);
                if (arp) result.Add((ok ? "✅" : "❌") + " Caches ARP / NetBIOS vidés" + (ok ? "" : " (accord admin refusé ?)"));
                if (delivery) result.Add((ok ? "✅" : "❌") + " Envoi des mises à jour vers Internet coupé" + (ok ? "" : " (accord admin refusé ?)"));
            }
            if (renew && adapterName != null) result.Add((WifiService.RenewIp(adapterName) ? "✅" : "❌") + " Nouvelle adresse IP demandée à la box");
            return result;
        });
        OptimizeResult.Text = lines.Count == 0 ? "Coche au moins une action." : string.Join("\n", lines) + "\n\nPersonne d'autre sur le Wi-Fi n'a été touché.";
        OptimizeButton.IsEnabled = true;
        _lastRx = -1; // l'adresse IP a pu changer : on repart à zéro pour le graphique
    }

    // ---------------------------------------------------------------------
    //  Appareils
    // ---------------------------------------------------------------------

    private async void DevicesScan_Click(object sender, RoutedEventArgs e)
    {
        var adapter = _adapter ?? WifiService.GetActiveAdapter();
        if (adapter == null) { DevicesStatus.Text = "Pas de réseau."; return; }
        DevicesScanButton.IsEnabled = false;
        DevicesStatus.Text = "Scan en cours (≈ 5 s)…";
        var devices = await WifiService.ScanDevicesAsync(adapter);
        DevicesScanButton.IsEnabled = true;
        DevicesStatus.Text = $"{devices.Count} appareil{(devices.Count > 1 ? "s" : "")} trouvé{(devices.Count > 1 ? "s" : "")} à {DateTime.Now:HH:mm}.";

        DevicesPanel.Children.Clear();
        foreach (var d in devices)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            foreach (var width in new[] { 32.0, 130, 0, 150, 70 })
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(width) });
            string icon = d.Kind == "Ce PC" ? "" : d.Kind.StartsWith("Box") ? "" : d.Name.StartsWith("Téléphone") ? "" : "";
            var cells = new UIElement[]
            {
                new TextBlock { Text = icon, FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 15, VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = d.Ip, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = d.Name.Length > 0 ? $"{d.Name}  ·  {d.Kind}" : d.Kind, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = d.Mac, FontSize = 11, Foreground = (Brush)FindResource("SubtleTextBrush"), VerticalAlignment = VerticalAlignment.Center },
                new TextBlock { Text = d.PingMs is { } ms ? $"{ms} ms" : "—", HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                                Foreground = (Brush)FindResource("SubtleTextBrush") }
            };
            for (int i = 0; i < cells.Length; i++)
            {
                Grid.SetColumn(cells[i], i);
                grid.Children.Add(cells[i]);
            }
            DevicesPanel.Children.Add(grid);
        }
    }

    private void OpenBox_Click(object sender, RoutedEventArgs e)
    {
        string? gateway = (_adapter ?? WifiService.GetActiveAdapter())?.Gateway;
        if (gateway == null) return;
        try { Process.Start(new ProcessStartInfo($"http://{gateway}") { UseShellExecute = true }); }
        catch { }
    }
}
