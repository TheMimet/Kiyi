using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Kiyi.UI;

/// <summary>Ekranın üstündeki çentik/ada. Boşta küçük, üstüne gelince açılır, bildirimde kısa süre genişler.</summary>
public sealed partial class IslandWindow : OverlayWindow
{
    enum Mode { Idle, Banner, Open }
    const double CanvasW = 700, CanvasH = 400, OpenW = 580, OpenH = 312;

    readonly App _app;
    readonly Border _shell = new() { ClipToBounds = true, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center };
    readonly Grid _idle = new(), _banner = new(), _open = new();
    readonly System.Windows.Shapes.Path _earL = Ear(false), _earR = Ear(true);
    readonly Grid _host = new();
    readonly DispatcherTimer _hover = new(), _leave = new() { Interval = TimeSpan.FromMilliseconds(120) }, _bannerEnd = new(), _clock = new() { Interval = TimeSpan.FromMilliseconds(250) };
    Mode _mode = Mode.Idle; string _page = ""; DateTime _grace; bool _pinned, _thin, _hiddenByFullscreen; int _outside; IntPtr _monitor;
    Action? _tick, _refresh; Notice? _bannerNotice;
    TextBlock? _time; Border[] _bars = Array.Empty<Border>(); string _idleSig = ""; int _beat;

    static IslandOptions O => SettingsStore.Current.Island;
    static double S => SettingsStore.Current.Look.Scale;
    static WeatherOptions W => SettingsStore.Current.Weather;

    public IslandWindow(App app)
    {
        _app = app;
        Title = "Kıyı çentik"; AllowDrop = true;
        var layers = new Grid(); layers.Children.Add(_idle); layers.Children.Add(_banner); layers.Children.Add(_open);
        _shell.Child = layers;
        _shell.SetResourceReference(Border.BackgroundProperty, "BgBrush");
        var row = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        row.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); row.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        Grid.SetColumn(_shell, 1); Grid.SetColumn(_earR, 2);
        row.Children.Add(_earL); row.Children.Add(_shell); row.Children.Add(_earR);
        _host.Children.Add(row); Content = _host;

