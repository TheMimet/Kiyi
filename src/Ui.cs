using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Kiyi.UI;

public static class Theme
{
    public sealed record Preset(string Name, string Background, string Text, string Accent);
    public static readonly Preset[] Presets =
    {
        new("Gece", "#101216", "#F4F3EF", "#F2B45C"),
        new("Kömür", "#1E1E1E", "#EDEDED", "#7FC8A9"),
        new("Derin deniz", "#0B1F2A", "#E6F1F2", "#4FC3C7"),
        new("Orman", "#14211A", "#EAF1E6", "#A9CF6B"),
        new("Kiremit", "#2A1613", "#F7EAE4", "#F08A5D"),
        new("Kâğıt", "#F6F4EE", "#23221F", "#B4532A"),
        new("Buz", "#EEF3F6", "#1B2A33", "#1F7A9C"),
    };

    public static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    static double Lum(Color c)
    {
        static double f(byte b) { var v = b / 255.0; return v <= .03928 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4); }
        return .2126 * f(c.R) + .7152 * f(c.G) + .0722 * f(c.B);
    }
    static SolidColorBrush B(Color c, double a = 1) { var b = new SolidColorBrush(Color.FromArgb((byte)(a * 255), c.R, c.G, c.B)); b.Freeze(); return b; }

    /// <summary>Masaüstü resminden çıkarılan renkler; hesaplanana kadar null.</summary>
    public static (string Background, string Text, string Accent)? FromWallpaper;

    public static void Apply()
    {
        var o = SettingsStore.Current.Look; var r = Application.Current.Resources;
        var auto = o.FromWallpaper ? FromWallpaper : null;
        var bg = C(auto?.Background ?? o.Background); var tx = C(auto?.Text ?? o.Text);
        var ac = C(auto?.Accent ?? (o.UseWindowsAccent ? WindowsActions.AccentColor() ?? o.Accent : o.Accent));
        r["BgBrush"] = B(bg, o.Opacity); r["SolidBrush"] = B(bg); r["GlassBrush"] = B(bg, Math.Min(o.Opacity, .5)); r["TextBrush"] = B(tx);
        r["DimBrush"] = B(tx, .66); r["FaintBrush"] = B(tx, .08); r["HoverBrush"] = B(tx, .12); r["TrackBrush"] = B(tx, .22);
        r["AccentBrush"] = B(ac); r["AccentSoftBrush"] = B(ac, .2);
        r["OnAccentBrush"] = Lum(ac) > .32 ? B(Color.FromRgb(20, 18, 14)) : Brushes.White;
        r["AppFont"] = new FontFamily(o.Font + ", Segoe UI Variable Text, Segoe UI, Arial");
    }
    public static Brush Get(string key) => (Brush)Application.Current.Resources[key + "Brush"];
}

public static class Ui
{
    static readonly Dictionary<string, Geometry> Geo = new();
    public static Geometry Geometry(string name)
    {
        if (Geo.TryGetValue(name, out var g)) return g;
        g = System.Windows.Media.Geometry.Parse(IconData.Paths[name]); g.Freeze();
        return Geo[name] = g;
    }

