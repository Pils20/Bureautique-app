using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using WinMedia = Windows.Media.Control;

namespace BureautiqueApp;

/// <summary>Ce qui joue en ce moment.</summary>
public sealed record NowPlaying(string Title, string Artist, string Album, string App, bool IsPlaying, BitmapImage? Cover,
                                TimeSpan Position, TimeSpan Duration);

/// <summary>
/// Lit et pilote la musique via les « contrôles multimédias » de Windows (ceux qui s'affichent quand on
/// appuie sur une touche de volume). Deezer, Spotify, YouTube dans le navigateur… y publient leur musique.
/// On privilégie Deezer s'il est ouvert.
/// </summary>
public sealed class MediaService
{
    private WinMedia.GlobalSystemMediaTransportControlsSessionManager? _manager;
    private string _lastCoverKey = "";
    private BitmapImage? _lastCover;

    public async Task<NowPlaying?> GetAsync()
    {
        try
        {
            _manager ??= await WinMedia.GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            var session = PickSession();
            if (session == null) return null;

            var props = await session.TryGetMediaPropertiesAsync();
            var playback = session.GetPlaybackInfo();
            var timeline = session.GetTimelineProperties();

            // La pochette : on ne la recharge que si le morceau a changé.
            string coverKey = props.Title + "|" + props.Artist + "|" + props.AlbumTitle;
            if (coverKey != _lastCoverKey)
            {
                _lastCoverKey = coverKey;
                _lastCover = props.Thumbnail != null ? await LoadCover(props.Thumbnail) : null;
            }

            bool playing = playback.PlaybackStatus == WinMedia.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var position = timeline.Position;
            // La position n'est mise à jour que de temps en temps : on rajoute le temps écoulé depuis.
            if (playing && timeline.LastUpdatedTime.Year > 2000)
                position += DateTimeOffset.Now - timeline.LastUpdatedTime;
            var duration = timeline.EndTime - timeline.StartTime;
            if (position > duration && duration > TimeSpan.Zero) position = duration;

            return new NowPlaying(props.Title ?? "", props.Artist ?? "", props.AlbumTitle ?? "",
                                  AppName(session.SourceAppUserModelId), playing, _lastCover, position, duration);
        }
        catch
        {
            return null;
        }
    }

    public async Task PlayPauseAsync() { if (PickSession() is { } s) await s.TryTogglePlayPauseAsync(); }
    public async Task NextAsync() { if (PickSession() is { } s) await s.TrySkipNextAsync(); }
    public async Task PreviousAsync() { if (PickSession() is { } s) await s.TrySkipPreviousAsync(); }

    private WinMedia.GlobalSystemMediaTransportControlsSession? PickSession()
    {
        if (_manager == null) return null;
        var sessions = _manager.GetSessions();
        return sessions.FirstOrDefault(s => s.SourceAppUserModelId.Contains("deezer", StringComparison.OrdinalIgnoreCase))
               ?? _manager.GetCurrentSession();
    }

    private static string AppName(string id)
    {
        if (id.Contains("deezer", StringComparison.OrdinalIgnoreCase)) return "Deezer";
        if (id.Contains("spotify", StringComparison.OrdinalIgnoreCase)) return "Spotify";
        if (id.Contains("chrome", StringComparison.OrdinalIgnoreCase)) return "Chrome";
        if (id.Contains("msedge", StringComparison.OrdinalIgnoreCase)) return "Edge";
        if (id.Contains("firefox", StringComparison.OrdinalIgnoreCase)) return "Firefox";
        return id.Split('!', '\\').LastOrDefault()?.Replace(".exe", "") ?? "Lecteur";
    }

    private static async Task<BitmapImage?> LoadCover(Windows.Storage.Streams.IRandomAccessStreamReference reference)
    {
        try
        {
            using var winStream = await reference.OpenReadAsync();
            using var stream = winStream.AsStreamForRead();
            var memory = new MemoryStream();
            await stream.CopyToAsync(memory);
            memory.Position = 0;

            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = memory;
            image.DecodePixelWidth = 300;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }
}
