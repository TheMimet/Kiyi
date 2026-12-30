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

// Duvar kağıdı kaynakları
{
    var js = """{"data":[{"id":"abc123","url":"https://wallhaven.cc/w/abc123","purity":"sfw","resolution":"3840x2160","path":"https://w.wallhaven.cc/full/ab/wallhaven-abc123.jpg","thumbs":{"large":"https://th.wallhaven.cc/lg/ab/abc123.jpg","small":"https://th.wallhaven.cc/small/ab/abc123.jpg"}},{"id":"x1","purity":"sketchy","path":"https://w.wallhaven.cc/a.jpg","thumbs":{"small":"https://th.wallhaven.cc/a.jpg"}},{"id":"../../kotu","purity":"sfw","path":"https://w.wallhaven.cc/a.jpg","thumbs":{"small":"https://th.wallhaven.cc/a.jpg"}},{"id":"y2","purity":"sfw","path":"https://kotu.example/a.jpg","thumbs":{"small":"https://th.wallhaven.cc/a.jpg"}}],"meta":{"current_page":1,"last_page":12}}""";
    var (items, last) = WallpaperFeeds.ParseSearch(js); Eq(items.Count, 1, "uygunsuz, bozuk kimlikli ve yabancı adresli sonuç elenir"); Eq(items[0].Id, "wh-abc123", "duvar kağıdı kimliği"); Eq(last, 12, "sayfa sayısı");
    var day = WallpaperFeeds.ParseDaily("""{"images":[{"startdate":"20261226","urlbase":"/th?id=OHR.Ornek_TR-TR123","copyright":"Örnek","copyrightlink":"javascript:void(0)"},{"startdate":"20261225","urlbase":"@kotu.example/x"}]}""");
    Eq(day.Count, 1, "günün fotoğrafı"); Eq(day[0].Full, "https://www.bing.com/th?id=OHR.Ornek_TR-TR123_UHD.jpg", "tam boy adres"); Eq(day[0].Page, "", "web dışı bağlantı atılır");
    var url = WallpaperFeeds.SearchUrl(WallpaperFeeds.Find("oyun")!, WallpaperSort.BuAy, 2, 1920, 1080, "s"); Eq(url.Contains("purity=100") && url.Contains("q=%22video%20game%20landscape%22%20-women%20") && url.Contains("sorting=toplist&topRange=1M") && url.EndsWith("page=2"), true, "sorgu adresi");
    var rn = new Random(5); int lead = Enumerable.Range(0, 2000).Count(_ => WallpaperFeeds.Order(new[] { "doga", "dag", "sehir" }, "sehir", rn)[0] == "sehir"); Eq(lead is > 1400 and < 1600, true, "ağırlıklı kategori dörtte üç");
    Eq(WallpaperFeeds.Order(new[] { "yok" }, "sehir", rn).Single(), "sehir", "tek kategori ağırlıklı"); Eq(string.Join(",", WallpaperFeeds.Order(new[] { "doga" }, "", rn)), "doga", "ağırlık yoksa listedekiler");
    Eq(WallpaperFeeds.SearchUrl(WallpaperFeeds.Find("sehir")!, WallpaperSort.EnYeni, 1, 1920, 1080, "s").Contains("sorting=date_added"), true, "en yeniler sırası");
    var hr = TimeSpan.FromHours(1); Eq(Logic.Crashed(unchecked((int)0xE0434352), hr) && Logic.Crashed(unchecked((int)0xC0000005), hr), true, "çöküş tanınır");
    Eq(Logic.Crashed(1, hr) || Logic.Crashed(-1, hr) || Logic.Crashed(0, hr) || Logic.Crashed(unchecked((int)0xC0000005), TimeSpan.FromSeconds(20)), false, "kapatma ve açılış çöküşü yeniden açmaz");
    Eq(WallpaperFeeds.All.Select(c => c.Id).Distinct().Count(), WallpaperFeeds.All.Length, "kategori kimlikleri tekil");
    Eq(WallpaperFeeds.ImageExt(new byte[] { 0xFF, 0xD8, 0xFF, 0 }), ".jpg", "jpg tanınır"); Eq(WallpaperFeeds.ImageExt("<!DOCTYPE html>"u8), null, "web sayfası resim sayılmaz");
    var t0 = new DateTime(2026, 12, 27, 23, 50, 0); Eq(WallpaperFeeds.Due(t0, t0.AddMinutes(15), 1440), true, "günlük: gün değişince"); Eq(WallpaperFeeds.Due(t0, t0.AddMinutes(5), 1440), false, "günlük: aynı gün"); Eq(WallpaperFeeds.Due(t0, t0.AddMinutes(29), 30), false, "30 dk dolmadı"); Eq(WallpaperFeeds.Due(t0, t0.AddMinutes(30), 30), true, "30 dk doldu"); Eq(WallpaperFeeds.Due(t0, t0.AddDays(-2), 30), true, "saat geri alınırsa takılmaz");
    var pool = Enumerable.Range(1, 3).Select(i => new Wallpaper { Id = "w" + i }).ToList(); Eq(WallpaperFeeds.Pick(pool, new[] { "w1", "w3" }, new Random(1))!.Id, "w2", "kullanılmayanı seçer"); Eq(WallpaperFeeds.Pick(pool, new[] { "w2", "w1", "w3" }, new Random(1))!.Id, "w2", "hepsi kullanıldıysa en eskisi"); Eq(WallpaperFeeds.Pick(new List<Wallpaper>(), Array.Empty<string>(), new Random(1)), null, "boş liste");
    var bozuk = SettingsStore.Parse("""{"Wallpaper":{"Minutes":0,"Categories":["doga","yok","doga"],"Folder":null}}""").Wallpaper; Eq(bozuk.Minutes, 5, "süre alt sınırı"); Eq(bozuk.Categories.Count, 1, "bilinmeyen kategori atılır"); Eq(bozuk.Folder, "", "boş klasör");
}

