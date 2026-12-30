using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Kiyi;

/// <summary>
/// Kamerayı ya da mikrofonu o an kullanan uygulama. Windows'un gizlilik ayarlarında da gösterdiği kaydı okur;
/// kameraya ve mikrofona kendisi dokunmaz.
/// </summary>
public sealed class PrivacyService
{
    const string Store = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";
    readonly App _app; Timer? _t; int _busy; string _sig = "|";
    /// <summary>Kullanan uygulamanın adı; kullanılmıyorsa null.</summary>
    public string? Camera { get; private set; }
    public string? Mic { get; private set; }
    public bool Any => Camera != null || Mic != null;
    /// <summary>Önceki kamera ve mikrofon durumuyla birlikte.</summary>
    public event Action<string?, string?>? Changed;
    public PrivacyService(App app) => _app = app;

    public void Apply(bool on)
    {
        if (on == (_t != null)) return;
        if (on) _t = new Timer(_ => Poll(), null, 500, 1500); else { _t!.Dispose(); _t = null; Set(null, null); }
    }
    void Poll()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        try { var c = User("webcam"); var m = User("microphone"); if ($"{c}|{m}" == _sig) return; _app.Dispatcher.BeginInvoke(() => { if (_t != null) Set(c, m); }); }
        catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException or InvalidOperationException) { Log.Write("kamera ve mikrofon kaydı", e); _t?.Change(60000, 60000); }
        finally { Volatile.Write(ref _busy, 0); }
    }
    public void Set(string? cam, string? mic) { var (c, m) = (Camera, Mic); if (c == cam && m == mic) return; Camera = cam; Mic = mic; _sig = $"{cam}|{mic}"; Changed?.Invoke(c, m); }

    /// <summary>Kaydın ayrıntısı, tanılama için: okunabilen uygulama sayısı.</summary>
    public static int Known(string what) { using var k = Registry.CurrentUser.OpenSubKey(Store + what); using var d = k?.OpenSubKey("NonPackaged"); return (k?.SubKeyCount ?? 0) + (d?.SubKeyCount ?? 0); }

    string? User(string what)
    {
        using var k = Registry.CurrentUser.OpenSubKey(Store + what); if (k == null) return null; List<(string? Path, string? AppId)>? run = null; var boot = DateTime.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64) - TimeSpan.FromMinutes(1);
        bool Open(RegistryKey p, string n) { using var a = p.OpenSubKey(n); return a?.GetValue("LastUsedTimeStart") is long s && s > 0 && a.GetValue("LastUsedTimeStop") is long e && e == 0 && DateTime.FromFileTimeUtc(s) > boot; }
        // Çöken uygulama kaydı açık bırakabilir: gerçekten çalışıyor mu diye bak.
        List<(string?, string?)> Running() => run ??= Process.GetProcesses().Select(p => { using (p) return Native.ProcessInfo((uint)p.Id); }).ToList();
        foreach (var n in k.GetSubKeyNames())
        {
            if (n == "NonPackaged") continue; if (!Open(k, n)) continue;
            if (Running().Any(p => p.Item2?.StartsWith(n + "!", StringComparison.OrdinalIgnoreCase) == true)) return _app.Catalog.All.FirstOrDefault(a => a.AppId.StartsWith(n + "!", StringComparison.OrdinalIgnoreCase))?.Name ?? n.Split('_')[0].Split('.')[^1];
        }
        using var d = k.OpenSubKey("NonPackaged"); if (d == null) return null;
        foreach (var n in d.GetSubKeyNames())
        {
            if (!Open(d, n)) continue; var exe = n.Replace('#', '\\'); if (exe.Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) continue;
            if (Running().Any(p => string.Equals(p.Item1, exe, StringComparison.OrdinalIgnoreCase))) return NameOf(exe);
        }
        return null;
    }
    string NameOf(string exe)
    {
        if (_app.Catalog.ByExe(exe) is { } a) return a.Name;
        try { if (FileVersionInfo.GetVersionInfo(exe).FileDescription is { } s && !string.IsNullOrWhiteSpace(s)) return s; } catch (IOException) { }
        return Path.GetFileNameWithoutExtension(exe);
    }
}

