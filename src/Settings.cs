using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kiyi;

public enum IslandStyle { Centik, Ada }
public enum IdleContent { SaatVeTarih, Saat, Cizgi, Gizli }
public enum MonitorChoice { AnaEkran, ImleciTakipEt }
public enum DockEdge { Alt, Ust, Sol, Sag }
public enum DockAlign { Bas, Orta, Son }
public enum DockShape { Yuzen, TamGenislik }
public enum StartMode { Kiyi, Windows }
public enum BannerMode { Windows, Tasi, Gizle }
public enum StartIcon { Windows, Vurgu, Izgara }
public enum Corner { SolUst, OrtaUst, SagUst, SolAlt, OrtaAlt, SagAlt }

public enum PinKind { Uygulama, Grup, Klasor }
public sealed class PinnedApp
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public PinKind Kind { get; set; }
    /// <summary>Gruptaki uygulamalar; yalnızca grup sabitlemesinde dolu.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public List<PinnedApp>? Apps { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Exe yolu (varsa). Çalışan pencerelerle eşleştirmek için.</summary>
    public string Path { get; set; } = "";
    /// <summary>Uygulama kimliği (AUMID, varsa). Başlatmak için.</summary>
    public string AppId { get; set; } = "";
}

public sealed class Appearance
{
    public string Theme { get; set; } = "Gece";
    public string Background { get; set; } = "#101216";
    public string Text { get; set; } = "#F4F3EF";
    public string Accent { get; set; } = "#F2B45C";
    public bool UseWindowsAccent { get; set; }
    /// <summary>Renkler masaüstü resminden çıkarılır ve onunla değişir.</summary>
    public bool FromWallpaper { get; set; }
    public double Opacity { get; set; } = 0.94;
    /// <summary>Çubuk ve Başlat'ın arkasını bulanıklaştırır.</summary>
    public bool Glass { get; set; }
    public string Font { get; set; } = "Segoe UI Variable Text";
    public double Scale { get; set; } = 1.0;
    public double AnimationSpeed { get; set; } = 1.0;
    /// <summary>Windows'un koyu modu, seçilen şehirde güneş batınca açılır, doğunca kapanır.</summary>
    public bool SunDark { get; set; }
}

public sealed class IslandOptions
{
    public bool Enabled { get; set; } = true;
    public IslandStyle Style { get; set; } = IslandStyle.Centik;
    public IdleContent Idle { get; set; } = IdleContent.SaatVeTarih;
    public MonitorChoice Monitor { get; set; } = MonitorChoice.AnaEkran;
    public double Width { get; set; } = 200;
    public double Height { get; set; } = 34;
    public double Radius { get; set; } = 16;
    /// <summary>Merkezden yatay kayma, -100..100 (%).</summary>
    public double Offset { get; set; }
    public bool OpenOnHover { get; set; } = true;
    public int HoverDelayMs { get; set; } = 140;
    public bool ThinWhenMaximized { get; set; } = true;
    public bool HideInFullscreen { get; set; } = true;
    public bool ShowMedia { get; set; } = true;
    public bool Clock24h { get; set; } = true;
    public bool ShowSeconds { get; set; }
    public bool VolumePopup { get; set; } = true;
    /// <summary>Caps Lock, mikrofon, ses aygıtı ve şarj değişince kısa bilgi.</summary>
    public bool Events { get; set; } = true;
    /// <summary>Bir uygulama kamerayı ya da mikrofonu kullanırken nokta ve uygulama adı.</summary>
    public bool Privacy { get; set; } = true;
    /// <summary>Kapalı çentikteki çubuklar çalan sesin düzeyine göre oynar.</summary>
    public bool LiveBars { get; set; } = true;
    /// <summary>Pano geçmişi resimleri de tutar.</summary>
    public bool ClipImages { get; set; } = true;
    /// <summary>Şarkı adı LRCLIB'e gönderildiği için kapalı başlar.</summary>
    public bool Lyrics { get; set; }
    public List<string> Pages { get; set; } = new(IslandPages.Default);
}