    public static FrameworkElement Icon(string name, double size = 18, string brush = "")
    {
        var p = new Path { Data = Geometry(name), StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        if (name is "play" or "pause" or "skip-back" or "skip-forward") BindBrush(p, Shape.FillProperty, brush);
        BindBrush(p, Shape.StrokeProperty, brush);
        var c = new Canvas { Width = 24, Height = 24 }; c.Children.Add(p);
        return new Viewbox { Width = size, Height = size, Child = c };
    }
    /// <summary>Başlat düğmesinin simgesi: dört pencere camı ya da ızgara.</summary>
    public static FrameworkElement StartIcon(double size, StartIcon kind)
    {
        if (kind == Kiyi.StartIcon.Izgara) return Icon("layout-grid", size, "Accent");
        var g = new GeometryGroup(); foreach (var x in new[] { 2.0, 12.6 }) foreach (var y in new[] { 2.0, 12.6 }) g.Children.Add(new RectangleGeometry(new Rect(x, y, 9.4, 9.4), .9, .9)); g.Freeze();
        var p = new Path { Data = g };
        if (kind == Kiyi.StartIcon.Vurgu) p.SetResourceReference(Shape.FillProperty, "AccentBrush");
        else { var b = new LinearGradientBrush(Color.FromRgb(0x7A, 0xD7, 0xFF), Color.FromRgb(0x0A, 0x78, 0xDE), 45); b.Freeze(); p.Fill = b; }
        var c = new Canvas { Width = 24, Height = 24 }; c.Children.Add(p);
        return new Viewbox { Width = size, Height = size, Child = c };
    }
    static void BindBrush(Path p, DependencyProperty dp, string brush)
    {
        // Boş bırakılırsa simge, içinde bulunduğu düğmenin yazı rengini alır.
        if (brush.Length > 0) p.SetResourceReference(dp, brush + "Brush");
        else p.SetBinding(dp, new System.Windows.Data.Binding { Path = new PropertyPath(TextElement_Foreground), RelativeSource = new(System.Windows.Data.RelativeSourceMode.Self) });
    }
    static readonly DependencyProperty TextElement_Foreground = System.Windows.Documents.TextElement.ForegroundProperty;

    public static TextBlock Text(string s, double size = 13, string brush = "Text", FontWeight? weight = null)
    {
        var t = new TextBlock { Text = s, FontSize = size, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        if (weight != null) t.FontWeight = weight.Value;
        t.SetResourceReference(TextBlock.ForegroundProperty, brush + "Brush");
        return t;
    }

    public static Button Button(object content, Action click, string? style = null, string? tip = null)
    {
        var b = new Button { Content = content };
        if (style != null) b.SetResourceReference(FrameworkElement.StyleProperty, style);
        if (tip != null) { b.ToolTip = tip; System.Windows.Automation.AutomationProperties.SetName(b, tip); }
        b.Click += (_, e) => { e.Handled = true; click(); };
        return b;
    }
    public static Button IconButton(string icon, string tip, Action click, double size = 18, double pad = 8)
    {
        var b = Button(Icon(icon, size), click, null, tip); b.Padding = new Thickness(pad); return b;
    }

    public static StackPanel Row(double gap, params UIElement[] items) => Stack(Orientation.Horizontal, gap, items);
    public static StackPanel Col(double gap, params UIElement[] items) => Stack(Orientation.Vertical, gap, items);
    static StackPanel Stack(Orientation o, double gap, UIElement[] items)
    {
        var p = new StackPanel { Orientation = o };
        foreach (var i in items)
        {
            if (p.Children.Count > 0 && i is FrameworkElement f)
                f.Margin = o == Orientation.Horizontal ? new Thickness(f.Margin.Left + gap, f.Margin.Top, f.Margin.Right, f.Margin.Bottom) : new Thickness(f.Margin.Left, f.Margin.Top + gap, f.Margin.Right, f.Margin.Bottom);
            p.Children.Add(i);
        }
        return p;
    }

    /// <summary>"auto,*,120" biçiminde sütunlu ızgara.</summary>
    public static Grid Cols(string spec, params UIElement[] items) => MakeGrid(spec, true, items);
    public static Grid Rows(string spec, params UIElement[] items) => MakeGrid(spec, false, items);
    static Grid MakeGrid(string spec, bool cols, UIElement[] items)
    {
        var g = new Grid();
        foreach (var s in spec.Split(','))
        {
            var l = s == "auto" ? GridLength.Auto : s.EndsWith('*') ? new GridLength(s.Length == 1 ? 1 : double.Parse(s[..^1], System.Globalization.CultureInfo.InvariantCulture), GridUnitType.Star) : new GridLength(double.Parse(s, System.Globalization.CultureInfo.InvariantCulture));
            if (cols) g.ColumnDefinitions.Add(new() { Width = l }); else g.RowDefinitions.Add(new() { Height = l });
        }
        for (int i = 0; i < items.Length; i++) { if (cols) Grid.SetColumn(items[i], i); else Grid.SetRow(items[i], i); g.Children.Add(items[i]); }
        return g;
    }

    public static ScrollViewer Scroll(UIElement e) => new() { Content = e, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };

    public static FrameworkElement Empty(string icon, string title, string? hint = null)
    {
        var t = Text(title, 14, "Text"); t.HorizontalAlignment = HorizontalAlignment.Center;
        var p = Col(8, Icon(icon, 26, "Dim"), t);
        if (hint != null) { var h = Text(hint, 12.5, "Dim"); h.TextWrapping = TextWrapping.Wrap; h.TextAlignment = TextAlignment.Center; h.MaxWidth = 340; p.Children.Add(h); h.Margin = new Thickness(0, 4, 0, 0); }
        p.HorizontalAlignment = HorizontalAlignment.Center; p.VerticalAlignment = VerticalAlignment.Center;
        return p;
    }

    public static Border Card(UIElement child, double pad = 12)
    {
        var b = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(pad), Child = child };
        b.SetResourceReference(Border.BackgroundProperty, "FaintBrush"); return b;
    }

    public static Border Image(ImageSource? src, double size, double radius, string fallbackIcon)
    {
        var b = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(radius), VerticalAlignment = VerticalAlignment.Center };
        if (src != null) b.Background = new ImageBrush(src) { Stretch = Stretch.UniformToFill };
        else { b.SetResourceReference(Border.BackgroundProperty, "AccentSoftBrush"); var i = Icon(fallbackIcon, size * .45, "Accent"); i.HorizontalAlignment = HorizontalAlignment.Center; i.VerticalAlignment = VerticalAlignment.Center; b.Child = i; }
        return b;
    }

