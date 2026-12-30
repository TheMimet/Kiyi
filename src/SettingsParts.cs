using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Kiyi.UI;

/// <summary>Ortamlar, gruplar, hazır metinler ve hareketli duvar kağıdı ayarları.</summary>
public sealed partial class SettingsWindow
{
    static TextBox NameBox(string text, string tag, Action<string> set, double w = 190)
    {
        var t = new TextBox { Text = text, Tag = tag, Width = w, FontSize = 13, MaxLength = 40 };
        void Done() { var v = t.Text.Trim(); if (v.Length == 0) t.Text = text; else if (v != text) { text = v; set(v); } }
        t.LostKeyboardFocus += (_, _) => Done(); t.KeyDown += (_, e) => { if (e.Key == Key.Enter) Done(); }; return t;
    }

    // ---- Ortamlar ----
    void ModePage(Panel p)
    {
        Note(p, "Bir ortam temayı, duvar kağıdı kategorisini, çubuktaki uygulamaları, masaüstü araçlarını, otomatik gizlemeyi ve sessiz modu birlikte saklar. Ortam açıkken yaptığın değişiklikler o ortama yazılır.");
        foreach (var m in Cfg.Modes.ToList())
        {
            bool on = m.Id == Cfg.Mode; var icon = Ui.IconButton(m.Icon, "Simgeyi değiştir", () => { m.Icon = Modes.Icons[(Array.IndexOf(Modes.Icons, m.Icon) + 1) % Modes.Icons.Length]; SettingsStore.Commit(); Rebuild(); }, 20, 9);
            icon.SetResourceReference(ForegroundProperty, on ? "AccentBrush" : "TextBrush"); var sw = Ui.Row(-5); sw.Margin = new Thickness(12, 0, 0, 0); sw.VerticalAlignment = VerticalAlignment.Center;
            foreach (var c in on ? new[] { Cfg.Look.Background, Cfg.Look.Accent } : new[] { m.Background, m.Accent }) { var d = new System.Windows.Shapes.Ellipse { Width = 18, Height = 18, Fill = new SolidColorBrush(Theme.C(c)), StrokeThickness = 1, Margin = new Thickness(sw.Children.Count > 0 ? -5 : 0, 0, 0, 0) }; d.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "TrackBrush"); sw.Children.Add(d); }
            var name = NameBox(m.Name, "Ortamın adı", v => { m.Name = v; SettingsStore.Commit(); }, 170); var go = on ? Ui.Button("Açık", () => { }, "Soft") : Ui.Button("Geç", () => { _app.SwitchMode(m.Id); Rebuild(); }, "Primary"); go.IsEnabled = !on; go.MinWidth = 64;
            var del = Ui.IconButton("trash-2", "Ortamı sil", () => { if (MessageBox.Show(this, $"\"{m.Name}\" ortamı silinsin mi?", "Kıyı", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return; Cfg.Modes.Remove(m); _app.Wallpapers.ForgetMode(m.Id); SettingsStore.Commit(); Rebuild(); }, 16, 8); del.IsEnabled = !on || Cfg.Modes.Count == 1;
            var g = Ui.Cols("auto,auto,auto,*,auto,auto", icon, name, sw, new Border(), go, del); g.Margin = new Thickness(0, 4, 0, 4); p.Children.Add(g);
        }
        bool ready = new[] { "İş", "Oyun", "Film" }.All(n => Cfg.Modes.Any(m => m.Name == n));
        var add = Ui.Button("İş, Oyun ve Film'i ekle", () => { Modes.AddReady(Cfg, n => Theme.Presets.FirstOrDefault(t => t.Name == n) is { } t ? (t.Background, t.Text, t.Accent) : null); SettingsStore.Commit(); Rebuild(); }, "Primary"); add.Visibility = ready ? Visibility.Collapsed : Visibility.Visible;
        var own = Ui.Button("Şu anki halden yeni ortam", () => { Modes.Add(Cfg, $"Ortam {Cfg.Modes.Count(m => m.Name.StartsWith("Ortam")) + 1}", "layers"); SettingsStore.Commit(); Rebuild(); }, "Soft"); own.IsEnabled = Cfg.Modes.Count < 12;
        var row = ready ? Ui.Row(0, own) : Ui.Row(8, add, own); row.Margin = new Thickness(0, 12, 0, 8); row.HorizontalAlignment = HorizontalAlignment.Left; p.Children.Add(row);
        Note(p, Cfg.Modes.Count == 0 ? "İlk eklediğinde şu anki görünümün \"Günlük\" adıyla saklanır, istediğin an ona dönersin." : "Ortamı buradan, çubuktaki ortam düğmesinden, tepsi menüsünden ya da Başlat'ta adını yazarak değiştirebilirsin.");
    }

    // ---- Çubuktaki gruplar ve klasörler ----
    void PinPart(Panel p, DockOptions o)
    {
        void Save() { SettingsStore.Commit(); Rebuild(); }
        Note(p, "Grup, tek tıkla birkaç uygulamayı birden açar. Klasöre tıklayınca içindekiler listelenir. Çubukta bir uygulamaya sağ tıklayarak da gruba ekleyebilir, bir klasörü çubuğun boş yerine sürükleyebilirsin.");
        foreach (var g in o.Pins.Where(x => x.Kind == PinKind.Grup).ToList())
        {
            var box = Ui.Col(0); var del = Ui.IconButton("trash-2", "Grubu sil", () => { o.Pins.Remove(g); Save(); }, 16, 8);
            box.Children.Add(Ui.Cols("auto,*,auto", NameBox(g.Name, "Grubun adı", v => { g.Name = v; SettingsStore.Commit(); }), new Border(), del));
            var w = new WrapPanel { Margin = new Thickness(0, 8, 0, 2) };
            foreach (var a in g.Apps!.ToList()) { var i = new Image { Width = 18, Height = 18 }; IconService.Get(a.Path, a.AppId, default, s => i.Source = s); var t = Ui.Text(a.Name, 12.5); t.Margin = new Thickness(7, 0, 0, 0); var x = Ui.Icon("x", 11, "Dim"); x.Margin = new Thickness(8, 0, 0, 0); var b = Ui.Button(Ui.Row(0, i, t, x), () => { g.Apps!.Remove(a); if (g.Apps.Count == 0) o.Pins.Remove(g); Save(); }, "Soft", a.Name + ": gruptan çıkar"); b.Margin = new Thickness(0, 0, 6, 6); b.Padding = new Thickness(9, 6, 9, 6); w.Children.Add(b); }
            box.Children.Add(w); box.Children.Add(AppPicker(a => { if (!g.Apps!.Any(x => Logic.SameApp(x, a.AppId, a.Path))) g.Apps!.Add(a); Save(); }, "Bu gruba uygulama ekle")); var c = Ui.Card(box); c.Margin = new Thickness(0, 4, 0, 6); p.Children.Add(c);
        }
        foreach (var f in o.Pins.Where(x => x.Kind == PinKind.Klasor).ToList()) Row(p, f.Name, f.Path, Ui.Button("Kaldır", () => { o.Pins.Remove(f); Save(); }, "Soft"));
        var make = Ui.Col(6, Ui.Text("Yeni grup için ilk uygulamayı seç", 12.5, "Dim"), AppPicker(a => { o.Pins.Add(new PinnedApp { Kind = PinKind.Grup, Name = DockWindow.NewGroupName(), Apps = new() { a } }); Save(); }, "Uygulama adı yaz")); make.Margin = new Thickness(0, 6, 0, 8); p.Children.Add(make);
        var down = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        var pick = Ui.Button("Klasör seç", () => { var d = new Microsoft.Win32.OpenFolderDialog { Title = "Çubuğa sabitlenecek klasör" }; if (d.ShowDialog(this) == true && DockWindow.PinFolder(d.FolderName)) Save(); }, "Soft"); var row = new StackPanel { Orientation = Orientation.Horizontal };
        if (Directory.Exists(down) && o.Pins.All(x => x.Kind != PinKind.Klasor || !x.Path.Equals(down, StringComparison.OrdinalIgnoreCase))) row.Children.Add(new Border { Margin = new Thickness(0, 0, 8, 0), Child = Ui.Button("İndirilenler'i ekle", () => { if (DockWindow.PinFolder(down)) { o.Pins[^1].Name = "İndirilenler"; Save(); } }, "Soft") });
        row.Children.Add(pick); Row(p, "Klasör sabitle", null, row);
    }
    /// <summary>Yazdıkça eşleşen uygulamaları gösterir.</summary>
    FrameworkElement AppPicker(Action<PinnedApp> pick, string tag)
    {
        var box = new TextBox { Tag = tag, FontSize = 13, MaxLength = 60 }; var list = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) }; PinnedApp? first = null;
        box.TextChanged += (_, _) =>
        {
            list.Children.Clear(); first = null;
            foreach (var a in _app.Catalog.All.Select(a => (a, s: Logic.Score(box.Text, a.Name))).Where(x => x.s > 0).OrderByDescending(x => x.s).Take(6).Select(x => x.a)) { first ??= a; var i = new Image { Width = 18, Height = 18 }; IconService.Get(a.Path, a.AppId, default, s => i.Source = s); var t = Ui.Text(a.Name, 12.5); t.Margin = new Thickness(7, 0, 0, 0); var b = Ui.Button(Ui.Row(0, i, t), () => pick(a), "Soft"); b.Margin = new Thickness(0, 0, 6, 6); b.Padding = new Thickness(9, 6, 11, 6); list.Children.Add(b); }
        };
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter && first != null) pick(first); }; return Ui.Col(0, box, list);
    }

    // ---- Hazır metinler ----
    void SnipPart(Panel p)
    {
        var d = _app.Data; var l = d.Data.Snips; Note(p, "Başlat'ta kısa adını yazınca metin kopyalanır, site ise açılır. Örneğin \"iban\", \"adres\" ya da \"okul\". Bu bilgisayarda kalır, dışa aktarılan ayarlara girmez. Parola yazma: şifrelenmeden saklanır.");
        foreach (var s in l.ToList())
        {
            var one = string.Join(" ", s.Text.Split((char[]?)null, 30, StringSplitOptions.RemoveEmptyEntries));
            Row(p, s.Name, (Finder.Link(s.Text) != null ? "Site: " : "Metin: ") + (one.Length > 80 ? one[..80] : one), Ui.IconButton("trash-2", "Sil", () => { l.Remove(s); d.Touch(); Rebuild(); }, 16, 8));
        }
        var name = new TextBox { Tag = "Kısa ad", FontSize = 13, MaxLength = 40, VerticalAlignment = VerticalAlignment.Top }; var text = new TextBox { Tag = "Metin ya da site adresi", FontSize = 13, MaxLength = 5000, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 120, Margin = new Thickness(8, 0, 8, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        void Add() { var n = name.Text.Trim(); var t = text.Text.Trim(); if (n.Length == 0) { name.Focus(); return; } if (t.Length == 0) { text.Focus(); return; } l.RemoveAll(x => x.Name.Equals(n, StringComparison.CurrentCultureIgnoreCase)); l.Add(new Snip { Name = n, Text = t }); d.Touch(); Rebuild(); }
        var add = Ui.Button("Ekle", Add, "Primary"); add.VerticalAlignment = VerticalAlignment.Top; var g = Ui.Cols("150,*,auto", name, text, add); g.Margin = new Thickness(0, 6, 0, 4); p.Children.Add(g);
    }

    // ---- Hareketli duvar kağıdı ----
    string _liveCat = "sehir"; int _livePg = 1; readonly Dictionary<string, (TextBlock Label, FrameworkElement Box)> _loadMarks = new();
    void OnLoad()
    {
        if (_id != "duvar" || !_live) return; var v = _app.Videos;
        foreach (var (id, m) in _loadMarks) { bool on = v.Loading == id; m.Box.Visibility = on || id == v.Current ? Visibility.Visible : Visibility.Collapsed; m.Label.Text = on ? $"İndiriliyor %{v.Progress * 100:0}" : "Oynuyor"; }
    }
    public void ShowLive() { _live = true; Rebuild(); }
    void LiveWalls(Panel p)
    {
        var o = Cfg.Wallpaper; var vs = _app.Videos; var state = Ui.Text("", 12.5, "Dim"); state.TextWrapping = TextWrapping.Wrap; state.Margin = new Thickness(0, 6, 0, 0);
        var off = Ui.Button("Kapat", () => { vs.Cancel(); o.Video = ""; SettingsStore.Commit(); Rebuild(); }, "Soft"); void Mark() => off.Visibility = o.Video.Length > 0 ? Visibility.Visible : Visibility.Collapsed; Mark();
        async void Do(Func<Task<string?>> f) { state.Text = "Video indiriliyor…"; var err = await f(); if (err is "") return; Mark(); state.Text = err ?? "Masaüstünde oynuyor."; _app.Settle(TimeSpan.FromSeconds(8)); }
        var next = Ui.Button("Yeni bir tane getir", () => { if (vs.Loading.Length == 0) { if (_liveCat != VideoFeeds.Favorites) { o.VideoCategory = _liveCat; SettingsStore.Commit(); } Do(vs.Next); } }, "Primary");
        var pick = Ui.Button("Kendi videom", () => { var d = new Microsoft.Win32.OpenFileDialog { Title = "Hareketli duvar kağıdı", Filter = "Video|*.mp4;*.m4v;*.mov;*.wmv;*.mkv;*.webm;*.avi|Bütün dosyalar|*.*" }; if (d.ShowDialog(this) != true) return; vs.Cancel(); o.Video = d.FileName; SettingsStore.Commit(); Rebuild(); }, "Soft");
        var row = Ui.Row(8, next, pick, off); row.HorizontalAlignment = HorizontalAlignment.Left; row.Margin = new Thickness(0, 6, 0, 0); p.Children.Add(row); p.Children.Add(state);
        Note(p, _app.Video.Problem ?? "Sessizce, simgelerin arkasında döner. Tam ekranda, ekran kilitliyken ve uzun süre başında değilken durur.");
        Toggle(p, "Kendiliğinden değişsin", "Seçkiden aldığın video, aynı kategoriden bir başkasıyla değişir. Kendi videona dokunulmaz.", () => o.VideoAuto, v => o.VideoAuto = v, true);
        if (o.VideoAuto) Choice(p, "Ne sıklıkla", null, () => o.VideoMinutes, v => o.VideoMinutes = v, false, new[] { 60, 180, 1440 }.Select(m => (m, WallpaperFeeds.Interval(m))).ToArray());
        Toggle(p, "Pilde de oynat", "Kapalıyken fiş çekilince durur.", () => o.VideoOnBattery, v => o.VideoOnBattery = v);

        Head(p, "Seçki"); var body = new StackPanel(); p.Children.Add(Chips(VideoFeeds.All, id => id == _liveCat, id => { _liveCat = id; _livePg = 1; LiveGallery(body, Do); })); p.Children.Add(body); LiveGallery(body, Do);
        Note(p, "Videolar Coverr'dan gelir, seçki her gün yenilenir. İndirilen son birkaç video bilgisayarında kalır. Sağ tıklayınca kaynağı açabilirsin.");
        p.Children.Add(Ui.Row(0, Ui.Button("Videos by Coverr", () => _app.Report(WindowsActions.Open("https://coverr.co")), "Soft")));
    }
    async void LiveGallery(StackPanel body, Action<Func<Task<string?>>> apply)
    {
        int gen = ++_wallGen; var vs = _app.Videos; _loadMarks.Clear(); body.Children.Clear(); var wait = Ui.Text("Yükleniyor…", 13, "Dim"); wait.Margin = new Thickness(0, 14, 0, 14); body.Children.Add(wait); List<LiveItem> items;
        try { items = await vs.List(_liveCat); }
        catch (Exception e) when (e is System.Net.Http.HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or IOException)
        {
            if (gen != _wallGen) return; body.Children.Clear(); var x = Ui.Empty("wifi-off", "Seçki yüklenemedi", "İnternet bağlantını kontrol edip yeniden dene."); x.Margin = new Thickness(0, 14, 0, 0); var again = Ui.Button("Yeniden dene", () => LiveGallery(body, apply), "Soft"); again.HorizontalAlignment = HorizontalAlignment.Center; again.Margin = new Thickness(0, 12, 0, 12); body.Children.Add(x); body.Children.Add(again); return;
        }
        if (gen != _wallGen) return; body.Children.Clear();
        if (items.Count == 0) { var x = _liveCat == VideoFeeds.Favorites ? Ui.Empty("heart", "Henüz favorin yok", "Beğendiğin videonun köşesindeki kalbe bas.") : Ui.Empty("video", "Bu kategoride video yok"); x.Margin = new Thickness(0, 14, 0, 14); body.Children.Add(x); return; }
        const int per = 24; int last = (items.Count + per - 1) / per; _livePg = Math.Clamp(_livePg, 1, last); items = items.Skip((_livePg - 1) * per).Take(per).ToList();
        var g = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(-4, 6, -4, 4) }; var load = new List<(LiveItem, Border)>();
        foreach (var v in items)
        {
            var pic = new Border { CornerRadius = new CornerRadius(9) }; pic.SetResourceReference(Border.BackgroundProperty, "FaintBrush"); pic.SizeChanged += (_, e) => { if (e.WidthChanged) pic.Height = Math.Round(e.NewSize.Width * .6); };
            var b = Ui.Button(pic, () => { if (vs.Loading == v.Id) { vs.Cancel(); return; } if (_liveCat != VideoFeeds.Favorites) Cfg.Wallpaper.VideoCategory = _liveCat; apply(() => vs.Apply(v)); }, null, v.Title.Length > 0 ? v.Title : "Masaüstünde oynat"); b.Padding = new Thickness(4); b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            var heart = new Button(); void Paint() { bool on = vs.IsFavorite(v); heart.Content = Ui.Icon("heart", 15, on ? "Accent" : "Text"); heart.ToolTip = on ? "Favorilerden çıkar" : "Favorilere ekle"; System.Windows.Automation.AutomationProperties.SetName(heart, (string)heart.ToolTip); }
            heart.Click += (_, e) => { e.Handled = true; vs.ToggleFavorite(v); Paint(); }; Paint(); heart.Padding = new Thickness(6); heart.SetResourceReference(BackgroundProperty, "BgBrush"); heart.HorizontalAlignment = HorizontalAlignment.Right; heart.VerticalAlignment = VerticalAlignment.Top; heart.Margin = new Thickness(0, 10, 10, 0);
            Border Badge(FrameworkElement c, HorizontalAlignment a) { var x = new Border { CornerRadius = new CornerRadius(6), Padding = new Thickness(7, 3, 7, 3), Margin = new Thickness(10, 0, 10, 10), HorizontalAlignment = a, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false, Child = c }; x.SetResourceReference(Border.BackgroundProperty, "BgBrush"); return x; }
            var mark = Ui.Text("", 11.5); var box = Badge(mark, HorizontalAlignment.Left); _loadMarks[v.Id] = (mark, box);
            if (v.Page.Length > 0) { var m = new ContextMenu(); m.Items.Add(Ui.Item("Kaynak sayfasını aç", () => _app.Report(WindowsActions.Open(v.Page)))); b.ContextMenu = m; }
            var cell = new Grid(); cell.Children.Add(b); cell.Children.Add(heart); cell.Children.Add(box); if (v.Seconds > 0) cell.Children.Add(Badge(Ui.Text($"{v.Seconds} sn", 11.5, "Dim"), HorizontalAlignment.Right)); g.Children.Add(cell); load.Add((v, pic));
        }
        body.Children.Add(g); OnLoad();
        if (last > 1)
        {
            var prev = Ui.IconButton("chevron-left", "Önceki sayfa", () => { _livePg--; LiveGallery(body, apply); }); prev.IsEnabled = _livePg > 1; var nx = Ui.IconButton("chevron-right", "Sonraki sayfa", () => { _livePg++; LiveGallery(body, apply); }); nx.IsEnabled = _livePg < last;
            var r = Ui.Row(8, prev, Ui.Text($"Sayfa {_livePg}", 13, "Dim"), nx); r.HorizontalAlignment = HorizontalAlignment.Center; body.Children.Add(r);
        }
        await Task.WhenAll(load.Select(async x => { var s = await WallpaperService.Preview(new Wallpaper { Thumb = x.Item1.Thumb }); if (s != null && gen == _wallGen) x.Item2.Background = new ImageBrush(s) { Stretch = Stretch.UniformToFill }; }));
    }
}
