using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Kiyi.UI;
using Forms = System.Windows.Forms;

namespace Kiyi;

public static class Program
{
    public static string? DiagFolder; public static double SoakMinutes;
    public static string MutexName => @"Local\Kiyi" + (Environment.GetEnvironmentVariable("KIYI_VERI") is { Length: > 0 } ? "Deneme" : "");

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--gozcu" && int.TryParse(args[1], out var pid)) { TaskbarController.RunWatchdog(pid); return 0; }
        if (args.Contains("--geri-al")) { TaskbarController.Restore(true); return 0; }
        if (args.Contains("--kur")) return WindowsActions.StartMenuAt(Environment.ProcessPath!) ? 0 : 1;
        if (args.Contains("--kaldir")) { WindowsActions.Autostart = false; WindowsActions.StartMenu = false; TaskbarController.Restore(true); return 0; }
        int t = Array.IndexOf(args, "--tani");
        if (t >= 0)
        {
            // Tanılama gerçek ayarlara dokunmaz; gözcü süreç de aynı deneme klasörünü kullanır.
            DiagFolder = t + 1 < args.Length ? args[t + 1] : Path.Combine(AppContext.BaseDirectory, "tani");
            Environment.SetEnvironmentVariable("KIYI_VERI", Path.Combine(DiagFolder, "veri")); SettingsStore.Folder = Path.Combine(DiagFolder, "veri");
        }
        int d = Array.IndexOf(args, "--dayan"); if (d >= 0 && d + 1 < args.Length) double.TryParse(args[d + 1], System.Globalization.CultureInfo.InvariantCulture, out SoakMinutes);
        bool demo = args.Contains("--demo");
        if (demo) SettingsStore.Folder = Path.Combine(Path.GetTempPath(), "kiyi-demo");
        using var one = new Mutex(true, MutexName + (demo ? "Demo" : ""), out bool first);
        using var wake = new EventWaitHandle(false, EventResetMode.AutoReset, MutexName + "Ayar" + (demo ? "Demo" : ""));
        if (!first) { wake.Set(); return 0; } // Zaten açık: çalışan kopya ayarları göstersin.
        using var close = new EventWaitHandle(false, EventResetMode.AutoReset, MutexName + "Kapat" + (demo ? "Demo" : "")); // kurulum dosyası bununla kapatır
        // Kıyı'dan açılan uygulamalar kurulum klasörünü tutup güncellemeyi engellemesin.
        if (!demo && DiagFolder == null) Environment.CurrentDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var app = new App { Demo = demo };
        int i = Array.IndexOf(args, "--cek"); if (i >= 0 && i + 1 < args.Length) app.ShotFolder = args[i + 1];
        ThreadPool.RegisterWaitForSingleObject(wake, (_, _) => app.Dispatcher.BeginInvoke(() => app.ShowSettings()), null, -1, false);
        ThreadPool.RegisterWaitForSingleObject(close, (_, _) => app.Dispatcher.BeginInvoke(app.Quit), null, -1, true);
        return app.Run();
    }
}

