using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Threading;

namespace Kiyi;

/// <summary>
/// Yanındaki klasöre konan daha yeni sürümü bulur ve tek tıkla ona geçer (Kiyi-0.5.0 yanında Kiyi-0.6.0).
/// Kopyalama yarım kalmışken geçilmesin diye yeni klasörde en son yazılan "hazir" dosyası aranır.
/// </summary>
public sealed class Updater
{
    readonly App _app; readonly DispatcherTimer _t = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(1) }; string _told = "";
    public string? Ready { get; private set; }
    string _exe = "";
    public event Action? Changed;
    public static Version Current => typeof(Updater).Assembly.GetName().Version!;
    public Updater(App app) { _app = app; _t.Tick += (_, _) => Check(); }
    public void Start() { _t.Start(); Check(); }
    public void Stop() => _t.Stop();

    public void Check()
    {
        try
        {
            var here = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory); if (Path.GetDirectoryName(here) is not { } up) return;
            var best = Directory.GetDirectories(up, "Kiyi-*").Where(d => !d.Equals(here, StringComparison.OrdinalIgnoreCase))
                .Select(d => (Dir: d, V: Logic.FolderVersion(Path.GetFileName(d)))).Where(x => x.V != null && x.V > new Version(Current.Major, Current.Minor, Current.Build) && File.Exists(Path.Combine(x.Dir, "Kiyi.exe")) && File.Exists(Path.Combine(x.Dir, "hazir"))).OrderByDescending(x => x.V).FirstOrDefault();
            var v = best.V?.ToString(3); if (v != Ready) { Ready = v; _exe = best.Dir == null ? "" : Path.Combine(best.Dir, "Kiyi.exe"); Changed?.Invoke(); }
            if (v != null && v != _told && _app.CanTell) { _told = v; _app.Tell("rocket", $"Kıyı {v} hazır", "Geçmek için Ayarlar > Genel'i aç"); }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("yeni sürüm denetimi", e); }
    }

    /// <summary>Yeni sürümü açar; o, bu kopya kapanana kadar bekler. Ayarlar ortak klasörde olduğundan aynen kalır.</summary>
    public string? Switch()
    {
        if (Ready == null || !File.Exists(_exe)) return "Yeni sürüm bulunamadı.";
        try
        {
            bool auto = WindowsActions.Autostart, menu = WindowsActions.StartMenu; _app.Data.Flush();
            using var p = Process.Start(new ProcessStartInfo(_exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(_exe)!, ArgumentList = { "--yerine", Environment.ProcessId.ToString() } });
            if (p == null) return "Yeni sürüm açılamadı."; if (auto) WindowsActions.AutostartAt(_exe); if (menu) WindowsActions.StartMenuAt(_exe);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { Log.Write("sürüm geçişi", e); return "Yeni sürüm açılamadı: " + e.Message; }
        _app.Dispatcher.BeginInvoke(_app.Quit); return null;
    }
}
