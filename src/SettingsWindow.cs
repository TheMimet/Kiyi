using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Kiyi.UI;

public sealed partial class SettingsWindow : Window
{
    readonly App _app; readonly StackPanel _nav = new(); readonly ContentControl _page = new() { Focusable = false };
    readonly DispatcherTimer _commit = new() { Interval = TimeSpan.FromMilliseconds(120) }; string _id = "gorunum";
    static Settings Cfg => SettingsStore.Current;

    static readonly (string Id, string Title, string Icon)[] Pages =
    {
        ("gorunum", "Görünüm", "palette"), ("duvar", "Duvar kağıdı", "image"), ("ortam", "Ortamlar", "layers"), ("centik", "Çentik", "panel-top"), ("cubuk", "Görev çubuğu", "panel-bottom"), ("baslat", "Başlat", "layout-grid"),
        ("bildirim", "Bildirimler", "bell"), ("araclar", "Masaüstü araçları", "app-window"), ("icerik", "Takvim, hava, söz", "calendar"), ("kisayol", "Kısayollar", "keyboard"), ("genel", "Genel", "settings"),
    };

    public SettingsWindow(App app)
    {
        _app = app; Title = "Kıyı ayarları"; Width = 860; Height = 640; MinWidth = 680; MinHeight = 460; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SetResourceReference(BackgroundProperty, "SolidBrush"); SetResourceReference(FontFamilyProperty, "AppFont"); SetResourceReference(ForegroundProperty, "TextBrush"); UseLayoutRounding = true;
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/assets/kiyi.ico"));
        _commit.Tick += (_, _) => { _commit.Stop(); SettingsStore.Commit(); };
        _nav.Margin = new Thickness(14, 18, 10, 14); _nav.Width = 190;
        Content = Ui.Cols("auto,*", _nav, _page);
        SettingsStore.Changed += OnChanged; app.Updates.Changed += OnUpdate; app.Video.Changed += OnVideo; app.Videos.Changed += OnLoad; Closed += (_, _) => { SettingsStore.Changed -= OnChanged; app.Updates.Changed -= OnUpdate; app.Video.Changed -= OnVideo; app.Videos.Changed -= OnLoad; if (_commit.IsEnabled) { _commit.Stop(); SettingsStore.Commit(); } };
        SourceInitialized += (_, _) => TitleBar();
    }
    void OnChanged() => TitleBar();
    void OnUpdate() { if (_id == "genel") Rebuild(); }
    void OnVideo() { if (_id == "duvar") Rebuild(); }
    void TitleBar()
    {
        var c = Theme.C(Cfg.Look.Background); int dark = c.R * .3 + c.G * .59 + c.B * .11 < 128 ? 1 : 0;
        var h = new WindowInteropHelper(this).Handle; if (h != IntPtr.Zero) Native.DwmSetWindowAttribute(h, 20, ref dark, 4);
    }

    public void Go(string id)
    {
        _id = id; _nav.Children.Clear();
        foreach (var (i, t, ic) in Pages)
        {
            var x = Ui.Text(t, 13.5, "Text", i == id ? FontWeights.SemiBold : null); x.Margin = new Thickness(12, 0, 0, 0);
            var b = Ui.Button(Ui.Cols("auto,*", Ui.Icon(ic, 17, i == id ? "Accent" : "Dim"), x), () => Go(i)); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new Thickness(11, 9, 11, 9); b.Margin = new Thickness(0, 0, 0, 2);
            if (i == id) b.SetResourceReference(BackgroundProperty, "FaintBrush"); _nav.Children.Add(b);
        }
        var p = Ui.Col(0, Ui.Text(Pages.First(x => x.Id == id).Title, 24, "Text", FontWeights.SemiBold)); p.Margin = new Thickness(18, 18, 26, 26); p.MaxWidth = 700;
        ((FrameworkElement)p.Children[0]).Margin = new Thickness(0, 0, 0, 10);
        switch (id) { case "gorunum": Look(p); break; case "duvar": Walls(p); break; case "ortam": ModePage(p); break; case "centik": Island(p); break; case "cubuk": Dock(p); break; case "baslat": Start(p); break; case "bildirim": Notify(p); break; case "icerik": Extras(p); break; case "araclar": WidgetPage(p); break; case "kisayol": Keys(p); break; default: General(p); break; }
        _page.Content = Ui.Scroll(p);
    }
    public void ScrollToEnd() => (_page.Content as ScrollViewer)?.ScrollToEnd();
    public void ScrollTo(double y) { UpdateLayout(); (_page.Content as ScrollViewer)?.ScrollToVerticalOffset(y); }
    void Rebuild() => Dispatcher.BeginInvoke(() => { var y = (_page.Content as ScrollViewer)?.VerticalOffset ?? 0; Go(_id); (_page.Content as ScrollViewer)?.ScrollToVerticalOffset(y); });
    void Later() { _commit.Stop(); _commit.Start(); }

