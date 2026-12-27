using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Threading;
using static Kiyi.Native;

namespace Kiyi;

public sealed record WindowInfo(IntPtr Hwnd, string Title, string Key, string? Exe, string? AppId, IntPtr Monitor);

/// <summary>Açık pencereleri, öndeki pencereyi ve tam ekran durumunu izler.</summary>
public sealed class ShellMonitor
{
    readonly Dispatcher _ui;
    readonly DispatcherTimer _timer;
    readonly ConcurrentDictionary<uint, (string?, string?)> _procs = new();
    readonly ConcurrentDictionary<IntPtr, string?> _ids = new();
    int _busy; string _sig = "";

    public IReadOnlyList<WindowInfo> Windows { get; private set; } = Array.Empty<WindowInfo>();
    public IntPtr Foreground { get; private set; }
    public HashSet<IntPtr> Attention { get; } = new();
    /// <summary>Tam ekran uygulama bulunan monitörler.</summary>
    public HashSet<IntPtr> Fullscreen { get; private set; } = new();
    /// <summary>Öndeki pencerenin ekranı kapladığı monitör (yoksa 0).</summary>
    public IntPtr MaximizedOn { get; private set; }
    public event Action? Changed;

    public ShellMonitor(Dispatcher ui)
    {
        _ui = ui;
        _timer = new DispatcherTimer(DispatcherPriority.Background, ui) { Interval = TimeSpan.FromMilliseconds(500) };
        _timer.Tick += (_, _) => Refresh();
    }
    public void Start() { _timer.Start(); Refresh(); }
    public void Stop() => _timer.Stop();

    public void Flash(IntPtr h) { if (h != Foreground && Attention.Add(h)) Changed?.Invoke(); }

    public void Refresh()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                var list = Scan();
                var fg = GetForegroundWindow();
                var (full, max) = Coverage(fg, list);
                var sig = fg + "|" + max + "|" + string.Join(",", full) + "|" + string.Join(";", list.Select(w => w.Hwnd + w.Title + w.Monitor));
                if (sig == _sig) return;
                _sig = sig;
                _ui.BeginInvoke(() =>
                {
                    Windows = list; Fullscreen = full; MaximizedOn = max;
                    // Kendi pencerelerimize tıklanınca "öndeki uygulama" değişmiş sayılmasın.
                    GetWindowThreadProcessId(fg, out var pid);
                    if (pid != Environment.ProcessId || list.Any(w => w.Hwnd == fg)) Foreground = fg;
                    Attention.Remove(fg); Attention.RemoveWhere(h => !IsWindow(h));
                    Changed?.Invoke();
                });
            }
            catch (Exception e) { Log.Write("pencere taraması", e); }
            finally { Volatile.Write(ref _busy, 0); }
        });
    }

    List<WindowInfo> Scan()
    {
        var res = new List<WindowInfo>();
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h)) return true;
            var ex = ExStyle(h);
            bool app = (ex & WS_EX_APPWINDOW) != 0;
            if ((ex & WS_EX_TOOLWINDOW) != 0 || !app && ((ex & WS_EX_NOACTIVATE) != 0 || GetWindow(h, 4) != IntPtr.Zero)) return true;
            var title = Title(h);
            if (title.Length == 0 || Cloaked(h)) return true;
            if (Class(h) is "Progman" or "WorkerW" or "Shell_TrayWnd") return true;
            GetWindowThreadProcessId(h, out var pid);
            var (exe, procId) = _procs.GetOrAdd(pid, ProcessInfo);
            var id = _ids.GetOrAdd(h, WindowAppId) ?? procId;
            res.Add(new(h, title, Logic.GroupKey(id, exe), exe, id, MonitorFromWindow(h, 2)));
            return true;
        }, IntPtr.Zero);
        // Kapanan pencere ve süreçlerin kimlikleri yeniden kullanılabilir; önbelleği temiz tut.
        var live = res.Select(w => w.Hwnd).ToHashSet();
        foreach (var k in _ids.Keys) if (!live.Contains(k)) _ids.TryRemove(k, out _);
        if (_procs.Count > 300) _procs.Clear();
        return res;
    }

    /// <param name="list">Açık pencereler, üstten alta sırayla.</param>
    static (HashSet<IntPtr>, IntPtr) Coverage(IntPtr fg, List<WindowInfo> list)
    {
        // Video bir ekranda oynarken öteki ekranda çalışılabilir: öndeki pencereye değil, her ekranın en üstteki penceresine bak.
        var full = Logic.FullscreenMonitors(list.Where(w => !IsIconic(w.Hwnd) && (ExStyle(w.Hwnd) & WS_EX_TRANSPARENT) == 0)
            .Select(w => new Logic.Cover(w.Monitor, Fills(w.Hwnd, w.Monitor), (ExStyle(w.Hwnd) & WS_EX_TOPMOST) != 0, w.Hwnd == fg)));
        if (fg == IntPtr.Zero || Class(fg) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow") return (full, default);
        GetWindowThreadProcessId(fg, out var pid);
        if (pid == Environment.ProcessId) return (full, default);
        var mon = MonitorFromWindow(fg, 2);
        // Başlıksız oyun pencereleri listede yer almaz.
        if (Fills(fg, mon)) { full.Add(mon); return (full, default); }
        return (full, IsZoomed(fg) ? mon : default);
    }

    static bool Fills(IntPtr h, IntPtr mon)
    {
        var i = MonitorInfo(mon);
        if (!GetWindowRect(h, out var r)) return false;
        bool framed = IsZoomed(h) && (GetWindowLong(h, -16).ToInt64() & 0xC00000) == 0xC00000;
        return Logic.Fills((r.L, r.T, r.R, r.B), (i.Monitor.L, i.Monitor.T, i.Monitor.R, i.Monitor.B), (i.Work.L, i.Work.T, i.Work.R, i.Work.B), framed);
    }
}