public static class IslandPages
{
    public static readonly string[] All = { "muzik", "bildirim", "takvim", "notlar", "zamanlayici", "pano", "raf", "kontrol", "hava", "sistem" };
    /// <summary>Sonradan eklenen sayfalar kendiliğinden açılmaz.</summary>
    public static readonly string[] Default = All[..8];
    public static string Title(string id) => id switch
    {
        "muzik" => "Müzik", "bildirim" => "Bildirimler", "takvim" => "Takvim", "notlar" => "Notlar",
        "zamanlayici" => "Zamanlayıcı", "pano" => "Pano", "raf" => "Dosya rafı", "hava" => "Hava durumu", "sistem" => "Sistem", "kontrol" => "Hızlı ayarlar", _ => id
    };
    public static string Icon(string id) => id switch
    {
        "muzik" => "music", "bildirim" => "bell", "takvim" => "calendar", "notlar" => "notebook-pen",
        "zamanlayici" => "timer", "pano" => "clipboard", "raf" => "folder-open", "hava" => "cloud-sun", "sistem" => "activity", _ => "sliders-horizontal"
    };
}

public sealed class DockOptions
{
    /// <summary>Kapalıyken Windows'un kendi görev çubuğuna hiç dokunulmaz.</summary>
    public bool Enabled { get; set; }
    public DockEdge Edge { get; set; } = DockEdge.Alt;
    public DockAlign Align { get; set; } = DockAlign.Orta;
    public DockShape Shape { get; set; } = DockShape.Yuzen;
    public double IconSize { get; set; } = 30;
    public double Padding { get; set; } = 8;
    public double Radius { get; set; } = 18;
    public double Gap { get; set; } = 8;
    public bool Magnify { get; set; } = true;
    public double MagnifyAmount { get; set; } = 1.35;
    public bool AutoHide { get; set; }
    public bool AllMonitors { get; set; }
    public bool ShowLabels { get; set; }
    public bool Previews { get; set; } = true;
    public bool ShowBadges { get; set; } = true;
    public bool ShowStart { get; set; } = true;
    public StartIcon StartIcon { get; set; } = StartIcon.Windows;
    public bool ShowClock { get; set; } = true;
    public bool ShowVolume { get; set; } = true;
    public bool ShowNetwork { get; set; } = true;
    public bool ShowBattery { get; set; } = true;
    public bool ShowBell { get; set; } = true;
    public bool ShowTrayButton { get; set; } = true;
    /// <summary>Tepsi simgeleri Kıyı'da açılır; kapalıyken Windows görev çubuğu kısa süre gösterilir.</summary>
    public bool TrayIcons { get; set; }
    public bool ShowDesktopButton { get; set; } = true;
    /// <summary>Ortam seçme düğmesi; ortam eklenmemişse görünmez.</summary>
    public bool ShowModes { get; set; } = true;
    public List<PinnedApp> Pins { get; set; } = new();
    public bool PinsSeeded { get; set; }
}

public sealed class StartOptions
{
    public StartMode Mode { get; set; } = StartMode.Kiyi;
    public double Width { get; set; } = 560;
    public double Height { get; set; } = 600;
    public int Columns { get; set; } = 6;
    public bool WebSearch { get; set; } = true;
    /// <summary>Windows arama dizininde dosya adı arar; internete çıkmaz.</summary>
    public bool FileSearch { get; set; } = true;
    /// <summary>"50 dolar" yazınca Merkez Bankası kuru indirilir.</summary>
    public bool Currency { get; set; } = true;
    public bool Recent { get; set; } = true;
    public List<PinnedApp> Pins { get; set; } = new();
}

public sealed class NotificationOptions
{
    public bool ShowInIsland { get; set; } = true;
    public double Seconds { get; set; } = 5;
    public bool HideContent { get; set; }
    public bool Quiet { get; set; }
    public BannerMode WindowsBanner { get; set; } = BannerMode.Windows;
    public Corner BannerCorner { get; set; } = Corner.SagUst;
    public List<string> MutedApps { get; set; } = new();
}

public sealed class WallpaperOptions
{
    /// <summary>Kapalıyken masaüstüne ve internete hiç dokunulmaz.</summary>
    public bool Auto { get; set; }
    public int Minutes { get; set; } = 1440;
    public bool PerScreen { get; set; }
    public List<string> Categories { get; set; } = new() { "sehirgece", "sehiraksam", "gunun" };
    /// <summary>Resimlerin çoğunun geleceği kategori; boşsa hepsi eşit.</summary>
    public string Main { get; set; } = "sehir";
    public string Folder { get; set; } = "";
    /// <summary>Masaüstünde dönen video; boşsa kapalı.</summary>
    public string Video { get; set; } = "";
    public bool VideoOnBattery { get; set; }
    /// <summary>Seçkiden gelen video belirli aralıkla değişsin mi?</summary>
    public bool VideoAuto { get; set; }
    public int VideoMinutes { get; set; } = 1440;
    public string VideoCategory { get; set; } = "sehir";
}

