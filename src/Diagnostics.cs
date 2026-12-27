using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using Kiyi.UI;

namespace Kiyi;

/// <summary>
/// --tani [KLASÖR]: uygulamayı gerçek Windows'ta sınar ve rapor.txt yazar.
/// Rapora pencere adı, bildirim metni, şarkı adı gibi kişisel içerik yazılmaz; yalnızca sayılar ve sonuçlar.
/// </summary>
static class Diagnostics
{
    [DllImport("user32")] static extern int GetGuiResources(IntPtr p, int kind);
    [DllImport("user32")] static extern bool SystemParametersInfo(uint a, uint b, out Native.RECT r, uint f);

    static IEnumerable<IntPtr> Bars() => TaskbarController.Bars();
    static Native.RECT Work() { SystemParametersInfo(0x30, 0, out var r, 0); return r; }
    static string R(Native.RECT r) => $"{r.L},{r.T},{r.R},{r.B}";

    public static async void Run(App a, string dir)
    {
        var log = new List<string>(); int bad = 0; string file = Path.Combine(dir, "rapor.txt");
        void W(string s) { log.Add(s); try { File.WriteAllLines(file, log); } catch (IOException) { } }
        void T(string name, bool ok, string detail = "") { if (!ok) bad++; W($"{(ok ? "GEÇTİ" : "KALDI")}  {name}{(detail.Length > 0 ? "  [" + detail + "]" : "")}"); }
        async Task<bool> Until(Func<bool> f, int ms) { for (int i = 0; i < ms; i += 100) { if (f()) return true; await Task.Delay(100); } return f(); }
        var s = SettingsStore.Current; var me = Process.GetCurrentProcess();
        try
        {
            Directory.CreateDirectory(dir);
            W($"Kıyı {typeof(App).Assembly.GetName().Version} | {RuntimeInformation.OSDescription} | {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            foreach (var sc in System.Windows.Forms.Screen.AllScreens) W($"Ekran {sc.Bounds.Width}x{sc.Bounds.Height} @ {sc.Bounds.X},{sc.Bounds.Y} ana={sc.Primary} ölçek={Native.Scale(Native.MonitorFromPoint(new Native.POINT { X = sc.Bounds.X + 5, Y = sc.Bounds.Y + 5 }, 2)):0.00}");
            var sw = Stopwatch.StartNew();
            T("Uygulama listesi", await Until(() => a.Catalog.All.Count > 0, 20000), $"{a.Catalog.All.Count} uygulama, {a.Catalog.All.Count(x => x.Path.Length > 0)} exe yolu, {sw.ElapsedMilliseconds} ms");
            T("Çubuk sabitlemeleri devralındı", s.Dock.Pins.Count > 0, s.Dock.Pins.Count.ToString());
            int got = 0, none = 0; sw.Restart(); var sample = a.Catalog.All.Take(60).ToList(); foreach (var x in sample) IconService.Get(x.Path, x.AppId, default, i => { if (i != null) got++; else none++; });
            await Until(() => got + none >= sample.Count, 20000); T("Simgeler", got >= sample.Count * .9, $"{got}/{sample.Count}, {sw.ElapsedMilliseconds} ms");
            T("Açık pencereler", a.Shell.Windows.Count > 0, $"{a.Shell.Windows.Count} pencere, {a.Shell.Windows.Select(w => w.Key).Distinct().Count()} grup, exe yolu olan {a.Shell.Windows.Count(w => w.Exe != null)}, kimliği olan {a.Shell.Windows.Count(w => w.AppId != null)}");
            T("Ses aygıtı", a.Audio.Available, $"mikrofon={a.Audio.HasMic}");
            T("Medya denetimleri", a.Media.Connected, $"{a.Media.Sources.Count} kaynak, çalan={(a.Media.State?.Playing == true)}, kapak={(a.Media.State?.Art != null)}");
            T("Bildirim veritabanı", a.Notices.Problem == null, a.Notices.Problem ?? $"{a.Notices.Items.Count} bildirim, adı çözülemeyen {a.Notices.Items.Count(n => n.App.Length == 0)}");
            W($"Bilgi  ağ={a.Status.Net} pil={a.Status.HasBattery} bellek=%{a.Status.Ram * 100:0} koyu={WindowsActions.DarkMode} vurgu={(WindowsActions.AccentColor() != null)}");
            foreach (var k in new[] { s.Hotkeys.Search, s.Hotkeys.Island }) W($"Bilgi  kısayol {k}: {(a.HotkeyProblem(k) == null ? "alındı" : "başka uygulamada")}");

            a.Radios.Refresh(); a.Brightness.Refresh(); await Task.Delay(2500); W($"Bilgi  Bluetooth={(a.Radios.Has(Windows.Devices.Radios.RadioKind.Bluetooth))} Wi-Fi={(a.Radios.Has(Windows.Devices.Radios.RadioKind.WiFi))} parlaklık={(a.Brightness.Available ? $"%{a.Brightness.Value * 100:0}" : "desteklenmiyor")}");
            try { var city = (await WeatherService.Find("Ankara")).First(); s.Weather.City = city.Name; s.Weather.Lat = city.Lat; s.Weather.Lon = city.Lon; a.Weather.Refresh(); T("Hava durumu", await Until(() => a.Weather.Now != null, 15000), a.Weather.Problem ?? $"{a.Weather.Now?.Days.Count} gün"); s.Weather.City = ""; } catch (Exception e) { T("Hava durumu", false, e.GetType().Name + ": " + e.Message); }
            try { var l = LyricsFeeds.ParseSearch(await Web.Http.GetStringAsync(LyricsFeeds.Url("Yellow", "Coldplay")), TimeSpan.FromSeconds(267)); T("Şarkı sözü", l.Count > 10, $"{l.Count} satır"); } catch (Exception e) { T("Şarkı sözü", false, e.GetType().Name + ": " + e.Message); }
            sw.Restart(); var hits = await FileSearch.Find("a b c d e f g h", 1); T("Dosya arama dizinine bağlanıyor", FileSearch.Problem == null, FileSearch.Problem ?? $"{sw.ElapsedMilliseconds} ms"); sw.Restart(); hits = await FileSearch.Find("doc", 5); W($"Bilgi  dosya araması: {hits.Count} sonuç, {sw.ElapsedMilliseconds} ms");
            for (int i = 0; i < 40 && a.Load.History.Count < 3; i++) { a.Load.Touch(); await Task.Delay(250); }
            T("Sistem ölçümü", a.Load.Now is { RamTotal: > 0, TopRam: not null }, a.Load.Now is { } ld ? $"işlemci %{ld.Cpu * 100:0}, bellek %{ld.Ram * 100:0}, ekran kartı {(ld.Gpu is { } gp ? $"%{gp * 100:0}" : "yok")}, disk {(ld.Disk is { } dk ? $"%{dk * 100:0}" : "yok")}, ağ {Logic.Rate(ld.Down)}" : "ölçüm yok");
            // Kişinin tam ekran videosu ya da oyunu varken çubuk, çentik ve baloncuk bilerek gizlidir; bu denetimler o sırada anlamlı sonuç vermez.
            bool Covered() { bool c = a.Shell.Fullscreen.Contains(Native.PrimaryMonitor()); if (c) W("ATLANDI  Ana ekranda tam ekran bir uygulama açık, sıradaki denetim yapılmadı"); return c; }
            if (!Covered()) { a.Data.Data.Reminders.Add(new Reminder { Text = "Kıyı deneme", At = DateTime.Now.AddSeconds(-1) }); T("Hatırlatıcı çalıyor", await Until(() => a.Data.Data.Reminders.Count == 0, 9000)); }
            int wins = 0; void Win() => wins++; a.WinKey.Start += Win; a.WinKey.Apply(true, false); W($"Bilgi  Windows tuşu dinleyicisi kuruldu={a.WinKey.Installed}"); a.WinKey.Apply(false, false); a.WinKey.Start -= Win; T("Windows tuşu dinleyicisi", a.WinKey.WasInstalled);

            // Sessiz bir parça çalıp medya denetimlerini uçtan uca sına
            if (a.Media.Connected) using (var mp = new Windows.Media.Playback.MediaPlayer())
            {
                var wav = Path.Combine(dir, "sessiz.wav"); WriteSilence(wav, 40);
                var item = new Windows.Media.Playback.MediaPlaybackItem(Windows.Media.Core.MediaSource.CreateFromUri(new Uri(wav)));
                var pr = item.GetDisplayProperties(); pr.Type = Windows.Media.MediaPlaybackType.Music; pr.MusicProperties.Title = "Kıyı deneme parçası"; pr.MusicProperties.Artist = "Kıyı"; item.ApplyDisplayProperties(pr);
                sw.Restart(); mp.Source = item; mp.Play(); bool Mine() => a.Media.State?.Title == "Kıyı deneme parçası";
                await Until(() => a.Media.Sources.Count > 0, 6000);
                foreach (var src in a.Media.Sources.ToList()) { if (Mine()) break; a.Media.Choose(src); await Until(Mine, 1500); }
                T("Müzik çentikte görünüyor", Mine() && a.Media.State!.Playing, $"{sw.ElapsedMilliseconds} ms, süre {a.Media.State?.Duration.TotalSeconds:0} sn");
                if (Mine())
                {
                    a.Media.Toggle(); T("Duraklat", await Until(() => Mine() && !a.Media.State!.Playing, 4000)); a.Media.Toggle(); T("Çal", await Until(() => Mine() && a.Media.State!.Playing, 4000));
                    if (a.Media.State!.CanSeek) { a.Media.Seek(TimeSpan.FromSeconds(25)); T("İleri sar", await Until(() => mp.PlaybackSession.Position.TotalSeconds is > 24 and < 33, 4000), $"oynatıcı {mp.PlaybackSession.Position.TotalSeconds:0} sn, çentik {a.Media.State!.Now.TotalSeconds:0} sn"); await Task.Delay(1000); T("Çentik yeni konumda kalıyor", a.Media.State is { } ms && Math.Abs(ms.Now.TotalSeconds - mp.PlaybackSession.Position.TotalSeconds) < 2); }
                }
                mp.Pause();
            }
            T("Müzik bitince çentik boşa dönüyor", await Until(() => a.Media.State?.Title != "Kıyı deneme parçası", 6000));

            try { await Walls(a, T, W); } catch (Exception e) { T("Duvar kağıdı denemesi", false, e.GetType().Name + ": " + e.Message); }

            // Gerçek bir Windows bildirimi gönder, veritabanından geri oku.
            var seen = false; void On(Notice n) { if (n.Title == "Kıyı tanılama") seen = true; }
            a.Notices.Arrived += On; sw.Restart(); var err = SendToast();
            T("Bildirim çentiğe ulaşıyor", err == null && await Until(() => seen, 8000), err ?? $"{sw.ElapsedMilliseconds} ms"); a.Notices.Arrived -= On;

            // Baloncuk taşıma
            var toast = IntPtr.Zero; for (var h = Native.FindWindowEx(default, default, "Windows.UI.Core.CoreWindow", null); h != default; h = Native.FindWindowEx(default, h, "Windows.UI.Core.CoreWindow", null)) { if (ToastMover.IsToast(h)) toast = h; }
            W($"Bilgi  baloncuk penceresi: {(toast != default ? "bulundu" : "bulunamadı")}");
            s.Notifications.WindowsBanner = BannerMode.Tasi; s.Notifications.BannerCorner = Corner.SolUst; SettingsStore.Commit(); SendToast();
            Native.RECT tr = default; bool moved = await Until(() => { for (var h = Native.FindWindowEx(default, default, "Windows.UI.Core.CoreWindow", null); h != default; h = Native.FindWindowEx(default, h, "Windows.UI.Core.CoreWindow", null)) if (ToastMover.IsToast(h) && Native.GetWindowRect(h, out tr) && tr.W > 0) return Math.Abs(tr.L - Work().L) < 3 && Math.Abs(tr.T - Work().T) < 3; return false; }, 5000);
            if (!Covered()) T("Baloncuk sol üste taşınıyor", moved, R(tr)); s.Notifications.WindowsBanner = BannerMode.Windows; SettingsStore.Commit();

            // Görev çubuğu: gizle, yerine geç, geri getir
            var before = Work(); int barsBefore = Bars().Count(Native.IsWindowVisible);
            W($"Bilgi  çakışabilecek uygulama: {TaskbarController.Rival() ?? "yok"}, görünür Windows çubuğu: {barsBefore}");
            bool rival = barsBefore == 0; if (rival) W("Bilgi  Windows çubuğunu başka bir uygulama gizlemiş, çubuk sonuçları güvenilir değil");
            sw.Restart(); s.Dock.Enabled = true; SettingsStore.Commit();
            T("Windows çubuğu gizleniyor", await Until(() => !Bars().Any(Native.IsWindowVisible), 4000), $"{sw.ElapsedMilliseconds} ms, önce {barsBefore} çubuk");
            await Task.Delay(2500); var during = Work(); var mon = Native.MonitorInfo(Native.PrimaryMonitor()).Monitor;
            int want = (int)Math.Ceiling(DockWindow.Reserved * Native.Scale(Native.PrimaryMonitor()));
            T("Çalışma alanı çubuk kadar daralıyor", Math.Abs(mon.B - during.B - want) <= 2, $"önce {R(before)}, şimdi {R(during)}, beklenen pay {want}");
            foreach (var e in new[] { DockEdge.Ust, DockEdge.Sol, DockEdge.Sag, DockEdge.Alt }) { s.Dock.Edge = e; SettingsStore.Commit(); await Task.Delay(900); var w = Work(); int gap = e switch { DockEdge.Ust => w.T - mon.T, DockEdge.Sol => w.L - mon.L, DockEdge.Sag => mon.R - w.R, _ => mon.B - w.B }; T($"Kenar {e}", Math.Abs(gap - want) <= 2, $"pay {gap}"); }
            var pv = await a.FirstDock!.TryPreview(); T("Canlı pencere önizlemesi", pv.Live > 0 && pv.Live == pv.Windows, $"{pv.Live}/{pv.Windows} pencere");
            var cap = EventService.Caps; Native.Press(0x14); T("Caps Lock olayı", await Until(() => EventService.Caps != cap, 1500)); Native.Press(0x14); await Until(() => EventService.Caps == cap, 1500);
            var screens = System.Windows.Forms.Screen.AllScreens;
            if (screens.Length > 1)
            {
                s.Dock.AllMonitors = true; SettingsStore.Commit(); await Task.Delay(1500);
                bool all = System.Windows.Forms.Screen.AllScreens.All(x => { var mi = Native.MonitorInfo(Native.MonitorFromPoint(new Native.POINT { X = x.Bounds.X + 5, Y = x.Bounds.Y + 5 }, 2)); return Math.Abs(mi.Monitor.B - mi.Work.B - (int)Math.Ceiling(DockWindow.Reserved * Native.Scale(Native.MonitorFromPoint(new Native.POINT { X = x.Bounds.X + 5, Y = x.Bounds.Y + 5 }, 2)))) <= 2; });
                T("Her ekranda bir çubuk", a.DockCount == screens.Length && all, $"{a.DockCount} çubuk, {screens.Length} ekran"); s.Dock.AllMonitors = false; SettingsStore.Commit(); await Task.Delay(800);
            }
            if (!Covered()) await FullscreenTest(a, T, Until);
            await Extras(a, T, W, Until, dir);
            Native.Press(0x5B); await Task.Delay(1500); Native.Press(0x1B); T("Başlat menüsünden sonra çubuk gizli kalıyor", await Until(() => !Bars().Any(Native.IsWindowVisible), 3000));
            DemoData.Save((FrameworkElement)a.FirstDock!.Content, Path.Combine(dir, "cubuk.png"));
            TaskbarController.Peek(TimeSpan.FromSeconds(3)); T("Tepsi düğmesi çubuğu gösteriyor", await Until(() => Bars().Any(Native.IsWindowVisible), 1500)); T("ve yeniden gizliyor", await Until(() => !Bars().Any(Native.IsWindowVisible), 5000));

            // Başlat paneli ve çentik sayfaları
            sw.Restart(); a.StartPanel.Toggle(a.FirstDock); a.StartPanel.UpdateLayout(); T("Başlat paneli odak alıyor", await Until(() => a.StartPanel.IsActive, 1500), $"{sw.ElapsedMilliseconds} ms"); a.StartPanel.Toggle(a.FirstDock);
            foreach (var p in IslandPages.All) { a.Island.Summon(p); await Task.Delay(250); } T("Çentik sayfaları", true);

            // Dayanıklılık: aç/kapa ve ayar değiştirme sızıntı yapıyor mu?
            await Task.Delay(1500); me.Refresh(); int gdi = GetGuiResources(me.Handle, 0), user = GetGuiResources(me.Handle, 1), hnd = me.HandleCount;
            for (int i = 0; i < 60; i++) { a.Island.Summon(IslandPages.All[i % 8]); s.Dock.IconSize = 26 + i % 10; s.Look.Opacity = .8 + i % 10 * .02; SettingsStore.Commit(); await Task.Delay(120); }
            for (int i = 0; i < 6; i++) { s.Dock.Enabled = i % 2 == 1; SettingsStore.Commit(); await Task.Delay(500); }
            await Task.Delay(2000); GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); me.Refresh(); int g2 = GetGuiResources(me.Handle, 0), u2 = GetGuiResources(me.Handle, 1);
            T("Tekrarlı kullanımda sızıntı yok", g2 - gdi < 40 && u2 - user < 40 && me.HandleCount - hnd < 200, $"GDI {gdi}->{g2}, USER {user}->{u2}, tutamaç {hnd}->{me.HandleCount}");

            // Boşta tüketim
            W($"Bilgi  yoğun kullanım sonrası bellek: özel {me.PrivateMemorySize64 >> 20} MB, çalışma kümesi {me.WorkingSet64 >> 20} MB, yönetilen {GC.GetTotalMemory(false) >> 20} MB"); a.Settle(TimeSpan.FromSeconds(2));
            await Task.Delay(7000); me.Refresh(); var c0 = me.TotalProcessorTime; sw.Restart(); int moves = 0; var at = System.Windows.Forms.Cursor.Position; for (int i = 0; i < 40; i++) { await Task.Delay(500); var q = System.Windows.Forms.Cursor.Position; if (q != at) { moves++; at = q; } } me.Refresh();
            double cpu = (me.TotalProcessorTime - c0).TotalMilliseconds / sw.ElapsedMilliseconds * 100;
            T("Boşta işlemci (tek çekirdek)", cpu < 3 || moves > 2 && cpu < 15, $"%{cpu:0.00}{(moves > 2 ? ", fare kullanıldığı için boşta sayılmaz" : "")}"); T("Bellek", me.PrivateMemorySize64 < 260L << 20, $"özel {me.PrivateMemorySize64 >> 20} MB, çalışma kümesi {me.WorkingSet64 >> 20} MB");

            sw.Restart(); s.Dock.Enabled = false; SettingsStore.Commit();
            T("Windows çubuğu geri geliyor", await Until(() => Bars().Count(Native.IsWindowVisible) >= barsBefore, 4000), $"{sw.ElapsedMilliseconds} ms"); await Task.Delay(1500);
            T("Çalışma alanı eski haline dönüyor", R(Work()) == R(before), R(Work()));
        }
        catch (Exception e) { bad++; W("KALDI  beklenmeyen hata: " + e); }
        TaskbarController.Restore();
        W(File.Exists(Log.Path_) ? "--- kiyi.log\n" + File.ReadAllText(Log.Path_) : "kiyi.log yok (hata kaydedilmedi)");
        W($"BİTTİ  kalan={bad}"); a.Quit();
    }

