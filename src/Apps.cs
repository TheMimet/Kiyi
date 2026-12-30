using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using static Kiyi.Native;

namespace Kiyi;

/// <summary>Kabuk (COM) işleri için tek STA iş parçacığı; arayüz hiç beklemez.</summary>
public static class ShellThread
{
    static readonly BlockingCollection<Action> Q = new();
    static ShellThread()
    {
        var t = new Thread(() => { foreach (var a in Q.GetConsumingEnumerable()) try { a(); } catch (Exception e) { Log.Write("kabuk işi", e); } }) { IsBackground = true, Name = "Kabuk" };
        t.SetApartmentState(ApartmentState.STA); t.Start();
    }
    public static void Run(Action a) => Q.Add(a);
}

public sealed class AppCatalog
{
    public List<PinnedApp> All { get; private set; } = new();
    Dictionary<string, PinnedApp> _byId = new(StringComparer.OrdinalIgnoreCase);
    public event Action? Changed;
    public string? NameOf(string id) => _byId.TryGetValue(id, out var a) ? a.Name : null;
    public PinnedApp? ByExe(string exe) => All.FirstOrDefault(a => string.Equals(a.Path, exe, StringComparison.OrdinalIgnoreCase));

    public void Load(Dispatcher ui) => ShellThread.Run(() =>
    {
        var type = Type.GetTypeFromProgID("Shell.Application") ?? throw new InvalidOperationException("Shell.Application yok");
        dynamic shell = Activator.CreateInstance(type)!;
        dynamic? folder = shell.NameSpace("shell:AppsFolder");
        var list = new List<PinnedApp>();
        if (folder != null)
            foreach (dynamic it in folder.Items())
            {
                string name = it.Name, id = it.Path; string exe = "";
                try { exe = it.ExtendedProperty("System.Link.TargetParsingPath") as string ?? ""; } catch (COMException) { }
                if (id.StartsWith("http", StringComparison.OrdinalIgnoreCase)) continue; // web kısayolları
                list.Add(new PinnedApp { Name = name, AppId = id, Path = exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe : "" });
            }
        list = list.OrderBy(a => a.Name, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"), true)).ToList();
        ui.BeginInvoke(() => Set(list));
    });

    public void Set(List<PinnedApp> list)
    {
        All = list; _byId = new(StringComparer.OrdinalIgnoreCase);
        foreach (var a in list) _byId.TryAdd(a.AppId, a);
        Changed?.Invoke();
    }
}

public static class IconService
{
    static readonly Dictionary<string, ImageSource?> Cache = new();
    static readonly Dictionary<string, List<Action<ImageSource?>>> Waiting = new();
    static readonly Guid Iid = new("bcc18b79-ba16-442f-80c4-8a59c30c463b");

    /// <summary>Arayüz iş parçacığından çağrılır; simge hazır olunca geri döner.</summary>
    public static void Get(string? path, string? appId, IntPtr hwnd, Action<ImageSource?> done) => Get(path, appId, hwnd, done, Logic.GroupKey(appId, path));
    /// <summary>Dosya simgesi. Aynı türdeki dosyalar tek simgeyi paylaşır, bellek dosya sayısıyla büyümez.</summary>
    public static void File(string path, bool dir, Action<ImageSource?> done)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant(); bool own = dir || ext is ".exe" or ".lnk" or ".ico" or ".url" or ""; Get(path, null, default, done, own ? Logic.GroupKey(null, path) : "ext:" + ext);
    }
    static void Get(string? path, string? appId, IntPtr hwnd, Action<ImageSource?> done, string key)
    {
        if (Cache.TryGetValue(key, out var hit)) { done(hit); return; }
        if (Waiting.TryGetValue(key, out var w)) { w.Add(done); return; }
        Waiting[key] = new() { done };
        var ui = Dispatcher.CurrentDispatcher;
        ShellThread.Run(() =>
        {
            ImageSource? img = null;
            try
            {
                bool idFirst = appId != null && (appId.Contains('!') || appId.Contains("_crx_"));
                if (idFirst) img = FromShell("shell:AppsFolder\\" + appId) ?? FromWindow(hwnd);
                if (img == null && !string.IsNullOrEmpty(path)) img = FromShell(path);
                if (img == null && !idFirst && !string.IsNullOrEmpty(appId)) img = FromShell("shell:AppsFolder\\" + appId);
                img ??= FromWindow(hwnd);
            }
            catch (Exception e) { Log.Write("simge " + key, e); }
            ui.BeginInvoke(() =>
            {
                if (img != null || hwnd != IntPtr.Zero) Cache[key] = img; // pencere bilinmeden boş sonucu kalıcı sayma
                if (Waiting.Remove(key, out var l)) foreach (var a in l) a(img);
            });
        });
    }

    static ImageSource? FromShell(string path)
    {
        if (SHCreateItemFromParsingName(path, default, Iid, out var o) != 0 || o is not IShellItemImageFactory f) return null;
        try
        {
            if (f.GetImage(new SIZE { W = 96, H = 96 }, 4 /* yalnızca simge */, out var hbm) != 0) return null;
            try { return Convert(hbm); } finally { DeleteObject(hbm); }
        }
        finally { Marshal.ReleaseComObject(o); }
    }

    static ImageSource? Convert(IntPtr hbm)
    {
        if (GetObject(hbm, Marshal.SizeOf<BITMAP>(), out var bm) == 0 || bm.Width <= 0) return null;
        int w = bm.Width, h = Math.Abs(bm.Height); var bits = new byte[w * h * 4];
        var bi = new BITMAPINFOHEADER { Size = 40, Width = w, Height = -h, Planes = 1, BitCount = 32 };
        var dc = GetDC(default);
        try { if (GetDIBits(dc, hbm, 0, (uint)h, bits, ref bi, 0) == 0) return null; } finally { ReleaseDC(default, dc); }
        bool alpha = false; for (int i = 3; i < bits.Length; i += 4) if (bits[i] != 0) { alpha = true; break; }
        if (!alpha && Array.TrueForAll(bits, b => b == 0)) return null; // boş resim: çağıran başka kaynağı denesin
        var s = BitmapSource.Create(w, h, 96, 96, alpha ? PixelFormats.Pbgra32 : PixelFormats.Bgr32, null, bits, w * 4);
        s.Freeze(); return s;
    }

    static ImageSource? FromWindow(IntPtr h)
    {
        if (h == IntPtr.Zero) return null;
        SendMessageTimeout(h, 0x7F, new IntPtr(1), IntPtr.Zero, 2, 200, out var ico);
        if (ico == IntPtr.Zero) ico = GetClassLong(h, -14);
        if (ico == IntPtr.Zero) SendMessageTimeout(h, 0x7F, new IntPtr(2), IntPtr.Zero, 2, 200, out ico);
        if (ico == IntPtr.Zero) return null;
        var s = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(ico, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        s.Freeze(); return s;
    }

    public static void PutDemo(string? path, string? id, ImageSource img) => Cache[Logic.GroupKey(id, path)] = img;
}
