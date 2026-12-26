using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Kiyi;

int bad = 0, ok = 0;
void Eq<T>(T got, T want, string name) { if (EqualityComparer<T>.Default.Equals(got, want)) ok++; else { bad++; Console.WriteLine($"HATA {name}: beklenen <{want}>, gelen <{got}>"); } }
byte[] X(string s) => Encoding.UTF8.GetBytes(s);

// Bildirim içeriği
var t = Logic.ParseToast(X("<toast launch='a'><visual><binding template='ToastGeneric'><text>Başlık</text><text>Gövde &amp; ek</text><text>{veri}</text></binding></visual></toast>"));
Eq(t?.Title, "Başlık", "toast başlık"); Eq(t?.Body, "Gövde & ek", "toast gövde"); Eq(t?.Url, null, "toast adres yok");
Eq(Logic.ParseToast(X("<toast activationType='protocol' launch='https://a.b/c'><visual><binding><text>x</text></binding></visual></toast>"))?.Url, "https://a.b/c", "https adres");
Eq(Logic.ParseToast(X("<toast activationType='protocol' launch='file:///c:/x.exe'><visual><binding><text>x</text></binding></visual></toast>"))?.Url, null, "dosya adresi açılmaz");
Eq(Logic.ParseToast(X("<toast activationType='protocol' launch='ms-foo:run'><visual><binding><text>x</text></binding></visual></toast>"))?.Url, null, "özel protokol açılmaz");
Eq(Logic.ParseToast(X("<toast><visual/></toast>")) == null, true, "boş toast"); Eq(Logic.ParseToast(X("bozuk")) == null, true, "bozuk xml"); Eq(Logic.ParseToast(Array.Empty<byte>()) == null, true, "boş veri");
Eq(Logic.ParseToast(X("<!DOCTYPE t [<!ENTITY a 'b'>]><toast><visual><binding><text>&a;</text></binding></visual></toast>")) == null, true, "DTD reddedilir");
Eq(Logic.ParseToast(new byte[] { 0xEF, 0xBB, 0xBF }.Concat(X("<toast><visual><binding><text>y</text></binding></visual></toast>")).ToArray())?.Title, "y", "BOM");

// Gruplama
Eq(Logic.GroupKey("Chrome", @"C:\c.exe"), Logic.GroupKey("Chrome.Profile1", @"c:\C.exe"), "aynı exe tek düğme");
Eq(Logic.GroupKey("Chrome._crx_abc", @"C:\c.exe") == Logic.GroupKey("Chrome", @"C:\c.exe"), false, "web uygulaması ayrı");
Eq(Logic.SameApp(new() { AppId = "com.squirrel.Discord.Discord", Path = @"C:\Update.exe" }, "com.squirrel.Discord.Discord", @"C:\app\Discord.exe"), true, "Discord kimlikle eşleşir");
Eq(Logic.SameApp(new() { AppId = "A!App" }, "a!app", @"C:\x.exe"), true, "mağaza uygulaması"); Eq(Logic.SameApp(new() { Path = @"C:\x.exe" }, null, @"C:\y.exe"), false, "farklı uygulama");

// Arama
Eq(Logic.Score("gorev", "Görev Yöneticisi") > 0, true, "aksansız arama"); Eq(Logic.Score("IŞIK", "ışık") > 0, true, "Türkçe büyük harf"); Eq(Logic.Score("istanbul", "İstanbul"), 1000, "noktalı İ");
Eq(Logic.Score("vsc", "Visual Studio Code") > 0, true, "baş harfler"); Eq(Logic.Score("word", "Word") > Logic.Score("word", "WordPad"), true, "tam ad önce"); Eq(Logic.Score("zzz", "Word"), 0, "eşleşme yok");

