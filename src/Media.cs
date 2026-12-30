using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;

namespace Kiyi;

public sealed class MediaState
{
    public string Title = "", Artist = "", SourceId = "";
    public bool Playing, CanSeek;
    public TimeSpan Position, Duration;
    public DateTime Stamp = DateTime.UtcNow;
    public ImageSource? Art;
    public TimeSpan Now
    {
        get
        {
            var p = Playing ? Position + (DateTime.UtcNow - Stamp) : Position;
            return Duration > TimeSpan.Zero && p > Duration ? Duration : p < TimeSpan.Zero ? TimeSpan.Zero : p;
        }
    }
}

/// <summary>Windows'un medya denetimlerine bağlanır (Spotify, tarayıcılar, oynatıcılar...).</summary>
public sealed class MediaService
{
    readonly Dispatcher _ui; readonly DispatcherTimer _debounce;
    GlobalSystemMediaTransportControlsSessionManager? _mgr;
    List<GlobalSystemMediaTransportControlsSession> _all = new(); volatile bool _relist = true;
    GlobalSystemMediaTransportControlsSession? _session;
    (TimeSpan To, DateTime At)? _seek;
    string? _preferred; string _artKey = ""; int _gen;

    public MediaState? State { get; private set; }
    public List<string> Sources { get; private set; } = new();
    public event Action? Changed;
    public bool Connected => _mgr != null;

    public MediaService(Dispatcher ui)
    {
        _ui = ui;
        _debounce = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromMilliseconds(120) };
        _debounce.Tick += async (_, _) => { _debounce.Stop(); try { await Refresh(); } catch (Exception e) { Log.Write("medya", e); } };
    }

    public async void Start()
    {
        try
        {
            _mgr = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _mgr.SessionsChanged += (_, _) => { _relist = true; Poke(); };
            _mgr.CurrentSessionChanged += (_, _) => Poke();
            Poke();
        }
        catch (Exception e) { Log.Write("medya denetimleri açılamadı", e); }
    }

    void OnMedia(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e) => Poke();
    void OnPlayback(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs e) => Poke();
    void OnTimeline(GlobalSystemMediaTransportControlsSession s, TimelinePropertiesChangedEventArgs e) => Poke();
    void Poke() => _ui.BeginInvoke(() => { if (!_debounce.IsEnabled) _debounce.Start(); });

    async Task Refresh()
    {
        if (_mgr == null) return;
        int gen = ++_gen;
        if (_relist)
        {
            // Yalnızca oturum listesi değişince yeniden bağlan; her yenilemede bağlanmak dinleyici biriktirirdi.
            _relist = false;
            foreach (var o in _all) { o.MediaPropertiesChanged -= OnMedia; o.PlaybackInfoChanged -= OnPlayback; o.TimelinePropertiesChanged -= OnTimeline; }
            _all = _mgr.GetSessions().ToList();
            foreach (var o in _all) { o.MediaPropertiesChanged += OnMedia; o.PlaybackInfoChanged += OnPlayback; o.TimelinePropertiesChanged += OnTimeline; }
        }
        var all = _all;
        Sources = all.Select(s => s.SourceAppUserModelId).Distinct().ToList();
        _session = all.FirstOrDefault(s => s.SourceAppUserModelId == _preferred) ?? _mgr.GetCurrentSession() ?? all.FirstOrDefault();
        if (_session == null) { State = null; _artKey = ""; Changed?.Invoke(); return; }

        var ses = _session;
        var p = await ses.TryGetMediaPropertiesAsync();
        if (gen != _gen || p == null) return;
        var info = ses.GetPlaybackInfo(); var t = ses.GetTimelineProperties();
        var st = new MediaState
        {
            Title = p.Title ?? "", Artist = p.Artist ?? "", SourceId = ses.SourceAppUserModelId,
            Playing = info?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
            CanSeek = info?.Controls?.IsPlaybackPositionEnabled ?? false,
            Position = t.Position - t.StartTime, Duration = t.EndTime - t.StartTime,
            Stamp = t.LastUpdatedTime.Year > 2000 ? t.LastUpdatedTime.UtcDateTime : DateTime.UtcNow
        };
        // Bazı oynatıcılar yeni konumu birkaç saniye geç bildirir; o arada eski konuma geri sıçrama.
        if (_seek is { } sk) { if (st.Stamp > sk.At || DateTime.UtcNow - sk.At > TimeSpan.FromSeconds(8) || st.Title != State?.Title) _seek = null; else { st.Position = sk.To; st.Stamp = sk.At; } }
        if (st.Title.Length == 0 && st.Artist.Length == 0) { State = null; Changed?.Invoke(); return; }
        var key = st.SourceId + "|" + st.Title + "|" + st.Artist;
        if (key == _artKey) st.Art = State?.Art;
        State = st; Changed?.Invoke();
        if ((key != _artKey || st.Art == null) && p.Thumbnail != null)
        {
            _artKey = key;
            try
            {
                using var ras = await p.Thumbnail.OpenReadAsync();
                using var ms = new MemoryStream();
                await ras.AsStreamForRead().CopyToAsync(ms); ms.Position = 0;
                var bi = new BitmapImage();
                bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 200; bi.StreamSource = ms; bi.EndInit(); bi.Freeze();
                if (_artKey == key && State != null) { State.Art = bi; Changed?.Invoke(); }
            }
            catch (Exception e) { Log.Write("albüm kapağı okunamadı", e); }
        }
        else _artKey = key;
    }

    async void Do(Func<GlobalSystemMediaTransportControlsSession, Windows.Foundation.IAsyncOperation<bool>> f)
    {
        if (_session == null) return;
        try { await f(_session); Poke(); } catch (Exception e) { Log.Write("medya komutu", e); }
    }
    public void Toggle() => Do(s => s.TryTogglePlayPauseAsync());
    public void Next() => Do(s => s.TrySkipNextAsync());
    public void Prev() => Do(s => s.TrySkipPreviousAsync());
    public void Seek(TimeSpan t)
    {
        var now = DateTime.UtcNow; _seek = (t, now); if (State != null) { State.Position = t; State.Stamp = now; Changed?.Invoke(); }
        Do(s => s.TryChangePlaybackPositionAsync(t.Ticks));
    }
    public void Choose(string source) { _preferred = source; Poke(); }

    public void SetDemo(MediaState? s) { State = s; Sources = s == null ? new() : new() { s.SourceId }; Changed?.Invoke(); }
}
