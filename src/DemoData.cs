using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Kiyi.UI;

namespace Kiyi;

/// <summary>--demo: örnek içerikle açar. --cek KLASÖR: ekran görüntüleri üretip kapanır.</summary>
static class DemoData
{
    static ImageSource Tile(string letter, string bg, string fg)
    {
        var g = new DrawingGroup();
        using (var d = g.Open())
        {
            d.DrawRoundedRectangle(new SolidColorBrush(Theme.C(bg)), null, new Rect(0, 0, 48, 48), 11, 11);
            var t = new FormattedText(letter, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 25, new SolidColorBrush(Theme.C(fg)), 1);
            d.DrawText(t, new Point(24 - t.Width / 2, 24 - t.Height / 2));
        }
        g.Freeze(); return new DrawingImage(g);
    }

    public static void Fill(App a)
    {
        var apps = new[] { ("Tarayıcı", "T", "#2F6DB5", "#FFFFFF"), ("Dosya Gezgini", "D", "#E8B23A", "#3A2A05"), ("E-posta", "E", "#C6503C", "#FFFFFF"), ("Müzik", "M", "#2E9E6B", "#FFFFFF"), ("Kod Düzenleyici", "K", "#27465C", "#9FE0FF"), ("Mesajlar", "S", "#4B8F8C", "#FFFFFF"), ("Hesap Tablosu", "H", "#3B7D3F", "#FFFFFF"), ("Fotoğraflar", "F", "#D8743A", "#FFFFFF"), ("Takvim", "V", "#8A8F98", "#FFFFFF") }
            .Select(x => { var p = new PinnedApp { Name = x.Item1, Path = @"C:\demo\" + x.Item2 + ".exe", AppId = "demo." + x.Item2 }; var img = Tile(x.Item2, x.Item3, x.Item4); IconService.PutDemo(p.Path, p.AppId, img); IconService.PutDemo(null, p.AppId, img); return p; }).ToList();
        a.Catalog.Set(apps.OrderBy(x => x.Name).ToList());
        var s = SettingsStore.Current; s.Dock.Enabled = true; s.Dock.Pins = apps.Take(7).ToList(); s.Dock.PinsSeeded = true; s.Start.Pins = apps.ToList();
        var now = DateTime.Now;
        a.Notices.Add(new[]
        {
            new Notice(1, "demo.E", "E-posta", "Proje toplantısı", "Yarın 10.00'daki toplantı 11.00'e alındı.", now.AddMinutes(-42), null),
            new Notice(2, "demo.S", "Mesajlar", "Ayşe", "Akşam için bilet aldım, kapıda buluşalım mı?", now.AddMinutes(-3), null),
        }, true);
        a.Data.Data.Todos.AddRange(new[] { new TodoItem { Text = "Sunumu gözden geçir" }, new TodoItem { Text = "Faturayı öde" }, new TodoItem { Text = "Kitabı iade et", Done = true } });
        a.Data.Data.Note = "Fikirler:\n- Çentikte hava durumu\n- Çubukta müzik denetimi";
        s.Dock.Pins.Insert(3, new PinnedApp { Kind = PinKind.Grup, Name = "İş", Apps = new() { apps[2], apps[4], apps[6], apps[8] } }); s.Dock.Pins.RemoveAll(x => x.AppId is "demo.K" or "demo.H");
        var inen = Path.Combine(SettingsStore.Folder, "İndirilenler"); Directory.CreateDirectory(inen); foreach (var (n, dk) in new[] { ("Tatil fotoğrafları.zip", 4), ("Sunum taslağı.pptx", 55), ("Fatura aralık.pdf", 180), ("boğaz-gece.jpg", 1500), ("Toplantı notları.docx", 3000) }) { var f = Path.Combine(inen, n); File.WriteAllText(f, ""); File.SetCreationTime(f, now.AddMinutes(-dk)); File.SetLastWriteTime(f, now.AddMinutes(-dk)); }
        s.Dock.Pins.Add(new PinnedApp { Kind = PinKind.Klasor, Name = "İndirilenler", Path = inen });
        a.Data.Data.Snips.AddRange(new[] { new Snip { Name = "adres", Text = "Örnek Mah. Deniz Sok. No: 5, İstanbul" }, new Snip { Name = "iban", Text = "TR00 0000 0000 0000 0000 0000 00" }, new Snip { Name = "okul", Text = "https://example.com/okul" } });
        a.Rates.SetDemo(new RateFeeds.Rates(DateTime.Today, new() { ["TRY"] = 1, ["USD"] = 48.23, ["EUR"] = 56.4 })); a.Recent.Items.AddRange(new[] { apps[7], apps[6], apps[8] });
        a.Data.AddClip("https://example.com/rapor"); a.Data.AddClip("Toplantı notları: bütçe onaylandı, tarih netleşecek."); a.Data.AddClip("0212 000 00 00");
        var walls = new List<Wallpaper>(); var dir = Path.Combine(SettingsStore.Folder, "ornek"); Directory.CreateDirectory(dir);
        foreach (var (c1, c2, i) in new[] { ("#1B3A4B", "#E8A87C", 1), ("#0B132B", "#5BC0BE", 2), ("#2D4739", "#C9E4CA", 3), ("#3D1308", "#F4A259", 4), ("#22223B", "#9A8C98", 5), ("#023047", "#8ECAE6", 6) })
        {
            var v = new DrawingVisual(); using (var d = v.RenderOpen()) d.DrawRectangle(new LinearGradientBrush(Theme.C(c1), Theme.C(c2), 60), null, new Rect(0, 0, 320, 192)); var rt = new RenderTargetBitmap(320, 192, 96, 96, PixelFormats.Pbgra32); rt.Render(v);
            var f = Path.Combine(dir, i + ".png"); var en = new PngBitmapEncoder(); en.Frames.Add(BitmapFrame.Create(rt)); using (var fs = File.Create(f)) en.Save(fs); walls.Add(new Wallpaper { Id = "ornek-" + i, Thumb = f, Full = f, Title = "Örnek " + i });
        }
        // Tanıtım görüntüleri için: klasördeki 1.jpg, 2.jpg… örnek resimlerin yerine geçer.
        ImageSource? art = null;
        if (Environment.GetEnvironmentVariable("KIYI_ORNEK") is { Length: > 0 } own)
        {
            foreach (var w in walls) { var f = Path.Combine(own, w.Id["ornek-".Length..] + ".jpg"); if (File.Exists(f)) w.Thumb = w.Full = f; }
            var cover = Path.Combine(own, "kapak.jpg"); if (File.Exists(cover)) { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.UriSource = new Uri(cover); b.EndInit(); b.Freeze(); art = b; }
        }
        a.Wallpapers.SetDemo("sehir", walls); a.Videos.SetDemo(walls.Select((w, i) => new LiveItem { Id = "ornek-" + i, Title = w.Title, Thumb = w.Thumb, Seconds = 9 + i * 4, Cats = new() { "sehir" } }).ToList());
        var h0 = DateTime.Today.AddHours(DateTime.Now.Hour + 1); s.Weather.City = "İstanbul"; s.Island.Pages.Add("hava");
        a.Weather.SetDemo(new WeatherNow(11.4, 9.2, 2, true, 14, 68, Enumerable.Range(0, 24).Select(i => new WeatherHour(h0.AddHours(i), 11 + 3 * Math.Sin(i / 4.0), new[] { 2, 3, 61, 80, 0 }[i / 5], i < 9)).ToList(), Enumerable.Range(0, 6).Select(i => new WeatherDay(DateTime.Today.AddDays(i), 13 - i % 3, 6 - i % 2, new[] { 2, 61, 80, 3, 0, 71 }[i], new[] { 10, 80, 65, 20, 0, 40 }[i])).ToList()));
        var words = new[] { "Işıklar suya iniyor", "Şehir hâlâ uyanık", "Kıyıda ağır ağır yürüyoruz", "Rüzgâr adını soruyor" };
        a.Lyrics.SetDemo(Enumerable.Range(0, 60).Select(i => new LyricLine(TimeSpan.FromSeconds(i * 4), words[i % words.Length])).ToList());
        var d0 = DateTime.Today; a.Calendar.SetDemo(new() { new(d0, d0.AddDays(1), true, "Ayşe'nin doğum günü", ""), new(d0.AddHours(11), d0.AddHours(12), false, "Proje toplantısı", "Toplantı odası 2"), new(d0.AddDays(2).AddHours(14), d0.AddDays(2).AddHours(15), false, "Diş hekimi", ""), new(d0.AddDays(6).AddHours(19), d0.AddDays(6).AddHours(21), false, "Konser", "") });
        a.Data.Data.Reminders.Add(new Reminder { Text = "İlaç", At = d0.AddHours(22), Repeat = Repeat.HerGun }); s.Island.Pages.Add("sistem");
        a.Load.SetDemo(Enumerable.Range(0, 60).Select(i => new Load(.25 + .15 * Math.Sin(i / 5.0), .58 + i * .0008, 19L << 30, 32L << 30, .4 + .3 * Math.Sin(i / 9.0), .1 + .08 * Math.Sin(i / 2.0), 2_400_000 + 1_500_000 * Math.Sin(i / 4.0), 180_000, new("Tarayıcı", .12, 0), new("Tarayıcı", 0, 3L << 30))).ToList());
        a.Audio.SetDemo(.62);
        a.Media.SetDemo(new MediaState { Title = "Sahilde Bir Gece", Artist = "Örnek Sanatçı", SourceId = "demo", Art = art, Playing = true, CanSeek = true, Position = TimeSpan.FromSeconds(83), Duration = TimeSpan.FromSeconds(214) });
    }

    static async Task Wait(int ms = 700) => await Task.Delay(ms);

    public static void Save(FrameworkElement e, string file, bool solid = false)
    {
        e.UpdateLayout(); int w = (int)Math.Ceiling(e.ActualWidth), h = (int)Math.Ceiling(e.ActualHeight); const double k = 1.5;
        var v = new DrawingVisual(); using (var d = v.RenderOpen()) { if (solid) d.DrawRectangle(Theme.Get("Solid"), null, new Rect(0, 0, w, h)); d.DrawRectangle(new VisualBrush(e) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, w, h) }, null, new Rect(0, 0, w, h)); }
        var b = new RenderTargetBitmap((int)(w * k), (int)(h * k), 96 * k, 96 * k, PixelFormats.Pbgra32); b.Render(v);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(b)); using var f = File.Create(file); enc.Save(f);
    }

