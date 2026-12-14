using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BureautiqueApp;

/// <summary>Carte « Son » de l'accueil : sortie audio, volume général et volume de chaque appli.</summary>
public partial class MainWindow
{
    private sealed record DeviceItem(AudioDevice Device)
    {
        public override string ToString() => Device.Name;
    }

    private sealed class AppVolumeRow
    {
        public required Grid Root { get; init; }
        public required Slider Slider { get; init; }
        public required Button Mute { get; init; }
        public required TextBlock Value { get; init; }
        public bool Muted { get; set; }
    }

    private readonly Dictionary<string, AppVolumeRow> _appRows = new();
    private bool _soundLoading;
    private bool _masterMuted;
    private int _soundTick;

    private const string IconVolume = "", IconMuted = "";

    /// <summary>Appelé par l'accueil chaque seconde (seulement quand l'accueil est affiché).</summary>
    private void RefreshSound()
    {
        _soundLoading = true;
        try
        {
            // Liste des sorties : toutes les 5 s suffit (on branche rarement un casque).
            if (_soundTick++ % 5 == 0) RefreshSoundDevices();

            if (AudioManager.GetMaster() is { } master)
            {
                _masterMuted = master.Muted;
                if (!MasterVolumeSlider.IsMouseCaptureWithin) MasterVolumeSlider.Value = Math.Round(master.Volume * 100);
                MasterVolumeText.Text = master.Muted ? "muet" : $"{MasterVolumeSlider.Value:0} %";
                MasterMuteButton.Content = master.Muted ? IconMuted : IconVolume;
            }

            RefreshAppVolumes();
        }
        finally
        {
            _soundLoading = false;
        }
    }

    private void RefreshSoundDevices()
    {
        var devices = AudioManager.GetOutputDevices();
        var current = SoundDeviceBox.ItemsSource as List<DeviceItem>;
        bool same = current != null && current.Select(d => d.Device).SequenceEqual(devices);
        if (same) return;
        var items = devices.Select(d => new DeviceItem(d)).ToList();
        SoundDeviceBox.ItemsSource = items;
        SoundDeviceBox.SelectedIndex = items.FindIndex(d => d.Device.IsDefault);
    }

    private void RefreshAppVolumes()
    {
        var apps = AudioManager.GetApps();

        foreach (var key in _appRows.Keys.Except(apps.Select(a => a.Key)).ToList())
        {
            AppVolumesPanel.Children.Remove(_appRows[key].Root);
            _appRows.Remove(key);
        }

        for (int i = 0; i < apps.Count; i++)
        {
            var app = apps[i];
            if (!_appRows.TryGetValue(app.Key, out var row))
            {
                row = CreateAppRow(app);
                _appRows[app.Key] = row;
            }
            // Garde l'ordre (Deezer en premier).
            int index = AppVolumesPanel.Children.IndexOf(row.Root);
            if (index != i)
            {
                if (index >= 0) AppVolumesPanel.Children.RemoveAt(index);
                AppVolumesPanel.Children.Insert(Math.Min(i, AppVolumesPanel.Children.Count), row.Root);
            }

            row.Muted = app.Muted;
            if (!row.Slider.IsMouseCaptureWithin) row.Slider.Value = Math.Round(app.Volume * 100);
            row.Value.Text = app.Muted ? "muet" : $"{row.Slider.Value:0} %";
            row.Mute.Content = app.Muted ? IconMuted : IconVolume;
        }
        NoAppSoundText.Visibility = apps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private AppVolumeRow CreateAppRow(AppVolume app)
    {
        var grid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });

        var name = new TextBlock { Text = app.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = app.Name };
        var mute = new Button
        {
            Style = (Style)FindResource("IconButton"), Width = 36, Height = 30, Margin = new Thickness(0, 0, 8, 0),
            Content = IconVolume, ToolTip = "Couper / remettre le son de " + app.Name
        };
        var slider = new Slider
        {
            Minimum = 0, Maximum = 100, SmallChange = 1, LargeChange = 5, IsMoveToPointEnabled = true,
            VerticalAlignment = VerticalAlignment.Center
        };
        var value = new TextBlock { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right, Foreground = (Brush)FindResource("SubtleTextBrush") };

        Grid.SetColumn(mute, 1);
        Grid.SetColumn(slider, 2);
        Grid.SetColumn(value, 3);
        grid.Children.Add(name);
        grid.Children.Add(mute);
        grid.Children.Add(slider);
        grid.Children.Add(value);

        var row = new AppVolumeRow { Root = grid, Slider = slider, Mute = mute, Value = value };
        string key = app.Key;
        slider.ValueChanged += (_, _) =>
        {
            if (_soundLoading) return;
            AudioManager.SetAppVolume(key, (float)(slider.Value / 100));
            row.Muted = false;
            row.Mute.Content = IconVolume;
            value.Text = $"{slider.Value:0} %";
        };
        mute.Click += (_, _) =>
        {
            row.Muted = !row.Muted;
            AudioManager.SetAppMute(key, row.Muted);
            mute.Content = row.Muted ? IconMuted : IconVolume;
            value.Text = row.Muted ? "muet" : $"{slider.Value:0} %";
        };
        return row;
    }

    private void MasterVolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready || _soundLoading) return;
        AudioManager.SetMaster((float)(MasterVolumeSlider.Value / 100));
        _masterMuted = false;
        MasterMuteButton.Content = IconVolume;
        MasterVolumeText.Text = $"{MasterVolumeSlider.Value:0} %";
    }

    private void MasterMute_Click(object sender, RoutedEventArgs e)
    {
        _masterMuted = !_masterMuted;
        AudioManager.SetMasterMute(_masterMuted);
        MasterMuteButton.Content = _masterMuted ? IconMuted : IconVolume;
        MasterVolumeText.Text = _masterMuted ? "muet" : $"{MasterVolumeSlider.Value:0} %";
    }

    private void SoundDeviceBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || _soundLoading || SoundDeviceBox.SelectedItem is not DeviceItem item || item.Device.IsDefault) return;
        if (AudioManager.SetDefaultDevice(item.Device.Id))
        {
            ToastWindow.Notify("Son : " + item.Device.Name);
            _soundTick = 0;          // relit la liste au prochain passage
            RefreshSound();
        }
    }
}