        _shell.MouseEnter += (_, _) => { if (_mode != Mode.Open && O.OpenOnHover) { _hover.Interval = TimeSpan.FromMilliseconds(Math.Max(1, _mode == Mode.Banner ? 450 : O.HoverDelayMs)); _hover.Start(); } };
        _shell.MouseEnter += (_, _) => { _pinned = false; _grace = default; };
        _shell.MouseLeave += (_, _) => _hover.Stop();
        _shell.MouseLeftButtonUp += (_, _) => ClickShell();
        _shell.MouseRightButtonUp += (_, e) => { e.Handled = true; _app.ShowMenu(); };
        _shell.MouseWheel += (_, e) => { if (_mode != Mode.Open) _app.Audio.Set(_app.Audio.Volume + Math.Sign(e.Delta) * .02); };
        _hover.Tick += (_, _) => { _hover.Stop(); if (_shell.IsMouseOver) OpenPage(null); };
        _leave.Tick += (_, _) => CheckLeave();
        _bannerEnd.Tick += (_, _) => { _bannerEnd.Stop(); if (_mode == Mode.Banner) { if (_shell.IsMouseOver) _bannerEnd.Start(); else SetMode(Mode.Idle); } };
        _clock.Tick += (_, _) => OnClock();
        PreviewMouseDown += (_, e) => { if (FindParent<TextBox>(e.OriginalSource as DependencyObject) != null) AllowFocus(true); };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close_(); } };
        DragEnter += (_, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop) && _mode != Mode.Open) OpenPage("raf"); };
        DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy | DragDropEffects.Link : DragDropEffects.None; e.Handled = true; _outside = 0; };
        Drop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] f && !_draggingOut) { _app.Data.AddShelf(f); OpenPage("raf"); } };

        app.Media.Changed += () => { UpdateIdle(); if (_page == "muzik") _refresh?.Invoke(); };
        app.Notices.Changed += () => { UpdateIdle(); if (_page == "bildirim") _refresh?.Invoke(); };
        app.Notices.Arrived += ShowNotice;
        app.Weather.Changed += () => { UpdateIdle(); if (_page == "hava") _refresh?.Invoke(); };
        app.Lyrics.Changed += () => { if (_page == "muzik") _refresh?.Invoke(); };
        app.Radios.Changed += () => { if (_page == "kontrol") _tick?.Invoke(); };
        app.Calendar.Changed += () => { if (_page == "takvim") _refresh?.Invoke(); };
        app.Load.Changed += () => { if (_page == "sistem") _refresh?.Invoke(); };
        app.Data.Changed += () => { if (_page is "notlar" or "pano" or "raf" or "takvim") _refresh?.Invoke(); };
        app.Timer.Changed += () => { UpdateIdle(); if (_page == "zamanlayici") _refresh?.Invoke(); };
        app.Timer.Finished += l => { System.Media.SystemSounds.Exclamation.Play(); ShowBanner("timer", l.Length > 0 ? l : "Zamanlayıcı", "Süre doldu", null, 8); };
        app.Audio.Changed += outside => { if (outside && O.VolumePopup && _mode != Mode.Open) ShowVolume(); if (_page == "kontrol" || _page == "muzik") _tick?.Invoke(); };
        app.Shell.Changed += OnShell; app.Privacy.Changed += OnPrivacy; _beatT.Tick += (_, _) => Beat();
    }

    // ---- Kamera ve mikrofon ----
    static readonly Brush CameraDot = Frozen(0x34, 0xC7, 0x59), MicDot = Frozen(0xFF, 0x9F, 0x0A);
    static Brush Frozen(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }
    void OnPrivacy(string? cam, string? mic)
    {
        var p = _app.Privacy; UpdateIdle(); if (_mode == Mode.Idle) SetMode(Mode.Idle);
        if (p.Camera != null && cam == null) ShowBanner("video", p.Camera, p.Mic != null ? "Kamerayı ve mikrofonu kullanıyor" : "Kamerayı kullanıyor", null, 3); else if (p.Mic != null && mic == null && p.Camera == null) ShowBanner("mic", p.Mic, "Mikrofonu kullanıyor", null, 3);
    }
    FrameworkElement PrivacyMark(bool name)
    {
        var p = _app.Privacy; bool cam = p.Camera != null; var dot = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = cam ? CameraDot : MicDot, VerticalAlignment = VerticalAlignment.Center };
        var r = Ui.Row(6, dot, Ui.Icon(cam ? "video" : "mic", 14)); if (name) { var t = Ui.Text(p.Camera ?? p.Mic!, 12.5); t.MaxWidth = 120; r.Children.Add(t); t.Margin = new Thickness(6, 0, 0, 0); } r.ToolTip = $"{p.Camera ?? p.Mic} {(cam ? "kamerayı" : "mikrofonu")} kullanıyor"; r.VerticalAlignment = VerticalAlignment.Center; return r;
    }

    // ---- Müzik çubukları ----
    readonly DispatcherTimer _beatT = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(66) }; readonly double[] _lv = new double[4]; double _loud = .1; bool _metered; readonly Random _rnd = new();
    /// <summary>Tek bir ses düzeyinden dört çubuk: her biri farklı hızda yükselip iner.</summary>
    void Beat()
    {
        if (_bars.Length == 0 || _app.Audio.Peak() is not { } p) { _metered = false; _beatT.Stop(); return; }
        _loud = Math.Max(Math.Max(p, .02), _loud * .997); double v = Math.Min(1, p / _loud);
        for (int i = 0; i < _bars.Length; i++) { double to = v * (.55 + .45 * _rnd.NextDouble()); _lv[i] += (to - _lv[i]) * (to > _lv[i] ? .75 - i * .08 : .28 + i * .05); _bars[i].Height = 3 + 13 * _lv[i]; }
    }

    static T? FindParent<T>(DependencyObject? d) where T : DependencyObject
    {
        while (d != null && d is not T) d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        return d as T;
    }

    /// <summary>Çentiğin ekran kenarıyla birleştiği içbükey köşe.</summary>
    static System.Windows.Shapes.Path Ear(bool right)
    {
        var p = new System.Windows.Shapes.Path { Data = Geometry.Parse(right ? "M0 0H10A10 10 0 0 0 0 10Z" : "M10 0H0A10 10 0 0 1 10 10Z"), Width = 10, Height = 10, VerticalAlignment = VerticalAlignment.Top };
        p.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "BgBrush");
        return p;
    }

    public void ApplySettings()
    {
        _host.LayoutTransform = new ScaleTransform(S, S);
        bool notch = O.Style == IslandStyle.Centik;
        _earL.Visibility = _earR.Visibility = notch ? Visibility.Visible : Visibility.Collapsed;
        _host.Margin = new Thickness(0, notch ? 0 : 6, 0, 0);
        _idleSig = ""; UpdateIdle(); Position(); SetMode(_mode, true);
        if (_mode == Mode.Open) OpenPage(_page);
        _clock.Start(); OnShell();
    }

    public void Position()
    {
        if (Handle == IntPtr.Zero) return;
        _monitor = Native.PrimaryMonitor();
        if (O.Monitor == MonitorChoice.ImleciTakipEt && Native.GetCursorPos(out var p)) _monitor = Native.MonitorFromPoint(p, 2);
        var m = Native.MonitorInfo(_monitor).Monitor; double k = Native.Scale(_monitor);
        double w = Math.Min(CanvasW * S * k, m.W), h = Math.Min(CanvasH * S * k, m.H);
        double x = m.L + (m.W - w) / 2 + O.Offset / 100 * (m.W - 240 * S * k) / 2;
        // Kenara yakın yerleşimde açılan panel ekrandan taşmasın.
        x = Math.Clamp(x, m.L - (w - OpenW * S * k) / 2, m.R - (w + OpenW * S * k) / 2);
        double y = m.T + _app.TopDockHeight(_monitor) * k;
        Place(x, y, w, h);
    }

    // ---- Durumlar ----
    (double W, double H) SizeFor(Mode m)
    {
        if (m == Mode.Open) return (OpenW, OpenH);
        if (m == Mode.Banner) return (Math.Max(O.Width, 400), 66);
        if (_thin) return (110, 5);
        return O.Idle switch
        {
            _ when Busy => (Math.Max(O.Width, 270), O.Height),
            IdleContent.Cizgi => (110, 5), IdleContent.Gizli => (O.Width, 1),
            _ => (O.Width, O.Height)
        };
    }
    bool Busy => O.ShowMedia && _app.Media.State is { Playing: true } || _app.Timer.Active || _app.Privacy.Any; bool _wasBusy;

    void SetMode(Mode m, bool instant = false)
    {
        bool opening = m == Mode.Open && _mode != Mode.Open;
        _mode = m;
        var (w, h) = SizeFor(m);
        bool line = h < 10; if (line && _app.Privacy.Any) _shell.Background = _app.Privacy.Camera != null ? CameraDot : MicDot; else _shell.SetResourceReference(Border.BackgroundProperty, "BgBrush");
        double r = m == Mode.Idle ? Math.Min(O.Radius, h / (O.Style == IslandStyle.Centik ? 1.2 : 2)) : Math.Max(O.Radius, 22);
        _shell.CornerRadius = O.Style == IslandStyle.Centik ? new CornerRadius(0, 0, r, r) : new CornerRadius(r);
        _earL.Opacity = _earR.Opacity = line ? 0 : 1;
        _shell.Opacity = m == Mode.Idle && !Busy && O.Idle == IdleContent.Gizli ? .01 : 1;
        double ms = instant ? 0 : m == Mode.Idle ? 240 : 340;
        if (double.IsNaN(_shell.Width)) { _shell.Width = w; _shell.Height = h; }
        Ui.Animate(_shell, WidthProperty, w, ms, opening); Ui.Animate(_shell, HeightProperty, h, ms, opening);
        Fade(_idle, m == Mode.Idle && !line, ms); Fade(_banner, m == Mode.Banner, ms); Fade(_open, m == Mode.Open, ms);
        if (m == Mode.Open) { _outside = 0; _leave.Start(); }
        else
        {
            _leave.Stop(); _open.Children.Clear(); _page = ""; _tick = _refresh = null; _pinned = false;
            AllowFocus(false);
        }
    }
    static void Fade(Grid g, bool on, double ms) { g.IsHitTestVisible = on; Ui.Animate(g, OpacityProperty, on ? 1 : 0, on ? ms : ms * .4); }

    void ClickShell()
    {
        if (_mode == Mode.Banner && _bannerNotice is { } n) { _app.OpenNotice(n); SetMode(Mode.Idle); }
        else if (_mode != Mode.Open) OpenPage(null);
    }
    void Close_() => SetMode(Mode.Idle);

    /// <summary>Kısayolla aç/kapa.</summary>
    public void Toggle()
    {
        if (_mode == Mode.Open) { Close_(); return; }
        if (O.Monitor == MonitorChoice.ImleciTakipEt) Position();
        if (!IsVisible) return;
        OpenPage(null); _pinned = true; AllowFocus(true);
    }

    /// <summary>Başka yerden (ör. çubuktaki saat) açılınca imlecin gelmesi için süre tanır.</summary>
    public void Summon(string page)
    {
        if (_mode == Mode.Open && _page == page) { Close_(); return; }
        _grace = DateTime.UtcNow.AddSeconds(6); OpenPage(page);
    }

    void CheckLeave()
    {
        if (_mode != Mode.Open || _pinned || DateTime.UtcNow < _grace || _draggingOut || (Native.GetAsyncKeyState(1) & 0x8000) != 0) { _outside = 0; return; }
        if (Keyboard.FocusedElement is TextBox && IsActive) { _outside = 0; return; }
        if (!Native.GetCursorPos(out var c)) return;
        var a = _shell.PointToScreen(new Point(-14, -14)); var b = _shell.PointToScreen(new Point(_shell.ActualWidth + 14, _shell.ActualHeight + 14));
        bool inside = c.X >= a.X && c.X <= b.X && c.Y >= a.Y && c.Y <= b.Y;
        _outside = inside ? 0 : _outside + 1;
        if (_outside >= 4) Close_();
    }
    protected override void OnDeactivated(EventArgs e) { base.OnDeactivated(e); if (_mode == Mode.Open) { _pinned = false; Keyboard.ClearFocus(); } }

    void OnShell()
    {
        if (Handle == IntPtr.Zero) return;
        bool hide = O.HideInFullscreen && _app.Shell.Fullscreen.Contains(_monitor);
        if (hide != _hiddenByFullscreen)
        {
            _hiddenByFullscreen = hide;
            if (hide) { SetMode(Mode.Idle, true); Hide(); } else { Show(); Position(); }
        }
        bool thin = O.ThinWhenMaximized && _app.Shell.MaximizedOn == _monitor;
        if (thin != _thin) { _thin = thin; if (_mode == Mode.Idle) SetMode(Mode.Idle); }
        if (!hide) Raise();
    }

    void OnClock()
    {
        if (O.Monitor == MonitorChoice.ImleciTakipEt && _mode == Mode.Idle && Native.GetCursorPos(out var p) && Native.MonitorFromPoint(p, 2) != _monitor) { Position(); OnShell(); }
        if (_time != null) { var t = ClockText(); if (_time.Text != t) _time.Text = t; }
        bool seen = _bars.Length > 0 && _mode == Mode.Idle && !_thin && IsVisible, live = seen && O.LiveBars && !_app.Demo && !(_app.Status.HasBattery && !_app.Status.Charging);
        if (live && !_beatT.IsEnabled && _app.Audio.Peak() != null) { _metered = true; _beatT.Start(); } else if (!live) { _beatT.Stop(); _metered = false; }
        if (seen && !_metered)
        {
            _beat++;
            for (int i = 0; i < _bars.Length; i++) _bars[i].Height = 4 + 10 * Math.Abs(Math.Sin(_beat * .9 + i * 1.7));
        }
        if (_mode == Mode.Open) _tick?.Invoke();
    }

    // ---- Kapalı görünüm ----
    string ClockText()
    {
        if (_app.Timer.Active) return Logic.Span(_app.Timer.Left);
        var n = DateTime.Now; var tr = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");
        var f = (O.Clock24h ? "HH:mm" : "h:mm") + (O.ShowSeconds ? ":ss" : "");
        return n.ToString(f, tr);
    }

    void UpdateIdle()
    {
        var m = O.ShowMedia && _app.Media.State is { Playing: true } s ? s : null;
        var sig = $"{m?.Title}|{m?.Art?.GetHashCode()}|{_app.Notices.Unread}|{_app.Timer.Active}|{_app.Timer.Paused}|{O.Idle}|{DateTime.Today}|{(W.InIsland ? _app.Weather.Now?.Temp : null):0}|{_app.Weather.Now?.Code}|{_app.Privacy.Camera}|{_app.Privacy.Mic}";
        if (sig == _idleSig) return;
        bool wasBusy = _wasBusy; _wasBusy = Busy; _idleSig = sig;
        _idle.Children.Clear(); _bars = Array.Empty<Border>();

        _time = Ui.Text(ClockText(), 13, "Text", FontWeights.SemiBold);
        System.Windows.Documents.Typography.SetNumeralAlignment(_time, FontNumeralAlignment.Tabular);
        var right = Ui.Row(8, _time);
        if (_app.Notices.Unread > 0)
        {
            var n = Ui.Text(_app.Notices.Unread > 99 ? "99+" : _app.Notices.Unread.ToString(), 11, "OnAccent", FontWeights.SemiBold);
            var b = new Border { CornerRadius = new CornerRadius(8), MinWidth = 17, Height = 17, Padding = new Thickness(5, 0, 5, 0), Child = n, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            n.HorizontalAlignment = HorizontalAlignment.Center;
            b.SetResourceReference(Border.BackgroundProperty, "AccentBrush"); right.Children.Add(b);
        }
        if (_app.Timer.Active)
        {
            right.Children.Insert(0, Ui.Icon(_app.Timer.Paused ? "pause" : "timer", 14, "Accent")); _time.Margin = new Thickness(8, 0, 0, 0);
        }
        if (m != null)
        {
            var bars = Ui.Row(2.5); _bars = new Border[4];
            for (int i = 0; i < 4; i++) { var b = new Border { Width = 3, Height = 6, CornerRadius = new CornerRadius(1.5), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(i > 0 ? 2.5 : 0, 0, 0, 0) }; b.SetResourceReference(Border.BackgroundProperty, "AccentBrush"); _bars[i] = b; bars.Children.Add(b); }
            if (_app.Privacy.Any) { var mark = PrivacyMark(false); mark.Margin = new Thickness(0, 0, 10, 0); right.Children.Insert(0, mark); }
            bars.Height = 16; bars.Margin = new Thickness(8, 0, 10, 0);
            var t = Ui.Text(m.Title, 12.5); t.Margin = new Thickness(8, 0, 0, 0);
            var g = Ui.Cols("auto,*,auto,auto", Ui.Image(m.Art, 22, 6, "music"), t, bars, right); g.Margin = new Thickness(10, 0, 14, 0);
            _idle.Children.Add(g);
        }
        else
        {
            var row = Ui.Row(10);
            if (_app.Privacy.Any) row.Children.Add(PrivacyMark(true));
            else if (O.Idle == IdleContent.SaatVeTarih && !_app.Timer.Active) row.Children.Add(Ui.Text(DateTime.Now.ToString("d MMM ddd", System.Globalization.CultureInfo.GetCultureInfo("tr-TR")), 12.5, "Dim"));
            right.Margin = new Thickness(row.Children.Count > 0 ? 9 : 0, 0, 0, 0); row.Children.Add(right);
            if (W.InIsland && !_app.Timer.Active && _app.Weather.Now is { } now) { var ic = Ui.Icon(WeatherFeeds.Describe(now.Code, now.Day).Icon, 14, "Accent"); ic.Margin = new Thickness(10, 0, 4, 0); row.Children.Add(ic); row.Children.Add(Ui.Text(WeatherFeeds.Deg(now.Temp), 12.5, "Dim")); }
            row.HorizontalAlignment = HorizontalAlignment.Center; row.VerticalAlignment = VerticalAlignment.Center;
            _idle.Children.Add(row);
        }
        if (_mode == Mode.Idle && (Busy != wasBusy || double.IsNaN(_shell.Width))) SetMode(Mode.Idle);
    }

    // ---- Kısa süreli bildirim ----
    void ShowNotice(Notice n)
    {
        if (_mode == Mode.Open) return; // Panel açıkken listeye düşer, yazı yazmayı bölmez.
        bool hide = SettingsStore.Current.Notifications.HideContent;
        ShowBanner("bell", hide ? n.App : n.Title, hide ? "Yeni bildirim" : n.Body.Length > 0 ? n.Body.Replace('\n', ' ') : n.App, n, SettingsStore.Current.Notifications.Seconds);
    }

    public bool CanBanner => _mode != Mode.Open && !_hiddenByFullscreen;
    public void ShowBanner(string icon, string title, string body, Notice? n, double seconds)
    {
        if (_mode == Mode.Open || _hiddenByFullscreen) return;
        _bannerNotice = n;
        var img = Ui.Image(null, 38, 11, icon);
        if (n != null) IconService.Get(null, n.AppId, default, s => { if (s != null) { img.Background = new ImageBrush(s) { Stretch = Stretch.Uniform }; img.Child = null; } });
        var head = Ui.Text(title, 13.5, "Text", FontWeights.SemiBold);
        FrameworkElement top = n != null && n.App != title ? Ui.Cols("*,auto", head, Ui.Text(n.App, 11.5, "Dim")) : head;
        if (top is Grid g) ((FrameworkElement)g.Children[1]).Margin = new Thickness(10, 0, 0, 0);
        var col = Ui.Col(2, top, Ui.Text(body, 12.5, "Dim")); col.VerticalAlignment = VerticalAlignment.Center; col.Margin = new Thickness(12, 0, 0, 0);
        var x = Ui.Cols("auto,*", img, col); x.Margin = new Thickness(14, 0, 18, 0);
        _banner.Children.Clear(); _banner.Children.Add(x);
        SetMode(Mode.Banner); _bannerEnd.Stop(); _bannerEnd.Interval = TimeSpan.FromSeconds(seconds); _bannerEnd.Start();
    }

    void ShowVolume()
    {
        var a = _app.Audio; ShowLevel(VolumeIcon(a), a.Muted ? 0 : a.Volume, null, a.Muted ? "Sessiz" : null);
    }
    /// <summary>Kısa süreli düzey göstergesi: genel ses ya da tek uygulamanın sesi.</summary>
    public void ShowLevel(string icon, double value, string? name, string? text = null)
    {
        if (_hiddenByFullscreen || _mode == Mode.Open || !O.Enabled) return;
        _bannerNotice = null;
        var bar = new Slider { Minimum = 0, Maximum = 1, Value = value, Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, Focusable = false };
        var g = Ui.Cols("auto,*,44", Ui.Icon(icon, 20), name == null ? bar : Ui.Col(0, LevelName(name), bar), Ui.Text(text ?? $"%{value * 100:0}", 13, "Text", FontWeights.SemiBold));
        g.Margin = new Thickness(20, 0, 14, 0);
        _banner.Children.Clear(); _banner.Children.Add(g);
        SetMode(Mode.Banner); _bannerEnd.Stop(); _bannerEnd.Interval = TimeSpan.FromSeconds(1.6); _bannerEnd.Start();
    }
    static TextBlock LevelName(string s) { var t = Ui.Text(s, 12, "Dim"); t.Margin = new Thickness(12, 0, 12, 0); return t; }
    public static string VolumeIcon(AudioService a) => a.Muted || a.Volume < .005 ? "volume-x" : a.Volume < .5 ? "volume-1" : "volume-2";

    // ---- Açık panel ----
    public void OpenPage(string? id)
    {
        if (_hiddenByFullscreen) return;
        var pages = O.Pages;
        if (id == null) id = _app.Notices.Unread > 0 && pages.Contains("bildirim") ? "bildirim" : _app.Media.State != null && pages.Contains("muzik") ? "muzik" : pages.Contains(_app.LastPage) ? _app.LastPage : pages[0];
        _page = id; _app.LastPage = id; _tick = _refresh = null;

        var tabs = Ui.Row(2);
        foreach (var p in pages)
        {
            var b = Ui.IconButton(IslandPages.Icon(p), IslandPages.Title(p), () => OpenPage(p), 17, 8);
            if (p == id) { b.SetResourceReference(BackgroundProperty, "AccentSoftBrush"); b.SetResourceReference(ForegroundProperty, "AccentBrush"); }
            tabs.Children.Add(b);
        }
        var head = Ui.Cols("auto,*,auto", tabs, new Border(), Ui.IconButton("settings", "Ayarlar", () => { Close_(); _app.ShowSettings(); }, 17, 8));
        var body = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        body.Children.Add(BuildPage(id));
        var all = Ui.Rows("auto,*", head, body);
        all.Margin = new Thickness(16, 12, 16, 16); all.Width = OpenW - 32; all.Height = OpenH - 28; all.HorizontalAlignment = HorizontalAlignment.Center; all.VerticalAlignment = VerticalAlignment.Top;
        _open.Children.Clear(); _open.Children.Add(all);
        if (_mode != Mode.Open) SetMode(Mode.Open);
        if (id == "bildirim") Dispatcher.BeginInvoke(_app.Notices.MarkRead, DispatcherPriority.Background);
    }
}