    public static async void Shoot(App a, string dir)
    {
        int code = 0;
        try
        {
            Directory.CreateDirectory(dir); string P(string n) => Path.Combine(dir, n + ".png"); var isl = (FrameworkElement)a.Island.Content;
            await Wait(1500); Save(isl, P("centik-gelen"));
            a.Island.ShowBanner("bell", "Örnek", "x", null, .1); await Wait(1200); Save(isl, P("centik-kapali")); a.TestNotice(); await Wait(); Save(isl, P("centik-bildirim"));
            foreach (var p in IslandPages.All) { a.Island.Summon(p); await Wait(500); Save(isl, P("centik-" + p)); }
            a.Timer.Start(TimeSpan.FromMinutes(25), "Odaklanma"); a.Island.Summon("zamanlayici"); await Wait(); Save(isl, P("centik-sayac"));
            a.Timer.Cancel(); a.Island.Summon("pano"); a.Island.Toggle(); await Wait(900); foreach (var (c, m) in new[] { ("Görüşme", (string?)null), (null, "Görüşme") }) { a.Privacy.Set(c, m); await Wait(3600); Save(isl, P("centik-gizlilik-" + (c != null ? "kamera" : "mikrofon"))); } a.Media.SetDemo(null); a.Privacy.Set("Görüşme", null); await Wait(3600); Save(isl, P("centik-gizlilik-bos")); a.Privacy.Set(null, null);
            { var kare = new System.Windows.Media.Imaging.RenderTargetBitmap(640, 360, 96, 96, PixelFormats.Pbgra32); var dv = new DrawingVisual(); using (var g = dv.RenderOpen()) { var wf = Path.Combine(Environment.GetEnvironmentVariable("KIYI_ORNEK") ?? "", "1.jpg"); if (File.Exists(wf)) g.DrawImage(new BitmapImage(new Uri(wf)), new Rect(0, 0, 640, 360)); else g.DrawRectangle(new LinearGradientBrush(Color.FromRgb(20, 40, 80), Color.FromRgb(240, 150, 90), 60), null, new Rect(0, 0, 640, 360)); } kare.Render(dv); var en = new PngBitmapEncoder(); en.Frames.Add(BitmapFrame.Create(kare)); using var o = new MemoryStream(); en.Save(o); a.Data.AddClip(o.ToArray(), App.ClipThumb(o.ToArray()), "640 × 360"); a.Data.PinClip(a.Data.Clips[^1], true); a.Island.Summon("pano"); await Wait(); Save(isl, P("centik-pano-resim")); }
            if (await a.FirstDock!.ShowFolder() is { } fold) { await Wait(); Save(fold, P("cubuk-klasor")); a.FirstDock.HideFolder(); }
            foreach (var e in new[] { DockEdge.Alt, DockEdge.Sol, DockEdge.Ust }) foreach (var sh in new[] { DockShape.Yuzen, DockShape.TamGenislik })
            { SettingsStore.Current.Dock.Edge = e; SettingsStore.Current.Dock.Shape = sh; SettingsStore.Commit(); await Wait(400); Save((FrameworkElement)a.FirstDock!.Content, P($"cubuk-{e}-{sh}")); }
            foreach (var st in new[] { WidgetStyle.Kart, WidgetStyle.Yalin }) { SettingsStore.Current.Widgets.Style = st; foreach (var w in SettingsStore.Current.Widgets.Items) w.On = true; SettingsStore.Commit(); await Wait(900); foreach (var w in a.Widgets) Save(w.Card, P($"arac-{w.Kind}-{st}")); }
            var look = SettingsStore.Current.Look; SettingsStore.Current.Dock.Edge = DockEdge.Alt; SettingsStore.Current.Dock.Shape = DockShape.Yuzen;
            foreach (var t in Theme.Presets) { look.Background = t.Background; look.Text = t.Text; look.Accent = t.Accent; SettingsStore.Commit(); await Wait(300); if (a.Island.CanBanner) a.Island.Summon("muzik"); await Wait(700); Save(isl, P("tema-" + t.Name)); Save((FrameworkElement)a.FirstDock!.Content, P("tema-cubuk-" + t.Name)); }
            look.Background = Theme.Presets[0].Background; look.Text = Theme.Presets[0].Text; look.Accent = Theme.Presets[0].Accent; SettingsStore.Commit(); await Wait(400);
            a.StartPanel.Toggle(null); await Wait(); Save((FrameworkElement)a.StartPanel.Content, P("baslat")); foreach (var (q, n) in new[] { ("50 dolar", "para"), ("10 km", "birim"), ("10 dk", "sayac"), ("iban", "metin"), ("yeniden", "komut"), ("mod", "mod") }) { a.StartPanel.Type(q); await Wait(300); Save((FrameworkElement)a.StartPanel.Content, P("baslat-" + n)); }
            Modes.AddReady(SettingsStore.Current, n => Theme.Presets.First(t => t.Name == n) is var t ? (t.Background, t.Text, t.Accent) : null); SettingsStore.Commit();
            foreach (var p in new[] { "gorunum", "duvar", "ortam", "centik", "cubuk", "baslat", "bildirim", "icerik", "araclar", "kisayol", "genel" }) { a.ShowSettings(p); await Wait(400); Save((FrameworkElement)a.SettingsUi!.Content, P("ayar-" + p), true); }
            foreach (var p in new[] { "cubuk", "baslat", "araclar" }) { a.ShowSettings(p); await Wait(500); a.SettingsUi!.ScrollToEnd(); await Wait(300); Save((FrameworkElement)a.SettingsUi.Content, P("ayar-" + p + "-son"), true); } a.ShowSettings("cubuk"); a.SettingsUi!.ScrollTo(560); await Wait(300); Save((FrameworkElement)a.SettingsUi.Content, P("ayar-cubuk-orta"), true);
            a.SwitchMode(SettingsStore.Current.Modes[2].Id); await Wait(900); Save((FrameworkElement)a.FirstDock!.Content, P("ortam-oyun-cubuk")); a.SwitchMode(SettingsStore.Current.Modes[0].Id); await Wait(500);
            a.ShowSettings("duvar"); await Wait(900); a.SettingsUi!.ScrollToEnd(); await Wait(400); Save((FrameworkElement)a.SettingsUi.Content, P("ayar-duvar-secki"), true); a.SettingsUi.ShowLive(); await Wait(900); Save((FrameworkElement)a.SettingsUi.Content, P("ayar-hareketli"), true); a.SettingsUi.ScrollToEnd(); await Wait(400); Save((FrameworkElement)a.SettingsUi.Content, P("ayar-hareketli-secki"), true);
        }
        catch (Exception e) { Log.Write("görüntü alma", e); File.WriteAllText(Path.Combine(dir, "hata.txt"), e.ToString()); code = 1; }
        a.Shutdown(code);
    }
}
