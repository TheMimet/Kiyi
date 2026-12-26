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

            // Gerçek bir Windows bildirimi gönder, veritabanından geri oku.
            var seen = false; void On(Notice n) { if (n.Title == "Kıyı tanılama") seen = true; }
            a.Notices.Arrived += On; sw.Restart(); var err = SendToast();
            T("Bildirim çentiğe ulaşıyor", err == null && await Until(() => seen, 8000), err ?? $"{sw.ElapsedMilliseconds} ms"); a.Notices.Arrived -= On;

            // Baloncuk taşıma
            var toast = IntPtr.Zero; for (var h = Native.FindWindowEx(default, default, "Windows.UI.Core.CoreWindow", null); h != default; h = Native.FindWindowEx(default, h, "Windows.UI.Core.CoreWindow", null)) { if (ToastMover.IsToast(h)) toast = h; }
            W($"Bilgi  baloncuk penceresi: {(toast != default ? "bulundu" : "bulunamadı")}");
            s.Notifications.WindowsBanner = BannerMode.Tasi; s.Notifications.BannerCorner = Corner.SolUst; SettingsStore.Commit(); SendToast();
            Native.RECT tr = default; bool moved = await Until(() => { for (var h = Native.FindWindowEx(default, default, "Windows.UI.Core.CoreWindow", null); h != default; h = Native.FindWindowEx(default, h, "Windows.UI.Core.CoreWindow", null)) if (ToastMover.IsToast(h) && Native.GetWindowRect(h, out tr) && tr.W > 0) return Math.Abs(tr.L - Work().L) < 3 && Math.Abs(tr.T - Work().T) < 3; return false; }, 5000);
            T("Baloncuk sol üste taşınıyor", moved, R(tr)); s.Notifications.WindowsBanner = BannerMode.Windows; SettingsStore.Commit();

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
            await Task.Delay(7000); me.Refresh(); var c0 = me.TotalProcessorTime; sw.Restart(); await Task.Delay(20000); me.Refresh();
            double cpu = (me.TotalProcessorTime - c0).TotalMilliseconds / sw.ElapsedMilliseconds * 100;
            T("Boşta işlemci (tek çekirdek)", cpu < 3, $"%{cpu:0.00}"); T("Bellek", me.PrivateMemorySize64 < 260L << 20, $"özel {me.PrivateMemorySize64 >> 20} MB, çalışma kümesi {me.WorkingSet64 >> 20} MB");

            sw.Restart(); s.Dock.Enabled = false; SettingsStore.Commit();
            T("Windows çubuğu geri geliyor", await Until(() => Bars().Count(Native.IsWindowVisible) >= barsBefore, 4000), $"{sw.ElapsedMilliseconds} ms"); await Task.Delay(1500);
            T("Çalışma alanı eski haline dönüyor", R(Work()) == R(before), R(Work()));
        }
        catch (Exception e) { bad++; W("KALDI  beklenmeyen hata: " + e); }
        TaskbarController.Restore();
        W(File.Exists(Log.Path_) ? "--- kiyi.log\n" + File.ReadAllText(Log.Path_) : "kiyi.log yok (hata kaydedilmedi)");
        W($"BİTTİ  kalan={bad}"); a.Quit();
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