// Hava durumu, şarkı sözü, renk çıkarma
{
    Eq(WeatherFeeds.ParseCities("""{"generationtime_ms":0.5}""").Count, 0, "şehir yoksa boş"); var c = WeatherFeeds.ParseCities("""{"results":[{"name":"Kadıköy","latitude":40.99,"longitude":29.03,"country":"Türkiye","admin1":"İstanbul"}]}"""); Eq(c[0].Region, "İstanbul, Türkiye", "şehir bölgesi");
    var w = WeatherFeeds.Parse("""{"current":{"time":"2026-12-27T09:15","temperature_2m":-0.3,"apparent_temperature":-4.1,"weather_code":71,"is_day":1,"wind_speed_10m":12.2,"relative_humidity_2m":80},"hourly":{"time":["2026-12-27T09:00","2026-12-27T10:00","2026-12-27T11:00"],"temperature_2m":[0,1,2],"weather_code":[71,3,0],"is_day":[1,1,1]},"daily":{"time":["2026-12-27","2026-12-28"],"weather_code":[71,0],"temperature_2m_max":[2,5],"temperature_2m_min":[-3,-1],"precipitation_probability_max":[90,null]}}""");
    Eq(w.Hours.Count, 2, "geçmiş saat atlanır"); Eq(WeatherFeeds.Deg(w.Temp), "0°", "eksi sıfır yazılmaz"); Eq(w.Days[1].Rain, 0, "boş yağış olasılığı"); Eq(WeatherFeeds.Describe(w.Code, true).Text, "Karlı", "hava kodu"); Eq(WeatherFeeds.Url(41.0123456, 29).Contains("latitude=41.0123&longitude=29&"), true, "koordinat noktalı yazılır");
    var l = LyricsFeeds.ParseLrc("[ar:X]\n[00:12.50]Bir\n[00:15.00][01:15.00]Nakarat\n[00:20.00]\n"); Eq(l.Count, 4, "söz satırları"); Eq(l[0].At.TotalSeconds, 12.5, "söz zamanı"); Eq(LyricsFeeds.IndexAt(l, TimeSpan.FromSeconds(1)), -1, "söz başlamadı"); Eq(l[LyricsFeeds.IndexAt(l, TimeSpan.FromSeconds(80))].Text, "Nakarat", "tekrarlanan söz");
    Eq(LyricsFeeds.Clean("Sanatçı - Şarkı (Official Video)", "SanatçıVEVO"), ("Şarkı", "Sanatçı"), "video başlığı ayıklanır"); Eq(LyricsFeeds.Clean("Gel - Git", "Başkası"), ("Gel - Git", "Başkası"), "şarkı adındaki çizgi korunur"); Eq(LyricsFeeds.Clean("Şarkı", "Biri - Topic").Artist, "Biri", "Topic eki");
    var js = """[{"duration":300,"syncedLyrics":"[00:01.00]uzun"},{"duration":201,"syncedLyrics":"[00:01.00]doğru"},{"duration":200,"syncedLyrics":null}]"""; Eq(LyricsFeeds.ParseSearch(js, TimeSpan.FromSeconds(200))[0].Text, "doğru", "süresi yakın söz"); Eq(LyricsFeeds.ParseSearch(js, TimeSpan.FromSeconds(100)).Count, 0, "süre tutmuyorsa söz yok");
    var mavi = new byte[4000]; for (int i = 0; i < 4000; i += 4) { mavi[i] = 200; mavi[i + 1] = 90; mavi[i + 2] = 20; mavi[i + 3] = 255; } var p = Palette.From(mavi); int R(string h, int i) => Convert.ToInt32(h.Substring(i, 2), 16); Eq(R(p.Accent, 5) > R(p.Accent, 1), true, "mavi resimden mavi vurgu"); Eq(R(p.Background, 1) + R(p.Background, 3) + R(p.Background, 5) < 120, true, "arka plan koyu kalır"); Eq(Palette.From(new byte[400]).Accent, "#C9CDD3", "renksiz resim");
    Eq(SettingsStore.Parse("""{"Weather":{"City":"X","Lat":999}}""").Weather.City, "", "bozuk koordinat");
}