/// <summary>Tek tıkla geçilen ortam: tema, duvar kağıdı, çubuk ve araçların o ortamdaki hali.</summary>
public sealed class Mode
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "";
    public string Icon { get; set; } = "layers";
    public string Theme { get; set; } = "";
    public string Background { get; set; } = "";
    public string Text { get; set; } = "";
    public string Accent { get; set; } = "";
    public bool FromWallpaper { get; set; }
    public string Main { get; set; } = "";
    public List<string> Categories { get; set; } = new();
    public string Video { get; set; } = "";
    public List<PinnedApp> Pins { get; set; } = new();
    public bool AutoHide { get; set; }
    public bool Quiet { get; set; }
    public WidgetOptions Widgets { get; set; } = new();

    static T Copy<T>(T v) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(v, SettingsStore.Json), SettingsStore.Json)!;
    /// <summary>Şu anki ayarları bu ortama yazar.</summary>
    public void Take(Settings s)
    {
        (Theme, Background, Text, Accent, FromWallpaper) = (s.Look.Theme, s.Look.Background, s.Look.Text, s.Look.Accent, s.Look.FromWallpaper);
        (Main, Categories, Video) = (s.Wallpaper.Main, s.Wallpaper.Categories.ToList(), s.Wallpaper.Video);
        (Pins, AutoHide, Quiet, Widgets) = (Copy(s.Dock.Pins), s.Dock.AutoHide, s.Notifications.Quiet, Copy(s.Widgets));
    }
    public void Give(Settings s)
    {
        (s.Look.Theme, s.Look.Background, s.Look.Text, s.Look.Accent, s.Look.FromWallpaper) = (Theme, Background, Text, Accent, FromWallpaper);
        (s.Wallpaper.Main, s.Wallpaper.Categories, s.Wallpaper.Video) = (Main, Categories.ToList(), Video);
        (s.Dock.Pins, s.Dock.AutoHide, s.Notifications.Quiet, s.Widgets) = (Copy(Pins), AutoHide, Quiet, Copy(Widgets));
    }
    public Mode Clone(string name, string icon) { var m = Copy(this); m.Id = Guid.NewGuid().ToString("N")[..8]; m.Name = name; m.Icon = icon; return m; }
}

public static class Modes
{
    public static readonly string[] Icons = { "house", "briefcase", "gamepad-2", "film", "music", "moon", "sun", "layers" };
    public static Mode? Active(Settings s) => s.Modes.FirstOrDefault(m => m.Id == s.Mode);

    /// <summary>İlk ortam eklenirken şu anki hal "Günlük" olarak saklanır, böylece geri dönülebilir.</summary>
    static Mode Base(Settings s)
    {
        if (Active(s) is { } a) { a.Take(s); return a; }
        var d = new Mode { Name = "Günlük", Icon = "house" }; d.Take(s); s.Modes.Insert(0, d); s.Mode = d.Id; return d;
    }
    public static Mode Add(Settings s, string name, string icon) { var m = Base(s).Clone(name, icon); s.Modes.Add(m); return m; }

    /// <summary>Şu anki halin üstüne kurulan hazır ortamlar: İş, Oyun, Film.</summary>
    public static void AddReady(Settings s, Func<string, (string, string, string)?> theme)
    {
        var d = Base(s); void Paint(Mode m, string t) { if (theme(t) is { } c) { m.Theme = t; (m.Background, m.Text, m.Accent) = c; m.FromWallpaper = false; } }
        void Off(Mode m) { foreach (var w in m.Widgets.Items) w.On = false; }
        if (s.Modes.All(m => m.Name != "İş")) { var m = d.Clone("İş", "briefcase"); Paint(m, "Derin deniz"); m.Main = "sade"; m.Video = ""; Off(m); foreach (var w in m.Widgets.Items) if (w.Kind is WidgetKind.Saat or WidgetKind.Not) w.On = true; s.Modes.Add(m); }
        if (s.Modes.All(m => m.Name != "Oyun")) { var m = d.Clone("Oyun", "gamepad-2"); Paint(m, "Kiremit"); m.Main = "oyun"; m.Video = ""; m.Quiet = true; Off(m); s.Modes.Add(m); }
        if (s.Modes.All(m => m.Name != "Film")) { var m = d.Clone("Film", "film"); Paint(m, "Gece"); m.Main = "sehirgece"; m.Video = ""; m.Quiet = true; m.AutoHide = true; Off(m); s.Modes.Add(m); }
    }