public sealed class App : Application
{
    public bool Demo { get; init; }
    public string? ShotFolder { get; set; }
    public ShellMonitor Shell { get; private set; } = null!;
    public MediaService Media { get; private set; } = null!;
    public AudioService Audio { get; private set; } = null!;
    public NotificationService Notices { get; private set; } = null!;
    public SystemStatus Status { get; private set; } = null!;
    public AppCatalog Catalog { get; } = new();
    public UserData Data { get; private set; } = null!;
    public TimerService Timer { get; private set; } = null!;
    public WallpaperService Wallpapers { get; private set; } = null!;
    public WeatherService Weather { get; private set; } = null!;
    public CalendarService Calendar { get; private set; } = null!;
    public TrayHost Tray { get; private set; } = null!;
    readonly List<WidgetWindow> _widgets = new();
    public IReadOnlyList<WidgetWindow> Widgets => _widgets;
    public Updater Updates { get; private set; } = null!;
    public LoadProbe Load { get; private set; } = null!;
    public LyricsService Lyrics { get; private set; } = null!;
    public RadioService Radios { get; private set; } = null!;
    public BrightnessService Brightness { get; private set; } = null!;
    public WinKeyHook WinKey { get; private set; } = null!;
    public PrivacyService Privacy { get; private set; } = null!;
    public SunService Daylight { get; private set; } = null!;
    public DesktopClick Clicks { get; private set; } = null!;
    public RecentApps Recent { get; private set; } = null!;
    public RateService Rates { get; } = new();
    public LiveWall Video { get; private set; } = null!;
    public VideoService Videos { get; private set; } = null!;
    EventService? _events;
    public string LastPage { get; set; } = "takvim";
    public IslandWindow Island { get; private set; } = null!;
    public StartWindow StartPanel { get; private set; } = null!;
    public bool StartOpen => StartPanel?.IsVisible == true;

    readonly List<DockWindow> _docks = new(); readonly Dictionary<int, string> _hot = new(); readonly HashSet<string> _hotBad = new();
    SettingsWindow? _settings; Forms.NotifyIcon? _tray; HwndSource? _msg; ToastMover? _toast; DispatcherTimer? _guard; uint _shellMsg, _barMsg, _own; bool _quitting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        DispatcherUnhandledException += (_, x) => { Log.Write("beklenmeyen hata", x.Exception); x.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, x) => { Log.Write("çökme", x.ExceptionObject as Exception); TaskbarController.Restore(); };
        SessionEnding += (_, _) => Cleanup();

        if (!Demo) SettingsStore.Load();
        // Önceki oturum yarım kaldıysa görev çubuğu gizli kalmış olabilir.
        if (!SettingsStore.Current.Dock.Enabled) TaskbarController.Restore();
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/src/Styles.xaml") });
        Theme.Apply();