// Tam ekran: iki ekran, video birinde, odak ötekinde
{
    IntPtr a = 1, b = 2;
    string Full(params Logic.Cover[] w) => string.Join(",", Logic.FullscreenMonitors(w).OrderBy(x => x));
    Eq(Full(new(b, false, false, true), new(a, true, false, false)), "1", "odak öteki ekrandayken video tam ekran kalır");
    Eq(Full(new(a, false, false, true), new(a, true, false, false)), "", "videonun üstünde başka pencere açılınca çubuk gelir");
    Eq(Full(new(a, false, true, false), new(a, true, false, true)), "1", "hep üstte duran küçük pencere sayılmaz");
    Eq(Full(new(a, true, true, true), new(b, true, false, false)), "1,2", "iki ekran da tam ekran olabilir");
    var m = (0, 0, 1920, 1080); var work = (0, 0, 1920, 1010);
    Eq(Logic.Fills(m, m, work, false), true, "kenarlıksız tam ekran");
    Eq(Logic.Fills(m, m, work, true), true, "çerçevesi duran tam ekran");
    Eq(Logic.Fills((-8, -8, 1928, 1018), m, work, true), false, "büyütülmüş pencere tam ekran değil");
    Eq(Logic.Fills((-8, -8, 1928, 1088), m, m, true), false, "yer ayrılmamışken büyütülmüş pencere tam ekran değil");
}