/// <summary>Windows'un görev çubuğunu gizler ve HER durumda geri getirir.</summary>
public static class TaskbarController
{
    sealed class State { public int Original { get; set; } }
    static string StateFile => Path.Combine(SettingsStore.Folder, "gorev-cubugu-gizli.json");
    static DateTime _peekUntil;
    public static bool Hidden { get; private set; }

    /// <summary>Kendi çubuğunu koyan, aynı anda açıkken çakışabilecek uygulamalardan çalışan varsa adı.</summary>
    public static string? Rival()
    {
        foreach (var (proc, name) in new[] { ("pixelperch", "PixelPerch"), ("ayasanotch", "Aya Notch"), ("aya notch", "Aya Notch"), ("ayanotch", "Aya Notch") })
        {
            var l = Process.GetProcessesByName(proc); foreach (var p in l) p.Dispose();
            if (l.Length > 0) return name;
        }
        return null;
    }

    /// <summary>Yalnızca Gezgin'in çubukları: başka uygulamalar da aynı sınıf adıyla pencere açabiliyor.</summary>
    public static IEnumerable<IntPtr> Bars()
    {
        foreach (var cls in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
            for (var h = FindWindowEx(default, default, cls, null); h != IntPtr.Zero; h = FindWindowEx(default, h, cls, null))
            {
                GetWindowThreadProcessId(h, out var pid);
                if (ProcessInfo(pid).Path is { } exe && Path.GetFileName(exe).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)) yield return h;
            }
    }

    static int GetState() { var d = new APPBARDATA { Size = System.Runtime.InteropServices.Marshal.SizeOf<APPBARDATA>() }; return (int)SHAppBarMessage(4, ref d); }
    static void SetState(int s)
    {
        var d = new APPBARDATA { Size = System.Runtime.InteropServices.Marshal.SizeOf<APPBARDATA>(), Hwnd = Bars().FirstOrDefault(), Param = s };
        SHAppBarMessage(10, ref d);
    }

    public static bool Hide()
    {
        if (Hidden) return true;
        // Geri alma bilgisi diske yazılmadan çubuğa dokunma.
        if (!File.Exists(StateFile) && !SettingsStore.WriteJson(StateFile, new State { Original = GetState() })) return false;
        if (!StartWatchdog()) { try { File.Delete(StateFile); } catch (IOException) { } return false; }
        Hidden = true;
        SetState(1);
        Reassert();
        return true;
    }

    /// <summary>Gezgin çubuğu kendiliğinden geri açarsa yeniden gizler.</summary>
    public static void Reassert()
    {
        if (!Hidden || DateTime.UtcNow < _peekUntil) return;
        foreach (var h in Bars()) if (IsWindowVisible(h)) ShowWindowAsync(h, 0);
    }

    /// <summary>Gezgin yeniden başlayınca çubuk yeniden yaratılır.</summary>
    public static void OnExplorerRestart() { if (!Hidden) return; SetState(1); Reassert(); }

    public static void Peek(TimeSpan t)
    {
        if (!Hidden) return;
        _peekUntil = DateTime.UtcNow + t;
        foreach (var h in Bars()) ShowWindowAsync(h, 8);
        SetState(0);
        var timer = new DispatcherTimer { Interval = t + TimeSpan.FromMilliseconds(50) };
        timer.Tick += (_, _) => { timer.Stop(); if (Hidden) { SetState(1); Reassert(); } };
        timer.Start();
    }

