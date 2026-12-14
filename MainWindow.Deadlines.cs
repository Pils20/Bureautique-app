using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace BureautiqueApp;

/// <summary>Page « Rendus ISART » : deadlines avec compte à rebours, recherche des dates dans les cours.</summary>
public partial class MainWindow
{
    private static readonly CultureInfo FrenchCulture = CultureInfo.GetCultureInfo("fr-FR");
    private readonly DispatcherTimer _deadlineTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private Deadline? _deadlineEditing;

    // Couleurs : vert, orange, rouge, gris (fait).
    private static readonly Color[] UrgencyColors =
    {
        Color.FromRgb(0x4A, 0xDE, 0x80), Color.FromRgb(0xF5, 0x9E, 0x0B), Color.FromRgb(0xF0, 0x50, 0x5A), Color.FromRgb(0x6B, 0x6B, 0x80),
    };

    private void InitDeadlinesPage()
    {
        // Premier lancement : le rendu déjà connu (SHMUP). Le reste s'ajoute à la main ou via « Chercher dans mes cours ».
        if (!_app.Config.DeadlinesSeeded)
        {
            _app.Config.DeadlinesSeeded = true;
            // Seulement chez Léo (réglages déjà existants) : un PC tout neuf (version portable d'un pote) commence vide.
            if (_app.Config.Deadlines.Count == 0 && !AppConfig.IsBrandNew)
                _app.Config.Deadlines.Add(new Deadline
                {
                    Title = "Projet SHMUP (Godot C#)",
                    Subject = "Programmation",
                    Due = new DateTime(2027, 1, 19, 23, 59, 0),
                    Notes = "Heure à vérifier dans le cahier des charges.",
                });
            _app.Config.Save();
        }
        _deadlineTimer.Tick += (_, _) => RefreshDeadlines();
    }

    private void UpdateDeadlinesPage(bool visible)
    {
        if (visible)
        {
            RefreshDeadlines();
            _deadlineTimer.Start();
        }
        else
        {
            _deadlineTimer.Stop();
        }
    }

    private void RefreshDeadlines()
    {
        var now = DateTime.Now;
        bool showAll = DeadlinesShowDone.IsChecked == true;
        var items = _app.Config.Deadlines
            .Where(d => showAll || (!d.Done && d.Due > now.AddDays(-1)))
            .OrderBy(d => d.Done)
            .ThenBy(d => d.Due)
            .ToList();

        DeadlinesList.Children.Clear();
        foreach (var d in items) DeadlinesList.Children.Add(BuildDeadlineCard(d, now));
        DeadlinesEmpty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private Border BuildDeadlineCard(Deadline d, DateTime now)
    {
        var color = UrgencyColors[d.Urgency(now)];
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        grid.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(color), Margin = new Thickness(0, 2, 0, 2) });