// Birim, para, sayaç, kısa bağlantı, güneş
{
    string? C(string q) => Finder.Convert(q)?.Result;
    Eq(C("5 km"), "3,1069 mil", "km varsayılanı"); Eq(C("5km kaç m"), "5.000 m", "istenen birim"); Eq(C("1.250,5 kg"), "2.756,88 lb", "Türkçe sayı"); Eq(C("100 f"), "37,7778 °C", "sıcaklık"); Eq(C("-10 derece"), "14 °F", "eksi derece"); Eq(C("2 hafta gün"), "14 gün", "süre çevirisi");
    foreach (var s in new[] { "5 km kg", "km", "5", "5 elma", "3 m hesap", "10 dk", "7zip", "2+2" }) Eq(C(s), null, "çeviri değil: " + s);
    Eq(Finder.Currency("50 dolar"), new(50, "USD", null), "dolar"); Eq(Finder.Currency("$1.500 kaç tl"), new(1500, "USD", "TRY"), "simge başta"); Eq(Finder.Currency("2 bin euro"), new(2000, "EUR", null), "bin"); Eq(Finder.Currency("100 kanada doları"), new(100, "CAD", null), "iki sözcük"); Eq(Finder.Currency("100 TL'ye dolar"), new(100, "TRY", "USD"), "ek atılır"); Eq(Finder.Currency("dolar"), null, "sayısız");
    Eq(Finder.Timer("10 dk")?.TotalMinutes, 10.0, "sayaç"); Eq(Finder.Timer("sayaç 25")?.TotalMinutes, 25.0, "adıyla sayaç"); Eq(Finder.Timer("1,5 saat")?.TotalMinutes, 90.0, "buçuk saat"); Eq(Finder.Timer("3 gün"), null, "uzun sayaç yok"); Eq(Finder.Timer("25"), null, "yalnız sayı sayaç değil");
    Eq(Finder.Link("github.com/a"), "https://github.com/a", "şemasız adres"); foreach (var s in new[] { "file:///c:/x.exe", "javascript:alert(1)", "a@b.com", "TR12 0001", "merhaba", "C:\\x.exe" }) Eq(Finder.Link(s), null, "adres değil: " + s);
    var kur = RateFeeds.Parse("""<?xml version="1.0" encoding="UTF-8"?><Tarih_Date Tarih="04.09.2026" Date="09/04/2026"><Currency Kod="USD" CurrencyCode="USD"><Unit>1</Unit><ForexBuying>48.2326</ForexBuying></Currency><Currency CurrencyCode="JPY"><Unit>100</Unit><ForexBuying>32.5</ForexBuying></Currency><Currency CurrencyCode="XDR"><Unit>1</Unit><ForexBuying></ForexBuying></Currency></Tarih_Date>""");
    Eq(kur.Convert(50, "USD", "TRY"), 50 * 48.2326, "dolar kaç lira"); Eq(Math.Round(kur.Convert(1, "JPY", "TRY")!.Value, 4), .325, "yüzlük birim"); Eq(kur.Convert(1, "EUR", "TRY"), null, "olmayan kur"); Eq(kur.Date, new DateTime(2026, 9, 4), "kur tarihi");
    DateTime U(int m, int d, int h, int mi) => new(2026, m, d, h, mi, 0, DateTimeKind.Utc); double mins(DateTime? a, DateTime b) => Math.Abs((a!.Value - b).TotalMinutes);
    // İstanbul: 21 Haziran batış 20.39, 21 Aralık batış 17.38, doğuş 8.25 (UTC+3)
    Eq(mins(Sun.Next(41.01, 28.98, U(6, 21, 12, 0)), U(6, 21, 17, 39)) < 4, true, "yaz batışı"); Eq(mins(Sun.Next(41.01, 28.98, U(12, 21, 12, 0)), U(12, 21, 14, 38)) < 4, true, "kış batışı"); Eq(mins(Sun.Next(41.01, 28.98, U(12, 21, 0, 0)), U(12, 21, 5, 25)) < 4, true, "kış doğuşu"); Eq(Sun.Next(78, 15, U(12, 21, 12, 0)), null, "kutup gecesi");
}

// Grup, klasör ve ortamlar
{
    var s = SettingsStore.Parse("""{"Dock":{"Pins":[{"Kind":"Grup","Name":"İş","Apps":[{"Path":"a.exe"},{"Kind":"Klasor","Path":"C:\\x"}]},{"Kind":"Grup","Name":"boş","Apps":[]},{"Kind":"Klasor","Path":"C:\\İndirilenler"},{"Kind":"Klasor"}]},"Start":{"Pins":[{"Kind":"Klasor","Path":"C:\\x"}]},"Mode":"yok"}""");
    Eq(s.Dock.Pins.Count, 2, "boş grup ve yolsuz klasör atılır"); Eq(s.Dock.Pins[0].Apps!.Count, 1, "grupta yalnızca uygulama"); Eq(s.Start.Pins.Count, 0, "Başlat'ta klasör olmaz"); Eq(s.Mode, "", "olmayan ortam"); Eq(Logic.SameApp(s.Dock.Pins[1], null, @"C:\İndirilenler"), false, "klasör pencereyle eşleşmez");
    s.Look.Accent = "#112233"; s.Wallpaper.Main = "sehir"; Modes.AddReady(s, n => ("#000000", "#FFFFFF", "#ABCDEF")); s.Normalize(); Eq(string.Join(",", s.Modes.Select(m => m.Name)), "Günlük,İş,Oyun,Film", "hazır ortamlar"); Eq(Modes.Active(s)!.Name, "Günlük", "eski hal korunur");
    var film = s.Modes[3]; Eq(Modes.Switch(s, film.Id), true, "ortama geç"); Eq((s.Look.Accent, s.Wallpaper.Main, s.Dock.AutoHide, s.Notifications.Quiet), ("#ABCDEF", "sehirgece", true, true), "film uygulanır"); s.Dock.Pins.RemoveAt(0);
    Modes.Switch(s, s.Modes[0].Id); Eq((s.Look.Accent, s.Dock.Pins.Count, s.Dock.AutoHide), ("#112233", 2, false), "günlük aynen geri gelir"); Eq(film.Pins.Count, 1, "ortamda yapılan değişiklik ortama yazılır"); Eq(Modes.Switch(s, "yok"), false, "olmayan ortama geçilmez");
    var geri = SettingsStore.Parse(System.Text.Json.JsonSerializer.Serialize(s, SettingsStore.Json)); Eq(geri.Modes.Count, 4, "ortamlar kaydedilir"); Eq(geri.Mode, s.Modes[0].Id, "etkin ortam kaydedilir");
}