    /// <summary>Duvar kağıdı kaynakları ve masaüstüne uygulama; sonunda eski resim ve yerleşim geri konur.</summary>
    static async Task Extras(App a, Action<string, bool, string> T, Action<string> W, Func<Func<bool>, int, Task<bool>> until, string dir)
    {
        var s = SettingsStore.Current;
        s.Dock.TrayIcons = true; SettingsStore.Commit(); await until(() => a.Tray.Icons.Any(), 6000); await Task.Delay(1500); T("Tepsi simgeleri alınıyor", a.Tray.Active && a.Tray.Icons.Any(), $"{a.Tray.Icons.Count()} simge, resmi olan {a.Tray.Icons.Count(i => i.Icon != null)}");
        s.Dock.TrayIcons = false; SettingsStore.Commit(); T("Tepsi Gezgin'e geri veriliyor", !a.Tray.Active, "");
        s.Look.Glass = true; SettingsStore.Commit(); await Task.Delay(700); using (var g = new Glass()) T("Bulanık cam destekleniyor", g.Works, "");
        foreach (var w in s.Widgets.Items) w.On = true; SettingsStore.Commit(); await Task.Delay(1200);
        T("Masaüstü araçları", a.Widgets.Count == 4 && a.Widgets.All(w => w.IsVisible), $"{a.Widgets.Count} araç");
        Native.Press(0x5B, 0x44); await Task.Delay(1500); Shot(Path.Combine(dir, "cam-cubuk.png")); Native.Press(0x5B, 0x44); await Task.Delay(1000); T("Araçlar pencerelerin altına dönüyor", a.Widgets.All(w => (Native.ExStyle(w.Handle) & Native.WS_EX_TOPMOST) == 0), "");
        foreach (var w in s.Widgets.Items) w.On = false; s.Look.Glass = false; SettingsStore.Commit(); await Task.Delay(500);
    }
    /// <summary>Bulanık camı görmek için yalnızca çubuğun olduğu şeridi kaydeder.</summary>
    static void Shot(string file)
    {
        var d = ((App)System.Windows.Application.Current).FirstDock; if (d == null) return; var m = Native.MonitorInfo(d.Monitor).Monitor; int h = (int)(DockWindow.Reserved * Native.Scale(d.Monitor)) + 4;
        using var b = new System.Drawing.Bitmap(m.W, h); using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(m.L, m.B - h, 0, 0, b.Size); b.Save(file, System.Drawing.Imaging.ImageFormat.Png);
    }

