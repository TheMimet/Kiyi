using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Kiyi.UI;

/// <summary>Masaüstünde, bütün pencerelerin altında duran küçük araç: saat, hava, müzik ya da not.</summary>
public sealed class WidgetWindow : OverlayWindow
{
    static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    readonly App _app; readonly Widget _w; readonly DispatcherTimer _t; readonly Border _card = new() { CornerRadius = new CornerRadius(20), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    Action? _tick; bool _desk; Native.POINT? _grab; Point _from; string _sig = "";
    static WidgetOptions O => SettingsStore.Current.Widgets;
    public WidgetKind Kind => _w.Kind;
    public Widget Item => _w;
    public FrameworkElement Card => _card;
    protected override IntPtr Layer => _desk ? Native.HWND_TOPMOST : new IntPtr(1);

    public WidgetWindow(App app, Widget w)
    {
        _app = app; _w = w; Topmost = false; Title = "Kıyı aracı"; Content = _card; SizeToContent = SizeToContent.WidthAndHeight;
        _t = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) }; _t.Tick += (_, _) => { _tick?.Invoke(); Sink(); };
        void Refresh() => Dispatcher.BeginInvoke(Build); if (w.Kind == WidgetKind.Muzik) app.Media.Changed += Refresh; if (w.Kind == WidgetKind.Hava) app.Weather.Changed += Refresh; app.Shell.Changed += Sink;
        Closed += (_, _) => { _t.Stop(); app.Media.Changed -= Refresh; app.Weather.Changed -= Refresh; app.Shell.Changed -= Sink; };
        SizeChanged += (_, _) => Put();
        MouseLeftButtonDown += (_, e) => { if (O.Locked || !Native.GetCursorPos(out var p) || !Native.GetWindowRect(Handle, out var r)) return; _grab = p; _from = new(r.L, r.T); CaptureMouse(); };
        MouseMove += (_, _) => { if (_grab is { } g && Native.GetCursorPos(out var p)) Native.SetWindowPos(Handle, Layer, (int)_from.X + p.X - g.X, (int)_from.Y + p.Y - g.Y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE); };
        MouseLeftButtonUp += (_, _) => Release(); LostMouseCapture += (_, _) => Release();
        MouseRightButtonUp += (_, e) => { e.Handled = true; Menu(); };
    }
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e); HwndSource.FromHwnd(Handle).AddHook(Hook);
    }
    /// <summary>Üstüne tıklansa da öteki pencerelerin önüne geçmez.</summary>
    unsafe IntPtr Hook(IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) { if (m == 0x46 && !_desk) { var after = (IntPtr*)l + 1; if ((*(uint*)((byte*)l + 32) & 4) == 0) *after = new IntPtr(1); } return default; }

    /// <summary>"Masaüstünü göster" masaüstünü pencerelerin üstüne çıkarır; o sırada araçlar da görünür kalsın.</summary>
    void Sink()
    {
        if (Handle == default || _app.Demo) return; bool under = false;
        for (var h = Native.GetWindow(Handle, 3); h != default; h = Native.GetWindow(h, 3)) if (Native.IsWindowVisible(h) && Native.Class(h) is "Progman" or "WorkerW" && Native.GetWindowRect(h, out var r) && r.W > 200) { under = true; break; }
        bool desk = under || _desk && Native.Class(Native.GetForegroundWindow()) is "Progman" or "WorkerW"; if (desk == _desk) return; _desk = desk; if (!desk) Native.SetWindowPos(Handle, new IntPtr(-2), 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE); Raise();
    }

    void Release()
    {
        if (_grab == null) return; _grab = null; ReleaseMouseCapture(); if (!Native.GetWindowRect(Handle, out var r)) return;
        var mon = Native.MonitorFromWindow(Handle, 2); var m = Native.MonitorInfo(mon).Monitor; double k = Native.Scale(mon);
        _w.Screen = Screens().FirstOrDefault(s => s.Mon == mon).Name ?? ""; _w.X = (r.L - m.L) / k; _w.Y = (r.T - m.T) / k; SettingsStore.Save(); Put();
    }
    static List<(IntPtr Mon, string Name)> Screens() => System.Windows.Forms.Screen.AllScreens.Select(s => (Native.MonitorFromPoint(new Native.POINT { X = s.Bounds.X + 5, Y = s.Bounds.Y + 5 }, 2), s.DeviceName)).ToList();

    /// <summary>Kayıtlı yere koyar; ekran değiştiyse görünür alana çeker.</summary>
    public void Put()
    {
        if (Handle == default || _grab != null) return; var mon = Screens().FirstOrDefault(s => s.Name == _w.Screen).Mon; if (mon == default) mon = Native.PrimaryMonitor();
        var i = Native.MonitorInfo(mon); double k = Native.Scale(mon); if (!Native.GetWindowRect(Handle, out var r)) return;
        double x = i.Monitor.L + _w.X * k, y = i.Monitor.T + _w.Y * k; x = Math.Clamp(x, i.Work.L, Math.Max(i.Work.L, i.Work.R - r.W)); y = Math.Clamp(y, i.Work.T, Math.Max(i.Work.T, i.Work.B - r.H));
        Native.SetWindowPos(Handle, Layer, (int)x, (int)y, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    void Menu()
    {
        var m = new ContextMenu(); m.SetResourceReference(FontFamilyProperty, "AppFont");
        foreach (var (n, v) in new[] { ("Küçük", .8), ("Orta", 1.0), ("Büyük", 1.35) }) m.Items.Add(Ui.Item(n, () => { _w.Scale = v; SettingsStore.Save(); _sig = ""; Build(); }, Math.Abs(_w.Scale - v) > .01));
        m.Items.Add(new System.Windows.Controls.Separator()); m.Items.Add(Ui.Item(O.Locked ? "Yer kilidini aç" : "Yerini kilitle", () => { O.Locked = !O.Locked; SettingsStore.Save(); }));
        m.Items.Add(Ui.Item("Araç ayarları", () => _app.ShowSettings("araclar"))); m.Items.Add(Ui.Item("Kaldır", () => { _w.On = false; SettingsStore.Commit(); }));
        AllowFocus(true); m.PlacementTarget = this; m.Closed += (_, _) => AllowFocus(false); m.IsOpen = true;
    }

    // ---- İçerik ----
    static TextBlock T(string s, double size, string brush = "Text", FontWeight? w = null) => Ui.Text(s, size, brush, w);
    public void Build()
    {
        bool plain = O.Style == WidgetStyle.Yalin; var m = _app.Media.State;
        var sig = $"{plain}|{_w.Scale}|{Theme.Get("Bg")}|{(_w.Kind == WidgetKind.Muzik ? $"{m?.Title}|{m?.Artist}|{m?.Playing}|{m?.Art?.GetHashCode()}" : "")}|{(_w.Kind == WidgetKind.Hava ? _app.Weather.Now?.GetHashCode() + SettingsStore.Current.Weather.City + _app.Weather.Problem : "")}";
        if (sig == _sig) return; _sig = sig; _tick = null;
        // Yalın görünümde yazı doğrudan duvar kağıdının üstünde: her zeminde okunsun diye beyaz ve gölgeli.
        if (plain) { Resources["TextBrush"] = Brushes.White; Resources["DimBrush"] = new SolidColorBrush(Color.FromArgb(215, 255, 255, 255)); } else { Resources.Remove("TextBrush"); Resources.Remove("DimBrush"); }
        _card.Child = _w.Kind switch { WidgetKind.Saat => Clock(), WidgetKind.Hava => Weather(), WidgetKind.Muzik => Music(), _ => Note() };
        _card.Padding = new Thickness(plain && _w.Kind != WidgetKind.Not ? 6 : 18); _card.LayoutTransform = new ScaleTransform(_w.Scale, _w.Scale); _card.Effect = plain ? new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 10, ShadowDepth = 1, Opacity = .75 } : null;
        if (plain && _w.Kind != WidgetKind.Not) _card.Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)); else _card.SetResourceReference(Border.BackgroundProperty, "BgBrush"); // 1/255: sürüklenebilsin
        _tick?.Invoke(); _t.Start();
    }
    UIElement Clock()
    {
        var a = T("", 64, "Text", FontWeights.SemiBold); a.LineHeight = 66; a.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; var d = T("", 17, "Dim"); d.Margin = new Thickness(4, 2, 0, 0); System.Windows.Documents.Typography.SetNumeralAlignment(a, FontNumeralAlignment.Tabular);
        _tick = () => { var n = DateTime.Now; var s = n.ToString(SettingsStore.Current.Island.Clock24h ? "HH:mm" : "h:mm", Tr); if (a.Text != s) a.Text = s; var x = n.ToString("d MMMM dddd", Tr); if (d.Text != x) d.Text = x; };
        return Ui.Col(0, a, d);
    }
    UIElement Weather()
    {
        var o = SettingsStore.Current.Weather;
        if (o.City.Length == 0) { var b = Ui.Button("Şehir seç", () => _app.ShowSettings("icerik"), "Soft"); b.HorizontalAlignment = HorizontalAlignment.Left; return Ui.Col(8, T("Hava durumu", 14, "Text", FontWeights.SemiBold), b); }
        if (_app.Weather.Now is not { } n) return Ui.Col(3, T(o.City, 14, "Text", FontWeights.SemiBold), T(_app.Weather.Problem ?? "Yükleniyor", 13, "Dim"));
        var (text, icon) = WeatherFeeds.Describe(n.Code, n.Day); var deg = T(WeatherFeeds.Deg(n.Temp), 46, "Text", FontWeights.SemiBold); deg.Margin = new Thickness(12, 0, 0, 0);
        var c = Ui.Col(1, T(o.City, 15, "Text", FontWeights.SemiBold), T(text, 13, "Dim"), T(n.Days.Count > 0 ? $"En çok {WeatherFeeds.Deg(n.Days[0].Max)}, en az {WeatherFeeds.Deg(n.Days[0].Min)}" : "", 13, "Dim")); c.VerticalAlignment = VerticalAlignment.Center; c.Margin = new Thickness(16, 0, 0, 0);
        return Ui.Row(0, Ui.Icon(icon, 46, "Accent"), deg, c);
    }
    UIElement Music()
    {
        var m = _app.Media.State; var t = T(m?.Title ?? "Çalan bir şey yok", 15, "Text", FontWeights.SemiBold); var a = T(m?.Artist ?? "", 13, "Dim"); foreach (var x in new[] { t, a }) { x.MaxWidth = 210; x.HorizontalAlignment = HorizontalAlignment.Left; }
        var c = Ui.Col(1, t, a); c.Width = 210; if (m != null) { var r = Ui.Row(2, Ui.IconButton("skip-back", "Önceki", _app.Media.Prev, 17, 7), Ui.IconButton(m.Playing ? "pause" : "play", m.Playing ? "Duraklat" : "Çal", _app.Media.Toggle, 19, 7), Ui.IconButton("skip-forward", "Sonraki", _app.Media.Next, 17, 7)); r.Margin = new Thickness(-7, 5, 0, 0); c.Children.Add(r); }
        c.VerticalAlignment = VerticalAlignment.Center; c.Margin = new Thickness(16, 0, 0, 0); return Ui.Row(0, Ui.Image(m?.Art, 92, 14, "music"), c);
    }
    UIElement Note()
    {
        var d = _app.Data; var n = new TextBox { Tag = "Not yaz", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontSize = 14, Width = 240, Height = 170, Text = d.Data.Note, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top, Padding = new Thickness(10, 8, 10, 8) };
        n.PreviewMouseLeftButtonDown += (_, _) => { AllowFocus(true); n.Focus(); }; n.LostKeyboardFocus += (_, _) => AllowFocus(false); n.TextChanged += (_, _) => { if (n.IsKeyboardFocused && d.Data.Note != n.Text) { d.Data.Note = n.Text; d.Touch(false); } };
        _tick = () => { if (!n.IsKeyboardFocused && n.Text != d.Data.Note) n.Text = d.Data.Note; };
        var h = Ui.Row(7, Ui.Icon("notebook-pen", 14, "Accent"), T("Notlar", 13, "Dim")); h.Margin = new Thickness(0, 0, 0, 8); return Ui.Col(0, h, n);
    }
}
