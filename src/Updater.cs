using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Kiyi;

/// <summary>
/// Yeni sürümü GitHub'daki yayından bulur, arka planda indirir, özetini doğrular ve bilgisayar boştayken kurar.
/// Kurulum dosyaları hazırlayana kadar Kıyı açık kalır; sonra "Kapat" olayıyla kapatır, dosyaları değiştirir ve yeniden açar.
/// </summary>
public sealed class Updater
{
    static readonly TimeSpan Every = TimeSpan.FromHours(6), Idle = TimeSpan.FromMinutes(3), AfterStart = TimeSpan.FromMinutes(2);
    static string Folder => Path.Combine(SettingsStore.Folder, "guncelleme");
    static string TriedFile => Path.Combine(Folder, "denenen.txt");
#if DENEME
    static string Feed => Environment.GetEnvironmentVariable("KIYI_YAYIN") ?? ReleaseFeed.Latest;
#else
    static string Feed => ReleaseFeed.Latest;
#endif

    readonly App _app; readonly DispatcherTimer _t = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(20) };
    readonly DateTime _started = DateTime.UtcNow; readonly CancellationTokenSource _stop = new();
    DateTime _next = DateTime.UtcNow + TimeSpan.FromSeconds(40); string? _file; bool _told, _installing;

    public static Version Current { get; } = Short(typeof(Updater).Assembly.GetName().Version!);
    static Version Short(Version v) => new(v.Major, v.Minor, v.Build);
    /// <summary>Yalnızca kurulumla gelen kopya kendini yenileyebilir.</summary>
    public static bool Installed => File.Exists(Path.Combine(AppContext.BaseDirectory, "Kaldir.exe"));
    /// <summary>İndirilmiş ve kurulmayı bekleyen sürüm.</summary>
    public string? Ready { get; private set; }
    public bool Busy { get; private set; }
    /// <summary>Ayarlar'da gösterilecek son durum.</summary>
    public string Status { get; private set; } = "";
    public event Action? Changed;

    public Updater(App app) { _app = app; _t.Tick += (_, _) => Tick(); }
    public void Start() { if (!Installed) return; FindDownloaded(); _t.Start(); }
    public void Stop() { _t.Stop(); _stop.Cancel(); }

    void Tick()
    {
        if (!SettingsStore.Current.AutoUpdate) return;
        if (DateTime.UtcNow >= _next) Check();
        if (_file == null) return;
        if (!_told && _app.CanTell) { _told = true; _app.Tell("rocket", $"Kıyı {Ready} hazır", "Bilgisayar boştayken kendiliğinden kurulur"); }
        if (Quiet() && !TriedToday()) Install();
    }

    /// <summary>Kimse bilgisayarın başında değilken ya da Kıyı yeni açılmışken; oyun, video ve sayaç sırasında asla.</summary>
    bool Quiet() => !_app.Timer.Active && _app.Shell.Fullscreen.Count == 0 && (DateTime.UtcNow - _started < AfterStart || Native.IdleTime() >= Idle);

    /// <summary>Kurulamayan bir sürüm Kıyı'yı tekrar tekrar kapatıp açmasın: kendiliğinden günde bir kez denenir.</summary>
    bool TriedToday()
    {
        try { return File.Exists(TriedFile) && File.ReadAllText(TriedFile) == Ready && DateTime.UtcNow - File.GetLastWriteTimeUtc(TriedFile) < TimeSpan.FromDays(1); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; }
    }

    void Say(string s) { Status = s; Changed?.Invoke(); }

    /// <summary>Önceki oturumda inen kurulumu bulur, eskileri siler. Özet dosya adındadır, kurmadan önce yeniden denetlenir.</summary>
    void FindDownloaded()
    {
        try
        {
            if (!Directory.Exists(Folder)) return;
            foreach (var f in Directory.GetFiles(Folder, "*.exe").Concat(Directory.GetFiles(Folder, "*.part")))
                if (ReleaseFeed.ParseFileName(Path.GetFileName(f)) is { } p && p.Version > Current && (Ready == null || p.Version > Version.Parse(Ready))) { _file = f; Ready = p.Version.ToString(); }
            foreach (var f in Directory.GetFiles(Folder)) if (f != _file && f != TriedFile) File.Delete(f);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("güncelleme klasörü", e); }
    }

    public async void Check()
    {
        if (Busy || _installing || !Installed) return;
        Busy = true; _next = DateTime.UtcNow + Every; Say("Denetleniyor...");
        try
        {
            var r = ReleaseFeed.Parse(await Web.Http.GetStringAsync(Feed, _stop.Token));
            if (r == null || r.Version <= Current) Say("Kıyı güncel.");
            else if (_file != null && Path.GetFileName(_file) == ReleaseFeed.FileName(r)) Say("");
            else { Say($"Kıyı {r.Version} indiriliyor..."); _file = await Download(r); Ready = r.Version.ToString(); _told = false; Say(""); }
        }
        catch (Exception e) when (Web.Expected(e) || e is UnauthorizedAccessException) { if (_stop.IsCancellationRequested) return; Log.Write("güncelleme denetimi", e); _next = DateTime.UtcNow.AddMinutes(30); Say("Yeni sürüme bakılamadı. İnternet bağlantını denetle."); }
        finally { Busy = false; }
        Changed?.Invoke();
    }

    async Task<string> Download(Release r)
    {
        Directory.CreateDirectory(Folder); var to = Path.Combine(Folder, ReleaseFeed.FileName(r)); var part = to + ".part";
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token); limit.CancelAfter(TimeSpan.FromMinutes(20));
        try
        {
            using (var a = await Web.Http.GetAsync(r.Url, HttpCompletionOption.ResponseHeadersRead, limit.Token))
            {
                a.EnsureSuccessStatusCode();
                await using var from = await a.Content.ReadAsStreamAsync(limit.Token); await using var f = File.Create(part); await from.CopyToAsync(f, limit.Token);
            }
            if (!await Matches(part, r.Sha256)) throw new IOException("inen dosya yayındakiyle aynı değil");
            File.Move(part, to, true); return to;
        }
        catch { try { File.Delete(part); } catch (IOException) { } throw; }
    }
    static async Task<bool> Matches(string file, string sha) { await using var f = File.OpenRead(file); return Convert.ToHexString(await SHA256.HashDataAsync(f)).Equals(sha, StringComparison.OrdinalIgnoreCase); }

    /// <summary>Kurulumu sessizce başlatır. Başarılıysa Kıyı'yı o kapatır; kapanmadan biterse kurulamamış demektir.</summary>
    public async void Install()
    {
        if (_installing || _file is not { } file || ReleaseFeed.ParseFileName(Path.GetFileName(file)) is not { } p) return;
        _installing = true; Say("Kuruluyor. Kıyı birazdan kapanıp yeniden açılacak.");
        try
        {
            File.WriteAllText(TriedFile, Ready);
            if (!await Matches(file, p.Sha256)) { File.Delete(file); _file = null; Ready = null; _next = DateTime.UtcNow; throw new IOException("kurulum dosyası bozulmuş, yeniden inecek"); }
            _app.Data.Flush();
            using var s = Process.Start(new ProcessStartInfo(file) { UseShellExecute = false, WorkingDirectory = Folder, ArgumentList = { "/S" } }) ?? throw new InvalidOperationException("kurulum açılmadı");
            await s.WaitForExitAsync(_stop.Token);
            throw new InvalidOperationException("kurulum çıkış kodu " + s.ExitCode);
        }
        catch (OperationCanceledException) { } // kurulum bizi kapatıyor
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception) { Log.Write("güncelleme kurulamadı", e); Say("Güncelleme kurulamadı: " + e.Message); }
        finally { _installing = false; }
    }
}
