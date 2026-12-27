using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using ManagedShell.WindowsTray;

namespace Kiyi;

/// <summary>
/// Uygulamaların tepsi simgelerini alır (ManagedShell, Apache 2.0). Gezgin'in tepsisinin önüne görünmez bir pencere koyar;
/// kapanınca uygulamalara simgelerini yeniden Gezgin'e vermeleri söylenir.
/// </summary>
public sealed class TrayHost
{
    static readonly HashSet<string> Own = new(StringComparer.OrdinalIgnoreCase) { NotificationArea.VOLUME_GUID, NotificationArea.NETWORK_GUID, NotificationArea.POWER_GUID, NotificationArea.MICROPHONE_GUID };
    readonly App _app; TrayService? _svc; NotificationArea? _area;
    public bool Active => _area is { IsFailed: false };
    public event Action? Changed;
    public TrayHost(App app) => _app = app;

    public IEnumerable<NotifyIcon> Icons => Active ? _area!.TrayIcons.Where(i => !i.IsHidden && !Own.Contains(i.GUID.ToString()) && Native.IsWindow(i.HWnd)) : Array.Empty<NotifyIcon>();

    public void Apply(bool on)
    {
        if (on == (_area != null)) return;
        if (!on) { Stop(); return; }
        try
        {
            _svc = new TrayService(); _area = new NotificationArea(Array.Empty<string>(), _svc, new ExplorerTrayService());
            _area.TrayIcons.Clear(); _area.TrayIcons.CollectionChanged += OnIcons; _area.NotificationBalloonShown += OnBalloon; _area.Initialize();
            if (_area.IsFailed) { Log.Write("tepsi simgeleri alınamadı"); Stop(); }
        }
        catch (Exception e) { Log.Write("tepsi simgeleri", e); Stop(); }
    }
    public void Stop()
    {
        var a = _area; _area = null; if (a != null) { a.TrayIcons.CollectionChanged -= OnIcons; a.NotificationBalloonShown -= OnBalloon; }
        try { _svc?.Dispose(); } catch (Exception e) { Log.Write("tepsi kapatma", e); } _svc = null; a?.TrayIcons.Clear(); Changed?.Invoke();
    }
    void OnIcons(object? s, EventArgs e) => _app.Dispatcher.BeginInvoke(() => Changed?.Invoke());

    /// <summary>Eski tip balon bildirimler artık Gezgin'e gitmez; çentikte biz gösteririz.</summary>
    void OnBalloon(object? s, NotificationBalloonEventArgs e)
    {
        e.Handled = true; var b = e.Balloon; var o = SettingsStore.Current.Notifications; if (o.Quiet) return;
        _app.Dispatcher.BeginInvoke(() => { if (_app.CanTell) _app.Tell("bell", b.Title, o.HideContent ? "Yeni bildirim" : (b.Info ?? "").Replace('\n', ' ')); });
    }

    static uint Mouse => Native.GetCursorPos(out var p) ? (uint)(p.Y << 16 | p.X & 0xFFFF) : 0;
    static int Double => System.Windows.Forms.SystemInformation.DoubleClickTime;
    public static void Wire(FrameworkElement e, NotifyIcon i)
    {
        e.MouseEnter += (_, _) => { Spot(e, i); i.IconMouseEnter(Mouse); }; e.MouseLeave += (_, _) => i.IconMouseLeave(Mouse); e.MouseMove += (_, _) => i.IconMouseMove(Mouse);
        e.MouseDown += (_, a) => { a.Handled = true; Spot(e, i); i.IconMouseDown(a.ChangedButton, Mouse, Double); }; e.MouseUp += (_, a) => { a.Handled = true; i.IconMouseUp(a.ChangedButton, Mouse, Double); };
    }
    /// <summary>Uygulama menüsünü simgenin yanında açsın diye yerini bildirir.</summary>
    static void Spot(FrameworkElement e, NotifyIcon i)
    {
        if (PresentationSource.FromVisual(e) == null) return; var a = e.PointToScreen(new Point(0, 0)); var b = e.PointToScreen(new Point(e.ActualWidth, e.ActualHeight));
        i.Placement = new ManagedShell.Interop.NativeMethods.Rect { Left = (int)a.X, Top = (int)a.Y, Right = (int)b.X, Bottom = (int)b.Y };
    }
}
