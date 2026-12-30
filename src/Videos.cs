using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Kiyi;

public sealed class VideoState
{
    public DateTime LastChange { get; set; }
    public List<string> History { get; set; } = new();
    public List<LiveItem> Favorites { get; set; } = new();
}

/// <summary>Hareketli duvar kağıdı seçkisi: liste, indirme, favoriler ve kendiliğinden değişim. Oynatma LiveWall'da.</summary>
public sealed class VideoService
{
    const long Largest = 400_000_000;
    static readonly HttpClient Http = NewHttp();
    static HttpClient NewHttp() { var h = new HttpClient { Timeout = TimeSpan.FromSeconds(30) }; h.DefaultRequestHeaders.UserAgent.ParseAdd("Kiyi/" + typeof(VideoService).Assembly.GetName().Version!.ToString(2)); return h; }
    static string Dir => Path.Combine(SettingsStore.Folder, "video"); static string StateFile => Path.Combine(SettingsStore.Folder, "video.json"); static string IndexFile => Path.Combine(Dir, "secki.json");
    static WallpaperOptions O => SettingsStore.Current.Wallpaper;

    readonly DispatcherTimer _tick; readonly Random _rnd = new(); List<LiveItem>? _all; DateTime _at, _retry; CancellationTokenSource? _load;
    public VideoState State { get; private set; } = new();
    /// <summary>İndirilen videonun kimliği; yoksa boş.</summary>
    public string Loading { get; private set; } = "";
    /// <summary>İndirme oranı, 0 ile 1 arası.</summary>
    public double Progress { get; private set; }
    public event Action? Changed;

