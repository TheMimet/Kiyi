using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Kiyi.UI;

public sealed class SettingsWindow : Window
{
    readonly App _app; readonly StackPanel _nav = new(); readonly ContentControl _page = new() { Focusable = false };
    readonly DispatcherTimer _commit = new() { Interval = TimeSpan.FromMilliseconds(120) }; string _id = "gorunum";
    static Settings Cfg => SettingsStore.Current;

    static readonly (string Id, string Title, string Icon)[] Pages =
    {
        ("gorunum", "Görünüm", "palette"), ("centik", "Çentik", "panel-top"), ("cubuk", "Görev çubuğu", "panel-bottom"), ("baslat", "Başlat", "layout-grid"),
        ("bildirim", "Bildirimler", "bell"), ("kisayol", "Kısayollar", "keyboard"), ("genel", "Genel", "settings"),
    };

    public SettingsWindow(App app)
    {
        _app = app; Title = "Kıyı ayarları"; Width = 860; Height = 640; MinWidth = 680; MinHeight = 460; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SetResourceReference(BackgroundProperty, "SolidBrush"); SetResourceReference(FontFamilyProperty, "AppFont"); SetResourceReference(ForegroundProperty, "TextBrush"); UseLayoutRounding = true;
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/assets/kiyi.ico"));
        _commit.Tick += (_, _) => { _commit.Stop(); SettingsStore.Commit(); };
        _nav.Margin = new Thickness(14, 18, 10, 14); _nav.Width = 190;
        Content = Ui.Cols("auto,*", _nav, _page);
        SettingsStore.Changed += OnChanged; Closed += (_, _) => { SettingsStore.Changed -= OnChanged; if (_commit.IsEnabled) { _commit.Stop(); SettingsStore.Commit(); } };
        SourceInitialized += (_, _) => TitleBar();
    }
    void OnChanged() => TitleBar();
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
        switch (id) { case "gorunum": Look(p); break; case "centik": Island(p); break; case "cubuk": Dock(p); break; case "baslat": Start(p); break; case "bildirim": Notify(p); break; case "kisayol": Keys(p); break; default: General(p); break; }
        _page.Content = Ui.Scroll(p);
    }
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
        Range(p, "Opaklık", null, .3, 1, .01, () => o.Opacity, v => o.Opacity = v, Pc);
        Head(p, "Yazı ve boyut");
        Choice(p, "Yazı tipi", null, () => o.Font, v => o.Font = v, false, ("Segoe UI Variable Text", "Segoe"), ("Bahnschrift", "Bahnschrift"), ("Georgia", "Georgia"), ("Cascadia Mono", "Cascadia"));
        Range(p, "Arayüz boyutu", null, .8, 1.5, .05, () => o.Scale, v => o.Scale = v, Pc);
        Range(p, "Animasyon hızı", null, .5, 3, .1, () => o.AnimationSpeed, v => o.AnimationSpeed = v, v => $"{v:0.0}x");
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
        Toggle(p, "Otomatik gizle", "İmleci kenara götürünce çıkar.", () => o.AutoHide, v => o.AutoHide = v); Toggle(p, "Tüm ekranlarda göster", "Her çubuk kendi ekranındaki pencereleri gösterir.", () => o.AllMonitors, v => o.AllMonitors = v); Toggle(p, "Pencere adlarını yaz", "Yalnızca alt ve üst kenarda.", () => o.ShowLabels, v => o.ShowLabels = v);
        Head(p, "Çubukta neler olsun");
        Toggle(p, "Başlat düğmesi", null, () => o.ShowStart, v => o.ShowStart = v); Toggle(p, "Saat ve tarih", null, () => o.ShowClock, v => o.ShowClock = v); Toggle(p, "Ses", null, () => o.ShowVolume, v => o.ShowVolume = v); Toggle(p, "Ağ", null, () => o.ShowNetwork, v => o.ShowNetwork = v);
        Toggle(p, "Pil", null, () => o.ShowBattery, v => o.ShowBattery = v); Toggle(p, "Bildirimler", null, () => o.ShowBell, v => o.ShowBell = v); Toggle(p, "Masaüstünü göster", null, () => o.ShowDesktopButton, v => o.ShowDesktopButton = v);
        Toggle(p, "Sistem tepsisi düğmesi", "Tepsi simgelerine ulaşman için Windows görev çubuğunu 8 saniyeliğine gösterir.", () => o.ShowTrayButton, v => o.ShowTrayButton = v);
    }

    void Start(Panel p)
    {
        var o = Cfg.Start;
        Choice(p, "Başlat düğmesi neyi açsın", "Klavyedeki Windows tuşu her zaman Windows'un kendi Başlat menüsünü açar.", () => o.Mode, v => o.Mode = v, false, (StartMode.Kiyi, "Kıyı Başlat"), (StartMode.Windows, "Windows Başlat"));
        Range(p, "Genişlik", null, 420, 900, 10, () => o.Width, v => o.Width = v, Px); Range(p, "Yükseklik", null, 400, 900, 10, () => o.Height, v => o.Height = v, Px); Range(p, "Sütun sayısı", null, 4, 9, 1, () => o.Columns, v => o.Columns = (int)v, v => $"{v:0}");
        Toggle(p, "Aramada web seçeneğini göster", "Google araması yalnızca sen seçince açılır.", () => o.WebSearch, v => o.WebSearch = v);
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
    }

    void General(Panel p)
    {
        Toggle(p, "Windows ile başlat", null, () => WindowsActions.Autostart, v => WindowsActions.Autostart = v);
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
        Row(p, "Varsayılana dön", "Sabitlediğin uygulamalar kalır.", Ui.Button("Sıfırla", () =>
        {
            if (MessageBox.Show(this, "Tüm görünüm ve davranış ayarları varsayılana dönsün mü?", "Kıyı", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            var n = new Settings { FirstRunDone = true }; n.Dock.Pins = Cfg.Dock.Pins; n.Dock.PinsSeeded = true; n.Start.Pins = Cfg.Start.Pins; SettingsStore.Replace(n); Rebuild();
        }, "Soft"));
        Head(p, "Hakkında"); Note(p, $"Kıyı {typeof(App).Assembly.GetName().Version?.ToString(3)}. Hesap istemez, veri göndermez. Simgeler: Lucide (ISC lisansı).");
        var q = Ui.Button("Kıyı'dan çık", _app.Quit, "Soft"); q.HorizontalAlignment = HorizontalAlignment.Left; q.Margin = new Thickness(0, 8, 0, 0); p.Children.Add(q);
    }
}
