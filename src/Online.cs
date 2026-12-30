using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Kiyi;

static class Web
{
    public static readonly HttpClient Http = New();
    static HttpClient New() { var h = new HttpClient { Timeout = TimeSpan.FromSeconds(20) }; h.DefaultRequestHeaders.UserAgent.ParseAdd("Kiyi/" + typeof(Web).Assembly.GetName().Version!.ToString(2)); return h; }
    public static bool Expected(Exception e) => e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException or System.IO.IOException or IndexOutOfRangeException;
}

/// <summary>Seçilen şehrin havası; şehir seçilmeden hiçbir istek gitmez.</summary>
public sealed class WeatherService
{
    readonly DispatcherTimer _t; bool _busy; DateTime _next; string _for = "";
    static WeatherOptions O => SettingsStore.Current.Weather;
    public WeatherNow? Now { get; private set; }
    public string? Problem { get; private set; }
    public event Action? Changed;
    public WeatherService(Dispatcher ui) { _t = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromSeconds(30) }; _t.Tick += (_, _) => Refresh(); }
    public void Start() { _t.Start(); Refresh(); }
    public void Stop() => _t.Stop();

    public async void Refresh()
    {
        if (O.City.Length == 0) { if (Now != null) { Now = null; Changed?.Invoke(); } return; }
        var key = $"{O.Lat}|{O.Lon}"; if (_busy || key == _for && DateTime.UtcNow < _next) return;
        if (key != _for) Now = null; _busy = true; _for = key;
        try { var w = WeatherFeeds.Parse(await Web.Http.GetStringAsync(WeatherFeeds.Url(O.Lat, O.Lon))); if (key == $"{O.Lat}|{O.Lon}") Now = w; Problem = null; _next = DateTime.UtcNow.AddMinutes(20); }
        catch (Exception e) when (Web.Expected(e)) { if (Problem == null) Log.Write("hava durumu", e); Problem = "Hava durumu alınamadı."; _next = DateTime.UtcNow.AddMinutes(3); }
        finally { _busy = false; }
        Changed?.Invoke();
    }
    public static async Task<List<City>> Find(string q) => WeatherFeeds.ParseCities(await Web.Http.GetStringAsync(WeatherFeeds.CityUrl(q)));
    public void SetDemo(WeatherNow n) { Now = n; Changed?.Invoke(); }
}

/// <summary>Çalan şarkının zaman damgalı sözleri. Ayar kapalıyken şarkı adı hiçbir yere gönderilmez.</summary>
public sealed class LyricsService
{
    readonly App _app; readonly Dictionary<string, List<LyricLine>> _cache = new(); string _key = "";
    public List<LyricLine> Lines { get; private set; } = new();
    public event Action? Changed;
    public LyricsService(App app) { _app = app; app.Media.Changed += Check; }

    public async void Check()
    {
        var m = _app.Media.State; var on = SettingsStore.Current.Island.Lyrics && !_app.Demo && m is { Title.Length: > 0, Artist.Length: > 0 };
        var key = on ? $"{m!.Title}|{m.Artist}|{m.Duration.TotalSeconds:0}" : ""; if (key == _key || _app.Demo) return;
        _key = key; if (Lines.Count > 0) { Lines = new(); Changed?.Invoke(); } if (!on) return;
        if (!_cache.TryGetValue(key, out var l))
        {
            var (t, a) = LyricsFeeds.Clean(m!.Title, m.Artist); var d = m.Duration;
            try { await Task.Delay(600); if (key != _key) return; l = LyricsFeeds.ParseSearch(await Web.Http.GetStringAsync(LyricsFeeds.Url(t, a)), d); }
            catch (Exception e) when (Web.Expected(e)) { Log.Write("şarkı sözü alınamadı: " + e.GetType().Name); if (key == _key) _key = ""; await Task.Delay(1); return; }
            if (_cache.Count > 60) _cache.Clear(); _cache[key] = l;
        }
        if (key == _key) { Lines = l; Changed?.Invoke(); }
    }
    public string? Current()
    {
        if (Lines.Count == 0 || _app.Media.State is not { } m) return null; int i = LyricsFeeds.IndexAt(Lines, m.Now + TimeSpan.FromMilliseconds(150)); return i < 0 ? "" : Lines[i].Text;
    }
    public string? Next() { if (Lines.Count == 0 || _app.Media.State is not { } m) return null; int i = LyricsFeeds.IndexAt(Lines, m.Now + TimeSpan.FromMilliseconds(150)) + 1; return i < Lines.Count ? Lines[i].Text : ""; }
    public void SetDemo(List<LyricLine> l) { Lines = l; Changed?.Invoke(); }
}

/// <summary>Merkez Bankası kurları. Yalnızca aramaya bir para tutarı yazılınca indirilir; yazılan tutar gönderilmez.</summary>
public sealed class RateService
{
    DateTime _next; bool _busy; public RateFeeds.Rates? Now { get; private set; } public bool Failed { get; private set; }
    /// <summary>Kur gerekiyorsa indirir; yeni bir sonuç geldiyse true.</summary>
    public async Task<bool> Need()
    {
        if (_busy || DateTime.UtcNow < _next) return false; _busy = true;
        try { Now = RateFeeds.Parse(await Web.Http.GetStringAsync(RateFeeds.Url)); Failed = false; _next = DateTime.UtcNow.AddHours(2); }
        catch (Exception e) when (Web.Expected(e) || e is System.Xml.XmlException) { Log.Write("döviz kuru", e); Failed = Now == null; _next = DateTime.UtcNow.AddMinutes(1); }
        finally { _busy = false; }
        return true;
    }
    public void SetDemo(RateFeeds.Rates r) { Now = r; _next = DateTime.MaxValue; }
}