    /// <summary>Bir ekranda tam ekran pencere varken çubuk kaybolmalı; odak öteki ekrana geçse de geri gelmemeli.</summary>
    static async Task FullscreenTest(App a, Action<string, bool, string> T, Func<Func<bool>, int, Task<bool>> until)
    {
        var dock = a.FirstDock!; var m = Native.MonitorInfo(dock.Monitor).Monitor; double k = Native.Scale(dock.Monitor);
        Window Make(string title, Native.RECT r)
        {
            var w = new Window { Title = title, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Background = System.Windows.Media.Brushes.Black, WindowStartupLocation = WindowStartupLocation.Manual, Left = r.L / k, Top = r.T / k, Width = r.W / k, Height = r.H / k };
            w.Show(); Native.SetWindowPos(new System.Windows.Interop.WindowInteropHelper(w).Handle, default, r.L, r.T, r.W, r.H, 0x14); w.Activate(); return w;
        }
        var film = Make("Kıyı tam ekran denemesi", m);
        try
        {
            T("Tam ekranda çubuk gizleniyor", await until(() => !dock.IsVisible, 3000), "");
            var other = System.Windows.Forms.Screen.AllScreens.FirstOrDefault(x => !x.Bounds.Contains(m.L + 5, m.T + 5));
            if (other != null)
            {
                var b = other.Bounds; var work = Make("Kıyı ikinci pencere", new Native.RECT { L = b.X + 100, T = b.Y + 100, R = b.X + 500, B = b.Y + 400 });
                await Task.Delay(1500); T("Odak öteki ekrana geçince de gizli kalıyor", !dock.IsVisible, $"odak ikinci pencerede={work.IsActive}"); work.Close();
            }
        }
        finally { film.Close(); }
        T("Tam ekran bitince çubuk geri geliyor", await until(() => dock.IsVisible, 3000), "");
    }

