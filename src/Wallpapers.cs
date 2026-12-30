using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Kiyi;

/// <summary>Duvar kağıdı durumu; ayarlardan ayrı dosyada durur ki ayar dışa aktarımına karışmasın.</summary>
public sealed class WallpaperState
{
    public DateTime LastChange { get; set; }
    public List<string> History { get; set; } = new();
    public List<Wallpaper> Favorites { get; set; } = new();
    /// <summary>Kıyı'dan önceki duvar kağıtlarının kopyaları (ekran kimliği, dosya) ve yerleşimi.</summary>
    public Dictionary<string, string> Original { get; set; } = new();
    public int OriginalPosition { get; set; } = 4;
    /// <summary>Ortam kimliği, sonra ekran kimliği ve dosya: her ortam kendi son resmine döner.</summary>
    public Dictionary<string, Dictionary<string, string>> Modes { get; set; } = new();
}

/// <summary>Windows'un masaüstü arka planı arabirimi; her ekrana ayrı resim verebilir.</summary>
static class Desktop
{
    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitor, [MarshalAs(UnmanagedType.LPWStr)] string file);
        void GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitor, [MarshalAs(UnmanagedType.LPWStr)] out string file);
        void GetMonitorDevicePathAt(uint i, [MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetMonitorDevicePathCount(out uint n);
        [PreserveSig] int GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string id, out Native.RECT r);
        void SetBackgroundColor(uint c); void GetBackgroundColor(out uint c);
        void SetPosition(int p); void GetPosition(out int p);
        void SetSlideshow(IntPtr items); void GetSlideshow(out IntPtr items);
        void SetSlideshowOptions(int o, uint tick); void GetSlideshowOptions(out int o, out uint tick);
        void AdvanceSlideshow([MarshalAs(UnmanagedType.LPWStr)] string? monitor, int dir);
        void GetStatus(out int state);
        void Enable([MarshalAs(UnmanagedType.Bool)] bool on);
    }
    public sealed record Screen(string Id, Native.RECT Rect);

    static T With<T>(Func<IDesktopWallpaper, T> f)
    {
        var o = (IDesktopWallpaper)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD"), true)!)!;
        try { return f(o); } finally { Marshal.ReleaseComObject(o); }
    }
    public static List<Screen> Screens() => With(d =>
    {
        d.GetMonitorDevicePathCount(out var n); var l = new List<Screen>();
        // Takılı olmayan eski ekranlar da listelenir; onlarda dikdörtgen gelmez (S_FALSE).
        for (uint i = 0; i < n; i++) { d.GetMonitorDevicePathAt(i, out var id); if (!string.IsNullOrEmpty(id) && d.GetMonitorRECT(id, out var r) == 0 && r.W > 0) l.Add(new(id, r)); }
        return l.OrderBy(s => s.Rect.L).ThenBy(s => s.Rect.T).ToList();
    });
    public static string Get(string id) => With(d => { d.GetWallpaper(id, out var f); return f ?? ""; });
    public static int Position() => With(d => { d.GetPosition(out var p); return p; });
    public static void Set(IEnumerable<(string Id, string File)> items, int position) => With(d => { foreach (var (id, f) in items) d.SetWallpaper(id, f); d.SetPosition(position); return 0; });

    /// <summary>Windows'un kendi slayt gösterisi ya da Spotlight açık mı? Bir resim seçmek bunları kapatır.</summary>
    public static bool Dynamic
    {
        get
        {
            try { using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Wallpapers"); return k?.GetValue("BackgroundType") is int and (2 or 3); }
            catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException) { return false; }
        }
    }
}

public sealed class WallpaperService
{
    static readonly HttpClient Http = NewHttp();
    static HttpClient NewHttp() { var h = new HttpClient { Timeout = TimeSpan.FromSeconds(60) }; h.DefaultRequestHeaders.UserAgent.ParseAdd("Kiyi/" + typeof(WallpaperService).Assembly.GetName().Version!.ToString(2)); return h; }
    static string Dir => Path.Combine(SettingsStore.Folder, "duvar"); static string StateFile => Path.Combine(SettingsStore.Folder, "duvar.json");
    static WallpaperOptions O => SettingsStore.Current.Wallpaper;

    readonly DispatcherTimer _tick; readonly Random _rnd = new(); readonly SemaphoreSlim _one = new(1, 1);
    readonly Dictionary<string, (DateTime At, List<Wallpaper> Items, int Last)> _pages = new(); readonly string _seed = Guid.NewGuid().ToString("N")[..6];
    DateTime _retry;
    public WallpaperState State { get; private set; } = new();
    public string? Problem { get; private set; }
    public bool Busy { get; private set; }
    public event Action? Changed;

