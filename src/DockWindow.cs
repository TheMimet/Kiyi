using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Kiyi.UI;

/// <summary>Windows görev çubuğunun yerine geçen çubuk. Her ekran için bir tane açılabilir.</summary>
public sealed partial class DockWindow : OverlayWindow
{
    const string PinFormat = "KiyiSabit";

    sealed class Item
    {
        public required string Key; public PinnedApp? Pin; public List<WindowInfo> Windows = new();
        public required Grid Root; public required Image Img; public required ScaleTransform Zoom; public required StackPanel Dots; public required Border Glow; public TextBlock? Label; public required Border Badge; public string Seen = "";
        public string Name = ""; public Point? Down;
    }

    readonly App _app; readonly IntPtr _mon;
    readonly Grid _root = new(); readonly Border _bg = new(); readonly StackPanel _apps = new(), _status = new();
    readonly TranslateTransform _slide = new();
    readonly Dictionary<string, Item> _items = new();
    readonly Popup _popup = new() { AllowsTransparency = false, StaysOpen = true, PopupAnimation = PopupAnimation.None };
    readonly DispatcherTimer _popOpen = new() { Interval = TimeSpan.FromMilliseconds(380) }, _popClose = new() { Interval = TimeSpan.FromMilliseconds(120) }, _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    readonly List<Action> _statusTicks = new();
    Item? _popItem; int _popOut, _outside; bool _appbar, _slid, _full; double _icon; string _barRect = ""; FrameworkElement? _startBtn;

    static DockOptions O => SettingsStore.Current.Dock;
    static double S => SettingsStore.Current.Look.Scale;
    static bool Vertical => O.Edge is DockEdge.Sol or DockEdge.Sag;
    static double Gap => O.Shape == DockShape.Yuzen ? O.Gap : 0;
    public static double Thickness_ => O.IconSize + O.Padding * 2 + 4;
    /// <summary>Pencerelerin kullanamayacağı kenar payı (dip, ölçekli).</summary>
    public static double Reserved => (Thickness_ + Gap) * S;
    static double Extra => (O.Magnify ? O.IconSize * (O.MagnifyAmount - 1) : 0) + 6;

    public IntPtr Monitor => _mon;

    public DockWindow(App app, IntPtr monitor)
    {
        _app = app; _mon = monitor; Title = "Kıyı çubuk"; AllowDrop = true;
        _bg.SetResourceReference(Border.BackgroundProperty, "BgBrush");
        _root.RenderTransform = _slide; Content = _root;
        MouseMove += (_, e) => Magnify(e.GetPosition(_apps)); MouseLeave += (_, _) => Magnify(null);
        MouseRightButtonUp += (_, e) => { if (!e.Handled) { e.Handled = true; ShowMenu(BarMenu()); } };
        // Çubuğun boş yerine bırakılan klasör sabitlenir.
        DragOver += (_, e) => { if (!e.Handled) { e.Effects = Folders(e).Any() ? DragDropEffects.Link : DragDropEffects.None; e.Handled = true; } };
        Drop += (_, e) => { if (e.Handled) return; e.Handled = true; bool any = false; foreach (var f in Folders(e).Take(4).ToList()) any |= PinFolder(f); if (any) { SettingsStore.Save(); _app.SyncDocks(); } };
        _popOpen.Tick += (_, _) => { _popOpen.Stop(); if (_popItem is { } i && i.Root.IsMouseOver) OpenPopup(i); };
        _popClose.Tick += (_, _) => { bool over = _popup.Child is { IsMouseOver: true } || _popItem?.Root.IsMouseOver == true || _trayOpen && _trayBtn?.IsMouseOver == true; _popOut = over ? 0 : _popOut + 1; if (_popOut >= 3) ClosePopup(); };
        _tick.Tick += (_, _) => { foreach (var t in _statusTicks) t(); AutoHideTick(); GlassTick(); }; _bg.LayoutUpdated += (_, _) => GlassTick(); app.Tray.Changed += OnTray;
        app.Shell.Changed += Sync; app.Notices.Changed += OnNotices; app.Audio.Changed += OnAudio; app.Catalog.Changed += Sync;
        Closed += (_, _) => { app.Shell.Changed -= Sync; app.Notices.Changed -= OnNotices; app.Audio.Changed -= OnAudio; app.Catalog.Changed -= Sync; _tick.Stop(); ClosePopup(); RemoveAppBar(); app.Tray.Changed -= OnTray; _glass?.Dispose(); _glass = null; _gone = true; };
    }
    static IEnumerable<string> Folders(DragEventArgs e) => (e.Data.GetDataPresent(DataFormats.FileDrop) ? e.Data.GetData(DataFormats.FileDrop) as string[] : null)?.Where(System.IO.Directory.Exists) ?? Enumerable.Empty<string>();
    Glass? _glass; bool _gone, _glassOn;
    void GlassTick()
    {
        if (_gone || Handle == IntPtr.Zero || _app.Demo) return; bool on = SettingsStore.Current.Look.Glass;
        if (on && _glass == null) _glass = new Glass(); on = on && _glass!.Works; if (on != _glassOn) { _glassOn = on; _bg.SetResourceReference(Border.BackgroundProperty, on ? "GlassBrush" : "BgBrush"); }
        if (_glass == null) return; if (!on) { _glass.Dispose(); _glass = null; return; }
        if (_full || _slid || !IsVisible) _glass.Hide(); else _glass.Follow(_bg, Handle, _bg.CornerRadius.TopLeft);
    }