    // ---- Yapı taşları ----
    static void Row(Panel p, string title, string? hint, FrameworkElement ctl)
    {
        var t = Ui.Col(1, Ui.Text(title, 13.5)); if (hint != null) { var h = Ui.Text(hint, 12.5, "Dim"); h.TextWrapping = TextWrapping.Wrap; t.Children.Add(h); }
        t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 24, 0); ctl.VerticalAlignment = VerticalAlignment.Center; ctl.HorizontalAlignment = HorizontalAlignment.Right;
        System.Windows.Automation.AutomationProperties.SetName(ctl, title);
        var g = Ui.Cols("*,auto", t, ctl); g.MinHeight = 46; g.Margin = new Thickness(0, 3, 0, 3); p.Children.Add(g);
    }
    static void Head(Panel p, string s) { var t = Ui.Text(s, 14.5, "Accent", FontWeights.SemiBold); t.Margin = new Thickness(0, 22, 0, 4); p.Children.Add(t); }
    static void Note(Panel p, string s) { var t = Ui.Text(s, 12.5, "Dim"); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 2, 0, 8); p.Children.Add(t); }

    void Toggle(Panel p, string title, string? hint, Func<bool> get, Action<bool> set, bool rebuild = false)
    {
        var c = new CheckBox { IsChecked = get() }; c.Click += (_, _) => { set(c.IsChecked == true); SettingsStore.Commit(); if (rebuild) Rebuild(); }; Row(p, title, hint, c);
    }
    void Range(Panel p, string title, string? hint, double lo, double hi, double step, Func<double> get, Action<double> set, Func<double, string> fmt)
    {
        var v = Ui.Text(fmt(get()), 12.5, "Dim"); v.Width = 62; v.TextAlignment = TextAlignment.Right;
        var s = new Slider { Minimum = lo, Maximum = hi, Value = get(), Width = 190, TickFrequency = step, IsSnapToTickEnabled = true, SmallChange = step, LargeChange = step * 5 };
        System.Windows.Automation.AutomationProperties.SetName(s, title);
        s.ValueChanged += (_, _) => { set(s.Value); v.Text = fmt(s.Value); Later(); }; Row(p, title, hint, Ui.Row(6, s, v));
    }
    void Choice<T>(Panel p, string title, string? hint, Func<T> get, Action<T> set, bool rebuild, params (T V, string Name)[] opts)
    {
        var w = new WrapPanel { MaxWidth = 380 }; var all = new List<(Button, T)>();
        void Paint() { foreach (var (b, v) in all) { bool on = Equals(v, get()); b.SetResourceReference(BackgroundProperty, on ? "AccentBrush" : "FaintBrush"); b.SetResourceReference(ForegroundProperty, on ? "OnAccentBrush" : "TextBrush"); } }
        foreach (var (v, n) in opts) { var b = Ui.Button(n, () => { set(v); SettingsStore.Commit(); Paint(); if (rebuild) Rebuild(); }, "Soft"); b.FontSize = 12.5; b.Margin = new Thickness(4, 2, 0, 2); all.Add((b, v)); w.Children.Add(b); }
        Paint(); w.HorizontalAlignment = HorizontalAlignment.Right; Row(p, title, hint, w);
    }
    void Colour(Panel p, string title, Func<string> get, Action<string> set)
    {
        var sw = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), Background = new SolidColorBrush(Theme.C(get())) }; sw.SetResourceReference(Border.BorderBrushProperty, "TrackBrush");
        var t = new TextBox { Text = get(), Width = 96, MaxLength = 7, FontSize = 13 };
        void Use(string s) { set(s); Cfg.Look.Theme = "Özel"; sw.Background = new SolidColorBrush(Theme.C(s)); Later(); }
        t.TextChanged += (_, _) => { if (Settings.IsHex(t.Text)) Use(t.Text.ToUpperInvariant()); };
        var b = Ui.Button(sw, () => { var c = Theme.C(get()); using var d = new System.Windows.Forms.ColorDialog { FullOpen = true, Color = System.Drawing.Color.FromArgb(c.R, c.G, c.B) }; if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) t.Text = $"#{d.Color.R:X2}{d.Color.G:X2}{d.Color.B:X2}"; }, null, "Renk seç"); b.Padding = new Thickness(2);
        Row(p, title, null, Ui.Row(8, b, t));
    }
    static string Px(double v) => $"{v:0} px"; static string Pc(double v) => $"%{v * 100:0}";

    // ---- Sayfalar ----
    void Look(Panel p)
    {
        var o = Cfg.Look; var w = new WrapPanel { Margin = new Thickness(0, 4, 0, 4) };
        foreach (var t in Theme.Presets)
        {
            var pill = new Border { Width = 58, Height = 17, CornerRadius = new CornerRadius(0, 0, 8, 8), Background = new SolidColorBrush(Theme.C(t.Accent)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
            var nm = new TextBlock { Text = t.Name, FontSize = 12.5, Foreground = new SolidColorBrush(Theme.C(t.Text)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 9) };
            var g = new Grid(); g.Children.Add(pill); g.Children.Add(nm);
            var card = new Border { Width = 116, Height = 66, CornerRadius = new CornerRadius(11), Background = new SolidColorBrush(Theme.C(t.Background)), Child = g, BorderThickness = new Thickness(2) };
            card.SetResourceReference(Border.BorderBrushProperty, o.Theme == t.Name ? "AccentBrush" : "TrackBrush");
            var b = Ui.Button(card, () => { o.Theme = t.Name; o.Background = t.Background; o.Text = t.Text; o.Accent = t.Accent; o.UseWindowsAccent = false; SettingsStore.Commit(); Rebuild(); }, null, t.Name + " teması"); b.Padding = new Thickness(3); b.Margin = new Thickness(0, 0, 6, 6); w.Children.Add(b);
        }
        p.Children.Add(w);
        Head(p, "Renkler");
        Colour(p, "Arka plan", () => o.Background, v => o.Background = v); Colour(p, "Yazı", () => o.Text, v => o.Text = v); Colour(p, "Vurgu", () => o.Accent, v => o.Accent = v);
        Toggle(p, "Windows vurgu rengini kullan", "Vurgu rengi Windows'ta seçtiğin renge uyar.", () => o.UseWindowsAccent, v => o.UseWindowsAccent = v);
        Toggle(p, "Bulanık cam", "Çubuğun ve Başlat'ın arkası buzlu cam gibi görünür. Windows'ta saydamlık efektleri açık olmalı.", () => o.Glass, v => o.Glass = v);
        Toggle(p, "Renkleri duvar kağıdından al", "Duvar kağıdı değişince renkler de değişir. Yukarıdaki renklerin kapatınca geri gelir.", () => o.FromWallpaper, v => o.FromWallpaper = v);
        Range(p, "Opaklık", null, .3, 1, .01, () => o.Opacity, v => o.Opacity = v, Pc);
        Head(p, "Windows'un koyu modu");
        Toggle(p, "Güneş batınca koyu mod", SunService.Ready ? o.SunDark ? SunService.Next() ?? "Bu şehirde bugün güneş doğmuyor ya da batmıyor." : $"{Cfg.Weather.City} için gün batımında açılır, gün doğumunda kapanır." : "Önce Takvim, hava, söz sayfasından şehrini seç.", () => o.SunDark && SunService.Ready, v => o.SunDark = v && SunService.Ready, true);
        Head(p, "Yazı ve boyut");
        Choice(p, "Yazı tipi", null, () => o.Font, v => o.Font = v, false, ("Segoe UI Variable Text", "Segoe"), ("Bahnschrift", "Bahnschrift"), ("Georgia", "Georgia"), ("Cascadia Mono", "Cascadia"));
        Range(p, "Arayüz boyutu", null, .8, 1.5, .05, () => o.Scale, v => o.Scale = v, Pc);
        Range(p, "Animasyon hızı", null, .5, 3, .1, () => o.AnimationSpeed, v => o.AnimationSpeed = v, v => $"{v:0.0}x");
    }

    // ---- Duvar kağıdı ----
    string _cat = "sehir"; bool _live; WallpaperSort _sort; int _pg = 1, _wallGen; string? _screen;

    /// <summary>Birden çok seçilebilen etiketler.</summary>
    static WrapPanel Chips(IEnumerable<(string Id, string Name)> items, Func<string, bool> on, Action<string> click)
    {
        var w = new WrapPanel { Margin = new Thickness(-2, 4, 0, 6) }; var all = new List<(Button, string)>();
        void Paint() { foreach (var (b, id) in all) { b.SetResourceReference(BackgroundProperty, on(id) ? "AccentBrush" : "FaintBrush"); b.SetResourceReference(ForegroundProperty, on(id) ? "OnAccentBrush" : "TextBrush"); } }
        foreach (var (id, n) in items) { var b = Ui.Button(n, () => { click(id); Paint(); }, "Soft"); b.FontSize = 12.5; b.Margin = new Thickness(2, 2, 2, 2); all.Add((b, id)); w.Children.Add(b); }
        Paint(); return w;
    }

    void Walls(Panel p)
    {
        p.Children.Add(Chips(new[] { ("resim", "Resimler"), ("video", "Hareketli") }, id => _live == (id == "video"), id => { if (_live == (id == "video")) return; _live = !_live; Rebuild(); }));
        if (_live) { LiveWalls(p); return; }
        var o = Cfg.Wallpaper; var ws = _app.Wallpapers; var state = Ui.Text("", 12.5, "Dim"); state.TextWrapping = TextWrapping.Wrap; state.Margin = new Thickness(0, 6, 0, 0);
        async void Do(Func<Task<string?>> f) { state.Text = "Duvar kağıdı hazırlanıyor…"; _app.ClearVideo(); var err = await f(); state.Text = err ?? "Masaüstüne uygulandı."; _app.Settle(TimeSpan.FromSeconds(8)); }
        var next = Ui.Button("Yeni bir tane getir", () => { if (!ws.Busy) Do(() => ws.Next(o.Auto ? null : _cat)); }, "Primary");
        var back = Ui.Button("Eski duvar kağıdıma dön", () => { if (!ws.Busy) Do(async () => { var e = await ws.RestoreOriginal(); Rebuild(); return e; }); }, "Soft"); back.Visibility = ws.HasOriginal ? Visibility.Visible : Visibility.Collapsed;
        var row = Ui.Row(8, next, back); row.HorizontalAlignment = HorizontalAlignment.Left; p.Children.Add(row); p.Children.Add(state);
        if (Desktop.Dynamic && !_app.Demo) Note(p, "Windows'ta slayt gösterisi ya da Spotlight açık. Buradan resim seçince o kapanır; Windows kişiselleştirme ayarlarından yeniden açabilirsin.");

        Head(p, "Otomatik değişim");
        Toggle(p, "Kendiliğinden değişsin", "Seçtiğin kategorilerden, son kullanılanları tekrarlamadan getirir.", () => o.Auto, v => o.Auto = v, true);
        if (o.Auto) Choice(p, "Ne sıklıkla", null, () => o.Minutes, v => o.Minutes = v, false, new[] { 15, 30, 60, 180, 1440 }.Select(m => (m, WallpaperFeeds.Interval(m))).ToArray());
        if (System.Windows.Forms.Screen.AllScreens.Length > 1 || _app.Demo) Toggle(p, "Her ekrana farklı resim", null, () => o.PerScreen, v => o.PerScreen = v);
        if (o.Auto) Note(p, "Çoğu şundan gelsin (yeniden basınca ağırlık kalkar):");
        if (o.Auto) p.Children.Add(Chips(WallpaperFeeds.All.Select(c => (c.Id, c.Title)), id => o.Main == id, id => { o.Main = o.Main == id ? "" : id; SettingsStore.Commit(); }));
        if (o.Auto) Note(p, "Arada bunlardan da gelsin:");
        if (o.Auto) p.Children.Add(Chips(WallpaperFeeds.All.Select(c => (c.Id, c.Title)), o.Categories.Contains, id =>
        {
            if (!o.Categories.Remove(id)) o.Categories.Add(id); else if (o.Categories.Count == 0) o.Categories.Add(id); // en az biri seçili kalsın
            SettingsStore.Commit();
        }));

        if (o.Video.Length > 0) Note(p, "Şu an hareketli bir duvar kağıdı açık. Buradan bir resim seçince kapanır.");
        Head(p, "Seçki"); var body = new StackPanel(); void Show() { _pg = 1; Gallery(body, Do); }
        p.Children.Add(Chips(WallpaperFeeds.All.Select(c => (c.Id, c.Title)), id => id == _cat, id => { _cat = id; Show(); }));
        Choice(p, "Sıralama", null, () => _sort, v => { _sort = v; Show(); }, false, (WallpaperSort.EnSevilen, "En sevilenler"), (WallpaperSort.EnYeni, "En yeniler"), (WallpaperSort.BuAy, "Bu ay"), (WallpaperSort.Karisik, "Karışık"));
        List<Desktop.Screen> screens = new(); if (!_app.Demo) try { screens = Desktop.Screens(); } catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidCastException) { Log.Write("ekran listesi", e); }
        if (screens.Count > 1) Choice(p, "Tıklayınca uygulanacak ekran", null, () => _screen, v => _screen = v, false, screens.Select((s, i) => ((string?)s.Id, $"{i + 1}. ekran")).Prepend((null, "Hepsi")).ToArray()); else _screen = null;
        Row(p, "Kendi klasörüm", o.Folder.Length > 0 ? o.Folder : "Bilgisayarındaki resimleri de seçkiye kat.", Ui.Button("Klasör seç", () =>
        {
            var d = new Microsoft.Win32.OpenFolderDialog { Title = "Duvar kağıdı klasörü" }; if (d.ShowDialog(this) != true) return; o.Folder = d.FolderName; _cat = WallpaperFeeds.Folder; SettingsStore.Commit(); Rebuild();
        }, "Soft"));
        p.Children.Add(body); Gallery(body, Do);
        Note(p, "Kaynaklar: Wallhaven (yalnızca herkese uygun içerik) ve Bing. Resimlerin hakları sahiplerine aittir, kişisel kullanım içindir. Sağ tıklayınca kaynağı açabilirsin.");
    }

    async void Gallery(StackPanel body, Action<Func<Task<string?>>> apply)
    {
        int gen = ++_wallGen; var ws = _app.Wallpapers; body.Children.Clear(); var wait = Ui.Text("Yükleniyor…", 13, "Dim"); wait.Margin = new Thickness(0, 14, 0, 14); body.Children.Add(wait);
        List<Wallpaper> items; int last;
        try { (items, last) = await ws.List(_cat, _sort, _pg); }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Log.Write("duvar kağıdı listesi", e); if (gen != _wallGen) return; body.Children.Clear();
            var x = Ui.Empty("wifi-off", "Seçki yüklenemedi", "İnternet bağlantını kontrol edip yeniden dene."); var again = Ui.Button("Yeniden dene", () => Gallery(body, apply), "Soft"); again.HorizontalAlignment = HorizontalAlignment.Center; again.Margin = new Thickness(0, 12, 0, 12); x.Margin = new Thickness(0, 14, 0, 0); body.Children.Add(x); body.Children.Add(again); return;
        }
        if (gen != _wallGen) return; body.Children.Clear();
        if (items.Count == 0) { var x = _cat == WallpaperFeeds.Favorites ? Ui.Empty("heart", "Henüz favorin yok", "Beğendiğin resmin köşesindeki kalbe bas.") : _cat == WallpaperFeeds.Folder ? Ui.Empty("folder-open", "Resim bulunamadı", "Yukarıdan içinde JPG ya da PNG olan bir klasör seç.") : Ui.Empty("image", "Bu seçimde resim yok"); x.Margin = new Thickness(0, 14, 0, 14); body.Children.Add(x); return; }
        int per = 24; bool local = !WallpaperFeeds.IsWeb(_cat) && _cat != WallpaperFeeds.Daily; if (local) { last = (items.Count + per - 1) / per; items = items.Skip((_pg - 1) * per).Take(per).ToList(); }
        var g = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(-4, 6, -4, 4) }; var load = new List<(Wallpaper, Border)>();
        foreach (var w in items)
        {
            var pic = new Border { CornerRadius = new CornerRadius(9) }; pic.SetResourceReference(Border.BackgroundProperty, "FaintBrush"); pic.SizeChanged += (_, e) => { if (e.WidthChanged) pic.Height = Math.Round(e.NewSize.Width * .6); };
            var b = Ui.Button(pic, () => { if (!ws.Busy) apply(() => ws.Apply(w, _screen)); }, null, w.Title.Length > 0 ? w.Title : "Duvar kağıdı yap"); b.Padding = new Thickness(4); b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            var heart = new Button(); void Paint() { bool on = ws.IsFavorite(w); heart.Content = Ui.Icon("heart", 15, on ? "Accent" : "Text"); heart.ToolTip = on ? "Favorilerden çıkar" : "Favorilere ekle"; System.Windows.Automation.AutomationProperties.SetName(heart, (string)heart.ToolTip); }
            heart.Click += (_, e) => { e.Handled = true; ws.ToggleFavorite(w); Paint(); }; Paint(); heart.Padding = new Thickness(6); heart.SetResourceReference(BackgroundProperty, "BgBrush"); heart.HorizontalAlignment = HorizontalAlignment.Right; heart.VerticalAlignment = VerticalAlignment.Top; heart.Margin = new Thickness(0, 10, 10, 0);
            if (w.Page.Length > 0) { var m = new ContextMenu(); m.Items.Add(Ui.Item("Kaynak sayfasını aç", () => _app.Report(WindowsActions.Open(w.Page)))); b.ContextMenu = m; }
            var cell = new Grid(); cell.Children.Add(b); cell.Children.Add(heart); g.Children.Add(cell); load.Add((w, pic));
        }
        body.Children.Add(g);
        if (last > 1)
        {
            var prev = Ui.IconButton("chevron-left", "Önceki sayfa", () => { _pg--; Gallery(body, apply); }); prev.IsEnabled = _pg > 1; var nx = Ui.IconButton("chevron-right", "Sonraki sayfa", () => { _pg++; Gallery(body, apply); }); nx.IsEnabled = _pg < last;
            var r = Ui.Row(8, prev, Ui.Text($"Sayfa {_pg}", 13, "Dim"), nx); r.HorizontalAlignment = HorizontalAlignment.Center; body.Children.Add(r);
        }
        await Task.WhenAll(load.Select(async x => { var s = await WallpaperService.Preview(x.Item1); if (s != null && gen == _wallGen) x.Item2.Background = new ImageBrush(s) { Stretch = Stretch.UniformToFill }; }));
    }

    void Island(Panel p)
    {
        var o = Cfg.Island;
        Toggle(p, "Çentiği göster", null, () => o.Enabled, v => o.Enabled = v, true); if (!o.Enabled) return;
        Choice(p, "Biçim", null, () => o.Style, v => o.Style = v, false, (IslandStyle.Centik, "Kenara bitişik"), (IslandStyle.Ada, "Yüzen ada"));
        Choice(p, "Boştayken", null, () => o.Idle, v => o.Idle = v, false, (IdleContent.SaatVeTarih, "Saat ve tarih"), (IdleContent.Saat, "Saat"), (IdleContent.Cizgi, "İnce çizgi"), (IdleContent.Gizli, "Gizli"));
        Range(p, "Genişlik", null, 90, 420, 5, () => o.Width, v => o.Width = v, Px); Range(p, "Yükseklik", null, 22, 60, 1, () => o.Height, v => o.Height = v, Px);
        Range(p, "Köşe yuvarlaklığı", null, 0, 30, 1, () => o.Radius, v => o.Radius = v, Px); Range(p, "Yatay konum", "Ortadan sola ya da sağa kaydırır.", -100, 100, 5, () => o.Offset, v => o.Offset = v, v => v == 0 ? "Orta" : $"{v:0}");
        Choice(p, "Ekran", null, () => o.Monitor, v => o.Monitor = v, false, (MonitorChoice.AnaEkran, "Ana ekran"), (MonitorChoice.ImleciTakipEt, "İmlecin olduğu ekran"));
        Head(p, "Davranış");
        Toggle(p, "Üstüne gelince aç", "Kapalıyken tıklayarak açılır.", () => o.OpenOnHover, v => o.OpenOnHover = v);
        Range(p, "Açılma gecikmesi", null, 0, 1000, 20, () => o.HoverDelayMs, v => o.HoverDelayMs = (int)v, v => $"{v:0} ms");
        Toggle(p, "Pencere ekranı kaplayınca incelt", "Tarayıcı sekmelerinin üstünü örtmez.", () => o.ThinWhenMaximized, v => o.ThinWhenMaximized = v);
        Toggle(p, "Tam ekranda gizle", "Oyun ve videoda kaybolur.", () => o.HideInFullscreen, v => o.HideInFullscreen = v);
        Toggle(p, "Çalan müziği göster", null, () => o.ShowMedia, v => o.ShowMedia = v); Toggle(p, "Ses değişince göster", null, () => o.VolumePopup, v => o.VolumePopup = v);
        Toggle(p, "Olayları göster", "Caps Lock, mikrofon, kulaklık bağlanması ve şarj.", () => o.Events, v => o.Events = v);
        Toggle(p, "Müzik çubukları sesle oynasın", "Yalnızca sesin düzeyine bakılır, ses kaydedilmez. Pilde kapanır.", () => o.LiveBars, v => o.LiveBars = v);
        Toggle(p, "Kamera ve mikrofon uyarısı", "Bir uygulama kullanırken renkli nokta ve uygulamanın adı görünür: yeşil kamera, turuncu mikrofon.", () => o.Privacy, v => o.Privacy = v);
        Toggle(p, "Panoda resimleri de tut", "Son 12 resim bellekte durur. Sabitlemediklerin diske yazılmaz.", () => o.ClipImages, v => o.ClipImages = v);
        Toggle(p, "24 saat biçimi", null, () => o.Clock24h, v => o.Clock24h = v); Toggle(p, "Saniyeyi göster", null, () => o.ShowSeconds, v => o.ShowSeconds = v);
        Head(p, "Sayfalar"); Note(p, "Açık olanlar çentikte bu sırayla görünür.");
        foreach (var id in o.Pages.Concat(IslandPages.All.Except(o.Pages)).ToList())
        {
            int i = o.Pages.IndexOf(id); void Move(int d) { o.Pages.RemoveAt(i); o.Pages.Insert(i + d, id); SettingsStore.Commit(); Rebuild(); }
            var up = Ui.IconButton("chevron-up", "Yukarı taşı", () => Move(-1), 15, 6); up.IsEnabled = i > 0; var dn = Ui.IconButton("chevron-down", "Aşağı taşı", () => Move(1), 15, 6); dn.IsEnabled = i >= 0 && i < o.Pages.Count - 1;
            var c = new CheckBox { IsChecked = i >= 0, IsEnabled = i < 0 || o.Pages.Count > 1, VerticalAlignment = VerticalAlignment.Center }; c.Click += (_, _) => { if (i >= 0) o.Pages.Remove(id); else o.Pages.Add(id); SettingsStore.Commit(); Rebuild(); };
            System.Windows.Automation.AutomationProperties.SetName(c, IslandPages.Title(id));
            Row(p, IslandPages.Title(id), null, Ui.Row(4, up, dn, c));
        }
    }

    void WidgetPage(Panel p)
    {
        var o = Cfg.Widgets; Note(p, "Duvar kağıdının üstünde, pencerelerin altında dururlar. Sürükleyerek taşı, sağ tıklayarak boyutunu değiştir.");
        foreach (var (k, name, hint) in new[] { (WidgetKind.Saat, "Saat ve tarih", (string?)null), (WidgetKind.Hava, "Hava durumu", Cfg.Weather.City.Length > 0 ? Cfg.Weather.City : "Önce şehrini seçmen gerekir."), (WidgetKind.Muzik, "Müzik", "Çalan parça ve denetimleri."), (WidgetKind.Not, "Notlar", "Çentikteki not defterinin aynısı.") })
        { var w = o.Items.First(x => x.Kind == k); Toggle(p, name, hint, () => w.On, v => w.On = v); }
        Head(p, "Masaüstü simgeleri");
        Toggle(p, "Boş yere çift tıklayınca gizle", "Bir daha çift tıklayınca geri gelir. Bunun için Kıyı fare tıklamalarını izler; yalnızca boş masaüstüne çift tıklamaya bakar, hiçbirini kaydetmez.", () => Cfg.HideIconsOnDoubleClick, v => Cfg.HideIconsOnDoubleClick = v);
        Head(p, "Görünüm");
        Choice(p, "Arka plan", null, () => o.Style, v => o.Style = v, false, (WidgetStyle.Kart, "Kart"), (WidgetStyle.Yalin, "Yalnızca yazı"));
        Toggle(p, "Yerlerini kilitle", "Yanlışlıkla sürüklenmesinler.", () => o.Locked, v => o.Locked = v);
    }

    void Dock(Panel p)
    {
        var o = Cfg.Dock;
        Toggle(p, "Kıyı çubuğunu kullan", "Windows görev çubuğu gizlenir, yerine bu çubuk gelir. Kapatınca, uygulamadan çıkınca ya da uygulama çökerse Windows'unki geri gelir.", () => o.Enabled, v => o.Enabled = v, true);
        if (!o.Enabled) return;
        Choice(p, "Kenar", null, () => o.Edge, v => o.Edge = v, false, (DockEdge.Alt, "Alt"), (DockEdge.Ust, "Üst"), (DockEdge.Sol, "Sol"), (DockEdge.Sag, "Sağ"));
        Choice(p, "Biçim", null, () => o.Shape, v => o.Shape = v, true, (DockShape.Yuzen, "Yüzen"), (DockShape.TamGenislik, "Kenar boyunca"));
        Choice(p, "Hizalama", null, () => o.Align, v => o.Align = v, false, (DockAlign.Bas, "Başta"), (DockAlign.Orta, "Ortada"), (DockAlign.Son, "Sonda"));
        Range(p, "Simge boyutu", null, 18, 64, 1, () => o.IconSize, v => o.IconSize = v, Px); Range(p, "İç boşluk", null, 2, 24, 1, () => o.Padding, v => o.Padding = v, Px);
        if (o.Shape == DockShape.Yuzen) { Range(p, "Köşe yuvarlaklığı", null, 0, 40, 1, () => o.Radius, v => o.Radius = v, Px); Range(p, "Kenardan uzaklık", null, 0, 40, 1, () => o.Gap, v => o.Gap = v, Px); }
        Head(p, "Davranış");
        Toggle(p, "Üstüne gelince büyüt", null, () => o.Magnify, v => o.Magnify = v, true); if (o.Magnify) Range(p, "Büyütme oranı", null, 1, 2, .05, () => o.MagnifyAmount, v => o.MagnifyAmount = v, v => $"{v:0.00}x");
        Toggle(p, "Otomatik gizle", "İmleci kenara götürünce çıkar.", () => o.AutoHide, v => o.AutoHide = v); Toggle(p, "Tüm ekranlarda göster", "Her çubuk kendi ekranındaki pencereleri gösterir.", () => o.AllMonitors, v => o.AllMonitors = v); Toggle(p, "Canlı pencere önizlemesi", "Simgenin üstüne gelince pencerenin küçük görüntüsü çıkar.", () => o.Previews, v => o.Previews = v); Toggle(p, "Okunmamış bildirim sayısı", "Simgenin köşesinde görünür, uygulamayı açınca silinir.", () => o.ShowBadges, v => o.ShowBadges = v); Toggle(p, "Pencere adlarını yaz", "Yalnızca alt ve üst kenarda.", () => o.ShowLabels, v => o.ShowLabels = v);
        Head(p, "Gruplar ve klasörler"); PinPart(p, o);
        Head(p, "Çubukta neler olsun");
        Toggle(p, "Başlat düğmesi", null, () => o.ShowStart, v => o.ShowStart = v, true);
        if (o.ShowStart) Choice(p, "Başlat simgesi", null, () => o.StartIcon, v => o.StartIcon = v, false, (StartIcon.Windows, "Mavi pencere"), (StartIcon.Vurgu, "Vurgu renginde"), (StartIcon.Izgara, "Izgara"));
        Toggle(p, "Saat ve tarih", null, () => o.ShowClock, v => o.ShowClock = v); Toggle(p, "Ses", null, () => o.ShowVolume, v => o.ShowVolume = v); Toggle(p, "Ağ", null, () => o.ShowNetwork, v => o.ShowNetwork = v);
        Toggle(p, "Pil", null, () => o.ShowBattery, v => o.ShowBattery = v); Toggle(p, "Bildirimler", null, () => o.ShowBell, v => o.ShowBell = v); Toggle(p, "Masaüstünü göster", null, () => o.ShowDesktopButton, v => o.ShowDesktopButton = v);
        if (Cfg.Modes.Count > 0) Toggle(p, "Ortam düğmesi", "Tek tıkla ortam değiştirir.", () => o.ShowModes, v => o.ShowModes = v);
        Toggle(p, "Sistem tepsisi düğmesi", "Tepsi simgelerine ulaştırır.", () => o.ShowTrayButton, v => o.ShowTrayButton = v, true);
        if (o.ShowTrayButton) Toggle(p, "Tepsi simgeleri Kıyı'da açılsın", "Kapalıyken düğme Windows görev çubuğunu 8 saniyeliğine gösterir.", () => o.TrayIcons, v => o.TrayIcons = v);
    }

    void Start(Panel p)
    {
        var o = Cfg.Start;
        Choice(p, "Başlat düğmesi neyi açsın", "Klavyedeki Windows tuşunu Kısayollar sayfasından ayrıca seçebilirsin.", () => o.Mode, v => o.Mode = v, false, (StartMode.Kiyi, "Kıyı Başlat"), (StartMode.Windows, "Windows Başlat"));
        Range(p, "Genişlik", null, 420, 900, 10, () => o.Width, v => o.Width = v, Px); Range(p, "Yükseklik", null, 400, 900, 10, () => o.Height, v => o.Height = v, Px); Range(p, "Sütun sayısı", null, 4, 9, 1, () => o.Columns, v => o.Columns = (int)v, v => $"{v:0}");
        Toggle(p, "Aramada dosyaları göster", "Windows'un kendi arama dizinini kullanır, bilgisayarından dışarı bir şey gitmez.", () => o.FileSearch, v => o.FileSearch = v);
        Toggle(p, "Aramada web seçeneğini göster", "Google araması yalnızca sen seçince açılır.", () => o.WebSearch, v => o.WebSearch = v);
        Toggle(p, "Aramada döviz çevir", "\"50 dolar\" yazınca Merkez Bankası'nın günlük kuru indirilir. Yazdığın tutar gönderilmez.", () => o.Currency, v => o.Currency = v);
        Toggle(p, "Son kapatılan uygulamalar", "Uygulama yeniden açılır, içindeki belge geri gelmez. Liste diske yazılmaz.", () => o.Recent, v => o.Recent = v);
        Head(p, "Hazır metinler ve bağlantılar"); SnipPart(p);
        var b = Ui.Button("Başlat'ı aç", () => _app.ToggleStart(null, true), "Primary"); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 14, 0, 0); p.Children.Add(b);
    }

    void Notify(Panel p)
    {
        var o = Cfg.Notifications;
        if (_app.Notices.Problem != null) Note(p, "Windows bildirimleri şu an okunamıyor: " + _app.Notices.Problem);
        Toggle(p, "Bildirimleri çentikte göster", null, () => o.ShowInIsland, v => o.ShowInIsland = v); Range(p, "Ekranda kalma süresi", null, 2, 20, 1, () => o.Seconds, v => o.Seconds = v, v => $"{v:0} sn");
        Toggle(p, "İçeriği gizle", "Yalnızca uygulamanın adı görünür.", () => o.HideContent, v => o.HideContent = v); Toggle(p, "Sessiz mod", "Bildirimler listeye düşer, çentik açılmaz.", () => o.Quiet, v => o.Quiet = v);
        var t = Ui.Button("Örnek bildirim göster", _app.TestNotice, "Soft"); t.HorizontalAlignment = HorizontalAlignment.Left; t.Margin = new Thickness(0, 6, 0, 0); p.Children.Add(t);
        Head(p, "Windows'un kendi baloncuğu");
        Choice(p, "Baloncuk", null, () => o.WindowsBanner, v => o.WindowsBanner = v, true, (BannerMode.Windows, "Olduğu gibi"), (BannerMode.Tasi, "Yerini değiştir"), (BannerMode.Gizle, "Gizle"));
        if (o.WindowsBanner == BannerMode.Tasi) Choice(p, "Konum", null, () => o.BannerCorner, v => o.BannerCorner = v, false, (Corner.SolUst, "Sol üst"), (Corner.OrtaUst, "Orta üst"), (Corner.SagUst, "Sağ üst"), (Corner.SolAlt, "Sol alt"), (Corner.OrtaAlt, "Orta alt"), (Corner.SagAlt, "Sağ alt"));
        if (o.WindowsBanner == BannerMode.Gizle && !o.ShowInIsland) Note(p, "Dikkat: çentik bildirimleri de kapalı, yeni bildirimleri görmeyeceksin.");
        Head(p, "Susturulan uygulamalar");
        if (o.MutedApps.Count == 0) Note(p, "Yok. Çentikteki bildirim listesinden bir uygulamayı susturabilirsin.");
        foreach (var id in o.MutedApps.ToList()) Row(p, _app.Catalog.NameOf(id) ?? id, null, Ui.Button("Yeniden göster", () => { o.MutedApps.Remove(id); SettingsStore.Commit(); Rebuild(); }, "Soft"));
    }

    void Extras(Panel p)
    {
        Head(p, "Takvim"); Note(p, "Google Takvim, Outlook ya da iCloud'un verdiği .ics adresini yapıştır. Kıyı takvimini yalnızca okur. Adres gizli olduğu için dışa aktarılan ayarlara girmez.");
        foreach (var c in _app.Data.Data.Calendars.ToList()) Row(p, c.Name, _app.Calendar.Failed(c) ? "Okunamadı, birkaç dakikada bir yeniden denenir." : "Bağlı", Ui.Button("Kaldır", () => { _app.Calendar.Remove(c); Rebuild(); }, "Soft"));
        var link = new TextBox { Tag = "https://… .ics adresi", FontSize = 13, MaxLength = 2000 }; var said = Ui.Text("", 12.5, "Dim"); said.TextWrapping = TextWrapping.Wrap; said.Margin = new Thickness(2, 5, 0, 0); bool adding = false;
        async void AddCal()
        {
            if (adding) return; if (CalendarService.Clean(link.Text) is not { } url) { said.Text = "Adres https:// ya da webcal:// ile başlamalı."; return; }
            if (_app.Data.Data.Calendars.Any(x => x.Url == url)) { said.Text = "Bu takvim zaten bağlı."; return; } adding = true; said.Text = "Kontrol ediliyor…";
            try
            {
                var t = await CalendarService.Download(url); var name = System.Text.RegularExpressions.Regex.Match(t, @"^X-WR-CALNAME[^:\r\n]*:(.+?)\r?$", System.Text.RegularExpressions.RegexOptions.Multiline).Groups[1].Value.Trim();
                _app.Data.Data.Calendars.Add(new CalLink { Url = url, Name = name.Length > 0 ? name : new Uri(url).Host }); _app.Data.Touch(); _app.Calendar.Refresh(); Rebuild();
            }
            catch (Exception e) when (Web.Expected(e)) { said.Text = e is FormatException ? "Bu adres bir takvim dosyası vermiyor. Adresin .ics bağlantısı olduğundan emin ol." : "Takvime ulaşılamadı. Adresi ve internet bağlantını kontrol et."; }
            finally { adding = false; }
        }
        link.KeyDown += (_, e) => { if (e.Key == Key.Enter) AddCal(); }; var plus = Ui.Button("Ekle", AddCal, "Primary"); plus.Margin = new Thickness(8, 0, 0, 0); p.Children.Add(Ui.Cols("*,auto", link, plus)); p.Children.Add(said);
        Choice(p, "Etkinlikten önce haber ver", null, () => Cfg.CalendarLead, v => Cfg.CalendarLead = v, false, (0, "Kapalı"), (5, "5 dk"), (10, "10 dk"), (30, "30 dk"));
        var o = Cfg.Weather; Head(p, "Hava durumu");
        Row(p, o.City.Length > 0 ? o.City : "Şehir seçilmedi", o.City.Length > 0 ? _app.Weather.Now is { } n ? $"{WeatherFeeds.Deg(n.Temp)}, {WeatherFeeds.Describe(n.Code, n.Day).Text.ToLower(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"))}" : _app.Weather.Problem ?? "Yükleniyor" : "Konumun tahmin edilmez, şehrini sen seçersin.",
            o.City.Length > 0 ? Ui.Button("Kaldır", () => { o.City = ""; Cfg.Island.Pages.Remove("hava"); if (Cfg.Island.Pages.Count == 0) Cfg.Island.Pages.AddRange(IslandPages.Default); SettingsStore.Commit(); Rebuild(); }, "Soft") : new Border());
        var box = new TextBox { Tag = "Şehir ya da ilçe adı", FontSize = 13, MaxLength = 60 }; var list = new StackPanel { Margin = new Thickness(0, 6, 0, 0) }; bool busy = false;
        async void Search()
        {
            var q = box.Text.Trim(); if (q.Length < 2 || busy) return; busy = true; list.Children.Clear(); list.Children.Add(Ui.Text("Aranıyor…", 12.5, "Dim"));
            List<City>? l = null; try { l = await WeatherService.Find(q); } catch (Exception e) when (Web.Expected(e)) { Log.Write("şehir araması", e); }
            busy = false; list.Children.Clear(); if (l == null || l.Count == 0) { list.Children.Add(Ui.Text(l == null ? "Arama yapılamadı. İnternet bağlantını kontrol et." : "Bu adla bir yer bulunamadı.", 12.5, "Dim")); return; }
            foreach (var c in l)
            {
                var b = Ui.Button(Ui.Row(8, Ui.Icon("map-pin", 15, "Accent"), Ui.Text(c.Name, 13, "Text", FontWeights.SemiBold), Ui.Text(c.Region, 12.5, "Dim")), () =>
                {
                    o.City = c.Name; o.Lat = c.Lat; o.Lon = c.Lon; if (!Cfg.Island.Pages.Contains("hava")) Cfg.Island.Pages.Add("hava"); SettingsStore.Commit(); Rebuild();
                }, "Soft"); b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 0, 0, 4); list.Children.Add(b);
            }
        }
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Search(); }; var go = Ui.Button("Ara", Search, "Primary"); go.Margin = new Thickness(8, 0, 0, 0); p.Children.Add(Ui.Cols("*,auto", box, go)); p.Children.Add(list);
        if (o.City.Length > 0) Toggle(p, "Kapalı çentikte de göster", "Saatin yanında sıcaklık görünür.", () => o.InIsland, v => o.InIsland = v);
        Head(p, "Şarkı sözü"); var i = Cfg.Island;
        Toggle(p, "Eşzamanlı şarkı sözü", "Çalan şarkının adı ve sanatçısı LRCLIB'e gönderilir. Söz bulunursa müzik sayfasında şarkıyla birlikte ilerler.", () => i.Lyrics, v => i.Lyrics = v);
        Note(p, "Kaynaklar: Open-Meteo.com (CC BY 4.0) ve LRCLIB.");
    }

    void Keys(Panel p)
    {
        void Hot(string title, string hint, Func<string> get, Action<string> set)
        {
            var t = new TextBox { Text = get(), IsReadOnly = true, Width = 190, Tag = "Kısayol yok", FontSize = 13 };
            // Kutu odaktayken kısayollar askıda: yoksa basılan tuş kutuya değil uygulamaya gider.
            t.GotKeyboardFocus += (_, _) => _app.SuspendHotkeys(true); t.LostKeyboardFocus += (_, _) => _app.SuspendHotkeys(false);
            t.PreviewKeyDown += (_, e) =>
            {
                var k = e.Key == Key.System ? e.SystemKey : e.Key; if (k == Key.Tab) return; e.Handled = true;
                if (k is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
                if (k is Key.Back or Key.Delete) { set(""); t.Text = ""; SettingsStore.Commit(); Rebuild(); return; }
                var m = new List<string>(); var mod = Keyboard.Modifiers; if (mod.HasFlag(ModifierKeys.Control)) m.Add("Ctrl"); if (mod.HasFlag(ModifierKeys.Alt)) m.Add("Alt"); if (mod.HasFlag(ModifierKeys.Shift)) m.Add("Shift"); if (mod.HasFlag(ModifierKeys.Windows)) m.Add("Win");
                if (m.Count == 0) return; m.Add(k.ToString()); set(string.Join("+", m)); SettingsStore.Commit(); Rebuild();
            };
            var why = _app.HotkeyProblem(get()); Row(p, title, why ?? hint, t);
        }
        Note(p, "Kutuya tıkla ve yeni kısayola bas. Silmek için Backspace.");
        Hot("Başlat ve arama", "Kıyı Başlat panelini açar.", () => Cfg.Hotkeys.Search, v => Cfg.Hotkeys.Search = v); Hot("Çentiği aç/kapat", "Her uygulamadan çalışır.", () => Cfg.Hotkeys.Island, v => Cfg.Hotkeys.Island = v);
        Head(p, "Windows tuşu"); var h = Cfg.Hotkeys;
        Toggle(p, "Windows tuşu Kıyı Başlat'ı açsın", "Win+E, Win+D gibi birleşimler eskisi gibi çalışır.", () => h.WinKey, v => h.WinKey = v);
        Toggle(p, "Win+1…9 çubuktaki uygulamaları açsın", Cfg.Dock.Enabled ? "Kıyı çubuğundaki sıraya göre." : "Kıyı çubuğu açıkken çalışır.", () => h.WinNumbers, v => h.WinNumbers = v);
        Note(p, "Bu ikisi için Kıyı klavyeyi dinler. Yalnızca Windows tuşuna ve onunla basılan rakamlara bakar, bastığın hiçbir tuşu kaydetmez ya da göndermez.");
    }

    void General(Panel p)
    {
        if (_app.Updates.Ready is { } nv) Row(p, $"Kıyı {nv} hazır", "Ayarların ve notların aynen kalır. Kıyı birkaç saniyeliğine kapanıp yeni sürümle açılır.", Ui.Button("Şimdi güncelle", _app.Updates.Install, "Primary"));
        Toggle(p, "Windows ile başlat", null, () => WindowsActions.Autostart, v => WindowsActions.Autostart = v);
        Toggle(p, "Windows'un Başlat menüsünde göster", "Çıktıktan sonra Kıyı'yı oradan yeniden açabilirsin.", () => WindowsActions.StartMenu, v => WindowsActions.StartMenu = v);
        Head(p, "Güncelleme");
        if (Updater.Installed)
        {
            Toggle(p, "Kendiliğinden güncelle", "Yeni sürüm arka planda iner, bilgisayar boştayken kurulur.", () => Cfg.AutoUpdate, v => Cfg.AutoUpdate = v);
            Row(p, "Sürüm " + Updater.Current, _app.Updates.Status.Length > 0 ? _app.Updates.Status : null, Ui.Button("Yeni sürüme bak", _app.Updates.Check, "Soft"));
        }
        else Row(p, "Sürüm " + Updater.Current, "Bu kopya kurulumla gelmediği için kendini güncelleyemez.", Ui.Button("Kurulumu indir", () => _app.Report(WindowsActions.Open(ReleaseFeed.Page)), "Soft"));
        Head(p, "Ayarlarını taşı");
        var ex = Ui.Button("Dışa aktar", () =>
        {
            var d = new Microsoft.Win32.SaveFileDialog { FileName = "kiyi-ayarlar.json", Filter = "Kıyı ayarları|*.json" };
            if (d.ShowDialog(this) == true) try { File.WriteAllText(d.FileName, SettingsStore.Export()); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { MessageBox.Show(this, "Kaydedilemedi: " + e.Message, "Kıyı"); }
        }, "Soft");
        var im = Ui.Button("İçe aktar", () =>
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "Kıyı ayarları|*.json" }; if (d.ShowDialog(this) != true) return;
            try { SettingsStore.Replace(SettingsStore.Parse(File.ReadAllText(d.FileName))); Rebuild(); } catch (Exception e) when (e is IOException or System.Text.Json.JsonException or UnauthorizedAccessException) { MessageBox.Show(this, "Bu dosya okunamadı: " + e.Message, "Kıyı"); }
        }, "Soft");
        Row(p, "Ayar dosyası", "Tema, çentik, çubuk ve kısayolların hepsi. Notların dahil değildir.", Ui.Row(8, ex, im));
        Row(p, "Veri klasörü", SettingsStore.Folder, Ui.Button("Klasörü aç", () => _app.Report(WindowsActions.Open(SettingsStore.Folder)), "Soft"));
        Row(p, "Varsayılana dön", "Sabitlediğin uygulamalar ve ortamların kalır.", Ui.Button("Sıfırla", () =>
        {
            if (MessageBox.Show(this, "Tüm görünüm ve davranış ayarları varsayılana dönsün mü?", "Kıyı", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            var n = new Settings { FirstRunDone = true }; n.Dock.Pins = Cfg.Dock.Pins; n.Dock.PinsSeeded = true; n.Start.Pins = Cfg.Start.Pins; n.Modes = Cfg.Modes; n.Wallpaper.Folder = Cfg.Wallpaper.Folder; SettingsStore.Replace(n); Rebuild();
        }, "Soft"));
        Head(p, "Hakkında"); Note(p, $"Kıyı {typeof(App).Assembly.GetName().Version?.ToString(3)}. Hesap istemez, kişisel veri göndermez. İnternete yalnızca kullandığın özellikler bağlanır: duvar kağıdı (Wallhaven, Bing, Coverr), şehir seçtiysen hava durumu (Open-Meteo), açtıysan şarkı sözü (LRCLIB), aramaya para tutarı yazınca kur (Merkez Bankası), eklediysen takvim adresin, güncelleme için GitHub. Simgeler: Lucide (ISC). Sistem tepsisi: ManagedShell (Apache 2.0).");
        var q = Ui.Button("Kıyı'dan çık", _app.Quit, "Soft"); q.HorizontalAlignment = HorizontalAlignment.Left; q.Margin = new Thickness(0, 8, 0, 0); p.Children.Add(q);
    }
}