    /// <summary>Çıkılan ortam son haliyle saklanır, girilen ortam uygulanır. Duvar kağıdı değişmeli mi, onu söyler.</summary>
    public static bool Switch(Settings s, string id)
    {
        if (s.Modes.FirstOrDefault(m => m.Id == id) is not { } to || id == s.Mode) return false;
        Active(s)?.Take(s); s.Mode = id; to.Give(s); return true;
    }
}

public enum WidgetKind { Saat, Hava, Muzik, Not }
public enum WidgetStyle { Kart, Yalin }
public sealed class Widget
{
    public WidgetKind Kind { get; set; }
    public bool On { get; set; }
    /// <summary>Ekranın sol üst köşesine uzaklık (dip).</summary>
    public double X { get; set; }
    public double Y { get; set; }
    public string Screen { get; set; } = "";
    public double Scale { get; set; } = 1;
}
public sealed class WidgetOptions
{
    public WidgetStyle Style { get; set; } = WidgetStyle.Kart;
    public bool Locked { get; set; }
    public List<Widget> Items { get; set; } = new();
    public void Normalize()
    {
        Items = (Items ?? new()).Where(w => w != null && Enum.IsDefined(w.Kind)).GroupBy(w => w.Kind).Select(g => g.First()).ToList();
        foreach (var k in Enum.GetValues<WidgetKind>()) if (Items.All(w => w.Kind != k)) Items.Add(new Widget { Kind = k, X = 40, Y = 60 + 170 * (int)k });
        foreach (var w in Items) { w.Screen ??= ""; w.Scale = double.IsFinite(w.Scale) ? Math.Clamp(w.Scale, .6, 2) : 1; if (!double.IsFinite(w.X)) w.X = 40; if (!double.IsFinite(w.Y)) w.Y = 60; }
    }
}

public sealed class WeatherOptions
{
    /// <summary>Boşken hiçbir istek gitmez; konum tahmin edilmez.</summary>
    public string City { get; set; } = "";
    public double Lat { get; set; }
    public double Lon { get; set; }
    public bool InIsland { get; set; } = true;
}

public sealed class HotkeyOptions
{
    public string Search { get; set; } = "Alt+Space";
    public string Island { get; set; } = "Ctrl+Shift+Space";
    /// <summary>Windows tuşu Kıyı Başlat'ı açar. Klavye dinlendiği için kapalı başlar.</summary>
    public bool WinKey { get; set; }
    public bool WinNumbers { get; set; }
}

public sealed class Settings
{
    public int Version { get; set; } = 1;
    public bool FirstRunDone { get; set; }
    /// <summary>Yeni sürüm kendiliğinden inip kurulsun. Kapalıyken GitHub'a yalnızca düğmeyle bakılır.</summary>
    public bool AutoUpdate { get; set; } = true;
    public Appearance Look { get; set; } = new();
    public IslandOptions Island { get; set; } = new();
    public DockOptions Dock { get; set; } = new();
    public StartOptions Start { get; set; } = new();
    public NotificationOptions Notifications { get; set; } = new();
    public HotkeyOptions Hotkeys { get; set; } = new();
    public WallpaperOptions Wallpaper { get; set; } = new();
    public WeatherOptions Weather { get; set; } = new();
    public WidgetOptions Widgets { get; set; } = new();
    /// <summary>Etkinlikten kaç dakika önce haber verilsin; 0 kapalı.</summary>
    public int CalendarLead { get; set; } = 10;
    public List<Mode> Modes { get; set; } = new();
    /// <summary>Etkin ortamın kimliği; ortam kullanılmıyorsa boş.</summary>
    public string Mode { get; set; } = "";
    /// <summary>Boş masaüstüne çift tıklamak simgeleri gizler. Fare dinlendiği için kapalı başlar.</summary>
    public bool HideIconsOnDoubleClick { get; set; }