    // ---- Tepsi simgeleri ----
    bool _trayOpen;
    void OnTray() { if (_trayOpen && _popup.IsOpen) OpenTray(); }
    void OpenTray()
    {
        var l = _app.Tray.Icons.ToList(); UIElement body;
        if (l.Count == 0) { var t = Ui.Text("Tepside simge yok", 12.5, "Dim"); t.Margin = new Thickness(12, 9, 12, 9); body = t; }
        else
        {
            var g = new UniformGrid { Columns = Math.Min(6, Math.Max(3, (int)Math.Ceiling(Math.Sqrt(l.Count)))) };
            foreach (var i in l)
            {
                var img = new Image { Width = 18, Height = 18, Stretch = Stretch.Uniform }; img.SetBinding(Image.SourceProperty, new System.Windows.Data.Binding("Icon") { Source = i }); var c = new Border { Padding = new Thickness(9), CornerRadius = new CornerRadius(9), Child = img, Background = Brushes.Transparent };
                c.SetBinding(ToolTipProperty, new System.Windows.Data.Binding("Title") { Source = i }); c.MouseEnter += (_, _) => c.SetResourceReference(Border.BackgroundProperty, "HoverBrush"); c.MouseLeave += (_, _) => c.Background = Brushes.Transparent; TrayHost.Wire(c, i); c.MouseUp += (_, _) => Dispatcher.BeginInvoke(ClosePopup); g.Children.Add(c);
            }
            body = g;
        }
        ShowPopup(body, _trayBtn!); _popItem = null; _trayOpen = true; _popClose.Start();
    }
    FrameworkElement? _trayBtn;
    void OnNotices() { StatusTick(); foreach (var i in _items.Values) PaintBadge(i); }
    void OnAudio(bool _) => StatusTick();
    void StatusTick() { foreach (var t in _statusTicks) t(); }

    // ---- Kurulum ----
    public void Build()
    {
        _items.Clear(); _apps.Children.Clear(); _status.Children.Clear(); _statusTicks.Clear(); _root.Children.Clear(); ClosePopup();
        _root.LayoutTransform = new ScaleTransform(S, S);
        _icon = O.IconSize;
        var or = Vertical ? Orientation.Vertical : Orientation.Horizontal;
        _apps.Orientation = _status.Orientation = or;
        foreach (var p in new[] { _apps, _status }) { p.VerticalAlignment = VerticalAlignment.Center; p.HorizontalAlignment = HorizontalAlignment.Center; }
        Detach(_apps); Detach(_status); Detach(_bg);
        _bg.Width = _bg.Height = _status.Width = _status.Height = double.NaN;
        BuildStatus();
        _startBtn = O.ShowStart ? StartButton() : null;
        if (_startBtn != null) _apps.Children.Add(_startBtn);

        bool floating = O.Shape == DockShape.Yuzen;
        var (ha, va) = (EdgeH(), EdgeV());
        var line = new Grid();
        _bg.CornerRadius = new CornerRadius(floating ? O.Radius : 0);
        AlignEdge(_bg, Vertical ? ha : HorizontalAlignment.Stretch, Vertical ? VerticalAlignment.Stretch : va); if (Vertical) _bg.Width = Thickness_; else _bg.Height = Thickness_;
        line.Children.Add(_bg);

        FrameworkElement content;
        if (floating)
        {
            var p = new StackPanel { Orientation = or }; p.Children.Add(_apps); p.Children.Add(Separator()); p.Children.Add(_status); content = p;
            line.HorizontalAlignment = Vertical ? ha : ToH(O.Align); line.VerticalAlignment = Vertical ? ToV(O.Align) : va;
            line.Margin = new Thickness(O.Gap);
        }
        else
        {
            // Uygulamalar gerçekten ekran ortasında dursun diye durum alanı ayrı katmanda.
            var g = new Grid(); g.Children.Add(_apps); g.Children.Add(_status);
            if (Vertical) { _apps.VerticalAlignment = ToV(O.Align); _status.VerticalAlignment = VerticalAlignment.Bottom; }
            else { _apps.HorizontalAlignment = ToH(O.Align); _status.HorizontalAlignment = HorizontalAlignment.Right; }
            content = g;
        }
        AlignEdge(_apps, Vertical ? ha : _apps.HorizontalAlignment, Vertical ? _apps.VerticalAlignment : va);
        AlignEdge(_status, Vertical ? ha : _status.HorizontalAlignment, Vertical ? _status.VerticalAlignment : va);
        double pad = O.Padding;
        content.Margin = Vertical ? new Thickness(0, pad, 0, pad) : new Thickness(pad, 0, pad, 0);
        if (Vertical) content.HorizontalAlignment = floating ? ha : HorizontalAlignment.Stretch; else content.VerticalAlignment = floating ? va : VerticalAlignment.Stretch;
        if (Vertical) _status.Width = Thickness_; else _status.Height = Thickness_;
        line.Children.Add(content); _root.Children.Add(line);
        Sync(); PlaceDock(); _tick.Start(); StatusTick();
        Dispatcher.BeginInvoke(() => FitIcons(_items.Count), DispatcherPriority.Loaded); // durum alanının gerçek genişliği ancak şimdi belli
    }
    static void Detach(FrameworkElement e) { if (e.Parent is Panel p) p.Children.Remove(e); }
    static void AlignEdge(FrameworkElement e, HorizontalAlignment h, VerticalAlignment v) { e.HorizontalAlignment = h; e.VerticalAlignment = v; }
    static HorizontalAlignment EdgeH() => O.Edge == DockEdge.Sag ? HorizontalAlignment.Right : HorizontalAlignment.Left;
    static VerticalAlignment EdgeV() => O.Edge == DockEdge.Ust ? VerticalAlignment.Top : VerticalAlignment.Bottom;
    static HorizontalAlignment ToH(DockAlign a) => a switch { DockAlign.Bas => HorizontalAlignment.Left, DockAlign.Son => HorizontalAlignment.Right, _ => HorizontalAlignment.Center };
    static VerticalAlignment ToV(DockAlign a) => a switch { DockAlign.Bas => VerticalAlignment.Top, DockAlign.Son => VerticalAlignment.Bottom, _ => VerticalAlignment.Center };

