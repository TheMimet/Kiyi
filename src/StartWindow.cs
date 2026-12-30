using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Kiyi.UI;

/// <summary>Kıyı'nın Başlat paneli: arama, sabitlenenler, tüm uygulamalar, güç düğmesi.</summary>
public sealed class StartWindow : OverlayWindow
{
    readonly App _app; readonly TextBox _box = new() { Tag = "Uygulama, dosya ya da komut ara; 12*3, 50 dolar, 5 km yaz", FontSize = 15, Padding = new Thickness(14, 10, 14, 10) };
    readonly ContentControl _body = new() { Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    readonly Border _panel = new() { CornerRadius = new CornerRadius(20), Padding = new Thickness(18), BorderThickness = new Thickness(1) };
    readonly List<(Button B, Action Run)> _hits = new(); int _sel; bool _all; DateTime _closedAt; bool _menu;
    static StartOptions O => SettingsStore.Current.Start;
    static double S => SettingsStore.Current.Look.Scale;

    public StartWindow(App app)
    {
        _app = app; Title = "Kıyı Başlat"; Content = _panel;
        _panel.SetResourceReference(Border.BackgroundProperty, "BgBrush"); _panel.SetResourceReference(Border.BorderBrushProperty, "FaintBrush");
        _box.TextChanged += (_, _) => { _sure = ""; _files.Clear(); _filesFor = ""; Fill(); _wait.Stop(); if (O.FileSearch && !_app.Demo && Logic.FileQuery(_box.Text) != null) _wait.Start(); };
        _wait.Tick += (_, _) => { _wait.Stop(); FindFiles(_box.Text.Trim()); };
        PreviewKeyDown += Keys;
        _panel.LayoutUpdated += (_, _) => { if (IsVisible) _glass?.Follow(_panel, Handle, 20); }; IsVisibleChanged += (_, _) => { if (!IsVisible) _glass?.Hide(); };
        Deactivated += (_, _) => { if (!_menu) Close_(); };
        app.Catalog.Changed += () => { if (IsVisible) Fill(); };
    }

    Glass? _glass;
    void SetGlass()
    {
        bool on = SettingsStore.Current.Look.Glass && !_app.Demo; if (on) _glass ??= new Glass(); else { _glass?.Dispose(); _glass = null; }
        _panel.SetResourceReference(Border.BackgroundProperty, _glass is { Works: true } ? "GlassBrush" : "BgBrush");
    }

    public void Toggle(DockWindow? from)
    {
        if (IsVisible) { Close_(); return; }
        if ((DateTime.UtcNow - _closedAt).TotalMilliseconds < 250) return; // düğmeye basmak zaten kapattı
        _panel.LayoutTransform = new System.Windows.Media.ScaleTransform(S, S);
        var foot = Footer(); foot.Margin = new Thickness(0, 12, 0, 0); _body.Margin = new Thickness(0, 14, 0, 0);
        if (_box.Parent is Grid g) g.Children.Clear();
        _panel.Child = Ui.Rows("auto,*,auto", _box, _body, foot);
        _all = false; _box.Clear(); Fill(); SetGlass();
        Show(); PlaceNear(from); AllowFocus(true); _box.Focus();
        _panel.Opacity = 0; Ui.Animate(_panel, OpacityProperty, 1, 130);
    }

    void PlaceNear(DockWindow? d)
    {
        var mon = d?.Monitor ?? (Native.GetCursorPos(out var c) ? Native.MonitorFromPoint(c, 2) : Native.PrimaryMonitor());
        var m = Native.MonitorInfo(mon).Monitor; double k = Native.Scale(mon), w = O.Width * S * k, h = Math.Min(O.Height * S * k, m.H * .85), pad = 10 * k;
        double x = m.L + (m.W - w) / 2, y = m.T + (m.H - h) / 2;
        if (d != null)
        {
            double r = DockWindow.Reserved * k + pad; var a = d.StartAnchor(); var e = SettingsStore.Current.Dock.Edge;
            (x, y) = e switch { DockEdge.Alt => (a.X, m.B - r - h), DockEdge.Ust => (a.X, m.T + r), DockEdge.Sol => (m.L + r, a.Y), _ => (m.R - r - w, a.Y) };
        }
        x = Math.Clamp(x, m.L + pad, Math.Max(m.L + pad, m.R - w - pad)); y = Math.Clamp(y, m.T + pad, Math.Max(m.T + pad, m.B - h - pad));
        Place(x, y, w, h);
    }

    void Close_() { if (!IsVisible) return; _closedAt = DateTime.UtcNow; Hide(); }

    readonly DispatcherTimer _wait = new() { Interval = TimeSpan.FromMilliseconds(220) }; List<string> _files = new(); string _filesFor = ""; int _fileAt;
    async void FindFiles(string q)
    {
        var l = await FileSearch.Find(q, 6); if (!IsVisible || q != _box.Text.Trim() || l.Count == 0) return;
        int sel = _sel; _files = l; _filesFor = q; Fill(); _sel = sel >= _fileAt ? Math.Min(sel + l.Count, _hits.Count - 1) : sel; Mark(); // seçili satır değişmesin
    }

    public void Type(string q) => _box.Text = q;
    void Run(Action a) { Close_(); a(); }
    void Launch(PinnedApp a) => Run(() => _app.Report(WindowsActions.Launch(a)));

    void Fill()
    {
        _hits.Clear(); _sel = 0; var q = _box.Text.Trim();
        if (q.Length > 0) { _body.Content = Ui.Scroll(Results(q)); Mark(); return; }
        var toggle = Ui.Button(Ui.Text(_all ? "Sabitlenenler" : "Tüm uygulamalar", 12.5), () => { _all = !_all; Fill(); }, "Soft");
        var head = Ui.Cols("*,auto", Ui.Text(_all ? "Tüm uygulamalar" : "Sabitlenenler", 14, "Text", FontWeights.SemiBold), toggle);
        FrameworkElement list;
        if (_all) { var p = Ui.Col(0); foreach (var a in _app.Catalog.All) p.Children.Add(Row(a)); list = _app.Catalog.All.Count == 0 ? Ui.Empty("layout-grid", "Uygulamalar yükleniyor") : Ui.Scroll(p); }
        else if (O.Pins.Count == 0) list = Ui.Empty("pin", "Henüz sabitlenen uygulama yok", "Bir uygulamaya sağ tıklayıp Başlat'a sabitleyebilirsin.");
        else
        {
            var g = new System.Windows.Controls.Primitives.UniformGrid { Columns = O.Columns, VerticalAlignment = VerticalAlignment.Top };
            foreach (var a in O.Pins)
            {
                var img = AppIcon(a, 36); var t = Ui.Text(a.Name, 12); t.HorizontalAlignment = HorizontalAlignment.Center;
                var b = Ui.Button(Ui.Col(7, img, t), () => Launch(a), null, a.Name); b.Padding = new Thickness(6, 11, 6, 9); Menu(b, a); g.Children.Add(b);
            }
            list = Ui.Scroll(g);
        }
        list.Margin = new Thickness(0, 8, 0, 0); _body.Content = !_all && O.Recent && _app.Recent.Items.Count > 0 ? Ui.Rows("auto,*,auto", head, list, RecentRow()) : Ui.Rows("auto,*", head, list);
    }

    FrameworkElement RecentRow()
    {
        var t = Ui.Text("Son kapatılanlar", 12.5, "Dim"); t.Margin = new Thickness(0, 8, 0, 4); var w = new WrapPanel { MaxHeight = 40 };
        foreach (var a in _app.Recent.Items) { var n = Ui.Text(a.Name, 12.5); n.MaxWidth = 130; n.Margin = new Thickness(8, 0, 0, 0); var b = Ui.Button(Ui.Row(0, AppIcon(a, 18), n), () => Launch(a), "Soft", a.Name + ": yeniden aç"); b.Padding = new Thickness(9, 6, 11, 6); b.Margin = new Thickness(0, 0, 6, 6); Menu(b, a); w.Children.Add(b); }
        return Ui.Col(0, t, w);
    }

    static Image AppIcon(PinnedApp a, double s) { var i = new Image { Width = s, Height = s }; IconService.Get(a.Path, a.AppId, default, x => i.Source = x); return i; }

    Button Row(PinnedApp a)
    {
        var t = Ui.Text(a.Name, 13.5); t.Margin = new Thickness(12, 0, 0, 0);
        var b = Ui.Button(Ui.Cols("auto,*", AppIcon(a, 26), t), () => Launch(a)); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new Thickness(10, 7, 10, 7); Menu(b, a); return b;
    }

    void Menu(Button b, PinnedApp a) => b.PreviewMouseRightButtonUp += (_, e) =>
    {
        e.Handled = true; var m = new ContextMenu(); m.SetResourceReference(FontFamilyProperty, "AppFont");
        var dock = SettingsStore.Current.Dock;
        PinnedApp? s = O.Pins.FirstOrDefault(p => p.AppId == a.AppId && p.Path == a.Path), d = dock.Pins.FirstOrDefault(p => Logic.SameApp(p, a.AppId, a.Path));
        m.Items.Add(Ui.Item(s == null ? "Başlat'a sabitle" : "Başlat'tan kaldır", () => { if (s == null) O.Pins.Add(a); else O.Pins.Remove(s); SettingsStore.Save(); Fill(); }));
        m.Items.Add(Ui.Item(d == null ? "Çubuğa sabitle" : "Çubuktan kaldır", () => { if (d == null) dock.Pins.Add(a); else dock.Pins.Remove(d); SettingsStore.Save(); _app.SyncDocks(); }));
        if (a.Path.Length > 0) m.Items.Add(Ui.Item("Dosya konumunu aç", () => Run(() => WindowsActions.Open("explorer.exe", $"/select,\"{a.Path}\""))));
        Open(m, b);
    };
    void Open(ContextMenu m, UIElement at) { _menu = true; m.PlacementTarget = at; m.Closed += (_, _) => { _menu = false; if (!IsActive) Close_(); }; m.IsOpen = true; }

    static readonly (string Name, string Uri, string Icon)[] Extras =
    {
        ("Windows ayarları", "ms-settings:", "settings"), ("Bluetooth ayarları", "ms-settings:bluetooth", "bluetooth"), ("Wi-Fi ve ağ ayarları", "ms-settings:network", "wifi"),
        ("Ses ayarları", "ms-settings:sound", "volume-2"), ("Ekran ayarları", "ms-settings:display", "monitor"), ("Bildirim ayarları", "ms-settings:notifications", "bell"),
        ("Uygulama kaldır", "ms-settings:appsfeatures", "trash-2"), ("Görev Yöneticisi", "taskmgr.exe", "cpu"), ("Aygıt Yöneticisi", "devmgmt.msc", "hard-drive"), ("Denetim Masası", "control.exe", "sliders-horizontal"),
    };

    string _sure = "";
    /// <summary>Aramadan çalıştırılan komutlar. Bilgisayarı kapatanlar ikinci bir Enter ister.</summary>
    IEnumerable<(string Name, string Words, string Icon, bool Ask, Action Run)> Commands()
    {
        var s = SettingsStore.Current; var n = s.Notifications; bool dark = WindowsActions.DarkMode, icons = DesktopIcons.Visible;
        yield return ("Çöpü boşalt", "geri dönüşüm kutusu çöp", "trash-2", false, () => _app.Report(WindowsActions.EmptyBin()));
        yield return ("Kilitle", "ekranı kilitle", "lock", false, () => Native.LockWorkStation());
        yield return ("Uyku", "uyut", "moon", false, () => Native.SetSuspendState(false, false, false));
        yield return ("Yeniden başlat", "restart", "power", true, () => WindowsActions.Open("shutdown.exe", "/r /t 0"));
        yield return ("Bilgisayarı kapat", "shutdown", "power", true, () => WindowsActions.Open("shutdown.exe", "/s /t 0"));
        yield return ("Oturumu kapat", "çıkış", "power", true, () => WindowsActions.Open("shutdown.exe", "/l"));
        yield return (dark ? "Açık moda geç" : "Koyu moda geç", "koyu mod karanlık tema", dark ? "sun" : "moon", false, WindowsActions.ToggleDarkMode);
        yield return (_app.Audio.Muted ? "Sesi aç" : "Sesi kapat", "sessiz", "volume-x", false, _app.Audio.ToggleMute);
        if (_app.Audio.HasMic) yield return (_app.Audio.MicMuted ? "Mikrofonu aç" : "Mikrofonu kapat", "mikrofon", "mic", false, _app.Audio.ToggleMic);
        yield return (n.Quiet ? "Bildirimleri aç" : "Bildirimleri sustur", "sessiz mod rahatsız etme", "bell-off", false, () => { n.Quiet = !n.Quiet; SettingsStore.Commit(); });
        yield return ("Ekran alıntısı", "ekran görüntüsü", "camera", false, () => WindowsActions.Open("ms-screenclip:"));
        yield return ("Sonraki duvar kağıdı", "arka plan değiştir", "image", false, _app.NextWallpaper);
        yield return (icons ? "Masaüstü simgelerini gizle" : "Masaüstü simgelerini göster", "ikonlar", "eye-off", false, DesktopIcons.Toggle);
        yield return ("Masaüstünü göster", "pencereleri küçült", "monitor", false, () => Native.Press(0x5B, 0x44));
        foreach (var m in s.Modes.Where(m => m.Id != s.Mode)) yield return (m.Name + " ortamı", "ortam", m.Icon, false, () => _app.SwitchMode(m.Id));
    }
    async void NeedRates() { if (await _app.Rates.Need() && IsVisible && Finder.Currency(_box.Text) != null) { int sel = _sel; Fill(); _sel = Math.Clamp(sel, 0, Math.Max(0, _hits.Count - 1)); Mark(); } }

    UIElement Results(string q)
    {
        var p = Ui.Col(0);
        void Add(Button b, Action run) { _hits.Add((b, run)); p.Children.Add(b); }
        Button Line(string icon, string text, string hint, Action run)
        {
            var i = Ui.Icon(icon, 19, "Accent"); i.Margin = new Thickness(3, 3, 4, 3); var c = Ui.Col(0, Ui.Text(text, 14, "Text", FontWeights.SemiBold)); if (hint.Length > 0) c.Children.Add(Ui.Text(hint, 12, "Dim")); c.Margin = new Thickness(12, 0, 0, 0);
            var b = Ui.Button(Ui.Cols("auto,*", i, c), run); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new Thickness(10, 8, 10, 8); return b;
        }
        if (Logic.Calculate(q) is { } r) { void C() => Run(() => _app.CopyText(r)); Add(Line("check", r, "Enter ile sonucu kopyala", C), C); }
        else if (Finder.Convert(q) is { } u) { void C() => Run(() => _app.CopyText(u.Result)); Add(Line("arrow-right-left", u.Result, u.Hint + ". Enter ile kopyala", C), C); }
        if (O.Currency && Finder.Currency(q) is { } cash)
        {
            if (!_app.Demo) NeedRates(); var rates = _app.Rates.Now; int put = 0;
            foreach (var to in cash.To != null ? new[] { cash.To } : cash.From == "TRY" ? new[] { "USD", "EUR" } : new[] { "TRY" })
                if (rates?.Convert(cash.Amount, cash.From, to) is { } v) { put++; var r2 = $"{v.ToString("#,0.00", System.Globalization.CultureInfo.GetCultureInfo("tr-TR"))} {(to == "TRY" ? "TL" : to)}"; void C() => Run(() => _app.CopyText(r2)); Add(Line("coins", r2, $"Merkez Bankası alış kuru, {rates.Date.ToString("d MMMM", System.Globalization.CultureInfo.GetCultureInfo("tr-TR"))}. Enter ile kopyala", C), C); }
            if (put == 0) { var t = Ui.Text(_app.Rates.Failed ? "Kur alınamadı. İnternet bağlantını kontrol et." : rates == null ? "Kur alınıyor…" : "Bu para biriminin kuru yok.", 13, "Dim"); t.Margin = new Thickness(14, 8, 10, 8); p.Children.Add(t); }
        }
        if (Finder.Timer(q) is { } span) { void Go() => Run(() => _app.Timer.Start(span, "Zamanlayıcı")); Add(Line("timer", $"{Logic.Span(span)} sayaç başlat", "Süre çentikte görünür", Go), Go); }
        foreach (var x in _app.Data.Data.Snips.Select(x => (x, s: Logic.Score(q, x.Name))).Where(x => x.s > 0).OrderByDescending(x => x.s).Take(4).Select(x => x.x))
        {
            var url = Finder.Link(x.Text); void Go() => Run(() => { if (url != null) _app.Report(WindowsActions.Open(url)); else { _app.CopyText(x.Text); if (_app.CanTell) _app.Tell("check", x.Name + " kopyalandı", "Ctrl+V ile yapıştır", 2); } });
            var one = string.Join(" ", x.Text.Split((char[]?)null, 40, StringSplitOptions.RemoveEmptyEntries)); var b = Line(url != null ? "link" : "text-quote", x.Name, (url != null ? "Aç: " : "Kopyala: ") + (one.Length > 90 ? one[..90] : one), Go);
            b.PreviewMouseRightButtonUp += (_, e) => { e.Handled = true; var m = new ContextMenu(); m.SetResourceReference(FontFamilyProperty, "AppFont"); m.Items.Add(Ui.Item("Metni kopyala", () => Run(() => _app.CopyText(x.Text)))); m.Items.Add(Ui.Item("Düzenle", () => Run(() => _app.ShowSettings("baslat")))); Open(m, b); }; Add(b, Go);
        }
        var apps = _app.Catalog.All.Select(a => (a, s: Logic.Score(q, a.Name))).Where(x => x.s > 0).OrderByDescending(x => x.s).Take(8).ToList();
        foreach (var (a, _) in apps) Add(Row(a), () => Launch(a));
        foreach (var x in Commands().Select(c => (c, s: Math.Max(Logic.Score(q, c.Name), q.Length > 2 ? Logic.Score(q, c.Words) / 2 : 0))).Where(x => x.s > 0).OrderByDescending(x => x.s).Take(4).Select(x => x.c))
        {
            void Go() { if (x.Ask && _sure != x.Name) { _sure = x.Name; int at = _sel; Fill(); _sel = Math.Min(at, _hits.Count - 1); Mark(); return; } _sure = ""; Run(x.Run); }
            Add(Line(x.Icon, _sure == x.Name ? x.Name + ": emin misin?" : x.Name, _sure == x.Name ? "Onaylamak için bir daha Enter'a bas ya da tıkla" : "Komut", Go), Go);
        }
        foreach (var x in Extras.Where(x => Logic.Score(q, x.Name) > 0).Take(3)) { void Go() => Run(() => _app.Report(WindowsActions.Open(x.Uri))); Add(Line(x.Icon, x.Name, "", Go), Go); }
        _fileAt = _hits.Count;
        if (_filesFor == q) foreach (var f in _files) { void Go() => Run(() => _app.Report(WindowsActions.Open(f))); var b = Line(System.IO.Directory.Exists(f) ? "folder" : "file-text", System.IO.Path.GetFileName(f), System.IO.Path.GetDirectoryName(f) ?? "", Go); b.ToolTip = f; b.PreviewMouseRightButtonUp += (_, e) => { e.Handled = true; var m = new ContextMenu(); m.SetResourceReference(FontFamilyProperty, "AppFont"); m.Items.Add(Ui.Item("Klasörde göster", () => Run(() => WindowsActions.Open("explorer.exe", $"/select,\"{f}\"")))); m.Items.Add(Ui.Item("Yolu kopyala", () => Run(() => _app.CopyText(f)))); Open(m, b); }; Add(b, Go); }
        if (O.WebSearch) { void W() => Run(() => _app.Report(WindowsActions.Open("https://www.google.com/search?q=" + Uri.EscapeDataString(q)))); Add(Line("search", $"\"{q}\" için web'de ara", "Google, varsayılan tarayıcıda", W), W); }
        if (_hits.Count == 0) p.Children.Add(Ui.Empty("search", "Sonuç yok"));
        return p;
    }

    void Mark() { for (int i = 0; i < _hits.Count; i++) if (i == _sel) { _hits[i].B.SetResourceReference(BackgroundProperty, "AccentSoftBrush"); _hits[i].B.BringIntoView(); } else _hits[i].B.Background = System.Windows.Media.Brushes.Transparent; }

    void Keys(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { e.Handled = true; if (_box.Text.Length > 0) _box.Clear(); else Close_(); return; }
        if (_hits.Count == 0) return;
        if (e.Key is Key.Down or Key.Up) { e.Handled = true; _sel = (_sel + (e.Key == Key.Down ? 1 : _hits.Count - 1)) % _hits.Count; Mark(); }
        else if (e.Key == Key.Enter && _box.IsKeyboardFocused) { e.Handled = true; _hits[_sel].Run(); }
    }

    FrameworkElement Footer()
    {
        var power = Ui.IconButton("power", "Güç", () => { }, 18, 9);
        power.Click += (_, _) =>
        {
            var m = new ContextMenu(); m.SetResourceReference(FontFamilyProperty, "AppFont");
            m.Items.Add(Ui.Item("Kilitle", () => Run(() => Native.LockWorkStation()))); m.Items.Add(Ui.Item("Uyku", () => Run(() => Native.SetSuspendState(false, false, false))));
            m.Items.Add(Ui.Item("Oturumu kapat", () => Run(() => WindowsActions.Open("shutdown.exe", "/l"))));
            m.Items.Add(Ui.Item("Yeniden başlat", () => Run(() => WindowsActions.Open("shutdown.exe", "/r /t 0")))); m.Items.Add(Ui.Item("Bilgisayarı kapat", () => Run(() => WindowsActions.Open("shutdown.exe", "/s /t 0"))));
            Open(m, power);
        };
        return Ui.Cols("*,auto,auto", Ui.Text(_app.Demo ? "Kullanıcı" : Environment.UserName, 13, "Dim"), Ui.IconButton("settings", "Kıyı ayarları", () => Run(() => _app.ShowSettings()), 18, 9), power);
    }
}