    /// <summary>Elle düzenlenmiş ya da içe aktarılmış dosyadaki uç değerleri güvenli aralığa çeker.</summary>
    public void Normalize()
    {
        Look ??= new(); Island ??= new(); Dock ??= new(); Start ??= new(); Notifications ??= new(); Hotkeys ??= new(); Wallpaper ??= new(); Weather ??= new(); Widgets ??= new(); Widgets.Normalize();
        Look.Background = Hex(Look.Background, "#101216"); Look.Text = Hex(Look.Text, "#F4F3EF"); Look.Accent = Hex(Look.Accent, "#F2B45C");
        Look.Opacity = Clamp(Look.Opacity, .3, 1, .94);
        Look.Scale = Clamp(Look.Scale, .8, 1.5, 1);
        Look.AnimationSpeed = Clamp(Look.AnimationSpeed, .5, 3, 1);
        if (string.IsNullOrWhiteSpace(Look.Font)) Look.Font = "Segoe UI Variable Text";
        Island.Width = Clamp(Island.Width, 90, 420, 200);
        Island.Height = Clamp(Island.Height, 22, 60, 34);
        Island.Radius = Clamp(Island.Radius, 0, 30, 16);
        Island.Offset = Clamp(Island.Offset, -100, 100, 0);
        Island.HoverDelayMs = Math.Clamp(Island.HoverDelayMs, 0, 1000);
        Island.Pages = (Island.Pages ?? new()).Where(p => IslandPages.All.Contains(p)).Distinct().ToList();
        if (Island.Pages.Count == 0) Island.Pages = new(IslandPages.Default);
        Dock.IconSize = Clamp(Dock.IconSize, 18, 64, 30);
        Dock.Padding = Clamp(Dock.Padding, 2, 24, 8);
        Dock.Radius = Clamp(Dock.Radius, 0, 40, 18);
        Dock.Gap = Clamp(Dock.Gap, 0, 40, 8);
        Dock.MagnifyAmount = Clamp(Dock.MagnifyAmount, 1, 2, 1.35);
        Dock.Pins = CleanPins(Dock.Pins); Start.Pins = CleanPins(Start.Pins).Where(p => p.Kind == PinKind.Uygulama).ToList();
        Modes = (Modes ?? new()).Where(m => m != null && !string.IsNullOrWhiteSpace(m.Id)).GroupBy(m => m.Id).Select(g => g.First()).Take(12).ToList(); Mode ??= ""; if (Modes.All(m => m.Id != Mode)) Mode = "";
        foreach (var m in Modes)
        {
            if (string.IsNullOrWhiteSpace(m.Name)) m.Name = "Ortam"; if (!Kiyi.Modes.Icons.Contains(m.Icon)) m.Icon = "layers"; m.Theme ??= ""; m.Video ??= "";
            m.Background = Hex(m.Background, "#101216"); m.Text = Hex(m.Text, "#F4F3EF"); m.Accent = Hex(m.Accent, "#F2B45C");
            if (WallpaperFeeds.Find(m.Main ?? "") == null) m.Main = ""; m.Categories = (m.Categories ?? new()).Where(c => WallpaperFeeds.Find(c) != null).Distinct().ToList(); m.Pins = CleanPins(m.Pins); m.Widgets ??= new(); m.Widgets.Normalize();
        }
        Start.Width = Clamp(Start.Width, 420, 900, 560);
        Start.Height = Clamp(Start.Height, 400, 900, 600);
        Start.Columns = Math.Clamp(Start.Columns, 4, 9);
        Notifications.Seconds = Clamp(Notifications.Seconds, 2, 20, 5);
        Notifications.MutedApps ??= new();
        Wallpaper.Minutes = Math.Clamp(Wallpaper.Minutes, 5, 1440); Wallpaper.Folder ??= ""; Wallpaper.Video ??= ""; Wallpaper.VideoMinutes = Math.Clamp(Wallpaper.VideoMinutes, 15, 1440); if (!VideoFeeds.Known(Wallpaper.VideoCategory ?? "")) Wallpaper.VideoCategory = "sehir"; if (WallpaperFeeds.Find(Wallpaper.Main ?? "") == null) Wallpaper.Main = "";
        Wallpaper.Categories = (Wallpaper.Categories ?? new()).Where(c => WallpaperFeeds.Find(c) != null).Distinct().ToList();
        Weather.City ??= ""; if (!(Math.Abs(Weather.Lat) <= 90 && Math.Abs(Weather.Lon) <= 180)) { Weather.City = ""; Weather.Lat = Weather.Lon = 0; }
        CalendarLead = Math.Clamp(CalendarLead, 0, 120);
        Hotkeys.Search ??= ""; Hotkeys.Island ??= "";
    }