    static FrameworkElement Separator()
    {
        var r = new Border { Opacity = .7 }; r.SetResourceReference(Border.BackgroundProperty, "TrackBrush");
        if (Vertical) { r.Height = 1; r.Width = Thickness_ * .5; r.Margin = new Thickness((Thickness_ - r.Width) / 2, 7, 0, 7); r.HorizontalAlignment = HorizontalAlignment.Left; if (O.Edge == DockEdge.Sag) { r.HorizontalAlignment = HorizontalAlignment.Right; r.Margin = new Thickness(0, 7, (Thickness_ - r.Width) / 2, 7); } }
        else { r.Width = 1; r.Height = Thickness_ * .5; double m = (Thickness_ - r.Height) / 2; r.VerticalAlignment = EdgeV(); r.Margin = new Thickness(7, O.Edge == DockEdge.Ust ? m : 0, 7, O.Edge == DockEdge.Ust ? 0 : m); }
        return r;
    }

    public void PlaceDock()
    {
        if (Handle == IntPtr.Zero) return;
        var m = Native.MonitorInfo(_mon).Monitor; double k = Native.Scale(_mon) * S, d = (Thickness_ + (O.Shape == DockShape.Yuzen ? O.Gap * 2 : 0) + Extra) * k;
        switch (O.Edge)
        {
            case DockEdge.Alt: Place(m.L, m.B - d, m.W, d); break;
            case DockEdge.Ust: Place(m.L, m.T, m.W, d); break;
            case DockEdge.Sol: Place(m.L, m.T, d, m.H); break;
            default: Place(m.R - d, m.T, d, m.H); break;
        }
        UpdateAppBar(m, Native.Scale(_mon));
    }

    // ---- Çalışma alanı: büyütülen pencereler çubuğun altında kalmasın ----
    void UpdateAppBar(Native.RECT m, double k)
    {
        if (O.AutoHide || _app.Demo) { RemoveAppBar(); return; }
        int r = (int)Math.Ceiling(Reserved * k);
        var d = Bar(); d.Edge = O.Edge switch { DockEdge.Sol => 0u, DockEdge.Ust => 1u, DockEdge.Sag => 2u, _ => 3u };
        d.Rc = m;
        switch (O.Edge) { case DockEdge.Alt: d.Rc.T = m.B - r; break; case DockEdge.Ust: d.Rc.B = m.T + r; break; case DockEdge.Sol: d.Rc.R = m.L + r; break; default: d.Rc.L = m.R - r; break; }
        var sig = $"{d.Edge} {d.Rc.L} {d.Rc.T} {d.Rc.R} {d.Rc.B}"; if (_appbar && sig == _barRect) return; _barRect = sig;
        if (!_appbar) { Native.SHAppBarMessage(0, ref d); _appbar = true; }
        Native.SHAppBarMessage(3, ref d);
    }
    Native.APPBARDATA Bar() => new() { Size = System.Runtime.InteropServices.Marshal.SizeOf<Native.APPBARDATA>(), Hwnd = Handle };
    public void ReRegister() { _appbar = false; PlaceDock(); }
    void RemoveAppBar() { if (!_appbar) return; var d = Bar(); Native.SHAppBarMessage(1, ref d); _appbar = false; _barRect = ""; }

    // ---- Uygulama düğmeleri ----
    void Sync()
    {
        if (Handle == IntPtr.Zero) return;
        bool full = _app.Shell.Fullscreen.Contains(_mon);
        if (full != _full) { _full = full; if (full) { ClosePopup(); Hide(); } else { Show(); PlaceDock(); } }
        if (!full) Raise();

        var wins = _app.Shell.Windows.Where(w => !O.AllMonitors || w.Monitor == _mon).ToList();
        var order = new List<Item>(); var used = new HashSet<IntPtr>();
        foreach (var p in O.Pins)
        {
            var mine = wins.Where(w => !used.Contains(w.Hwnd) && Logic.SameApp(p, w.AppId, w.Exe)).ToList();
            foreach (var w in mine) used.Add(w.Hwnd);
            var it = Ensure(PinKey(p), p.Name, p.Path, p.AppId, default); it.Pin = p; it.Windows = mine; order.Add(it);
        }
        foreach (var g in wins.Where(w => !used.Contains(w.Hwnd)).GroupBy(w => w.Key))
        {
            var f = g.First();
            var it = Ensure(g.Key, AppName(f), f.Exe, f.AppId, f.Hwnd); it.Pin = null; it.Windows = g.ToList(); order.Add(it);
        }
        foreach (var dead in _items.Values.Except(order).ToList()) { _items.Remove(dead.Key); _apps.Children.Remove(dead.Root); if (_popItem == dead) ClosePopup(); }
        int at = _startBtn != null ? 1 : 0;
        foreach (var it in order)
        {
            if (at >= _apps.Children.Count || _apps.Children[at] != it.Root) { _apps.Children.Remove(it.Root); _apps.Children.Insert(Math.Min(at, _apps.Children.Count), it.Root); }
            at++; Paint(it);
        }
        FitIcons(order.Count);
        if (_popup.IsOpen && !_folderOpen && _popItem is { } open) { if (open.Windows.Count == 0) ClosePopup(); else OpenPopup(open); } else if (_folderOpen && _popItem is { } fo && !_items.ContainsValue(fo)) ClosePopup();
    }

    string AppName(WindowInfo w)
    {
        if (w.AppId != null && _app.Catalog.NameOf(w.AppId) is { } n) return n;
        if (w.Exe != null && _app.Catalog.ByExe(w.Exe) is { } a) return a.Name;
        if (w.Exe != null && System.IO.File.Exists(w.Exe)) { try { var d = System.Diagnostics.FileVersionInfo.GetVersionInfo(w.Exe).FileDescription; if (!string.IsNullOrWhiteSpace(d)) return d; } catch (System.IO.IOException) { } }
        return w.Title;
    }