/// <summary>Windows'un koyu modunu seçilen şehrin gün doğumu ve batımına göre değiştirir.</summary>
public sealed class SunService
{
    readonly App _app; readonly DispatcherTimer _t; bool? _last; string _for = "";
    static Settings S => SettingsStore.Current;
    public static bool Ready => S.Weather.City.Length > 0;
    public SunService(App app) { _app = app; _t = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(45) }; _t.Tick += (_, _) => Tick(); }
    public void Apply() { bool on = S.Look.SunDark && Ready; if (!on) { _t.Stop(); _last = null; return; } if (!_t.IsEnabled) _t.Start(); Tick(); }
    public void Stop() => _t.Stop();
    void Tick()
    {
        var w = S.Weather; var key = $"{w.Lat}|{w.Lon}"; bool dark = !Sun.Up(w.Lat, w.Lon, DateTime.UtcNow);
        // Yalnızca doğuş ve batışta değiştirir; aradaki elle değişikliğe karışmaz. Oyun ortasında beklemeye alır.
        if (_last == dark && _for == key || _app.Shell.Fullscreen.Count > 0) return; _last = dark; _for = key; if (WindowsActions.DarkMode != dark) WindowsActions.SetDarkMode(dark);
    }
    public static string? Next()
    {
        if (!Ready) return null; var now = DateTime.UtcNow; if (Sun.Next(S.Weather.Lat, S.Weather.Lon, now) is not { } t) return null;
        return $"{S.Weather.City}: {t.ToLocalTime():HH:mm}'{Suffix(t.ToLocalTime())} {(Sun.Up(S.Weather.Lat, S.Weather.Lon, now) ? "koyuya" : "açığa")} geçecek.";
    }
    /// <summary>Saatin okunuşuna uyan "de, da, te, ta" eki.</summary>
    static string Suffix(DateTime t)
    {
        int n = t.Minute > 0 ? t.Minute : t.Hour; if (n == 0) return "da"; int d = n % 10;
        return d switch { 0 => (n / 10) switch { 1 or 3 => "da", 4 => "ta", _ => "de" }, 3 or 4 or 5 => "te", 6 or 9 => "da", _ => "de" };
    }
}

/// <summary>Masaüstü simgeleri: Windows'un kendi "Masaüstü simgelerini göster" komutu.</summary>
public static class DesktopIcons
{
    public static IntPtr View()
    {
        var p = Native.FindWindowEx(default, default, "Progman", null); var v = p == default ? default : Native.FindWindowEx(p, default, "SHELLDLL_DefView", null);
        for (var w = Native.FindWindowEx(default, default, "WorkerW", null); v == default && w != default; w = Native.FindWindowEx(default, w, "WorkerW", null)) v = Native.FindWindowEx(w, default, "SHELLDLL_DefView", null);
        return v;
    }
    public static IntPtr List() { var v = View(); return v == default ? default : Native.FindWindowEx(v, default, "SysListView32", null); }
    public static bool Visible => List() is var l && l != default && Native.IsWindowVisible(l);
    public static void Toggle() { var v = View(); if (v != default) Native.SendMessageTimeout(v, 0x111, new IntPtr(0x7402), IntPtr.Zero, 2, 1000, out _); }
}

/// <summary>Boş masaüstüne çift tıklamayı yakalar. Tuş yakalayıcı gibi kendi iş parçacığında çalışır ve hiçbir tıklamayı engellemez.</summary>
public sealed class DesktopClick
{
    delegate IntPtr Proc(int code, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] struct MOUSE { public Native.POINT At; public uint Data, Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr Hwnd; public uint Message; public IntPtr W, L; public uint Time; public int X, Y; }
    [DllImport("user32", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, Proc p, IntPtr mod, uint thread);
    [DllImport("user32")] static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32")] static extern IntPtr CallNextHookEx(IntPtr h, int c, IntPtr w, IntPtr l);
    [DllImport("user32")] static extern int GetMessage(out MSG m, IntPtr h, uint a, uint b);
    [DllImport("user32")] static extern bool PostThreadMessage(uint t, uint m, IntPtr w, IntPtr l);
    [DllImport("user32")] static extern UIntPtr SetTimer(IntPtr h, UIntPtr id, uint ms, IntPtr p);
    [DllImport("user32")] static extern uint GetDoubleClickTime();
    [DllImport("user32")] static extern IntPtr WindowFromPoint(Native.POINT p);
    [DllImport("user32")] static extern IntPtr GetAncestor(IntPtr h, uint f);
    [DllImport("kernel32")] static extern uint GetCurrentThreadId();
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string? n);

