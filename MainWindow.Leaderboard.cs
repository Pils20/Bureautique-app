using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using BureautiqueApp.PcTools;

namespace BureautiqueApp;

/// <summary>
/// Classement en ligne de l'Aim trainer (Supabase) : un classement par mode, difficulté et durée
/// (« Gridshot · Normal · 30 s »), pour comparer des parties comparables. Ton meilleur score part tout seul à la fin d'une partie.
/// </summary>
public partial class MainWindow
{
    private const string AimLeaderboardGame = "blopb-aim";
    private StackPanel? _lbList;
    private TextBlock? _lbTitle, _lbStatus, _lbMine;
    private TextBox? _lbName;
    private readonly DispatcherTimer _lbDebounce = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private string _lbShown = "";

    /// <summary>Nom du classement pour les réglages actuels (ex. « Gridshot-Normal-30s »).</summary>
    private static string AimBoard(AimMode mode, AimDifficulty difficulty, int seconds) => $"{mode}-{difficulty}-{seconds}s";

    private string CurrentAimBoard => AimBoard(_app.Config.AimMode, _app.Config.AimDifficulty, _app.Config.AimSeconds);

    private void InitLeaderboard()
    {
        if (AimSetup.Content is not StackPanel setup) return;
        var cfg = _app.Config;
        if (cfg.AimPlayerId == Guid.Empty) { cfg.AimPlayerId = Guid.NewGuid(); _app.ScheduleSave(); }

        var stack = new StackPanel();
        var head = new DockPanel();
        var refresh = UiButton("Actualiser", "", (_, _) => RefreshLeaderboard(force: true));
        DockPanel.SetDock(refresh, Dock.Right);
        head.Children.Add(refresh);
        _lbTitle = new TextBlock { FontWeight = FontWeights.SemiBold, FontSize = 15, VerticalAlignment = VerticalAlignment.Center };
        head.Children.Add(_lbTitle);
        stack.Children.Add(head);

        // Pseudo (une fois pour toutes).
        var nameRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        nameRow.Children.Add(new TextBlock { Text = "Ton pseudo", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0), Foreground = (Brush)FindResource("SubtleTextBrush") });
        _lbName = new TextBox { Width = 180, MaxLength = 20, Text = cfg.AimPlayerName, ToolTip = "2 à 20 caractères, visible par tout le monde" };
        nameRow.Children.Add(_lbName);
        var save = UiButton("OK", null, (_, _) => SaveAimName());
        save.Margin = new Thickness(8, 0, 0, 0);
        nameRow.Children.Add(save);
        _lbName.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) SaveAimName(); };
        stack.Children.Add(nameRow);

        _lbStatus = UiHint("", new Thickness(0, 8, 0, 0));
        stack.Children.Add(_lbStatus);
        _lbMine = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 0) };
        _lbMine.SetResourceReference(TextBlock.ForegroundProperty, "AccentLightBrush");
        stack.Children.Add(_lbMine);
        _lbList = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        stack.Children.Add(_lbList);

        var card = new Border { Style = (Style)FindResource("Card"), Child = stack, Margin = new Thickness(0, 18, 0, 0) };
        setup.Children.Add(new TextBlock { Text = "Classement en ligne", Style = (Style)FindResource("SectionTitle"), Margin = new Thickness(0, 22, 0, 0) });
        setup.Children.Add(card);

        // Le classement suit les réglages (mode, difficulté, durée).
        _lbDebounce.Tick += (_, _) => { _lbDebounce.Stop(); RefreshLeaderboard(); };
        void Later() { _lbDebounce.Stop(); _lbDebounce.Start(); }
        AimModeGridshot.Click += (_, _) => Later();
        AimModeReflex.Click += (_, _) => Later();
        AimModeTracking.Click += (_, _) => Later();
        AimDifficultyChips.SelectionChanged += (_, _) => Later();
        AimDurationSlider.ValueChanged += (_, _) => Later();
        AimPage.IsVisibleChanged += (_, _) => { if (AimPage.IsVisible) RefreshLeaderboard(); };
        RefreshLeaderboard();
    }

    private void SaveAimName()
    {
        if (_lbName == null) return;
        string name = _lbName.Text.Trim();
        if (name.Length is < 2 or > 20) { if (_lbStatus != null) _lbStatus.Text = "Ton pseudo doit faire entre 2 et 20 caractères."; return; }
        _app.Config.AimPlayerName = name;
        _app.ScheduleSave();
        if (_lbStatus != null) _lbStatus.Text = $"Pseudo enregistré : {name}. Tes prochains records seront envoyés au classement.";
    }

    private async void RefreshLeaderboard(bool force = false)
    {
        if (_lbList == null || _lbTitle == null || _lbStatus == null || _lbMine == null) return;
        string board = CurrentAimBoard;
        var cfg = _app.Config;
        _lbTitle.Text = $"{AimModeLabel(cfg.AimMode)} · {DifficultyLabel(cfg.AimDifficulty)} · {cfg.AimSeconds} s";
        if (!Leaderboard.IsConfigured)
        {
            _lbStatus.Text = "Le classement en ligne n'est pas encore branché (projet Supabase à configurer).";
            return;
        }
        if (!force && board == _lbShown && _lbList.Children.Count > 0) return;
        _lbStatus.Text = "Chargement…";

        var top = await Leaderboard.TopAsync(AimLeaderboardGame, board);
        if (board != CurrentAimBoard) return;   // les réglages ont changé pendant le chargement
        _lbShown = board;
        _lbList.Children.Clear();
        if (top == null) { _lbStatus.Text = "Classement injoignable (pas de connexion ?)."; return; }

        _lbStatus.Text = top.Count == 0
            ? "Personne n'a encore de score ici : à toi d'ouvrir le classement !"
            : string.IsNullOrWhiteSpace(cfg.AimPlayerName) ? "Choisis un pseudo pour apparaître dans le classement." : "";

        string me = cfg.AimPlayerId.ToString();
        for (int i = 0; i < top.Count; i++)
        {
            var e = top[i];
            bool mine = e.PlayerId == me;
            var row = new Grid { Margin = new Thickness(0, 1, 0, 1) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            string medal = i switch { 0 => "🥇", 1 => "🥈", 2 => "🥉", _ => $"{i + 1}." };
            var rank = new TextBlock { Text = medal, FontWeight = FontWeights.SemiBold };
            var name = new TextBlock { Text = e.Player + (mine ? "  (toi)" : ""), TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = mine ? FontWeights.Bold : FontWeights.Normal };
            var score = new TextBlock { Text = FormatAimScore(cfg.AimMode, e.Score), FontWeight = FontWeights.SemiBold };
            Grid.SetColumn(name, 1);
            Grid.SetColumn(score, 2);
            row.Children.Add(rank);
            row.Children.Add(name);
            row.Children.Add(score);
            var line = new Border { Child = row, Padding = new Thickness(8, 4, 8, 4), CornerRadius = new CornerRadius(6) };
            if (mine) line.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush");
            _lbList.Children.Add(line);
        }

        // Ton rang, même si tu n'es pas dans le top 50.
        double myBest = cfg.AimOnlineBest.TryGetValue(board, out var b) ? b : -1;
        if (myBest < 0) { _lbMine.Text = ""; return; }
        int? place = await Leaderboard.RankAsync(AimLeaderboardGame, board, myBest);
        _lbMine.Text = place is { } p ? $"Ton record : {FormatAimScore(cfg.AimMode, myBest)} · {p}{(p == 1 ? "er" : "e")} au classement" : $"Ton record : {FormatAimScore(cfg.AimMode, myBest)}";
    }

    private static string FormatAimScore(AimMode mode, double score) => mode == AimMode.Tracking ? $"{score:0.#} %" : $"{score:0}";

    /// <summary>Fin de partie : si c'est ton record pour ce classement, il part en ligne et on affiche ton rang.</summary>
    private async void SubmitAimOnline(AimResult result)
    {
        var cfg = _app.Config;
        if (!Leaderboard.IsConfigured || result.Score <= 0) return;
        string board = AimBoard(result.Mode, result.Difficulty, result.Seconds);
        if (string.IsNullOrWhiteSpace(cfg.AimPlayerName))
        {
            AimResultDetails.Text += "\n🌐 Choisis un pseudo (sous les réglages) pour entrer dans le classement en ligne.";
            return;
        }
        double best = cfg.AimOnlineBest.TryGetValue(board, out var b) ? b : -1;
        if (result.Score <= best) return;   // pas un record : rien à envoyer

        string? error = await Leaderboard.SubmitAsync(AimLeaderboardGame, board, cfg.AimPlayerName, cfg.AimPlayerId, result.Score, result.Seconds);
        if (error != null) { AimResultDetails.Text += "\n🌐 Classement en ligne : " + error; return; }
        cfg.AimOnlineBest[board] = result.Score;
        _app.ScheduleSave();
        WorkTracker.ProfileChanged();   // le record apparaîtra dans tes stats « Ma classe »
        int? place = await Leaderboard.RankAsync(AimLeaderboardGame, board, result.Score);
        AimResultDetails.Text += place is { } p ? $"\n🌐 Nouveau record en ligne : {p}{(p == 1 ? "er" : "e")} au classement !" : "\n🌐 Record envoyé au classement en ligne.";
        _lbShown = "";
        RefreshLeaderboard(force: true);
    }
}
