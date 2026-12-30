using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

namespace Kiyi;

/// <summary>
/// Hareketli duvar kağıdı: videoyu simgelerin arkasındaki masaüstü katmanında döndürür. Pencere Gezgin'in içinde durduğu için
/// kendi iş parçacığındadır; biri takılırsa öteki etkilenmez. Oyunda, pilde, kilitte ve uzun boşta kalmada durur.
/// </summary>
public sealed class LiveWall
{
    public const string ClassName = "KiyiVideo";
    delegate IntPtr Proc(IntPtr h, uint m, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct WNDCLASS { public uint Style; public Proc WndProc; public int A, B; public IntPtr Instance, Icon, Cursor, Background; public string? Menu; public string Name; }
    [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr Hwnd; public uint Message; public IntPtr W, L; public uint Time; public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct QUEUE { public int Size, Thread, Apartment; }
    [DllImport("user32", EntryPoint = "RegisterClassW", CharSet = CharSet.Unicode)] static extern ushort RegisterClass(ref WNDCLASS c);
    [DllImport("user32", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(uint ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr p);
    [DllImport("user32", EntryPoint = "DefWindowProcW")] static extern IntPtr DefWindowProc(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32")] static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32")] static extern IntPtr SetParent(IntPtr h, IntPtr p);
    [DllImport("user32")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
    [DllImport("user32")] static extern int GetMessage(out MSG m, IntPtr h, uint a, uint b);
    [DllImport("user32", EntryPoint = "DispatchMessageW")] static extern IntPtr DispatchMessage(ref MSG m);
    [DllImport("user32")] static extern bool PostThreadMessage(uint t, uint m, IntPtr w, IntPtr l);
    [DllImport("user32")] static extern bool RedrawWindow(IntPtr h, IntPtr r, IntPtr rgn, uint flags);
    [DllImport("kernel32")] static extern uint GetCurrentThreadId();
    [DllImport("CoreMessaging")] static extern int CreateDispatcherQueueController(QUEUE o, out IntPtr c);

    static readonly Proc _proc = (h, m, w, l) => m == 0x14 ? 1 : DefWindowProc(h, m, w, l); static bool _registered;
    readonly App _app; readonly DispatcherTimer _watch; Thread? _thread; uint _tid; volatile MediaPlayer? _player; IntPtr _hwnd; string _file = "", _failed = ""; bool _paused, _locked; int _tries;
    static WallpaperOptions O => SettingsStore.Current.Wallpaper;
    static bool Wanted => O.Video.Length > 0;
    /// <summary>Masaüstünde bir video duruyor; duraklatılmış da olabilir.</summary>
    public bool Attached => _hwnd != default && Native.IsWindow(_hwnd);
    public bool Playing => _player?.PlaybackSession.PlaybackState == MediaPlaybackState.Playing;
    public TimeSpan Position => _player?.PlaybackSession.Position ?? default;
    public string? Problem { get; private set; }
    public event Action? Changed;

    public LiveWall(App app)
    {
        _app = app; _watch = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) }; _watch.Tick += (_, _) => Watch(); app.Shell.Changed += Pace;
        Microsoft.Win32.SystemEvents.SessionSwitch += OnSession;
    }
    void OnSession(object? s, Microsoft.Win32.SessionSwitchEventArgs e) => _app.Dispatcher.BeginInvoke(() => { if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionLock) _locked = true; else if (e.Reason == Microsoft.Win32.SessionSwitchReason.SessionUnlock) _locked = false; Pace(); });

    public void Apply()
    {
        if (!Wanted) { Halt(); _failed = ""; Say(null); return; }
        if (O.Video == _file && _thread != null) { Pace(); return; }
        if (O.Video == _failed) return; Halt(); _tries = 0; Begin();
    }
    void Begin()
    {
        if (!File.Exists(O.Video)) { Fail("Video dosyası bulunamadı: " + Path.GetFileName(O.Video)); return; }
        _file = O.Video; Say(null); var file = _file; _thread = new Thread(() => Loop(file)) { IsBackground = true, Name = "Hareketli duvar kağıdı" }; _thread.SetApartmentState(ApartmentState.STA); _thread.Start(); _watch.Start();
    }
    void Fail(string why) { _failed = O.Video; Halt(); Log.Write("hareketli duvar kağıdı: " + why); Say(why); _app.Report(why); }
    void Say(string? p) { if (Problem == p) return; Problem = p; Changed?.Invoke(); }
    void Halt()
    {
        _watch.Stop(); if (_thread == null) return; if (_tid != 0) PostThreadMessage(_tid, 0x12, default, default); _thread.Join(3000); _thread = null; _tid = 0; _file = ""; _paused = false;
        foreach (var w in Layers()) RedrawWindow(w, default, default, 0x85); // altta kalan resim yeniden çizilsin
    }
    public void Stop() { Microsoft.Win32.SystemEvents.SessionSwitch -= OnSession; _app.Shell.Changed -= Pace; Halt(); }
    /// <summary>Ekran düzeni değişince ya da Gezgin yeniden başlayınca.</summary>
    public void Restart() { if (_thread == null) return; Halt(); Begin(); }

    void Watch()
    {
        // Gezgin masaüstünü yeniden kurunca pencere de gider; birkaç kez yeniden yerleş.
        if (_thread != null && _hwnd != default && !Native.IsWindow(_hwnd)) { if (++_tries > 5) { Fail("Hareketli duvar kağıdı masaüstüne yerleşemedi."); return; } Restart(); return; }
        Pace();
    }
    /// <summary>Görünmüyorken ya da güç harcamaması gerekirken durur.</summary>
    public bool ShouldPause => _locked || _app.Shell.Fullscreen.Count > 0 || !O.VideoOnBattery && _app.Status.HasBattery && !_app.Status.Charging || Native.IdleTime() > TimeSpan.FromMinutes(10)
        || _app.Shell.MaximizedOn != default && System.Windows.Forms.Screen.AllScreens.Length == 1;
    void Pace()
    {
        if (_player is not { } p) return; bool stop = ShouldPause; if (stop == _paused) return; _paused = stop;
        try { if (stop) p.Pause(); else p.Play(); } catch (Exception e) when (e is COMException or ObjectDisposedException or InvalidOperationException) { Log.Write("video duraklatma", e); }
    }

    // ---- Pencere ----
    static IntPtr[] Layers()
    {
        var pm = Native.FindWindowEx(default, default, "Progman", null); var a = pm == default ? default : Native.FindWindowEx(pm, default, "WorkerW", null); var l = new System.Collections.Generic.List<IntPtr>(); if (a != default) l.Add(a); if (pm != default) l.Add(pm);
        for (var w = Native.FindWindowEx(default, default, "WorkerW", null); w != default; w = Native.FindWindowEx(default, w, "WorkerW", null)) l.Add(w); return l.ToArray();
    }
    /// <summary>Simgelerin arkasındaki katman. Windows 11 24H2'den beri simgeler ve duvar kağıdı aynı pencerenin içindedir.</summary>
    static (IntPtr Parent, IntPtr After, IntPtr Below) Behind()
    {
        var pm = Native.FindWindowEx(default, default, "Progman", null); if (pm == default) return default;
        Native.SendMessageTimeout(pm, 0x52C, new IntPtr(0xD), new IntPtr(1), 0, 1000, out _);
        for (int i = 0; i < 20; i++)
        {
            if ((Native.ExStyle(pm) & 0x200000) != 0) { var view = Native.FindWindowEx(pm, default, "SHELLDLL_DefView", null); if (view != default) return (pm, view, Native.FindWindowEx(pm, default, "WorkerW", null)); }
            else
            {
                IntPtr found = default;
                for (var w = Native.FindWindowEx(default, default, "WorkerW", null); w != default; w = Native.FindWindowEx(default, w, "WorkerW", null)) if (Native.FindWindowEx(w, default, "SHELLDLL_DefView", null) != default) { found = Native.FindWindowEx(default, w, "WorkerW", null); break; }
                if (found != default) return (found, default, default);
            }
            Thread.Sleep(100);
        }
        return default;
    }

    unsafe void Loop(string file)
    {
        MediaPlayer? player = null; IntPtr queue = default, target = default; Compositor? comp = null; string? bad = null;
        try
        {
            _tid = GetCurrentThreadId(); var (parent, after, below) = Behind(); if (parent == default) { bad = "Masaüstünün arka katmanı bulunamadı."; return; }
            Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(new QUEUE { Size = sizeof(QUEUE), Thread = 2, Apartment = 0 }, out queue));
            if (!_registered) { var c = new WNDCLASS { WndProc = _proc, Name = ClassName }; RegisterClass(ref c); _registered = true; }
            var all = System.Windows.Forms.SystemInformation.VirtualScreen;
            _hwnd = CreateWindowEx((uint)(Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TRANSPARENT) | 0x80000, ClassName, "", 0x80000000, all.X, all.Y, all.Width, all.Height, default, default, default, default);
            SetLayeredWindowAttributes(_hwnd, 0, 255, 2);
            Native.SetWindowLong(_hwnd, -16, new IntPtr(0x40000000)); SetParent(_hwnd, parent); // WS_CHILD
            Native.SetWindowPos(_hwnd, after != default ? after : IntPtr.Zero, 0, 0, all.Width, all.Height, Native.SWP_NOACTIVATE);
            if (below != default) Native.SetWindowPos(below, _hwnd, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);

            comp = new Compositor(); var iid = new Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"); // ICompositorDesktopInterop
            var raw = ((WinRT.IWinRTObject)comp).NativeObject.ThisPtr; Marshal.ThrowExceptionForHR(Marshal.QueryInterface(raw, in iid, out var io));
            try { IntPtr t; Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int, IntPtr*, int>)(*(void***)io)[3])(io, _hwnd, 0, &t)); target = t; } finally { Marshal.Release(io); }
            var view = DesktopWindowTarget.FromAbi(target); var root = comp.CreateContainerVisual(); view.Root = root;

            player = new MediaPlayer { IsMuted = true, IsLoopingEnabled = true, AutoPlay = false }; player.CommandManager.IsEnabled = false; // çentikte müzik gibi görünmesin
            var screens = System.Windows.Forms.Screen.AllScreens; player.SetSurfaceSize(new Windows.Foundation.Size(screens.Max(s => s.Bounds.Width), screens.Max(s => s.Bounds.Height)));
            var brush = comp.CreateSurfaceBrush(player.GetSurface(comp).CompositionSurface); brush.Stretch = CompositionStretch.UniformToFill;
            foreach (var s in screens) { var v = comp.CreateSpriteVisual(); v.Offset = new Vector3(s.Bounds.X - all.X, s.Bounds.Y - all.Y, 0); v.Size = new Vector2(s.Bounds.Width, s.Bounds.Height); v.Brush = brush; v.Clip = comp.CreateInsetClip(); root.Children.InsertAtTop(v); }
            player.MediaOpened += (_, _) => Native.ShowWindowAsync(_hwnd, 4); // ilk kareden önce siyah görünmesin
            player.MediaFailed += (_, e) => _app.Dispatcher.BeginInvoke(() => { if (_file == file) Fail(e.Error is MediaPlayerError.SourceNotSupported or MediaPlayerError.DecodingError ? "Bu video oynatılamadı. MP4 (H.264) olan bir dosya dene." : "Video açılamadı."); });
            // Yakınlaştırma yerine ekranı doldursun diye yüzey video oranında kurulur.
            player.MediaOpened += (p, _) => { try { var ps = p.PlaybackSession; double w = ps.NaturalVideoWidth, h = ps.NaturalVideoHeight, mw = screens.Max(s => s.Bounds.Width), mh = screens.Max(s => s.Bounds.Height); if (w < 1 || h < 1) return; double k = Math.Min(1, Math.Max(mw / w, mh / h)); p.SetSurfaceSize(new Windows.Foundation.Size(Math.Round(w * k), Math.Round(h * k))); } catch (COMException) { } };
            player.Source = MediaSource.CreateFromUri(new Uri(file)); _player = player; _paused = false; player.Play(); _app.Dispatcher.BeginInvoke(Pace);
            while (GetMessage(out var m, default, 0, 0) > 0) DispatchMessage(ref m);
        }
        catch (Exception e) { Log.Write("hareketli duvar kağıdı", e); bad = "Hareketli duvar kağıdı bu bilgisayarda açılamadı."; }
        finally
        {
            _player = null; try { player?.Dispose(); comp?.Dispose(); } catch (COMException) { }
            if (target != default) Marshal.Release(target); if (_hwnd != default) DestroyWindow(_hwnd); _hwnd = default; if (queue != default) Marshal.Release(queue);
            if (bad != null) _app.Dispatcher.BeginInvoke(() => { if (_file == file) Fail(bad); });
        }
    }
}