    static List<PinnedApp> CleanPins(List<PinnedApp>? l)
    {
        var res = new List<PinnedApp>();
        foreach (var p in l ?? new())
        {
            if (p == null) continue; p.Name ??= ""; p.Path ??= ""; p.AppId ??= "";
            // Grubun içinde yalnızca uygulama olur; boşalan grup kalkar.
            if (p.Kind == PinKind.Grup) { p.Apps = CleanPins(p.Apps).Where(a => a.Kind == PinKind.Uygulama).ToList(); if (p.Apps.Count == 0) continue; if (p.Name.Length == 0) p.Name = "Grup"; } else p.Apps = null;
            if (p.Kind == PinKind.Klasor ? p.Path.Length > 0 : p.Kind == PinKind.Grup || p.Path.Length > 0 || p.AppId.Length > 0) res.Add(p);
        }
        return res;
    }

    static double Clamp(double v, double lo, double hi, double dflt) => double.IsFinite(v) ? Math.Clamp(v, lo, hi) : dflt;

    public static bool IsHex(string? s) => s is { Length: 7 } && s[0] == '#' && s.Skip(1).All(Uri.IsHexDigit);
    static string Hex(string? s, string dflt) => IsHex(s) ? s! : dflt;
}

public static class SettingsStore
{
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>KIYI_VERI ortam değişkeni verilirse ayarlar orada tutulur (deneme kopyaları için).</summary>
    public static string Folder { get; set; } = Environment.GetEnvironmentVariable("KIYI_VERI") is { Length: > 0 } v ? v :
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kiyi");
    static string File_ => Path.Combine(Folder, "ayarlar.json");

    public static Settings Current { get; private set; } = new();
    public static event Action? Changed;

    public static void Load()
    {
        Current = ReadJson<Settings>(File_) ?? new Settings();
        Current.Normalize();
    }

    /// <summary>Kaydeder ve açık pencerelere haber verir.</summary>
    public static void Commit()
    {
        Current.Normalize();
        Save();
        Changed?.Invoke();
    }

    public static void Save() => WriteJson(File_, Current);

    public static void Replace(Settings s) { Current = s; Commit(); }

    public static string Export() => JsonSerializer.Serialize(Current, Json);

    public static Settings Parse(string json)
    {
        var s = JsonSerializer.Deserialize<Settings>(json, Json) ?? throw new JsonException("Boş ayar dosyası");
        s.Normalize();
        return s;
    }

    public static T? ReadJson<T>(string path) where T : class
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json) : null; }
        catch (JsonException)
        {
            // Bozuk dosyayı silmek yerine yanına koy: kullanıcı elle kurtarabilsin.
            try { File.Copy(path, path + ".bozuk", true); } catch (IOException) { }
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("okunamadı " + path, e); return null; }
    }

    /// <summary>Önce geçici dosyaya yazar; elektrik kesilse bile eski dosya sağlam kalır.</summary>
    public static bool WriteJson<T>(string path, T value)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(value, Json));
            File.Move(tmp, path, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("yazılamadı " + path, e); return false; }
    }
}

public static class Log
{
    static readonly object Gate = new();
    public static string Path_ => Path.Combine(SettingsStore.Folder, "kiyi.log");
    public static void Write(string what, Exception? e = null)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(SettingsStore.Folder);
                var f = new FileInfo(Path_);
                if (f.Exists && f.Length > 512 * 1024) File.Move(Path_, Path_ + ".eski", true);
                File.AppendAllText(Path_, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {what}{(e == null ? "" : " :: " + e.GetType().Name + ": " + e.Message + "\n" + e.StackTrace)}\n");
            }
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
    }
}