    static async Task Walls(App a, Action<string, bool, string> T, Action<string> W)
    {
        var ws = a.Wallpapers; var counts = new List<string>(); int empty = 0; var pick = new Dictionary<string, Wallpaper>();
        foreach (var c in WallpaperFeeds.All.Where(c => WallpaperFeeds.IsWeb(c.Id) || c.Id == WallpaperFeeds.Daily))
        {
            try { var (l, _) = await ws.List(c.Id, WallpaperSort.EnSevilen, 1); counts.Add($"{c.Id}={l.Count}"); if (l.Count == 0) empty++; else pick[c.Id] = l[0]; }
            catch (Exception e) { counts.Add($"{c.Id}: {e.GetType().Name} {e.Message}"); empty++; }
        }
        T("Duvar kağıdı kategorileri", empty == 0, string.Join(" ", counts));
        if (pick.Count == 0) return; int seen = 0; foreach (var w in pick.Values) if (await WallpaperService.Preview(w) != null) seen++; T("Duvar kağıdı önizlemeleri", seen == pick.Count, $"{seen}/{pick.Count}");
        if (Desktop.Dynamic) { W("Bilgi  Windows slayt gösterisi/Spotlight açık, masaüstüne uygulama denenmedi"); return; }
        var screens = Desktop.Screens(); var before = screens.Select(x => (x.Id, Desktop.Get(x.Id))).ToList(); int pos = Desktop.Position();
        if (before.Any(b => !File.Exists(b.Item2))) { W("Bilgi  masaüstünde düz renk var, uygulama denenmedi"); return; }
        try
        {
            foreach (var id in new[] { "sehir", WallpaperFeeds.Daily }) if (pick.TryGetValue(id, out var w))
            { var e = await ws.Apply(w); T("Masaüstüne uygulama: " + id, e == null && screens.All(x => Path.GetFileNameWithoutExtension(Desktop.Get(x.Id)) == w.Id), e ?? $"{screens.Count} ekran"); }
            var o = SettingsStore.Current.Wallpaper; o.PerScreen = true; var n = await ws.Next(); var now = screens.Select(x => Desktop.Get(x.Id)).ToList(); T("Her ekrana farklı resim", n == null && now.Distinct().Count() == screens.Count, n ?? ""); o.PerScreen = false;
            var back = await ws.RestoreOriginal(); T("Eski duvar kağıdına dönüş", back == null && screens.All(x => Path.GetFileName(Desktop.Get(x.Id)).StartsWith("onceki-", StringComparison.Ordinal)), back ?? "");
        }
        finally { Desktop.Set(before, pos); T("Masaüstü ilk haline getirildi", before.All(b => Desktop.Get(b.Id) == b.Item2), ""); }
    }