    public WallpaperService(Dispatcher ui) { _tick = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromSeconds(30) }; _tick.Tick += (_, _) => Tick(); }
    public void Start() { State = SettingsStore.ReadJson<WallpaperState>(StateFile) ?? new(); State.History ??= new(); State.Favorites ??= new(); State.Original ??= new(); State.Modes ??= new(); _tick.Start(); }
    public void Stop() => _tick.Stop();
    void Save() => SettingsStore.WriteJson(StateFile, State);

    async void Tick()
    {
        var now = DateTime.Now; if (!O.Auto || O.Video.Length > 0 || Busy || now < _retry || !WallpaperFeeds.Due(State.LastChange, now, O.Minutes)) return;
        // Bağlantı yoksa beş dakika sonra yeniden dener; masaüstünü olduğu gibi bırakır.
        if (await Next() != null) _retry = DateTime.Now.AddMinutes(5);
    }

    // ---- Listeleme ----
    public async Task<(List<Wallpaper> Items, int Last)> List(string category, WallpaperSort sort, int page)
    {
        if (category == WallpaperFeeds.Favorites) return (State.Favorites.AsEnumerable().Reverse().ToList(), 1);
        if (category == WallpaperFeeds.Folder) return (await Task.Run(() => Local(O.Folder)), 1);
        var key = $"{category}/{sort}/{page}"; if (_pages.TryGetValue(key, out var c) && DateTime.UtcNow - c.At < TimeSpan.FromMinutes(30)) return (c.Items, c.Last);
        List<Wallpaper> items; int last;
        if (category == WallpaperFeeds.Daily) { items = WallpaperFeeds.ParseDaily(await Text(WallpaperFeeds.DailyUrl(page))); last = 2; }
        else
        {
            var big = System.Windows.Forms.Screen.AllScreens.Max(s => s.Bounds.Width); var (w, h) = big > 2560 ? (3840, 2160) : big > 1920 ? (2560, 1440) : (1920, 1080);
            (items, last) = WallpaperFeeds.ParseSearch(await Text(WallpaperFeeds.SearchUrl(WallpaperFeeds.Find(category)!, sort, page, w, h, _seed)));
        }
        if (_pages.Count > 40) _pages.Clear(); _pages[key] = (DateTime.UtcNow, items, last); return (items, last);
    }
    static async Task<string> Text(string url)
    {
        using var r = await Http.GetAsync(url); if ((int)r.StatusCode == 429) throw new HttpRequestException("Kaynak çok sık istek aldı, bir dakika sonra yeniden dene."); r.EnsureSuccessStatusCode(); return await r.Content.ReadAsStringAsync();
    }
    static List<Wallpaper> Local(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return new();
            return new DirectoryInfo(dir).EnumerateFiles().Where(f => f.Extension.ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".bmp").OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).Take(500)
                .Select(f => new Wallpaper { Id = f.FullName, Thumb = f.FullName, Full = f.FullName, Title = f.Name }).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("duvar kağıdı klasörü", e); return new(); }
    }

    /// <summary>Küçük önizleme; yüklenemezse null.</summary>
    public static async Task<BitmapSource?> Preview(Wallpaper w)
    {
        try
        {
            bool web = w.Thumb.StartsWith("https://", StringComparison.Ordinal); var data = web ? await Http.GetByteArrayAsync(w.Thumb) : null;
            return await Task.Run(() =>
            {
                using Stream s = data != null ? new MemoryStream(data) : File.OpenRead(w.Thumb);
                var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; b.DecodePixelWidth = 320; b.StreamSource = s; b.EndInit(); b.Freeze(); return (BitmapSource?)b;
            });
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or NotSupportedException or UnauthorizedAccessException or FileFormatException or COMException or ArgumentException) { return null; }
    }

    // ---- Uygulama ----
    static async Task<string> Fetch(Wallpaper w)
    {
        if (!w.Full.StartsWith("https://", StringComparison.Ordinal)) return File.Exists(w.Full) ? w.Full : throw new FileNotFoundException("Resim dosyası bulunamadı: " + Path.GetFileName(w.Full));
        Directory.CreateDirectory(Dir);
        foreach (var ext in new[] { ".jpg", ".png" }) { var f = Path.Combine(Dir, w.Id + ext); if (File.Exists(f)) { File.SetLastWriteTimeUtc(f, DateTime.UtcNow); return f; } }
        var tmp = Path.Combine(Dir, w.Id + ".indir"); string? kind;
        using (var r = await Http.GetAsync(w.Full, HttpCompletionOption.ResponseHeadersRead))
        {
            r.EnsureSuccessStatusCode(); if (r.Content.Headers.ContentLength > 80_000_000) throw new IOException("Resim çok büyük.");
            using (var o = File.Create(tmp)) await r.Content.CopyToAsync(o);
        }
        using (var i = File.OpenRead(tmp)) { var head = new byte[12]; int n = i.ReadAtLeast(head, 12, false); kind = WallpaperFeeds.ImageExt(head.AsSpan(0, n)); }
        if (kind == null) { File.Delete(tmp); throw new IOException("Kaynaktan resim yerine başka bir şey geldi."); }
        var path = Path.Combine(Dir, w.Id + kind); File.Move(tmp, path, true); return path;
    }

    /// <summary>İlk değişiklikten önce kullanıcının kendi duvar kağıdını kopyalar.</summary>
    void KeepOriginal(List<Desktop.Screen> screens)
    {
        if (State.Original.Count > 0) return;
        Directory.CreateDirectory(Dir); int n = 0; var pos = Desktop.Position();
        foreach (var s in screens)
        {
            var f = Desktop.Get(s.Id); if (!File.Exists(f)) continue;
            // Kendi klasörümüzdeki bir kopyaya dönülmüşse yeniden kopyalama.
            if (Path.GetFileName(f).StartsWith("onceki-", StringComparison.Ordinal) && Path.GetDirectoryName(f)!.Equals(Dir, StringComparison.OrdinalIgnoreCase)) { State.Original[s.Id] = f; continue; }
            var copy = Path.Combine(Dir, $"onceki-{DateTime.Now:yyyyMMddHHmmss}-{++n}{Path.GetExtension(f) switch { "" => ".jpg", var x => x }}"); File.Copy(f, copy, true); State.Original[s.Id] = copy;
        }
        State.OriginalPosition = pos; Save();
    }

    /// <summary>Resmi masaüstüne koyar. screen boşsa bütün ekranlara. Sorun varsa açıklamasını döndürür.</summary>
    public Task<string?> Apply(Wallpaper w, string? screen = null) => Run(async () =>
    {
        var f = await Fetch(w); await Task.Run(() => { var all = Desktop.Screens(); KeepOriginal(all); Desktop.Set(all.Where(s => screen == null || s.Id == screen).Select(s => (s.Id, f)), 4); });
        Remember(w);
    });

    /// <summary>Seçili kategorilerden yeni resim getirir.</summary>
    public Task<string?> Next(string? only = null) => Run(async () =>
    {
        IEnumerable<string> cats = only != null ? new List<string> { only } : O.Categories; var main = only != null ? "" : O.Main; if (main.Length == 0 && !cats.Any(c => WallpaperFeeds.Find(c) != null)) main = "sehir";
        var screens = await Task.Run(Desktop.Screens); var set = new List<(string, string)>(); int want = O.PerScreen ? screens.Count : 1; Exception? why = null;
        for (int i = 0; i < want; i++)
        {
            Wallpaper? w = null;
            // Bir kategori boş ya da erişilemezse sıradakine geç.
            foreach (var c in WallpaperFeeds.Order(cats, main, _rnd))
            {
                try
                {
                    // Yarı yarıya: kaynağa yeni eklenen, henüz görülmemiş bir resim ya da en sevilenlerden biri.
                    bool web = WallpaperFeeds.IsWeb(c); List<Wallpaper> items = new();
                    if (web && _rnd.Next(2) == 0) items = (await List(c, WallpaperSort.EnYeni, 1)).Items.Where(x => !State.History.Contains(x.Id)).ToList();
                    if (items.Count == 0) { (items, var last) = await List(c, WallpaperSort.EnSevilen, 1); if (web && last > 1) items = (await List(c, WallpaperSort.EnSevilen, _rnd.Next(1, Math.Min(last, 12) + 1))).Items; }
                    w = c == WallpaperFeeds.Daily ? items.FirstOrDefault(x => !State.History.Contains(x.Id)) ?? WallpaperFeeds.Pick(items, State.History, _rnd) : WallpaperFeeds.Pick(items, State.History, _rnd);
                    if (w == null) continue;
                    var f = await Fetch(w); foreach (var s in O.PerScreen ? screens.Skip(i).Take(1) : screens) set.Add((s.Id, f)); break;
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or JsonException) { why = e; w = null; }
            }
            if (w == null) throw why ?? new IOException("Seçili kategorilerde resim yok."); Remember(w);
        }
        await Task.Run(() => { KeepOriginal(screens); Desktop.Set(set, 4); });
    });

    /// <summary>Kıyı'dan önceki duvar kağıdına döner ve otomatik değişimi kapatır.</summary>
    public Task<string?> RestoreOriginal() => Run(async () =>
    {
        O.Auto = false; SettingsStore.Save();
        await Task.Run(() => { var on = Desktop.Screens().Select(s => s.Id).ToHashSet(); Desktop.Set(State.Original.Where(o => on.Contains(o.Key) && File.Exists(o.Value)).Select(o => (o.Key, o.Value)), State.OriginalPosition); });
        State.Original.Clear(); State.LastChange = DateTime.Now; Save();
    });
    /// <summary>Çıkılan ortamın resmini hatırlar, girilenin son resmini geri koyar; hiç yoksa ve kategori farklıysa yenisini getirir.</summary>
    public async Task<string?> ForMode(string from, string to, bool fresh)
    {
        bool found = false; var err = await Run(async () =>
        {
            await Task.Run(() =>
            {
                var all = Desktop.Screens();
                if (from.Length > 0)
                {
                    var now = new Dictionary<string, string>(); int n = 0;
                    foreach (var s in all)
                    {
                        var f = Desktop.Get(s.Id); if (!File.Exists(f)) continue;
                        // Windows'un kendi kopyası her değişimde üzerine yazılır; onu saklamak için ayrı kopya gerekir.
                        if (Path.GetFileName(f).StartsWith("Transcoded", StringComparison.OrdinalIgnoreCase)) { Directory.CreateDirectory(Dir); var c = Path.Combine(Dir, $"ortam-{from}-{++n}.jpg"); File.Copy(f, c, true); f = c; }
                        now[s.Id] = f;
                    }
                    State.Modes[from] = now;
                }
                if (State.Modes.TryGetValue(to, out var had) && had.Count > 0 && all.All(s => had.TryGetValue(s.Id, out var f) && File.Exists(f)))
                { found = true; if (all.Any(s => Desktop.Get(s.Id) != had[s.Id])) { KeepOriginal(all); Desktop.Set(all.Select(s => (s.Id, had[s.Id])), 4); } State.LastChange = DateTime.Now; }
            }); Save();
        });
        return err ?? (found || !fresh ? null : await Next());
    }
    public void ForgetMode(string id) { if (State.Modes.Remove(id)) Save(); }
    public bool HasOriginal => State.Original.Count > 0;

    async Task<string?> Run(Func<Task> f)
    {
        await _one.WaitAsync(); Busy = true; Problem = null; Changed?.Invoke();
        try { await f(); }
        catch (Exception e)
        {
            Log.Write("duvar kağıdı", e);
            Problem = e switch { HttpRequestException { StatusCode: null, InnerException: not null } => "Bağlantı kurulamadı. İnternetini kontrol et.", TaskCanceledException => "Kaynak zamanında yanıt vermedi.", HttpRequestException or IOException => e.Message, _ => "Duvar kağıdı değiştirilemedi: " + e.Message };
        }
        finally { Busy = false; _one.Release(); }
        Changed?.Invoke(); return Problem;
    }
    void Remember(Wallpaper w)
    {
        State.History.Remove(w.Id); State.History.Add(w.Id); if (State.History.Count > 1000) State.History.RemoveRange(0, State.History.Count - 1000);
        State.LastChange = DateTime.Now; Save(); _ = Task.Run(Clean);
    }
    /// <summary>İndirilenlerden son 40'ını ve favorileri tutar.</summary>
    void Clean()
    {
        try
        {
            var fav = State.Favorites.Select(f => f.Id).Concat(State.Modes.Values.SelectMany(m => m.Values).Select(f => Path.GetFileNameWithoutExtension(f)!)).ToHashSet();
            foreach (var f in new DirectoryInfo(Dir).GetFiles().Where(f => (f.Name.StartsWith("wh-") || f.Name.StartsWith("bing-")) && !fav.Contains(Path.GetFileNameWithoutExtension(f.Name))).OrderByDescending(f => f.LastWriteTimeUtc).Skip(40)) f.Delete();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { }
    }

    public bool IsFavorite(Wallpaper w) => State.Favorites.Any(f => f.Id == w.Id);
    public void ToggleFavorite(Wallpaper w) { if (State.Favorites.RemoveAll(f => f.Id == w.Id) == 0) State.Favorites.Add(w); Save(); }
    public void SetDemo(string category, List<Wallpaper> items) => _pages[$"{category}/{WallpaperSort.EnSevilen}/1"] = (DateTime.UtcNow, items, 9);
}