        var info = new StackPanel { Margin = new Thickness(14, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(new TextBlock
        {
            Text = d.Title, FontSize = 15, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis,
            TextDecorations = d.Done ? TextDecorations.Strikethrough : null,
        });
        string when = d.Due.ToString("dddd d MMMM yyyy · HH:mm", FrenchCulture);
        info.Children.Add(new TextBlock
        {
            Text = (d.Subject.Length > 0 ? d.Subject + "  ·  " : "") + char.ToUpper(when[0]) + when[1..],
            FontSize = 12, Foreground = (Brush)FindResource("SubtleTextBrush"), Margin = new Thickness(0, 3, 0, 0),
        });
        if (d.Notes.Length > 0)
            info.Children.Add(new TextBlock
            {
                Text = d.Notes, FontSize = 12, Foreground = (Brush)FindResource("SubtleTextBrush"), Opacity = 0.8,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0),
            });
        Grid.SetColumn(info, 1);
        grid.Children.Add(info);

        var remaining = new TextBlock
        {
            Text = d.Done ? "Fait ✓" : Deadline.Remaining(d.Due, now),
            FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(color),
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0),
        };
        Grid.SetColumn(remaining, 2);
        grid.Children.Add(remaining);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        buttons.Children.Add(IconAction(d.Done ? "" : "", d.Done ? "Remettre à faire" : "Marquer comme fait", () =>
        {
            d.Done = !d.Done;
            SaveDeadlines();
        }));
        buttons.Children.Add(IconAction("", "Modifier", () => OpenDeadlineForm(d)));
        buttons.Children.Add(IconAction("", "Supprimer", () =>
        {
            if (MessageBox.Show(this, $"Supprimer « {d.Title} » ?", "Rendus ISART", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            _app.Config.Deadlines.Remove(d);
            SaveDeadlines();
        }));
        Grid.SetColumn(buttons, 3);
        grid.Children.Add(buttons);

        return new Border
        {
            Style = (Style)FindResource("Card"),
            Padding = new Thickness(14, 12, 10, 12),
            Margin = new Thickness(0, 0, 0, 8),
            Opacity = d.Done ? 0.6 : 1,
            Child = grid,
        };
    }

    private Button IconAction(string glyph, string tip, Action action)
    {
        var b = new Button { Style = (Style)FindResource("IconButton"), Content = glyph, Width = 32, ToolTip = tip };
        b.Click += (_, _) => action();
        return b;
    }

    private void SaveDeadlines()
    {
        _app.Config.Save();
        RefreshDeadlines();
        InteractiveWidgets.RaiseDeadlinesChanged();
    }

    private void DeadlinesShowDone_Click(object sender, RoutedEventArgs e) => RefreshDeadlines();

    // ----- Formulaire -----

    private void DeadlineAdd_Click(object sender, RoutedEventArgs e) => OpenDeadlineForm(null);

    private void OpenDeadlineForm(Deadline? d, DeadlineSuggestion? from = null)
    {
        _deadlineEditing = d;
        DeadlineFormTitle.Text = d == null ? "Nouveau rendu" : "Modifier le rendu";
        DateTime due = d?.Due ?? from?.Date ?? DateTime.Today.AddDays(7).AddHours(23).AddMinutes(59);
        DeadlineTitleBox.Text = d?.Title ?? from?.SuggestedTitle ?? "";
        DeadlineSubjectBox.Text = d?.Subject ?? "";
        DeadlineDateBox.Text = due.ToString("dd/MM/yyyy");
        DeadlineTimeBox.Text = due.ToString("HH:mm");
        DeadlineNotesBox.Text = d?.Notes ?? (from != null ? "Trouvé dans " + Path.GetFileName(from.File) : "");
        DeadlineFormStatus.Text = "";
        DeadlineForm.Visibility = Visibility.Visible;
        DeadlineTitleBox.Focus();
        DeadlineForm.BringIntoView();
    }

    private void DeadlineCancel_Click(object sender, RoutedEventArgs e) => DeadlineForm.Visibility = Visibility.Collapsed;

    private void DeadlineSave_Click(object sender, RoutedEventArgs e)
    {
        string title = DeadlineTitleBox.Text.Trim();
        if (title.Length == 0) { DeadlineFormStatus.Text = "Donne un titre au rendu."; return; }
        if (!DateTime.TryParseExact(DeadlineDateBox.Text.Trim(), new[] { "dd/MM/yyyy", "d/M/yyyy", "dd/MM/yy", "d/M/yy" },
                                    FrenchCulture, DateTimeStyles.None, out var date))
        { DeadlineFormStatus.Text = "Date invalide (jj/mm/aaaa)."; return; }
        string timeText = DeadlineTimeBox.Text.Trim().Replace('h', ':');
        if (timeText.EndsWith(':')) timeText += "00";
        if (!TimeSpan.TryParseExact(timeText, new[] { @"h\:mm", @"hh\:mm" }, FrenchCulture, out var time))
        { DeadlineFormStatus.Text = "Heure invalide (hh:mm)."; return; }

        var target = _deadlineEditing ?? new Deadline();
        target.Title = title;
        target.Subject = DeadlineSubjectBox.Text.Trim();
        target.Due = date.Date + time;
        target.Notes = DeadlineNotesBox.Text.Trim();
        if (_deadlineEditing == null) _app.Config.Deadlines.Add(target);
        DeadlineForm.Visibility = Visibility.Collapsed;
        SaveDeadlines();
    }

    // ----- Recherche dans les cours -----

    private async void DeadlineScan_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Dossier de tes cours / consignes ISART",
            InitialDirectory = Directory.Exists(_app.Config.DeadlinesScanFolder) ? _app.Config.DeadlinesScanFolder
                             : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        if (dlg.ShowDialog(this) != true) return;
        _app.Config.DeadlinesScanFolder = dlg.FolderName;
        _app.Config.Save();

        DeadlineSuggestions.Visibility = Visibility.Visible;
        DeadlineSuggestionsTitle.Text = "Recherche en cours…";
        DeadlineSuggestionsPanel.Children.Clear();

        string folder = dlg.FolderName;
        List<DeadlineSuggestion> found;
        try
        {
            found = await Task.Run(() => DeadlineScanner.Scan(folder, DateTime.Now));
        }
        catch (Exception ex)
        {
            DeadlineSuggestionsTitle.Text = "Erreur : " + ex.Message;
            return;
        }

        // On enlève ce qui est déjà dans la liste (même jour + titre proche).
        found = found.Where(s => !_app.Config.Deadlines.Any(d => d.Due.Date == s.Date.Date)).ToList();
        DeadlineSuggestionsTitle.Text = found.Count == 0
            ? "Aucune nouvelle date de rendu trouvée (les PDF ne sont pas lus, seulement leur nom)."
            : $"{found.Count} date(s) trouvée(s) — vérifie avant d'ajouter";

        foreach (var s in found)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var text = new StackPanel();
            string when = s.Date.ToString(s.HasTime ? "ddd d MMM yyyy · HH:mm" : "ddd d MMM yyyy", FrenchCulture);
            text.Children.Add(new TextBlock { Text = $"{when}  —  {s.SuggestedTitle}", FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            text.Children.Add(new TextBlock
            {
                Text = "« " + s.Context + " »", FontSize = 11, Foreground = (Brush)FindResource("SubtleTextBrush"),
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0),
            });
            text.Children.Add(new TextBlock { Text = s.File, FontSize = 10, Opacity = 0.6, TextTrimming = TextTrimming.CharacterEllipsis });
            row.Children.Add(text);
            var add = new Button { Content = "Ajouter…", Padding = new Thickness(10, 4, 10, 4), FontSize = 12, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top };
            add.Click += (_, _) =>
            {
                OpenDeadlineForm(null, s);
                DeadlineSuggestionsPanel.Children.Remove(row);
            };
            Grid.SetColumn(add, 1);
            row.Children.Add(add);
            DeadlineSuggestionsPanel.Children.Add(row);
        }
    }

    private void DeadlineSuggestionsClose_Click(object sender, RoutedEventArgs e) => DeadlineSuggestions.Visibility = Visibility.Collapsed;

    private void DeadlineWidget_Click(object sender, RoutedEventArgs e) =>
        _app.AddWidget(new WidgetConfig { Kind = WidgetKind.Deadlines, Mode = WidgetMode.Desktop });
}