    /// <summary>--tani KLASÖR --dayan DAKİKA: rastgele ayar ve işlemlerle uzun süre zorlar.</summary>
    public static async void Soak(App a, string dir, double minutes)
    {
        Directory.CreateDirectory(dir); var file = Path.Combine(dir, "dayan.txt"); File.WriteAllText(file, ""); var rnd = new Random(7); var me = Process.GetCurrentProcess(); var end = DateTime.UtcNow.AddMinutes(minutes); var next = DateTime.UtcNow; int n = 0;
        T Pick<T>() where T : struct, Enum { var v = Enum.GetValues<T>(); return v[rnd.Next(v.Length)]; }
        double In(double lo, double hi) => lo + rnd.NextDouble() * (hi - lo);
        while (DateTime.UtcNow < end)
        {
            var s = SettingsStore.Current; n++;
            try
            {
                switch (rnd.Next(12))
                {
                    case 0: s.Dock.Edge = Pick<DockEdge>(); s.Dock.Shape = Pick<DockShape>(); s.Dock.Align = Pick<DockAlign>(); s.Dock.ShowLabels = rnd.Next(2) == 0; SettingsStore.Commit(); break;
                    case 1: s.Dock.IconSize = In(10, 80); s.Dock.Padding = In(0, 30); s.Dock.Gap = In(0, 50); s.Look.Scale = In(.5, 2); SettingsStore.Commit(); break;
                    case 2: s.Island.Style = Pick<IslandStyle>(); s.Island.Idle = Pick<IdleContent>(); s.Island.Width = In(50, 500); s.Island.Height = In(10, 80); s.Island.Offset = In(-120, 120); SettingsStore.Commit(); break;
                    case 3: var t = Theme.Presets[rnd.Next(Theme.Presets.Length)]; s.Look.Background = t.Background; s.Look.Text = t.Text; s.Look.Accent = t.Accent; s.Look.Opacity = In(0, 1.2); SettingsStore.Commit(); break;
                    case 4: s.Dock.Enabled = !s.Dock.Enabled; SettingsStore.Commit(); break;
                    case 5: a.Notices.Add(new[] { new Notice(n, "deneme" + rnd.Next(5), "Deneme", "Başlık " + n, new string('x', rnd.Next(400)), DateTime.Now, null) }, true); break;
                    case 6: a.Data.AddClip(new string('a', rnd.Next(1, 5000)) + n); break;
                    case 7: if (a.Timer.Active) a.Timer.Cancel(); else a.Timer.Start(TimeSpan.FromSeconds(In(1, 8)), "Deneme"); break;
                    case 8: a.StartPanel.Toggle(rnd.Next(2) == 0 ? a.FirstDock : null); break;
                    case 9: a.Island.Toggle(); break;
                    case 10: if (a.SettingsUi != null && rnd.Next(3) == 0) a.SettingsUi.Close(); else a.ShowSettings(new[] { "gorunum", "centik", "cubuk", "baslat", "bildirim", "kisayol", "genel", "duvar", "icerik" }[rnd.Next(IslandPages.All.Length)]); break;
                    default: a.Island.Summon(IslandPages.All[rnd.Next(9)]); break;
                }
            }
            catch (Exception e) { Log.Write("dayanıklılık", e); }
            await Task.Delay(rnd.Next(30, 260));
            if (DateTime.UtcNow < next) continue; next = DateTime.UtcNow.AddSeconds(20); GC.Collect(); me.Refresh();
            File.AppendAllText(file, $"{DateTime.Now:HH:mm:ss} işlem={n} yönetilen={GC.GetTotalMemory(true) >> 10}KB çalışma={me.WorkingSet64 >> 20}MB GDI={GetGuiResources(me.Handle, 0)} USER={GetGuiResources(me.Handle, 1)} tutamaç={me.HandleCount} pencere={a.Windows.Count}\n");
        }
        File.AppendAllText(file, "BİTTİ\n"); a.Quit();
    }

    static void WriteSilence(string path, int seconds)
    {
        int n = 8000 * 2 * seconds; using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8); w.Write(36 + n); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(8000); w.Write(16000); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(n); w.Write(new byte[n]);
    }

    static string? SendToast()
    {
        try
        {
            var x = new Windows.Data.Xml.Dom.XmlDocument(); x.LoadXml("<toast><visual><binding template='ToastGeneric'><text>Kıyı tanılama</text><text>Deneme bildirimi, birazdan kaybolur.</text></binding></visual><audio silent='true'/></toast>");
            // Kayıtlı bir kimlik gerekir; PowerShell'inki her Windows'ta vardır.
            var n = new Windows.UI.Notifications.ToastNotification(x) { ExpirationTime = DateTimeOffset.Now.AddMinutes(1), Tag = "kiyi" };
            Windows.UI.Notifications.ToastNotificationManager.CreateToastNotifier(@"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\WindowsPowerShell\v1.0\powershell.exe").Show(n); return null;
        }
        catch (Exception e) { return e.Message; }
    }
}