    readonly Dispatcher _ui; readonly Proc _proc; Thread? _thread; uint _tid, _span = 500; IntPtr _hook; MOUSE _was;
    public bool Installed => _hook != default;
    public DesktopClick(Dispatcher ui) { _ui = ui; _proc = Hook; }
    public void Apply(bool on) { if (on) Run(); else Stop(); }
    void Run()
    {
        if (_thread != null) return; using var ready = new ManualResetEventSlim(); _span = GetDoubleClickTime();
        _thread = new Thread(() =>
        {
            _tid = GetCurrentThreadId(); Install(); SetTimer(default, default, 60000, default); ready.Set();
            while (GetMessage(out var m, default, 0, 0) > 0) if (m.Message == 0x113) Install();
            if (_hook != default) UnhookWindowsHookEx(_hook); _hook = default;
        }) { IsBackground = true, Name = "Masaüstü tıklaması", Priority = ThreadPriority.Highest };
        _thread.Start(); ready.Wait(2000);
    }
    void Install() { var old = _hook; _hook = SetWindowsHookEx(14, _proc, GetModuleHandle(null), 0); if (old != default) UnhookWindowsHookEx(old); if (_hook == default) Log.Write("fare yakalanamadı: " + Marshal.GetLastWin32Error()); }
    public void Stop() { if (_thread == null) return; PostThreadMessage(_tid, 0x12, default, default); _thread.Join(1000); _thread = null; }

    unsafe IntPtr Hook(int code, IntPtr w, IntPtr l)
    {
        if (code >= 0 && w == 0x201)
        {
            var m = *(MOUSE*)l;
            if (m.Time - _was.Time <= _span && Math.Abs(m.At.X - _was.At.X) < 5 && Math.Abs(m.At.Y - _was.At.Y) < 5) { _was = default; _ui.BeginInvoke(() => Check(m.At)); } else _was = m;
        }
        return CallNextHookEx(_hook, code, w, l);
    }
    static bool OnDesktop(Native.POINT p) { var h = WindowFromPoint(p); return h != default && Native.Class(h) is "SysListView32" or "SHELLDLL_DefView" or "Progman" or "WorkerW" or LiveWall.ClassName && Native.Class(GetAncestor(h, 2)) is "Progman" or "WorkerW"; }
    static async void Check(Native.POINT p)
    {
        if (!OnDesktop(p)) return; await Task.Delay(80);
        // Bir simgeye tıklandıysa o seçili olur; o zaman çift tıklama dosyayı açmak içindir.
        if (DesktopIcons.Visible) { if (Native.SendMessageTimeout(DesktopIcons.List(), 0x1032, IntPtr.Zero, IntPtr.Zero, 2, 300, out var n) == IntPtr.Zero || n != IntPtr.Zero) return; }
        DesktopIcons.Toggle();
    }
    /// <summary>Tanılama için: verilen noktaya çift tıklanmış gibi davranır.</summary>
    public static void Try(Native.POINT p) => Check(p);
}

/// <summary>Son kapatılan uygulamalar; yalnızca bellekte tutulur.</summary>
public sealed class RecentApps
{
    readonly App _app; Dictionary<string, (WindowInfo Win, List<IntPtr> Handles)> _was = new();
    public List<PinnedApp> Items { get; } = new();
    public RecentApps(App app) { _app = app; app.Shell.Changed += Check; }
    void Check()
    {
        var now = _app.Shell.Windows.GroupBy(w => w.Key).ToDictionary(g => g.Key, g => (g.First(), g.Select(w => w.Hwnd).ToList()));
        foreach (var (k, v) in _was)
        {
            if (now.ContainsKey(k)) continue;
            if (v.Handles.Any(Native.IsWindow)) { now[k] = v; continue; } // tepsiye inmiş ya da başka masaüstünde
            if (Resolve(v.Win) is { } a) { Items.RemoveAll(x => Logic.SameApp(x, a.AppId, a.Path)); Items.Insert(0, a); if (Items.Count > 8) Items.RemoveAt(8); }
        }
        foreach (var w in _app.Shell.Windows) Items.RemoveAll(x => Logic.SameApp(x, w.AppId, w.Exe));
        _was = now;
    }
    PinnedApp? Resolve(WindowInfo w)
    {
        if (string.Equals(w.Exe, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) return null;
        var c = _app.Catalog; if (w.AppId != null && c.All.FirstOrDefault(a => a.AppId.Equals(w.AppId, StringComparison.OrdinalIgnoreCase)) is { } x) return x;
        return w.Exe != null ? c.ByExe(w.Exe) : null; // listede olmayan kurulum pencereleri ve yardımcılar önerilmez
    }
}