    /// <param name="force">Durum dosyası kaybolmuş olsa bile çubuğu göster (--geri-al).</param>
    public static void Restore(bool force = false)
    {
        Hidden = false;
        if (!File.Exists(StateFile)) { if (force) foreach (var h in Bars()) ShowWindowAsync(h, 8); return; }
        var st = SettingsStore.ReadJson<State>(StateFile);
        foreach (var h in Bars()) ShowWindowAsync(h, 8);
        SetState(st?.Original ?? 0);
        try { File.Delete(StateFile); } catch (IOException e) { Log.Write("durum dosyası silinemedi", e); }
    }

    static Process? _watchdog;
    static bool StartWatchdog()
    {
        if (_watchdog is { HasExited: false }) return true;
        try
        {
            _watchdog = Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, ArgumentList = { "--gozcu", Environment.ProcessId.ToString() } });
            return _watchdog != null;
        }
        catch (Exception e) { Log.Write("gözcü başlatılamadı", e); return false; }
    }

    /// <summary>Ayrı süreç: ana uygulama nasıl kapanırsa kapansın görev çubuğunu geri getirir.</summary>
    public static void RunWatchdog(int pid)
    {
        bool crashed = false;
        // SafeHandle süreç yaşarken alınmazsa çıkış kodu sonradan okunamaz.
        try { using var p = Process.GetProcessById(pid); _ = p.SafeHandle; var born = p.StartTime; p.WaitForExit(); crashed = Logic.Crashed(p.ExitCode, DateTime.Now - born); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        // Bu arada yeni bir kopya açıldıysa çubuğu o yönetir; durum dosyasını elinden alma.
        if (Mutex.TryOpenExisting(Program.MutexName, out var m)) { m.Dispose(); return; }
        Restore();
        // Çöken kopya tepsi simgelerini tutuyorduysa uygulamalar onları Gezgin'e yeniden versin.
        if (SettingsStore.ReadJson<Settings>(Path.Combine(SettingsStore.Folder, "ayarlar.json"))?.Dock?.TrayIcons == true) SendNotifyMessage(new IntPtr(0xFFFF), RegisterWindowMessage("TaskbarCreated"), default, default);
        if (!crashed || Environment.GetEnvironmentVariable("KIYI_VERI") is { Length: > 0 }) return;
        Log.Write("Kıyı çöktü, yeniden açılıyor"); try { Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false })?.Dispose(); } catch (System.ComponentModel.Win32Exception e) { Log.Write("yeniden açılamadı", e); }
    }
}

/// <summary>Windows bildirim baloncuğunu taşır ya da ekran dışına alır.</summary>
public sealed class ToastMover
{
    static readonly HashSet<string> Titles = new(StringComparer.OrdinalIgnoreCase)
        { "Yeni bildirim", "New notification", "Neue Benachrichtigung", "Nouvelle notification", "Nueva notificación" };
    readonly DispatcherTimer _timer;
    public static bool IsToast(IntPtr h) => Titles.Contains(Title(h).Trim());
    IntPtr _hwnd; RECT _original; bool _moved; int _scan;

    public ToastMover()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(60) };
        _timer.Tick += (_, _) => Tick();
    }

    public void Apply()
    {
        if (SettingsStore.Current.Notifications.WindowsBanner == BannerMode.Windows) { _timer.Stop(); Undo(); }
        else _timer.Start();
    }

    void Tick()
    {
        if (_hwnd == IntPtr.Zero || !IsWindow(_hwnd))
        {
            if (_scan++ % 16 != 0) return;
            _hwnd = IntPtr.Zero; _moved = false;
            for (var h = FindWindowEx(default, default, "Windows.UI.Core.CoreWindow", null); h != IntPtr.Zero; h = FindWindowEx(default, h, "Windows.UI.Core.CoreWindow", null))
                if (IsToast(h)) { _hwnd = h; break; }
            if (_hwnd == IntPtr.Zero) return;
        }
        if (!GetWindowRect(_hwnd, out var r) || r.W == 0) return;
        var o = SettingsStore.Current.Notifications;
        var mon = PrimaryMonitor(); var w = MonitorInfo(mon).Work;
        int x, y;
        if (o.WindowsBanner == BannerMode.Gizle) { x = -32000; y = -32000; }
        else
        {
            x = o.BannerCorner switch { Corner.SolUst or Corner.SolAlt => w.L, Corner.OrtaUst or Corner.OrtaAlt => (w.L + w.R - r.W) / 2, _ => w.R - r.W };
            y = o.BannerCorner is Corner.SolUst or Corner.OrtaUst or Corner.SagUst ? w.T : w.B - r.H;
        }
        if (r.L == x && r.T == y) return;
        if (!_moved) { _original = r; _moved = true; }
        SetWindowPos(_hwnd, default, x, y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_ASYNC);
    }

    public void Undo()
    {
        if (_moved && IsWindow(_hwnd)) SetWindowPos(_hwnd, default, _original.L, _original.T, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_ASYNC);
        _moved = false;
    }
}