    public static ProgressArc Arc(double size) => new() { Width = size, Height = size };

    public static Duration Ms(double ms) => new(TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? ms / SettingsStore.Current.Look.AnimationSpeed : 0));
    public static void Animate(FrameworkElement e, DependencyProperty p, double to, double ms, bool spring = false)
    {
        var a = new DoubleAnimation(to, Ms(ms)) { EasingFunction = spring ? new BackEase { Amplitude = .22, EasingMode = EasingMode.EaseOut } : new CubicEase { EasingMode = EasingMode.EaseOut } };
        e.BeginAnimation(p, a, HandoffBehavior.SnapshotAndReplace);
    }

    public static MenuItem Item(string text, Action a, bool enabled = true) { var m = new MenuItem { Header = text, IsEnabled = enabled }; m.Click += (_, _) => a(); return m; }
}

/// <summary>Başka bir pencerenin canlı küçük görüntüsü. Resmi Windows çizer, biz yalnızca yerini söyleriz.</summary>
public sealed class LiveThumb : FrameworkElement
{
    readonly IntPtr _src; IntPtr _id; string _rect = "";
    public bool Working => _id != IntPtr.Zero;
    public LiveThumb(IntPtr src)
    {
        _src = src; Loaded += (_, _) => { if (_id == IntPtr.Zero && PresentationSource.FromVisual(this) is HwndSource h && Native.DwmRegisterThumbnail(h.Handle, _src, out var id) == 0) { _id = id; Update(); } };
        LayoutUpdated += (_, _) => Update(); Unloaded += (_, _) => { if (_id != IntPtr.Zero) Native.DwmUnregisterThumbnail(_id); _id = IntPtr.Zero; _rect = ""; };
    }
    void Update()
    {
        if (_id == IntPtr.Zero || PresentationSource.FromVisual(this) is not HwndSource h || h.RootVisual is not Visual root || ActualWidth < 1) return;
        if (Native.DwmQueryThumbnailSourceSize(_id, out var s) != 0 || s.W <= 0 || s.H <= 0) return;
        var t = TransformToAncestor(root); var d = h.CompositionTarget!.TransformToDevice; var a = d.Transform(t.Transform(new Point(0, 0))); var b = d.Transform(t.Transform(new Point(ActualWidth, ActualHeight)));
        double w = b.X - a.X, he = b.Y - a.Y, k = Math.Min(1, Math.Min(w / s.W, he / s.H)), dw = s.W * k, dh = s.H * k, x = a.X + (w - dw) / 2, y = a.Y + (he - dh) / 2;
        var p = new Native.THUMBPROPS { Flags = 1 | 4 | 8, Opacity = 255, Visible = true, Dest = new Native.RECT { L = (int)x, T = (int)y, R = (int)(x + dw), B = (int)(y + dh) } };
        var sig = $"{p.Dest.L},{p.Dest.T},{p.Dest.R},{p.Dest.B}"; if (sig == _rect) return; if (Native.DwmUpdateThumbnailProperties(_id, ref p) == 0) _rect = sig;
    }
}