// Hesap
Eq(Logic.Calculate("12*(3+4,5)"), "90", "hesap"); Eq(Logic.Calculate("2^3^2"), "512", "üs"); Eq(Logic.Calculate("-2^2"), "-4", "eksi üs"); Eq(Logic.Calculate("10/4"), "2,5", "ondalık"); Eq(Logic.Calculate("1000*1000"), "1.000.000", "binlik");
foreach (var s in new[] { "1/0", "chrome", "5", "2+", "(1+2", "1..2+1", "", new string('(', 199) + "1" }) Eq(Logic.Calculate(s), null, "hesap değil: " + s[..Math.Min(8, s.Length)]);

// Zaman, kısayol, büyütme
Eq(Logic.GridStart(new(2026, 12, 26)), new DateTime(2026, 11, 30), "takvim ızgarası"); Eq(Logic.GridStart(new(2026, 6, 5)), new DateTime(2026, 6, 1), "ayın ilki pazartesi"); Eq(Logic.GridStart(new(2026, 11, 5)), new DateTime(2026, 10, 26), "ayın ilki pazar");
Eq(Logic.Span(TimeSpan.FromSeconds(3725)), "1:02:05", "süre"); Eq(Logic.Span(TimeSpan.FromSeconds(65)), "1:05", "kısa süre");
var n = new DateTime(2026, 12, 26, 12, 0, 0); Eq(Logic.Ago(n.AddSeconds(-5), n), "şimdi", "şimdi"); Eq(Logic.Ago(n.AddMinutes(-5), n), "5 dk", "dakika"); Eq(Logic.Ago(n.AddDays(-1), n), "dün", "dün");
Eq(Logic.ParseHotkey("Ctrl+Shift+Space"), (Logic.Mods.Ctrl | Logic.Mods.Shift, "Space"), "kısayol"); Eq(Logic.ParseHotkey("A") == null, true, "değiştiricisiz kısayol olmaz"); Eq(Logic.ParseHotkey("Ctrl+A+B") == null, true, "iki tuş olmaz"); Eq(Logic.ParseHotkey("") == null, true, "boş kısayol");
Eq(Logic.Magnify(0, 80, 1.5), 1.5, "tam üstünde"); Eq(Logic.Magnify(80, 80, 1.5), 1.0, "uzakta");

// Ayarlar
var set = SettingsStore.Parse("""{"Look":{"Opacity":9,"Background":"kırmızı","Accent":"#12ab34"},"Island":{"Pages":["pano","yok","pano"],"Width":-5},"Dock":{"Pins":[null,{"Name":"boş"},{"Path":"a.exe"}],"Edge":"Sol"},"Bilinmeyen":1}""");
Eq(set.Look.Opacity, 1.0, "opaklık sınırı"); Eq(set.Look.Background, "#101216", "bozuk renk"); Eq(set.Look.Accent, "#12ab34", "geçerli renk"); Eq(string.Join(",", set.Island.Pages), "pano", "sayfalar"); Eq(set.Island.Width, 90.0, "genişlik"); Eq(set.Dock.Pins.Count, 1, "sabitler"); Eq(set.Dock.Edge, DockEdge.Sol, "kenar");
Eq(SettingsStore.Parse("""{"Look":null,"Notifications":{"MutedApps":null}}""").Notifications.MutedApps.Count, 0, "null bölümler");
SettingsStore.Folder = Path.Combine(Path.GetTempPath(), "kiyi-test-" + Guid.NewGuid().ToString("N"));
SettingsStore.Load(); SettingsStore.Current.Dock.IconSize = 44; SettingsStore.Commit(); SettingsStore.Load(); Eq(SettingsStore.Current.Dock.IconSize, 44.0, "kaydet/yükle");
Eq(new Settings().Dock.Enabled, false, "çubuk varsayılan kapalı");
var f = Path.Combine(SettingsStore.Folder, "ayarlar.json"); File.WriteAllText(f, "{bozuk"); SettingsStore.Load(); Eq(SettingsStore.Current.Dock.IconSize, 30.0, "bozuk dosya varsayılana döner"); Eq(File.Exists(f + ".bozuk"), true, "bozuk dosya saklanır");
Directory.Delete(SettingsStore.Folder, true);