// Takvim (.ics)
{
    string Cal(string body) => "BEGIN:VCALENDAR\r\n" + body.Replace("\n", "\r\n") + "\r\nEND:VCALENDAR";
    string Ev(string body) => Cal("BEGIN:VEVENT\nUID:1\nSUMMARY:X\n" + body + "\nEND:VEVENT");
    DateTime D(int y, int m, int d, int h = 0, int mi = 0) => new(y, m, d, h, mi, 0);
    string Got(string ics, DateTime a, DateTime b) => string.Join(" ", Ics.Parse(ics, a, b).Select(e => e.Start.ToString("MMdd.HHmm")));
    var year = (a: D(2027, 1, 1), b: D(2028, 1, 1));
    var one = Ics.Parse(Cal("BEGIN:VEVENT\nUID:a\nSUMMARY:Diş\\, kontrol\n  uzun\nLOCATION:Ev\nDTSTART:20270105T090000\nDTEND:20270105T100000\nBEGIN:VALARM\nTRIGGER:-PT10M\nSUMMARY:alarm\nEND:VALARM\nEND:VEVENT"), year.a, year.b).Single();
    Eq(one.Title, "Diş, kontrol uzun", "katlanmış satır ve kaçışlar"); Eq(one.End, D(2027, 1, 5, 10), "bitiş"); Eq(one.Place, "Ev", "yer");
    Eq(Got(Ev("DTSTART:20270105T090000\nRRULE:FREQ=DAILY;COUNT=3"), year.a, year.b), "0105.0900 0106.0900 0107.0900", "her gün, 3 kez");
    Eq(Got(Ev("DTSTART:20270105T090000\nRRULE:FREQ=WEEKLY;BYDAY=TU,TH;UNTIL=20270115T235959"), year.a, year.b), "0105.0900 0107.0900 0112.0900 0114.0900", "salı ve perşembe");
    Eq(Got(Ev("DTSTART:20270105T090000\nRRULE:FREQ=WEEKLY;INTERVAL=2;COUNT=3"), year.a, year.b), "0105.0900 0119.0900 0202.0900", "iki haftada bir");
    Eq(Got(Ev("DTSTART:20270131T090000\nRRULE:FREQ=MONTHLY;COUNT=3"), year.a, year.b), "0131.0900 0331.0900 0531.0900", "ayın 31'i olmayan aylar atlanır");
    Eq(Got(Ev("DTSTART:20270112T090000\nRRULE:FREQ=MONTHLY;BYDAY=2TU;COUNT=2"), year.a, year.b), "0112.0900 0209.0900", "ayın ikinci salısı");
    Eq(Got(Ev("DTSTART:20270129T090000\nRRULE:FREQ=MONTHLY;BYDAY=MO,TU,WE,TH,FR;BYSETPOS=-1;COUNT=2"), year.a, year.b), "0129.0900 0226.0900", "ayın son iş günü");
    Eq(Got(Ev("DTSTART;VALUE=DATE:19800607\nRRULE:FREQ=YEARLY"), year.a, year.b), "0607.0000", "doğum günü");
    Eq(Got(Ev("DTSTART:20270105T090000\nRRULE:FREQ=DAILY;COUNT=3\nEXDATE:20270106T090000"), year.a, year.b), "0105.0900 0107.0900", "çıkarılan gün");
    Eq(Got(Cal("BEGIN:VEVENT\nUID:1\nDTSTART:20270105T090000\nRRULE:FREQ=DAILY;COUNT=2\nEND:VEVENT\nBEGIN:VEVENT\nUID:1\nRECURRENCE-ID:20270106T090000\nDTSTART:20270106T150000\nEND:VEVENT"), year.a, year.b), "0105.0900 0106.1500", "taşınan tekrar");
    Eq(Got(Ev("DTSTART:20270105T090000\nSTATUS:CANCELLED"), year.a, year.b), "", "iptal edilen görünmez");
    Eq(Got(Ev("DTSTART:20270701T060000Z"), year.a, year.b), TimeZoneInfo.ConvertTimeFromUtc(D(2027, 7, 1, 6), TimeZoneInfo.Local).ToString("MMdd.HHmm"), "UTC yerel saate çevrilir");
    var ny = Ics.Parse(Ev("DTSTART;TZID=America/New_York:20270310T090000\nRRULE:FREQ=WEEKLY;COUNT=2"), year.a, year.b); Eq((ny[1].Start - ny[0].Start).TotalHours, TimeZoneInfo.Local.IsDaylightSavingTime(ny[1].Start) == TimeZoneInfo.Local.IsDaylightSavingTime(ny[0].Start) ? 167.0 : 168.0, "başka dilimin yaz saati geçişi");
    Eq(new CalEvent(D(2027, 1, 5), D(2027, 1, 6), true, "", "").On(D(2027, 1, 6)), false, "tam gün etkinliği ertesi güne taşmaz");
    Eq(Got("bozuk", year.a, year.b), "", "bozuk dosya"); Eq(Got(Ev("DTSTART:20270105T090000\nRRULE:FREQ=HOURLY"), year.a, year.b), "0105.0900", "tanınmayan kural tek sefer sayılır");

    var now = D(2026, 12, 27, 10); // pazar
    string R(string s, DateTime? day = null) => ReminderText.Parse(s, now, day) is { } r ? $"{r.At:MMdd.HHmm}|{r.Text}|{r.Repeat}" : "yok";
    Eq(R("15:30 İlaç al"), "1227.1530|İlaç al|Yok", "saat"); Eq(R("9:00 toplantı"), "1228.0900|toplantı|Yok", "geçmiş saat yarına kalır");
    Eq(R("yarın 9.30 diş hekimi"), "1228.0930|diş hekimi|Yok", "yarın"); Eq(R("20 dk çay"), "1227.1020|çay|Yok", "dakika sonra"); Eq(R("2 saat sonra çamaşır"), "1227.1200|çamaşır|Yok", "saat sonra");
    Eq(R("her gün 22:00 ilaç"), "1227.2200|ilaç|HerGun", "her gün"); Eq(R("her salı 18:00 spor"), "1229.1800|spor|HerHafta", "her salı"); Eq(R("cuma fatura"), "0101.0900|fatura|Yok", "gün adı");
    Eq(R("3 Ocak 14:00 sınav"), "0103.1400|sınav|Yok", "tarih"); Eq(R("05.01.2027 vergi"), "0105.0900|vergi|Yok", "sayıyla tarih"); Eq(R("30 Şubat x"), "yok", "olmayan tarih");
    Eq(R("çay iç"), "yok", "zamansız"); Eq(R("çiçek al", D(2027, 1, 10)), "0110.0900|çiçek al|Yok", "seçili gün"); Eq(R("16:00 kuaför", D(2027, 1, 10)), "0110.1600|kuaför|Yok", "seçili gün ve saat");
    Eq(R("saat 18:00'de maç"), "1227.1800|maç|Yok", "saat eki"); Eq(ReminderText.Next(D(2026, 12, 20, 9), Repeat.HerHafta, now), D(2027, 1, 3, 9), "sonraki hafta");
    Eq(Logic.FileQuery("rapor 2026"), "CONTAINS(System.FileName,'\"rapor*\" AND \"2026*\"')", "dosya sorgusu"); Eq(Logic.FileQuery("a'b\") OR 1"), "CONTAINS(System.FileName,'\"a*\" AND \"b*\" AND \"OR*\" AND \"1*\"')", "sorguya kaçış yok"); Eq(Logic.FileQuery("x"), null, "tek harf aranmaz");
    var sha = new string('a', 64); string Rel(string tag, string name, string digest, bool pre = false) => $$"""{"tag_name":"{{tag}}","draft":false,"prerelease":{{(pre ? "true" : "false")}},"assets":[{"name":"baska.zip","digest":null,"browser_download_url":"x"},{"name":"{{name}}","digest":{{digest}},"browser_download_url":"https://github.com/k.exe"}]}""";
    var dg = $"\"sha256:{sha}\"";
    Eq(ReleaseFeed.Parse(Rel("v1.2.0", "Kiyi-Kurulum.exe", dg)), new Release(new(1, 2, 0), "https://github.com/k.exe", sha), "yayın okunur");
    Eq(ReleaseFeed.Parse(Rel("v1.2.0", "Kiyi-Kurulum.exe", "null")), null, "özetsiz dosya kurulmaz"); Eq(ReleaseFeed.Parse(Rel("v1.2.0", "Kiyi.zip", dg)), null, "kurulumsuz yayın"); Eq(ReleaseFeed.Parse(Rel("v1.2.0", "Kiyi-Kurulum.exe", dg, true)), null, "ön sürüm alınmaz"); Eq(ReleaseFeed.Parse(Rel("deneme", "Kiyi-Kurulum.exe", dg)), null, "sürüm olmayan etiket");
    Eq(ReleaseFeed.ParseFileName(ReleaseFeed.FileName(new(new(1, 10, 2), "", sha))), (new Version(1, 10, 2), sha), "indirilen dosyanın adı geri okunur"); Eq(ReleaseFeed.ParseFileName("Kiyi-Kurulum-1.1.0.exe"), null, "özetsiz ad"); Eq(ReleaseFeed.ParseFileName($"Kiyi-Kurulum-1.1.0-{sha}.exe.part"), null, "yarım dosya");
    Eq(Logic.Rate(1536), "1,5 KB/sn", "hız"); Eq(Logic.Rate(12_900_000), "12 MB/sn", "hız MB");
}