    public VideoService(Dispatcher ui) { _tick = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromMinutes(1) }; _tick.Tick += (_, _) => Tick(); }
    public void Start() { State = SettingsStore.ReadJson<VideoState>(StateFile) ?? new(); State.History ??= new(); State.Favorites ??= new(); _tick.Start(); }
    public void Stop() { _tick.Stop(); _load?.Cancel(); }
    void Save() => SettingsStore.WriteJson(StateFile, State);

    /// <summary>Masaüstündeki video seçkiden mi geldi? Kişinin kendi videosu kendiliğinden değiştirilmez.</summary>
    public static bool FromFeed => O.Video.Length > 0 && string.Equals(Path.GetDirectoryName(O.Video), Dir, StringComparison.OrdinalIgnoreCase);
    public string Current => FromFeed ? Path.GetFileNameWithoutExtension(O.Video) : "";

    async void Tick()
    {
        if (!O.VideoAuto || !FromFeed || Loading.Length > 0 || DateTime.Now < _retry || !WallpaperFeeds.Due(State.LastChange, DateTime.Now, O.VideoMinutes)) return;
        if (await Next() != null) _retry = DateTime.Now.AddMinutes(10);
    }

    // ---- Liste ----
    public async Task<List<LiveItem>> List(string cat)
    {
        if (cat == VideoFeeds.Favorites) return State.Favorites.AsEnumerable().Reverse().ToList();
        return (await Index()).Where(v => v.Cats.Contains(cat)).ToList();
    }
    async Task<List<LiveItem>> Index()
    {
        if (_all != null && DateTime.UtcNow - _at < TimeSpan.FromHours(3)) return _all;
        try
        {
            var json = await Http.GetStringAsync(VideoFeeds.Url); var l = VideoFeeds.Parse(json); if (l.Count == 0) throw new JsonException("Seçki boş.");
            (_all, _at) = (l, DateTime.UtcNow); try { Directory.CreateDirectory(Dir); await File.WriteAllTextAsync(IndexFile, json); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } return l;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            // Bağlantı yoksa son görülen liste iş görür.
            Log.Write("video seçkisi", e); if (_all != null) return _all; if (!File.Exists(IndexFile)) throw; return VideoFeeds.Parse(await File.ReadAllTextAsync(IndexFile));
        }
    }

    // ---- Uygulama ----
    /// <summary>Gerekirse indirir ve masaüstüne koyar. Sorun varsa açıklamasını, vazgeçildiyse boş yazı döndürür.</summary>
    public async Task<string?> Apply(LiveItem v)
    {
        _load?.Cancel(); var c = _load = new CancellationTokenSource(); (Loading, Progress) = (v.Id, 0); Changed?.Invoke();
        try
        {
            var f = await Fetch(v, c.Token); if (c.IsCancellationRequested) return ""; O.Video = f; State.History.Remove(v.Id); State.History.Add(v.Id); if (State.History.Count > 300) State.History.RemoveAt(0); State.LastChange = DateTime.Now; Save(); SettingsStore.Commit(); _ = Task.Run(() => Clean(f)); return null;
        }
        catch (OperationCanceledException) when (c.IsCancellationRequested) { return ""; }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException)
        {
            Log.Write("hareketli duvar kağıdı indirme", e); return e switch { HttpRequestException { StatusCode: null } or OperationCanceledException => "Video indirilemedi. İnternetini kontrol et.", HttpRequestException => "Bu video kaynaktan kaldırılmış olabilir. Başka birini dene.", _ => e.Message };
        }
        finally { if (_load == c) { _load = null; Loading = ""; Changed?.Invoke(); } c.Dispose(); }
    }
    public void Cancel() => _load?.Cancel();
    public async Task<string?> Next()
    {
        try
        {
            List<LiveItem> l = await List(VideoFeeds.Known(O.VideoCategory) ? O.VideoCategory : "sehir"); if (l.Count == 0) l = await List("sehir");
            var v = VideoFeeds.Pick(l.Where(x => x.Id != Current).ToList(), State.History, _rnd); return v == null ? "Bu kategoride başka video yok." : await Apply(v);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or IOException) { return "Video seçkisi yüklenemedi. İnternetini kontrol et."; }
    }
    async Task<string> Fetch(LiveItem v, CancellationToken stop)
    {
        Directory.CreateDirectory(Dir); var path = Path.Combine(Dir, v.Id + ".mp4"); if (File.Exists(path)) { File.SetLastWriteTimeUtc(path, DateTime.UtcNow); return path; }
        var tmp = path + ".indir"; using var stall = CancellationTokenSource.CreateLinkedTokenSource(stop); stall.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            using (var r = await Http.GetAsync(v.Url, HttpCompletionOption.ResponseHeadersRead, stall.Token))
            {
                r.EnsureSuccessStatusCode(); long all = r.Content.Headers.ContentLength ?? 0, got = 0; if (all > Largest) throw new IOException("Video çok büyük.");
                await using var i = await r.Content.ReadAsStreamAsync(stall.Token); await using var o = File.Create(tmp); var buf = new byte[1 << 17]; int n; long shown = 0;
                while ((n = await i.ReadAsync(buf, stall.Token)) > 0)
                {
                    if (got == 0 && !VideoFeeds.IsVideo(buf.AsSpan(0, n))) throw new IOException("Kaynaktan video yerine başka bir şey geldi.");
                    await o.WriteAsync(buf.AsMemory(0, n), stall.Token); got += n; if (got > Largest) throw new IOException("Video çok büyük."); stall.CancelAfter(TimeSpan.FromSeconds(30));
                    if (all > 0 && Environment.TickCount64 - shown > 150) { shown = Environment.TickCount64; Progress = (double)got / all; Changed?.Invoke(); }
                }
                if (got == 0 || all > 0 && got != all) throw new IOException("Video yarım kaldı, yeniden dene.");
            }
            File.Move(tmp, path, true); return path;
        }
        catch { try { File.Delete(tmp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } throw; }
    }
    /// <summary>Son altı videoyu, oynayanı ve ortamlarda kullanılanları tutar.</summary>
    static void Clean(string now)
    {
        try
        {
            var keep = SettingsStore.Current.Modes.Select(m => Path.GetFileName(m.Video)).Append(Path.GetFileName(now)).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var f in new DirectoryInfo(Dir).GetFiles("*.mp4").Where(f => !keep.Contains(f.Name)).OrderByDescending(f => f.LastWriteTimeUtc).Skip(6)) try { f.Delete(); } catch (IOException) { }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { }
    }

    public bool IsFavorite(LiveItem v) => State.Favorites.Any(f => f.Id == v.Id);
    public void ToggleFavorite(LiveItem v) { if (State.Favorites.RemoveAll(f => f.Id == v.Id) == 0) State.Favorites.Add(v); Save(); }
    public void SetDemo(List<LiveItem> l) => (_all, _at) = (l, DateTime.MaxValue);
}