// Bildirim veritabanı: Windows'taki şemanın aynısı, WAL kipinde, yazan bağlantı açıkken okunur
System.Runtime.InteropServices.NativeLibrary.SetDllImportResolver(typeof(NoticeDb).Assembly, (name, _, _) => name == "winsqlite3" && !OperatingSystem.IsWindows() ? System.Runtime.InteropServices.NativeLibrary.Load("libsqlite3.so.0") : IntPtr.Zero);
var dbf = Path.Combine(Path.GetTempPath(), "kiyi-" + Guid.NewGuid().ToString("N") + ".db");
using (var w = new Writer(dbf))
{
    w.Exec("PRAGMA journal_mode=WAL; CREATE TABLE NotificationHandler(RecordId INTEGER PRIMARY KEY, PrimaryId TEXT, HandlerType TEXT); CREATE TABLE HandlerAssets(HandlerId INTEGER, AssetKey TEXT, AssetValue TEXT); CREATE TABLE Notification([Order] INTEGER PRIMARY KEY, Id INTEGER, HandlerId INTEGER, Type TEXT, Payload BLOB, ArrivalTime INT64);");
    w.Exec("INSERT INTO NotificationHandler VALUES(7,'App!Id','app:immersive'); INSERT INTO HandlerAssets VALUES(7,'DisplayName','Örnek Uygulama');");
    long ft = new DateTime(2026, 12, 26, 9, 30, 0, DateTimeKind.Utc).ToFileTimeUtc();
    w.Exec($"INSERT INTO Notification VALUES(1,100,7,'toast',CAST('<toast><visual><binding><text>Bir</text></binding></visual></toast>' AS BLOB),{ft}); INSERT INTO Notification VALUES(2,101,7,'tile',CAST('<tile/>' AS BLOB),{ft});");
    using (var r = new NoticeDb(dbf))
    {
        var rows = r.Read(0, 10); Eq(rows.Count, 1, "yalnız toast okunur"); Eq(rows[0].AppId, "App!Id", "uygulama kimliği"); Eq(rows[0].Name, "Örnek Uygulama", "uygulama adı"); Eq(rows[0].Time.ToUniversalTime().Hour, 9, "geliş saati"); Eq(Logic.ParseToast(rows[0].Payload)?.Title, "Bir", "içerik");
        long v = r.DataVersion(); Eq(r.DataVersion(), v, "değişiklik yokken sürüm aynı");
        w.Exec($"INSERT INTO Notification VALUES(3,102,7,'toast',CAST('<toast/>' AS BLOB),{ft})");
        Eq(r.DataVersion() != v, true, "yeni bildirim fark edilir"); Eq(r.Read(100, 10).Single().Id, 102L, "yalnız yeniler gelir");
    }
}
foreach (var x in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(dbf) + "*")) File.Delete(x);
Console.WriteLine($"{ok} geçti, {bad} kaldı"); return bad == 0 ? 0 : 1;

unsafe sealed class Writer : IDisposable
{
    [System.Runtime.InteropServices.DllImport("winsqlite3")] static extern int sqlite3_open(string f, out IntPtr db);
    [System.Runtime.InteropServices.DllImport("winsqlite3")] static extern int sqlite3_exec(IntPtr db, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPUTF8Str)] string sql, IntPtr a, IntPtr b, IntPtr c);
    [System.Runtime.InteropServices.DllImport("winsqlite3")] static extern int sqlite3_close(IntPtr db);
    readonly IntPtr _db;
    public Writer(string f) { if (sqlite3_open(f, out _db) != 0) throw new Exception("açılamadı"); }
    public void Exec(string s) { int rc = sqlite3_exec(_db, s, default, default, default); if (rc != 0) throw new Exception("SQL hata " + rc); }
    public void Dispose() => sqlite3_close(_db);
}