        Shell = new ShellMonitor(Dispatcher); Media = new MediaService(Dispatcher); Audio = new AudioService(); Status = new SystemStatus(); Timer = new TimerService(); Data = new UserData(); Wallpapers = new WallpaperService(Dispatcher);
        Weather = new WeatherService(Dispatcher); Lyrics = new LyricsService(this); Calendar = new CalendarService(this); Load = new LoadProbe(this); Tray = new TrayHost(this); Updates = new Updater(this); Radios = new RadioService(Dispatcher); Brightness = new BrightnessService(Dispatcher);
        WinKey = new WinKeyHook(Dispatcher); WinKey.Start += () => StartPanel.Toggle(FirstDock); WinKey.Number += n => FirstDock?.Activate(n); Wallpapers.Changed += WallColours;
        Privacy = new PrivacyService(this); Daylight = new SunService(this); Clicks = new DesktopClick(Dispatcher); Recent = new RecentApps(this); Video = new LiveWall(this); Videos = new VideoService(Dispatcher);
        Notices = new NotificationService(Dispatcher) { NameOf = Catalog.NameOf };
        if (!Demo) Data.Load();
        Island = new IslandWindow(this); StartPanel = new StartWindow(this); _toast = new ToastMover();
        new WindowInteropHelper(StartPanel).EnsureHandle();
        MessageWindow(); TrayIcon();
        SettingsStore.Changed += ApplySettings;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplay;
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnPreference;
        _guard = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) }; _guard.Tick += (_, _) => TaskbarController.Reassert(); _guard.Start();

        if (Demo) DemoData.Fill(this);
        else { Catalog.Changed += SeedPins; Catalog.Load(Dispatcher); Shell.Start(); Media.Start(); Audio.Start(); Status.Start(); Notices.Start(); Wallpapers.Start(); Videos.Start(); Weather.Start(); Calendar.Start(); if (Program.DiagFolder == null) Updates.Start(); _events = new EventService(this); _events.Start(); }
        ApplySettings();
        if (!Demo) Settle(TimeSpan.FromSeconds(6)); // açılıştaki geçici belleği geri ver
        if (!Demo && Program.DiagFolder == null && !SettingsStore.Current.FirstRunDone)
        {
            SettingsStore.Current.FirstRunDone = true; SettingsStore.Save(); ShowSettings();
            Island.ShowBanner("rocket", "Kıyı hazır", "Açmak için imleci buraya getir", null, 7);
        }
        if (Program.DiagFolder != null) { if (Program.SoakMinutes > 0) Diagnostics.Soak(this, Program.DiagFolder, Program.SoakMinutes); else Diagnostics.Run(this, Program.DiagFolder); }
        if (ShotFolder != null) DemoData.Shoot(this, ShotFolder);
        if (Environment.GetCommandLineArgs().Contains("--guncellendi")) { var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; t.Tick += (_, _) => { if (!CanTell) return; t.Stop(); Tell("rocket", "Kıyı güncellendi", $"Sürüm {Updater.Current}"); }; t.Start(); }
    }

    /// <summary>Yoğun bir işten bir süre sonra kullanılmayan belleği Windows'a geri verir.</summary>
    public void Settle(TimeSpan after)
    {
        _settle ??= NewSettle(); _settle.Stop(); _settle.Interval = after; _settle.Start();
    }
    DispatcherTimer? _settle;
    static DispatcherTimer NewSettle()
    {
        var t = new DispatcherTimer(DispatcherPriority.ApplicationIdle);
        t.Tick += (_, _) => { t.Stop(); GC.Collect(2, GCCollectionMode.Aggressive, true, true); Native.EmptyWorkingSet(new IntPtr(-1)); };
        return t;
    }

    // ---- Ayarların uygulanması ----
    void ApplySettings()
    {
        Theme.Apply(); var s = SettingsStore.Current; if (!Demo) Tray.Apply(s.Dock is { Enabled: true, TrayIcons: true, ShowTrayButton: true });
        ApplyDocks(); ApplyWidgets();
        if (s.Island.Enabled) { Island.Show(); Island.ApplySettings(); } else Island.Hide();
        if (!Demo) { _toast!.Apply(); Hotkeys(); WinKey.Apply(s.Hotkeys.WinKey, s.Hotkeys.WinNumbers && s.Dock.Enabled); Weather.Refresh(); WallColours(); Privacy.Apply(s.Island.Privacy); Daylight.Apply(); Clicks.Apply(s.HideIconsOnDoubleClick); Video.Apply(); }
        Lyrics.Check();
    }

    string _wall = ""; bool _wallBusy;
    /// <summary>Masaüstü resmi değiştiyse temayı ondan yeniden çıkarır.</summary>
    async void WallColours()
    {
        if (!SettingsStore.Current.Look.FromWallpaper || _wallBusy || Demo || Wallpapers.Busy) return; _wallBusy = true;
        try
        {
            var was = _wall;
            var r = await System.Threading.Tasks.Task.Run(() =>
            {
                var scr = Desktop.Screens().OrderBy(x => Math.Abs(x.Rect.L) + Math.Abs(x.Rect.T)).FirstOrDefault(); var f = scr == null ? "" : Desktop.Get(scr.Id); if (!File.Exists(f)) return (Key: "", Pal: ((string, string, string)?)null);
                var key = f + File.GetLastWriteTimeUtc(f).Ticks; if (key == was) return (key, null);
                var b = new System.Windows.Media.Imaging.BitmapImage(); using (var s = File.OpenRead(f)) { b.BeginInit(); b.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; b.DecodePixelWidth = 64; b.StreamSource = s; b.EndInit(); }
                var c = new System.Windows.Media.Imaging.FormatConvertedBitmap(b, System.Windows.Media.PixelFormats.Bgra32, null, 0); var px = new byte[c.PixelWidth * c.PixelHeight * 4]; c.CopyPixels(px, c.PixelWidth * 4, 0); return (key, Palette.From(px));
            });
            if (r.Pal is { } p) { _wall = r.Key; Theme.FromWallpaper = p; Theme.Apply(); }
        }
        catch (Exception e) when (e is IOException or System.Runtime.InteropServices.COMException or NotSupportedException or UnauthorizedAccessException or ArgumentException or FileFormatException) { Log.Write("duvar kağıdı renkleri", e); }
        finally { _wallBusy = false; }
    }

    void ApplyDocks()
    {
        var o = SettingsStore.Current.Dock;
        if (o.Enabled && !Demo && !TaskbarController.Hide())
        {
            o.Enabled = false; SettingsStore.Save(); Report("Windows görev çubuğu gizlenemedi, Kıyı çubuğu açılmadı.");
        }
        if (!o.Enabled) { CloseDocks(); if (!Demo) TaskbarController.Restore(); return; }
        var mons = new List<IntPtr>();
        if (o.AllMonitors) Native.EnumDisplayMonitors(default, default, (IntPtr m, IntPtr _, ref Native.RECT _, IntPtr _) => { mons.Add(m); return true; }, default); else mons.Add(Native.PrimaryMonitor());
        if (!mons.SequenceEqual(_docks.Select(d => d.Monitor))) { CloseDocks(); foreach (var m in mons) { var d = new DockWindow(this, m); d.Show(); _docks.Add(d); } }
        foreach (var d in _docks) d.Build();
        if (!Demo && Program.DiagFolder == null && !_warned && TaskbarController.Rival() is { } r)
        {
            _warned = true; Dispatcher.BeginInvoke(() => Report($"{r} de açık. İki çubuk çakışabilir, birini kapat."), DispatcherPriority.Background);
        }
    }
    bool _warned;
    void ApplyWidgets()
    {
        var want = SettingsStore.Current.Widgets.Items.Where(w => w.On).ToList();
        foreach (var w in _widgets.Where(w => want.All(x => x != w.Item)).ToList()) { _widgets.Remove(w); w.Close(); }
        foreach (var x in want) { var w = _widgets.FirstOrDefault(y => y.Item == x); if (w == null) { w = new WidgetWindow(this, x); _widgets.Add(w); w.Build(); w.Show(); } else w.Build(); w.Put(); }
    }
    void CloseDocks() { foreach (var d in _docks) d.Close(); _docks.Clear(); }
    public void SyncDocks() { foreach (var d in _docks) d.Build(); }
    public double TopDockHeight(IntPtr mon) => SettingsStore.Current.Dock is { Enabled: true, Edge: DockEdge.Ust, AutoHide: false } && _docks.Any(d => d.Monitor == mon) ? DockWindow.Reserved : 0;
    public DockWindow? FirstDock => _docks.FirstOrDefault();
    public int DockCount => _docks.Count;

    void OnDisplay(object? s, EventArgs e) => Dispatcher.BeginInvoke(() => { CloseDocks(); ApplySettings(); if (!Demo) Video.Restart(); });
    void OnPreference(object? s, Microsoft.Win32.UserPreferenceChangedEventArgs e)
    {
        if (e.Category is Microsoft.Win32.UserPreferenceCategory.Desktop or Microsoft.Win32.UserPreferenceCategory.General) Dispatcher.BeginInvoke(WallColours);
        if (e.Category == Microsoft.Win32.UserPreferenceCategory.General) Dispatcher.BeginInvoke(() => { if (SettingsStore.Current.Look.UseWindowsAccent) Theme.Apply(); });
    }

    /// <summary>İlk açılışta Windows görev çubuğundaki sabitlemeleri devral.</summary>
    void SeedPins()
    {
        var o = SettingsStore.Current.Dock; if (o.PinsSeeded || Catalog.All.Count == 0) return;
        var names = new List<string>();
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
            if (Directory.Exists(dir)) names = Directory.GetFiles(dir, "*.lnk").OrderBy(File.GetCreationTimeUtc).Select(f => Path.GetFileNameWithoutExtension(f)).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write("sabitlemeler okunamadı", e); }
        var explorer = Catalog.All.FirstOrDefault(a => a.AppId.Equals("Microsoft.Windows.Explorer", StringComparison.OrdinalIgnoreCase));
        var pins = names.Select(n => n is "File Explorer" or "Dosya Gezgini" ? explorer : Catalog.All.FirstOrDefault(a => a.Name.Equals(n, StringComparison.CurrentCultureIgnoreCase))).Where(a => a != null).Select(a => a!).Distinct().ToList();
        if (pins.Count == 0) pins = Catalog.All.Where(a => a == explorer || a.AppId is "MSEdge" or "Chrome").ToList();
        o.Pins = pins; o.PinsSeeded = true;
        if (SettingsStore.Current.Start.Pins.Count == 0) SettingsStore.Current.Start.Pins = pins.ToList();
        SettingsStore.Save(); SyncDocks();
    }

    // ---- Eylemler ----
    public void ToggleStart(DockWindow? from, bool forceOwn = false)
    {
        if (!forceOwn && from != null && SettingsStore.Current.Start.Mode == StartMode.Windows) Native.Press(0x5B); else StartPanel.Toggle(from);
    }
    /// <summary>Çentikte sayfa açar; çentik kapalıysa Windows'un kendi panelini (Win + tuş) açar.</summary>
    public void OpenIsland(string page, byte winKey)
    {
        var o = SettingsStore.Current.Island;
        if (o.Enabled && o.Pages.Contains(page)) Island.Summon(page); else Native.Press(0x5B, winKey);
    }
    public void ShowSettings() => ShowSettings(null);
    public void ShowSettings(string? page)
    {
        if (_settings == null) { _settings = new SettingsWindow(this); _settings.Closed += (_, _) => { _settings = null; Settle(TimeSpan.FromSeconds(5)); }; _settings.Go(page ?? "gorunum"); _settings.Show(); }
        else if (page != null) _settings.Go(page);
        if (_settings.WindowState == WindowState.Minimized) _settings.WindowState = WindowState.Normal;
        _settings.Activate();
    }
    public SettingsWindow? SettingsUi => _settings;

    public void OpenNotice(Notice n)
    {
        Notices.Remove(n);
        if (n.Url != null) { Report(WindowsActions.Open(n.Url)); return; }
        var app = Catalog.All.FirstOrDefault(a => a.AppId.Equals(n.AppId, StringComparison.OrdinalIgnoreCase));
        var win = Shell.Windows.FirstOrDefault(w => app != null ? Logic.SameApp(app, w.AppId, w.Exe) : string.Equals(w.AppId, n.AppId, StringComparison.OrdinalIgnoreCase));
        if (win != null) Native.Activate(win.Hwnd); else if (app != null) Report(WindowsActions.Launch(app)); else Island.OpenPage("bildirim");
    }
    public async void NextWallpaper()
    {
        if (Wallpapers.Busy || Videos.Loading.Length > 0) return;
        if (VideoService.FromFeed) { if (await Videos.Next() is { Length: > 0 } e) Report(e); return; }
        ClearVideo(); Report(await Wallpapers.Next()); Settle(TimeSpan.FromSeconds(5));
    }
    /// <summary>Resim seçilince üstünü örten video kapanır.</summary>
    public void ClearVideo() { var w = SettingsStore.Current.Wallpaper; if (w.Video.Length == 0) return; w.Video = ""; SettingsStore.Commit(); }
    public void TestNotice() => Island.ShowBanner("bell", "Örnek bildirim", "Yeni bildirimler burada böyle görünecek", null, SettingsStore.Current.Notifications.Seconds);
    public void Report(string? problem) { if (problem == null) return; if (SettingsStore.Current.Island.Enabled) Island.ShowBanner("info", "Kıyı", problem, null, 6); else _tray?.ShowBalloonTip(5000, "Kıyı", problem, Forms.ToolTipIcon.Warning); }

    public void CopyText(string s) => Copy(s);
    void Copy(object o)
    {
        try { Clipboard.SetDataObject(o, true); _own = Native.GetClipboardSequenceNumber(); } catch (System.Runtime.InteropServices.COMException) { Report("Pano başka bir uygulama tarafından kullanılıyor, tekrar dene."); }
    }
    public void CopyClip(Clip c)
    {
        if (c.Text != null) { Copy(c.Text); return; }
        if (c.Bytes() is not { } b) { Report("Resim dosyası bulunamadı."); return; }
        try
        {
            var img = System.Windows.Media.Imaging.BitmapFrame.Create(new MemoryStream(b), System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
            var d = new DataObject(); d.SetImage(img); d.SetData("PNG", new MemoryStream(b), false); Copy(d);
        }
        catch (Exception e) when (e is NotSupportedException or FileFormatException or ArgumentException) { Report("Resim okunamadı."); }
    }

    // ---- Ortamlar ----
    public List<System.Windows.Controls.MenuItem> ModeItems()
    {
        var s = SettingsStore.Current; var l = s.Modes.Select(m => Ui.Item(m.Id == s.Mode ? m.Name + " (açık)" : m.Name, () => SwitchMode(m.Id), m.Id != s.Mode)).ToList(); l.Add(Ui.Item("Ortamları düzenle", () => ShowSettings("ortam"))); return l;
    }
    public System.Windows.Controls.MenuItem? ModeMenu()
    {
        if (SettingsStore.Current.Modes.Count == 0) return null; var m = new System.Windows.Controls.MenuItem { Header = "Ortam" }; foreach (var i in ModeItems()) m.Items.Add(i); return m;
    }
    /// <summary>Tema, çubuk, araçlar ve duvar kağıdını birlikte değiştirir.</summary>
    public async void SwitchMode(string id)
    {
        var s = SettingsStore.Current; var from = s.Mode; var was = s.Wallpaper.Main; if (!Modes.Switch(s, id)) return;
        SettingsStore.Commit(); var m = Modes.Active(s)!; if (Demo) return; if (CanTell) Tell(m.Icon, m.Name + " ortamı", "Tema, çubuk, araçlar ve duvar kağıdı değişti", 3);
        Report(await Wallpapers.ForMode(from, id, s.Wallpaper.Main != was)); Settle(TimeSpan.FromSeconds(6));
    }

    // ---- Windows iletileri: kısayollar, pano, pencere olayları ----
    void MessageWindow()
    {
        _msg = new HwndSource(new HwndSourceParameters("Kıyı ileti") { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x80, Width = 0, Height = 0 });
        _msg.AddHook(Hook); if (Demo) return;
        Native.AddClipboardFormatListener(_msg.Handle); Native.RegisterShellHookWindow(_msg.Handle);
        _shellMsg = Native.RegisterWindowMessage("SHELLHOOK"); _barMsg = Native.RegisterWindowMessage("TaskbarCreated");
    }
    IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == 0x312 && _hot.TryGetValue(w.ToInt32(), out var what)) { handled = true; if (what == "search") StartPanel.Toggle(FirstDock); else if (SettingsStore.Current.Island.Enabled) Island.Toggle(); }
        else if (msg == 0x31D) Dispatcher.BeginInvoke(ReadClipboard, DispatcherPriority.Background);
        else if (_shellMsg != 0 && msg == _shellMsg) { if ((w.ToInt64() & 0xFFFF) == 0x8006) Shell.Flash(l); else Shell.Refresh(); }
        else if (_barMsg != 0 && msg == _barMsg) { TaskbarController.OnExplorerRestart(); foreach (var d in _docks) d.ReRegister(); Video.Restart(); }
        return IntPtr.Zero;
    }
    void ReadClipboard()
    {
        try
        {
            var seq = Native.GetClipboardSequenceNumber(); if (seq == _own) return; // kendi kopyamız
            var d = Clipboard.GetDataObject(); if (d == null) return;
            // Parola yöneticileri kopyayı bu işaretlerle korur; geçmişe alma.
            if (d.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing", false) || d.GetDataPresent("Clipboard Viewer Ignore", false)) return;
            if (d.GetDataPresent("CanIncludeInClipboardHistory", false) && d.GetData("CanIncludeInClipboardHistory", false) is MemoryStream m && m.ReadByte() == 0) return;
            if (d.GetDataPresent(DataFormats.UnicodeText)) { if (d.GetData(DataFormats.UnicodeText) is string s) Data.AddClip(s); return; }
            if (!SettingsStore.Current.Island.ClipImages || d.GetDataPresent(DataFormats.FileDrop)) return;
            if (d.GetDataPresent("PNG", false) && d.GetData("PNG", false) is MemoryStream png) KeepImage(null, png.ToArray());
            else if (d.GetDataPresent(DataFormats.Bitmap) && Clipboard.GetImage() is { } b) { b.Freeze(); KeepImage(b, null); }
        }
        catch (System.Runtime.InteropServices.ExternalException) { } // pano o an meşgul
        catch (Exception e) when (e is OutOfMemoryException or NotSupportedException or ArgumentException) { }
    }
    /// <summary>Resmi arka planda sıkıştırıp küçük görüntüsünü çıkarır.</summary>
    async void KeepImage(System.Windows.Media.Imaging.BitmapSource? b, byte[]? png)
    {
        try
        {
            var (data, thumb, size) = await System.Threading.Tasks.Task.Run(() =>
            {
                if (png == null)
                {
                    // Panodaki bit eşlemin saydamlık kanalı çoğu zaman boştur; olduğu gibi alınırsa resim görünmez olur.
                    var e = new System.Windows.Media.Imaging.PngBitmapEncoder(); e.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(new System.Windows.Media.Imaging.FormatConvertedBitmap(b!, System.Windows.Media.PixelFormats.Bgr24, null, 0))); using var o = new MemoryStream(); e.Save(o); png = o.ToArray();
                }
                var f = System.Windows.Media.Imaging.BitmapFrame.Create(new MemoryStream(png), System.Windows.Media.Imaging.BitmapCreateOptions.DelayCreation, System.Windows.Media.Imaging.BitmapCacheOption.None);
                return (png, ClipThumb(png), $"{f.PixelWidth} × {f.PixelHeight}");
            });
            if (data.Length <= 25_000_000) Data.AddClip(data, thumb, size);
        }
        catch (Exception e) when (e is NotSupportedException or FileFormatException or ArgumentException or IOException or OutOfMemoryException or System.Runtime.InteropServices.COMException or InvalidOperationException) { Log.Write("panodaki resim: " + e.GetType().Name); }
    }
    public static System.Windows.Media.Imaging.BitmapSource ClipThumb(byte[] png)
    {
        var t = new System.Windows.Media.Imaging.BitmapImage(); t.BeginInit(); t.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; t.DecodePixelHeight = 120; t.StreamSource = new MemoryStream(png); t.EndInit(); t.Freeze(); return t;
    }

    bool _hotOff;
    public void SuspendHotkeys(bool off) { if (Demo || _hotOff == off) return; _hotOff = off; Hotkeys(); }
    void Hotkeys()
    {
        foreach (var id in _hot.Keys) Native.UnregisterHotKey(_msg!.Handle, id); _hot.Clear(); if (_hotOff) return; _hotBad.Clear();
        int n = 1; var h = SettingsStore.Current.Hotkeys;
        foreach (var (text, what) in new[] { (h.Search, "search"), (h.Island, "island") })
        {
            if (string.IsNullOrEmpty(text)) continue;
            if (Logic.ParseHotkey(text) is not { } p || !Enum.TryParse<Key>(p.Key, true, out var k) || !Native.RegisterHotKey(_msg!.Handle, n, (uint)p.Mods | 0x4000, (uint)KeyInterop.VirtualKeyFromKey(k))) { _hotBad.Add(text); continue; }
            _hot[n++] = what;
        }
    }
    public string? HotkeyProblem(string text) => _hotBad.Contains(text) ? "Bu kısayolu başka bir uygulama kullanıyor. Başka bir tane seç." : null;

    // ---- Tepsi simgesi ve çıkış ----
    void TrayIcon()
    {
        var m = new Forms.ContextMenuStrip();
        m.Items.Add("Ayarlar", null, (_, _) => ShowSettings());
        var modes = new Forms.ToolStripMenuItem("Ortam"); m.Items.Add(modes);
        m.Opening += (_, _) => { var s = SettingsStore.Current; modes.Visible = s.Modes.Count > 0; modes.DropDownItems.Clear(); foreach (var x in s.Modes) modes.DropDownItems.Add(new Forms.ToolStripMenuItem(x.Name, null, (_, _) => SwitchMode(x.Id)) { Checked = x.Id == s.Mode }); };
        m.Items.Add("Sonraki duvar kağıdı", null, (_, _) => NextWallpaper());
        m.Items.Add("Kıyı çubuğunu aç/kapat", null, (_, _) => { SettingsStore.Current.Dock.Enabled = !SettingsStore.Current.Dock.Enabled; SettingsStore.Commit(); });
        m.Items.Add("Çıkış", null, (_, _) => Quit());
        using var s = GetResourceStream(new Uri("pack://application:,,,/assets/kiyi.ico"))!.Stream;
        _tray = new Forms.NotifyIcon { Text = "Kıyı", Icon = new System.Drawing.Icon(s), ContextMenuStrip = m, Visible = !Demo };
        _tray.DoubleClick += (_, _) => ShowSettings();
    }
    /// <summary>Haber şu an görülebilir mi? Çentik kapalıysa Windows'un tepsi bildirimi kullanılır.</summary>
    public bool CanTell => !SettingsStore.Current.Island.Enabled || Island.CanBanner;
    public void Tell(string icon, string title, string body, double seconds = 12)
    {
        if (SettingsStore.Current.Island.Enabled) Island.ShowBanner(icon, title, body, null, seconds); else _tray?.ShowBalloonTip(10000, title, body, Forms.ToolTipIcon.None);
    }
    public void ShowMenu() => _tray?.ContextMenuStrip?.Show(Forms.Cursor.Position);

    void Cleanup()
    {
        if (_quitting) return; _quitting = true;
        Data.Flush(); Notices.Stop(); Wallpapers.Stop(); Videos.Stop(); Weather.Stop(); Calendar.Stop(); Updates.Stop(); _events?.Stop(); WinKey.Stop(); Clicks.Stop(); Privacy.Apply(false); Daylight.Stop(); Video.Stop(); Shell.Stop(); _toast?.Undo(); foreach (var w in _widgets) w.Close(); _widgets.Clear(); CloseDocks(); if (!Demo) Tray.Stop(); if (!Demo) TaskbarController.Restore();
        if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
        if (_msg != null && !Demo) { Native.DeregisterShellHookWindow(_msg.Handle); Native.RemoveClipboardFormatListener(_msg.Handle); }
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplay; Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnPreference;
    }
    public void Quit() { Cleanup(); Shutdown(); }
    protected override void OnExit(ExitEventArgs e) { Cleanup(); base.OnExit(e); }
}