/// <summary>Zamanlayıcı halkası.</summary>
/// <summary>Son ölçümlerin küçük çizgisi.</summary>
public sealed class Spark : FrameworkElement
{
    public double[] Values { get; set; } = Array.Empty<double>();
    public double Top { get; set; } = 1;
    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight; if (w < 4 || h < 4 || Values.Length < 2) return; const int n = 60; double step = w / (n - 1);
        Point P(int i) => new(w - (Values.Length - 1 - i) * step, h - 1 - Math.Clamp(Values[i] / Top, 0, 1) * (h - 2));
        StreamGeometry Path(bool fill) { var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(fill ? new Point(P(0).X, h) : P(0), fill, fill); for (int i = fill ? 0 : 1; i < Values.Length; i++) c.LineTo(P(i), !fill, true); if (fill) c.LineTo(new Point(w, h), false, false); } g.Freeze(); return g; }
        dc.DrawGeometry(Theme.Get("AccentSoft"), null, Path(true)); dc.DrawGeometry(null, new Pen(Theme.Get("Accent"), 1.5) { LineJoin = PenLineJoin.Round }, Path(false));
    }
}

public sealed class ProgressArc : FrameworkElement
{
    public double Value { get; set; }
    protected override void OnRender(DrawingContext dc)
    {
        double w = 7, r = Math.Min(ActualWidth, ActualHeight) / 2 - w / 2; if (r <= 0) return;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        dc.DrawEllipse(null, new Pen(Theme.Get("Track"), w), c, r, r);
        var v = Math.Clamp(Value, 0, 1); if (v <= 0) return;
        var pen = new Pen(Theme.Get("Accent"), w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        if (v > .999) { dc.DrawEllipse(null, pen, c, r, r); return; }
        var a = v * 2 * Math.PI; var end = new Point(c.X + r * Math.Sin(a), c.Y - r * Math.Cos(a));
        var g = new StreamGeometry();
        using (var x = g.Open()) { x.BeginFigure(new Point(c.X, c.Y - r), false, false); x.ArcTo(end, new Size(r, r), 0, v > .5, SweepDirection.Clockwise, true, false); }
        dc.DrawGeometry(null, pen, g);
    }
}

/// <summary>Çentik, çubuk ve Başlat için ortak: saydam, görev listesinde görünmeyen, odağı çalmayan pencere.</summary>
public abstract class OverlayWindow : Window
{
    public IntPtr Handle { get; private set; }
    protected OverlayWindow()
    {
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent;
        ShowInTaskbar = false; Topmost = true; ShowActivated = false; UseLayoutRounding = true; WindowStartupLocation = WindowStartupLocation.Manual;
        SetResourceReference(FontFamilyProperty, "AppFont"); SetResourceReference(ForegroundProperty, "TextBrush");
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
    }
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Handle = new WindowInteropHelper(this).Handle;
        Native.SetExStyle(Handle, Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
    }
    /// <summary>Klavye girişi gerekince pencerenin odak almasına izin verir.</summary>
    protected void AllowFocus(bool on)
    {
        if (on) { Native.SetExStyle(Handle, 0, Native.WS_EX_NOACTIVATE); Activate(); }
        else Native.SetExStyle(Handle, Native.WS_EX_NOACTIVATE);
    }
    /// <summary>Fiziksel piksel cinsinden yerleştirir (farklı ölçekli ekranlarda da doğru).</summary>
    protected void Place(double x, double y, double w, double h) { _last = (x, y, w, h); Native.SetWindowPos(Handle, Layer, (int)Math.Round(x), (int)Math.Round(y), (int)Math.Round(w), (int)Math.Round(h), Native.SWP_NOACTIVATE); }
    (double X, double Y, double W, double H)? _last;
    protected override void OnDpiChanged(DpiScale a, DpiScale b)
    {
        base.OnDpiChanged(a, b);
        // WPF ölçek değişince pencereyi kendi boyutlandırır; bizim yerleşimimizi geri koy.
        Dispatcher.BeginInvoke(() => { if (_last is { } l && Handle != IntPtr.Zero) Place(l.X, l.Y, l.W, l.H); });
    }
    protected virtual IntPtr Layer => Native.HWND_TOPMOST;
    public void Raise() => Native.SetWindowPos(Handle, Layer, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
}