    /// <summary>Simgeler ekrana sığmazsa hepsini birlikte küçültür.</summary>
    void FitIcons(int n)
    {
        var m = Native.MonitorInfo(_mon).Monitor; double len = (Vertical ? m.H : m.W) / (Native.Scale(_mon) * S);
        double status = Math.Max(Vertical ? _status.DesiredSize.Height : _status.DesiredSize.Width, 40) + 60;
        double avail = (len - status) / Math.Max(1, n + 1) - 10; if (O.ShowLabels && !Vertical) avail -= 90;
        double size = Math.Clamp(avail, 16, O.IconSize);
        if (Math.Abs(size - _icon) < 1) return;
        _icon = size; foreach (var i in _items.Values) i.Img.Width = i.Img.Height = size;
    }

    Item Ensure(string key, string name, string? path, string? id, IntPtr hwnd)
    {
        if (_items.TryGetValue(key, out var it)) { it.Name = name; return it; }
        var zoom = new ScaleTransform(1, 1);
        var img = new Image { Width = _icon, Height = _icon, LayoutTransform = zoom, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        var glow = new Border { CornerRadius = new CornerRadius(9) };
        var dots = new StackPanel { Orientation = Vertical ? Orientation.Vertical : Orientation.Horizontal };
        TextBlock? label = null; FrameworkElement body = img;
        if (O.ShowLabels && !Vertical) { label = Ui.Text(name, 12.5); label.MaxWidth = 90; label.Margin = new Thickness(8, 0, 4, 0); body = Ui.Row(0, img, label); }
        var root = new Grid { Background = Brushes.Transparent, Cursor = Cursors.Hand };
        double p = O.Padding, e = 4;
        switch (O.Edge)
        {
            case DockEdge.Alt: body.Margin = new Thickness(5, 0, 5, p + e / 2); body.VerticalAlignment = VerticalAlignment.Bottom; dots.HorizontalAlignment = HorizontalAlignment.Center; dots.VerticalAlignment = VerticalAlignment.Bottom; dots.Margin = new Thickness(0, 0, 0, 2.5); break;
            case DockEdge.Ust: body.Margin = new Thickness(5, p + e / 2, 5, 0); body.VerticalAlignment = VerticalAlignment.Top; dots.HorizontalAlignment = HorizontalAlignment.Center; dots.VerticalAlignment = VerticalAlignment.Top; dots.Margin = new Thickness(0, 2.5, 0, 0); break;
            case DockEdge.Sol: body.Margin = new Thickness(p + e / 2, 5, 0, 5); body.HorizontalAlignment = HorizontalAlignment.Left; dots.VerticalAlignment = VerticalAlignment.Center; dots.HorizontalAlignment = HorizontalAlignment.Left; dots.Margin = new Thickness(2.5, 0, 0, 0); break;
            default: body.Margin = new Thickness(0, 5, p + e / 2, 5); body.HorizontalAlignment = HorizontalAlignment.Right; dots.VerticalAlignment = VerticalAlignment.Center; dots.HorizontalAlignment = HorizontalAlignment.Right; dots.Margin = new Thickness(0, 0, 2.5, 0); break;
        }
        if (Vertical) { glow.Width = Thickness_ - 8; glow.HorizontalAlignment = EdgeH(); glow.Margin = new Thickness(4, 1, 4, 1); } else { glow.Height = Thickness_ - 8; glow.VerticalAlignment = EdgeV(); glow.Margin = new Thickness(1, 4, 1, 4); }
        var badge = new Border { CornerRadius = new CornerRadius(8), MinWidth = 16, Height = 16, Padding = new Thickness(4, 0, 4, 0), Visibility = Visibility.Collapsed, IsHitTestVisible = false }; badge.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        switch (O.Edge)
        {
            case DockEdge.Alt: AlignEdge(badge, HorizontalAlignment.Right, VerticalAlignment.Bottom); badge.Margin = new Thickness(0, 0, 0, p + _icon - 9); break;
            case DockEdge.Ust: AlignEdge(badge, HorizontalAlignment.Right, VerticalAlignment.Top); badge.Margin = new Thickness(0, p - 3, 0, 0); break;
            case DockEdge.Sol: AlignEdge(badge, HorizontalAlignment.Left, VerticalAlignment.Top); badge.Margin = new Thickness(p + _icon - 9, 0, 0, 0); break;
            default: AlignEdge(badge, HorizontalAlignment.Right, VerticalAlignment.Top); badge.Margin = new Thickness(0, 0, p - 3, 0); break;
        }
        root.Children.Add(glow); root.Children.Add(body); root.Children.Add(dots); root.Children.Add(badge);
        it = _items[key] = new Item { Key = key, Root = root, Img = img, Zoom = zoom, Dots = dots, Glow = glow, Badge = badge, Label = label, Name = name };
        var item = it;
        img.Source = null; if (key.StartsWith("grup:", StringComparison.Ordinal) && O.Pins.FirstOrDefault(x => x.Kind == PinKind.Grup && PinKey(x) == key) is { } grp) GroupIcon(grp.Apps!, s => img.Source = s); else IconService.Get(path, id, hwnd, s => { if (s != null) img.Source = s; else ReplaceWithLetter(item); });
        root.MouseEnter += (_, _) => { if (_folderOpen && _popItem == item) return; if (_popup.IsOpen) { _popItem = item; OpenPopup(item); } else { _popItem = item; _popOpen.Stop(); _popOpen.Start(); } };
        root.MouseLeave += (_, _) => { _popOpen.Stop(); item.Down = null; };
        root.MouseLeftButtonDown += (_, ev) => item.Down = ev.GetPosition(root);
        root.MouseLeftButtonUp += (_, ev) => { if (item.Down == null) return; item.Down = null; ev.Handled = true; Click(item); };
        root.MouseDown += (_, ev) => { if (ev.ChangedButton == MouseButton.Middle) { ev.Handled = true; LaunchNew(item); } };
        root.MouseWheel += (_, ev) =>
        {
            // O uygulama ses çalıyorsa yalnızca onun sesi değişir.
            if (item.Windows.FirstOrDefault()?.Exe is not { } exe) return; ev.Handled = true; if (_app.Audio.NudgeApp(exe, Math.Sign(ev.Delta) * .05) is { } v) _app.Island.ShowLevel(v < .005 ? "volume-x" : v < .5 ? "volume-1" : "volume-2", v, item.Name);
        };
        root.MouseRightButtonUp += (_, ev) => { ev.Handled = true; ClosePopup(); ShowMenu(ItemMenu(item)); };
        root.MouseMove += (_, ev) =>
        {
            if (item.Down is not { } d || item.Pin == null || ev.LeftButton != MouseButtonState.Pressed || (ev.GetPosition(root) - d).Length < 9) return;
            item.Down = null; ClosePopup(); DragDrop.DoDragDrop(root, new DataObject(PinFormat, item.Key), DragDropEffects.Move);
        };
        root.AllowDrop = true;
        root.DragOver += (_, ev) => { if (IsGroup(item) && ev.Data.GetDataPresent(DataFormats.FileDrop)) { ev.Effects = DragDropEffects.None; ev.Handled = true; return; } ev.Effects = ev.Data.GetDataPresent(PinFormat) && item.Pin != null ? DragDropEffects.Move : ev.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None; ev.Handled = true; };
        root.Drop += (_, ev) =>
        {
            ev.Handled = true;
            if (ev.Data.GetData(PinFormat) is string k && _items.TryGetValue(k, out var src) && src.Pin != null && item.Pin != null && src != item)
            {
                int to = O.Pins.IndexOf(item.Pin); O.Pins.Remove(src.Pin); O.Pins.Insert(Math.Clamp(to, 0, O.Pins.Count), src.Pin); SettingsStore.Save(); _app.SyncDocks();
            }
            else if (!IsGroup(item) && !IsFolder(item) && ev.Data.GetData(DataFormats.FileDrop) is string[] f) foreach (var x in f.Take(10)) _app.Report(WindowsActions.Launch(AppOf(item), x));
        };
        return it;
    }

    static void ReplaceWithLetter(Item it)
    {
        var dg = new DrawingGroup();
        using (var dc = dg.Open())
        {
            dc.DrawRoundedRectangle(Theme.Get("AccentSoft"), null, new Rect(0, 0, 48, 48), 12, 12);
            var t = new FormattedText(it.Name.Length > 0 ? it.Name[..1].ToUpper(System.Globalization.CultureInfo.GetCultureInfo("tr-TR")) : "?", System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 24, Theme.Get("Accent"), 1);
            dc.DrawText(t, new Point(24 - t.Width / 2, 24 - t.Height / 2));
        }
        it.Img.Source = new DrawingImage(dg);
    }

    void Paint(Item it)
    {
        bool active = it.Windows.Any(w => w.Hwnd == _app.Shell.Foreground), call = it.Windows.Any(w => _app.Shell.Attention.Contains(w.Hwnd));
        it.Glow.SetResourceReference(Border.BackgroundProperty, call ? "AccentSoftBrush" : "HoverBrush"); it.Glow.Opacity = active || call ? 1 : 0;
        int n = Math.Min(3, it.Windows.Count);
        while (it.Dots.Children.Count > n) it.Dots.Children.RemoveAt(0);
        while (it.Dots.Children.Count < n) it.Dots.Children.Add(new Border { CornerRadius = new CornerRadius(1.5), Margin = new Thickness(1) });
        foreach (Border d in it.Dots.Children)
        {
            double len = active && n == 1 ? 14 : 4; d.Width = Vertical ? 3 : len; d.Height = Vertical ? len : 3;
            d.SetResourceReference(Border.BackgroundProperty, active || call ? "AccentBrush" : "DimBrush");
        }
        if (active) _app.Notices.MarkRead(id => Same(it, id)); PaintBadge(it);
        System.Windows.Automation.AutomationProperties.SetName(it.Root, it.Name);
        it.Root.ToolTip = it.Windows.Count == 0 ? it.Name : null;
        if (it.Label != null) it.Label.Text = it.Windows.Count == 1 ? it.Windows[0].Title : it.Name;
    }

    static bool Same(Item it, string id) => id.Length > 0 && (string.Equals(it.Pin?.AppId, id, StringComparison.OrdinalIgnoreCase) || it.Windows.Any(w => string.Equals(w.AppId, id, StringComparison.OrdinalIgnoreCase)));
    void PaintBadge(Item it)
    {
        int n = O.ShowBadges ? _app.Notices.UnreadOf(id => Same(it, id)) : 0; it.Badge.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed; if (n == 0) return;
        var t = Ui.Text(n > 9 ? "9+" : n.ToString(), 10.5, "OnAccent", FontWeights.SemiBold); t.HorizontalAlignment = HorizontalAlignment.Center; it.Badge.Child = t;
    }
    /// <summary>Win+1…9: soldan n. uygulama.</summary>
    public void Activate(int n)
    {
        var it = _apps.Children.OfType<Grid>().Select(g => _items.Values.FirstOrDefault(i => i.Root == g)).Where(i => i != null).ElementAtOrDefault(n); if (it == null) return;
        if (it.Windows.Count < 2) { Click(it); return; }
        // Birden çok penceresi varsa her basışta sıradakine geç.
        int at = it.Windows.FindIndex(w => w.Hwnd == _app.Shell.Foreground); Native.Activate(it.Windows[(at + 1) % it.Windows.Count].Hwnd); _app.Shell.Refresh();
    }

    PinnedApp AppOf(Item it) => it.Pin ?? new PinnedApp
    {
        Name = it.Name, Path = it.Windows.FirstOrDefault()?.Exe ?? "",
        // Kimlik ancak Windows'un uygulama listesinde varsa başlatmaya yarar.
        AppId = it.Windows.FirstOrDefault() is { } w ? w.AppId != null && _app.Catalog.NameOf(w.AppId) != null ? w.AppId : w.Exe != null ? _app.Catalog.ByExe(w.Exe)?.AppId ?? "" : "" : ""
    };
    void LaunchNew(Item it) { if (IsGroup(it)) { OpenGroup(it); return; } if (IsFolder(it)) { OpenFolder(it); return; } ClosePopup(); _app.Report(WindowsActions.Launch(AppOf(it))); }

    void Click(Item it)
    {
        _popOpen.Stop();
        if (it.Windows.Count == 0) { LaunchNew(it); return; }
        if (it.Windows.Count > 1) { _popItem = it; OpenPopup(it); return; }
        ClosePopup(); var h = it.Windows[0].Hwnd;
        if (h == _app.Shell.Foreground && !Native.IsIconic(h)) Native.Minimize(h); else Native.Activate(h);
        _app.Shell.Refresh();
    }

    void Magnify(Point? p)
    {
        if (!O.Magnify) return;
        double reach = O.IconSize * 2.6;
        foreach (var it in _items.Values)
        {
            double k = 1;
            if (p is { } q && _apps.IsMouseOver)
            {
                var c = it.Root.TranslatePoint(new Point(it.Root.ActualWidth / 2, it.Root.ActualHeight / 2), _apps);
                k = Logic.Magnify(Vertical ? q.Y - c.Y : q.X - c.X, reach, O.MagnifyAmount);
            }
            if (p != null && _apps.IsMouseOver) { it.Zoom.BeginAnimation(ScaleTransform.ScaleXProperty, null); it.Zoom.BeginAnimation(ScaleTransform.ScaleYProperty, null); it.Zoom.ScaleX = it.Zoom.ScaleY = k; }
            else if (it.Zoom.ScaleX != 1)
            {
                var a = new System.Windows.Media.Animation.DoubleAnimation(1, Ui.Ms(160)); it.Zoom.BeginAnimation(ScaleTransform.ScaleXProperty, a); it.Zoom.BeginAnimation(ScaleTransform.ScaleYProperty, a);
            }
        }
    }

    // ---- Pencere listesi ----
    void OpenPopup(Item it)
    {
        if (it.Windows.Count == 0) { ClosePopup(); return; } _trayOpen = _folderOpen = false;
        var sig = it.Key + string.Join("|", it.Windows.Select(w => w.Hwnd + w.Title)) + _app.Shell.Foreground; if (_popup.IsOpen && _popSig == sig) { _popOut = 0; return; }
        _popItem = it; _popOut = 0; _popSig = sig;
        var m = Native.MonitorInfo(_mon).Monitor; bool live = O.Previews && it.Windows.Count <= (int)((Vertical ? m.H / 180.0 : m.W / 250.0) / (Native.Scale(_mon) * S));
        var p = live && !Vertical ? Ui.Row(0) : Ui.Col(0);
        foreach (var w in it.Windows)
        {
            if (live)
            {
                var img = new Image { Width = 44, Height = 44, Source = it.Img.Source, Opacity = .55 }; var area = new Grid { Width = 214, Height = 124, Background = Brushes.Transparent }; area.Children.Add(img); area.Children.Add(new LiveThumb(w.Hwnd));
                var cap = Ui.Text(w.Title, 12.5, "Text", w.Hwnd == _app.Shell.Foreground ? FontWeights.SemiBold : null); cap.Margin = new Thickness(4, 0, 4, 0);
                var top = Ui.Cols("*,auto", cap, Ui.IconButton("x", "Pencereyi kapat", () => { Native.Close(w.Hwnd); _app.Shell.Refresh(); }, 12, 6)); top.Width = 214;
                var card = Ui.Button(Ui.Col(4, top, area), () => { ClosePopup(); Native.Activate(w.Hwnd); }, null, null); card.Padding = new Thickness(7, 3, 7, 7); System.Windows.Automation.AutomationProperties.SetName(card, w.Title); p.Children.Add(card); continue;
            }
            var t = Ui.Text(w.Title, 13, "Text", w.Hwnd == _app.Shell.Foreground ? FontWeights.SemiBold : null); t.MaxWidth = 260;
            var b = Ui.Button(t, () => { ClosePopup(); Native.Activate(w.Hwnd); }); b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Padding = new Thickness(11, 8, 11, 8);
            p.Children.Add(Ui.Cols("*,auto", b, Ui.IconButton("x", "Pencereyi kapat", () => { Native.Close(w.Hwnd); _app.Shell.Refresh(); }, 13, 8)));
        }
        ShowPopup(p, it.Root); _popClose.Start();
    }
    void ShowPopup(UIElement p, FrameworkElement at)
    {
        var box = new Border { Padding = new Thickness(5), Child = p, BorderThickness = new Thickness(1), MinWidth = 150, LayoutTransform = new ScaleTransform(S, S) };
        box.SetResourceReference(Border.BackgroundProperty, "SolidBrush"); box.SetResourceReference(Border.BorderBrushProperty, "TrackBrush");
        box.SetResourceReference(System.Windows.Documents.TextElement.FontFamilyProperty, "AppFont"); box.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "TextBrush");
        bool same = _popup.IsOpen && _popup.PlacementTarget == at;
        if (!same) _popup.IsOpen = false;
        _popup.Child = box; _popup.PlacementTarget = at;
        _popup.Placement = PlacementMode.Custom;
        _popup.CustomPopupPlacementCallback = (ps, ts, _) => new[] { new CustomPopupPlacement(O.Edge switch
        {
            DockEdge.Alt => new Point((ts.Width - ps.Width) / 2, -ps.Height - 6), DockEdge.Ust => new Point((ts.Width - ps.Width) / 2, ts.Height + 6),
            DockEdge.Sol => new Point(ts.Width + 6, (ts.Height - ps.Height) / 2), _ => new Point(-ps.Width - 6, (ts.Height - ps.Height) / 2)
        }, PopupPrimaryAxis.None) };
        _popup.IsOpen = true;
        if (PresentationSource.FromVisual(box) is System.Windows.Interop.HwndSource hs) { int round = 2; Native.DwmSetWindowAttribute(hs.Handle, 33, ref round, 4); } // Windows 11 köşeleri yuvarlar
    }
    string _popSig = "";
    public bool PopupOpen => _popup.IsOpen;
    /// <summary>Tanılama: ilk açık uygulamanın önizlemesini açar, çalışan canlı görüntü sayısını döndürür.</summary>
    public async System.Threading.Tasks.Task<(int Live, int Windows)> TryPreview()
    {
        var it = _items.Values.FirstOrDefault(i => i.Windows.Count > 0); if (it == null) return (0, 0); _popClose.Stop(); OpenPopup(it); _popClose.Stop(); await System.Threading.Tasks.Task.Delay(500);
        int n = 0; void Walk(DependencyObject d) { if (d is LiveThumb { Working: true }) n++; for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) Walk(VisualTreeHelper.GetChild(d, i)); } if (_popup.Child != null) Walk(_popup.Child); int w = it.Windows.Count; ClosePopup(); return (n, w);
    }
    void ClosePopup() { _popSig = ""; _popOpen.Stop(); _popClose.Stop(); _popup.IsOpen = false; _popOut = 0; _trayOpen = _folderOpen = false; _folderGen++; }

    // ---- Menüler ----
    void ShowMenu(ContextMenu m)
    {
        // Odak alınmazsa menü, başka yere tıklanınca kapanmaz.
        AllowFocus(true); m.SetResourceReference(FontFamilyProperty, "AppFont");
        m.PlacementTarget = this; m.Placement = PlacementMode.MousePoint; m.Closed += (_, _) => AllowFocus(false); m.IsOpen = true;
    }

    ContextMenu ItemMenu(Item it)
    {
        if (IsGroup(it) || IsFolder(it)) return PinMenu(it);
        var m = new ContextMenu(); int n = it.Windows.Count;
        m.Items.Add(Ui.Item(n > 0 ? "Yeni pencere" : "Aç", () => LaunchNew(it)));
        if (it.Pin == null) m.Items.Add(Ui.Item("Çubuğa sabitle", () => { var a = AppOf(it); O.Pins.Add(a); SettingsStore.Save(); _app.SyncDocks(); }));
        else
        {
            m.Items.Add(Ui.Item("Sabitlemeyi kaldır", () => { O.Pins.Remove(it.Pin); SettingsStore.Save(); _app.SyncDocks(); }));
        }
        m.Items.Add(GroupMenu(it));
        if (it.Windows.FirstOrDefault()?.Exe is { } exe) m.Items.Add(Ui.Item("Dosya konumunu aç", () => WindowsActions.Open("explorer.exe", $"/select,\"{exe}\"")));
        if (n > 0) m.Items.Add(Ui.Item(n == 1 ? "Pencereyi kapat" : $"{n} pencereyi kapat", () => { foreach (var w in it.Windows.ToList()) Native.Close(w.Hwnd); }));
        return m;
    }

    ContextMenu BarMenu()
    {
        var m = new ContextMenu();
        m.Items.Add(Ui.Item("Çubuk ayarları", () => _app.ShowSettings("cubuk")));
        m.Items.Add(Ui.Item("Klasör sabitle", () => { var d = new Microsoft.Win32.OpenFolderDialog { Title = "Çubuğa sabitlenecek klasör" }; if (d.ShowDialog() == true && PinFolder(d.FolderName)) { SettingsStore.Save(); _app.SyncDocks(); } }));
        if (_app.ModeMenu() is { } modes) m.Items.Add(modes);
        m.Items.Add(Ui.Item("Sonraki duvar kağıdı", _app.NextWallpaper));
        m.Items.Add(Ui.Item("Görev Yöneticisi", () => _app.Report(WindowsActions.Open("taskmgr.exe"))));
        m.Items.Add(Ui.Item("Windows ayarları", () => _app.Report(WindowsActions.Open("ms-settings:"))));
        m.Items.Add(Ui.Item("Windows görev çubuğuna dön", () => { O.Enabled = false; SettingsStore.Commit(); }));
        m.Items.Add(Ui.Item("Kıyı'dan çık", _app.Quit));
        return m;
    }

    // ---- Başlat ve durum alanı ----
    FrameworkElement StartButton()
    {
        double sz = O.IconSize * .74;
        var b = Ui.Button(Ui.StartIcon(sz, O.StartIcon), () => _app.ToggleStart(this), null, "Başlat"); b.Padding = new Thickness((O.IconSize + 6 - sz) / 2);
        b.PreviewMouseRightButtonUp += (_, e) => { e.Handled = true; Native.Press(0x5B, 0x58); }; // Win+X
        b.HorizontalAlignment = EdgeH(); b.VerticalAlignment = EdgeV(); double c = (Thickness_ - O.IconSize - 6) / 2;
        b.Margin = O.Edge switch { DockEdge.Alt => new Thickness(0, 0, 4, c), DockEdge.Ust => new Thickness(0, c, 4, 0), DockEdge.Sol => new Thickness(c, 0, 0, 4), _ => new Thickness(0, 0, c, 4) };
        return b;
    }
    public Point StartAnchor() => (_startBtn ?? _apps).PointToScreen(new Point(0, 0));

    void Status(Func<string> icon, string tip, Action click, Func<string>? text = null, Func<bool>? show = null, Action<int>? wheel = null)
    {
        var holder = new ContentControl { Focusable = false }; var t = Ui.Text("", 12.5, "Text", FontWeights.SemiBold);
        FrameworkElement c = holder; if (text != null) { t.Margin = Vertical ? new Thickness(0, 2, 0, 0) : new Thickness(6, 0, 0, 0); c = Vertical ? Ui.Col(0, holder, t) : Ui.Row(0, holder, t); t.HorizontalAlignment = HorizontalAlignment.Center; }
        var b = Ui.Button(c, click, null, tip); b.Padding = new Thickness(7); b.VerticalAlignment = VerticalAlignment.Center; b.HorizontalAlignment = HorizontalAlignment.Center;
        if (wheel != null) b.MouseWheel += (_, e) => { e.Handled = true; wheel(Math.Sign(e.Delta)); };
        string shown = "";
        _statusTicks.Add(() =>
        {
            b.Visibility = show?.Invoke() != false ? Visibility.Visible : Visibility.Collapsed;
            var i = icon(); if (i != shown) { shown = i; holder.Content = Ui.Icon(i, 17); }
            if (text != null) { var s = text(); if (t.Text != s) { t.Text = s; t.Visibility = s.Length > 0 ? Visibility.Visible : Visibility.Collapsed; } }
        });
        _status.Children.Add(b);
    }

    void BuildStatus()
    {
        var st = _app.Status; var au = _app.Audio;
        if (O.ShowTrayButton) Status(() => O.Edge == DockEdge.Ust ? "chevron-down" : "chevron-up", O.TrayIcons ? "Sistem tepsisi" : "Sistem tepsisi: Windows görev çubuğunu 8 saniye göster", () => { if (!_app.Tray.Active) TaskbarController.Peek(TimeSpan.FromSeconds(8)); else if (_trayOpen) ClosePopup(); else { ClosePopup(); OpenTray(); } });
        _trayBtn = O.ShowTrayButton ? (FrameworkElement)_status.Children[^1] : null;
        if (O.ShowNetwork) Status(() => st.Net == NetKind.Yok ? "wifi-off" : st.Net == NetKind.Kablolu ? "ethernet-port" : "wifi", "Ağ", () => _app.OpenIsland("kontrol", 0x41));
        if (O.ShowVolume) Status(() => IslandWindow.VolumeIcon(au), "Ses. Tekerlekle ayarla", () => _app.OpenIsland("kontrol", 0x41), null, null, d => au.Set(au.Volume + d * .02));
        if (O.ShowBattery) Status(() => st.Charging ? "battery-charging" : "battery", "Pil", () => WindowsActions.Open("ms-settings:powersleep"), () => $"%{st.Battery}", () => st.HasBattery);
        if (O.ShowBell) Status(() => SettingsStore.Current.Notifications.Quiet ? "bell-off" : "bell", "Bildirimler", () => _app.OpenIsland("bildirim", 0x4E), () => _app.Notices.Unread > 0 ? _app.Notices.Unread.ToString() : "");
        if (O.ShowModes && SettingsStore.Current.Modes.Count > 0) Status(() => Modes.Active(SettingsStore.Current)?.Icon ?? "layers", "Ortam", () => { var m = new ContextMenu(); foreach (var i in _app.ModeItems()) m.Items.Add(i); ShowMenu(m); });
        if (O.ShowClock)
        {
            var tr = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");
            var a = Ui.Text("", 13, "Text", FontWeights.SemiBold); var d = Ui.Text("", 11.5, "Dim"); var al = Vertical ? HorizontalAlignment.Center : HorizontalAlignment.Right; a.HorizontalAlignment = d.HorizontalAlignment = al;
            var b = Ui.Button(Ui.Col(0, a, d), () => _app.OpenIsland("takvim", 0x4E), null, "Takvim"); b.Padding = Vertical ? new Thickness(2, 6, 2, 6) : new Thickness(9, 3, 9, 3); b.VerticalAlignment = VerticalAlignment.Center;
            _statusTicks.Add(() => { var n = DateTime.Now; var s = n.ToString(SettingsStore.Current.Island.Clock24h ? "HH:mm" : "h:mm", tr); if (a.Text != s) a.Text = s; var x = n.ToString(Vertical ? "d MMM" : "d MMMM ddd", tr); if (d.Text != x) d.Text = x; });
            _status.Children.Add(b);
        }
        if (O.ShowDesktopButton)
        {
            var b = Ui.Button(Ui.Icon("monitor", 16, "Dim"), () => Native.Press(0x5B, 0x44), null, "Masaüstünü göster"); b.Padding = new Thickness(7); b.VerticalAlignment = VerticalAlignment.Center; b.HorizontalAlignment = HorizontalAlignment.Center; _status.Children.Add(b);
        }
    }

    // ---- Otomatik gizleme ----
    void AutoHideTick()
    {
        bool hide = false;
        if (O.AutoHide && Native.GetCursorPos(out var c))
        {
            var m = Native.MonitorInfo(_mon).Monitor; int reach = _slid ? 2 : (int)(Reserved * Native.Scale(_mon)) + 6;
            bool on = c.X >= m.L && c.X < m.R && c.Y >= m.T && c.Y < m.B;
            bool near = on && O.Edge switch { DockEdge.Alt => c.Y >= m.B - reach, DockEdge.Ust => c.Y < m.T + reach, DockEdge.Sol => c.X < m.L + reach, _ => c.X >= m.R - reach };
            _outside = near || _popup.IsOpen || _app.StartOpen || _app.Shell.Attention.Count > 0 ? 0 : _outside + 1;
            hide = _outside >= 3;
        }
        if (hide == _slid) return; _slid = hide;
        double d = hide ? Thickness_ + O.Gap * 2 + Extra : 0; if (O.Edge is DockEdge.Ust or DockEdge.Sol) d = -d;
        _slide.BeginAnimation(Vertical ? TranslateTransform.XProperty : TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(d, Ui.Ms(200)) { EasingFunction = new System.Windows.Media.Animation.CubicEase() });
    }
}