// Hareketli duvar kağıdı seçkisi
{
    string One(string id, string url, string k = "[\"sehir\"]") => $"{{\"id\":\"{id}\",\"ad\":\"Şehir\",\"kucuk\":\"https://storage.coverr.co/t/a\",\"url\":\"{url}\",\"sayfa\":\"https://coverr.co/videos/a\",\"sn\":12,\"k\":{k}}}";
    var ok1 = "https://cdn.coverr.co/a.mp4"; var l = VideoFeeds.Parse("{\"videolar\":[" + string.Join(",", One("cv-bir", ok1), One("cv-bir", ok1), One("../kotu", ok1), One("cv-iki", "http://cdn.coverr.co/a.mp4"), One("cv-uc", "https://coverr.co.kotu.com/a.mp4"), One("cv-dort", ok1, "[\"yok\",\"favori\"]"), One("cv-bes", ok1, "[\"deniz\",\"yok\",3]"), "5") + "]}");
    Eq(string.Join(",", l.Select(v => v.Id)), "cv-bir,cv-bes", "seçkide yalnız geçerli kayıtlar"); Eq(l[0].Seconds, 12, "video süresi"); Eq(string.Join(",", l[1].Cats), "deniz", "bilinmeyen kategori atılır");
    bool threw = false; try { VideoFeeds.Parse("[]"); } catch (System.Text.Json.JsonException) { threw = true; } Eq(threw, true, "bozuk seçki reddedilir");
    Eq(VideoFeeds.IsVideo(new byte[] { 0, 0, 0, 32, 0x66, 0x74, 0x79, 0x70, 1 }), true, "mp4 tanınır"); Eq(VideoFeeds.IsVideo("<html><body>"u8), false, "sayfa video sayılmaz");
    Eq(VideoFeeds.Pick(l, new[] { "cv-bir" }, new Random(1))!.Id, "cv-bes", "oynatılmamış video öne geçer"); Eq(VideoFeeds.Pick(l, new[] { "cv-bes", "cv-bir" }, new Random(1))!.Id, "cv-bes", "hepsi oynatıldıysa en eskisi");
}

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
